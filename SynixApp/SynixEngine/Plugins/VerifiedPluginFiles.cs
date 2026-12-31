// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Synix_Control_Panel.SynixEngine;

/// <summary>Keep verified DLLs and their directories pinned for deferred managed and native loads.</summary>
internal sealed class VerifiedPluginFiles : IDisposable
{
    private readonly List<IDisposable> _handles = [];
    private readonly List<string> _folders = [];
    private readonly Dictionary<string, string> _paths = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyDictionary<string, string> Paths => _paths;

    internal static void CheckLocalPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith('\\') ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException(PluginErrors.Get("LocalDirectoryRequired"));

        var current = Path.GetPathRoot(path)!;
        foreach (var part in Path.GetRelativePath(current, path).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException(PluginErrors.Get("LinksForbidden"));
            }
            catch (FileNotFoundException) { break; }
            catch (DirectoryNotFoundException) { break; }
        }
    }

    private static VerifiedPluginFiles InspectLayout(string directory, IEnumerable<string> expected)
    {
        CheckLocalPath(directory);
        var files = new VerifiedPluginFiles();
        try
        {
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { directory };
            foreach (string name in expected)
            {
                string path = Path.GetFullPath(name, directory);
                if (!path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(PluginErrors.Get("InvalidPath"));
                allowed.Add(path);
                folders.Add(Path.GetDirectoryName(path)!);
            }
            foreach (string folder in folders.OrderBy(f => f.Length))
            {
                if (folder != directory && !Directory.Exists(folder)) continue;
                files._handles.Add(LockDirectory(folder));
                files._folders.Add(folder);
                foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
                {
                    var attributes = File.GetAttributes(entry);
                    bool isFolder = (attributes & FileAttributes.Directory) != 0;
                    if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                        !(isFolder ? folders : allowed).Contains(entry))
                        throw new InvalidDataException(PluginErrors.Get("UnexpectedEntry"));
                    if (!isFolder) files._paths.Add(Path.GetRelativePath(directory, entry), entry);
                }
            }
            return files;
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    // Only known package paths may be removed. Missing or damaged DLLs are
    // removable, but unknown files, links and unrecognized folders block cleanup.
    internal static void RemoveBuild(string directory, IEnumerable<string> expected)
    {
        using var files = InspectLayout(directory, expected);
        foreach (string path in files._paths.Values) File.Delete(path);
        for (int i = files._folders.Count - 1; i >= 0; i--)
        {
            files._handles[i].Dispose();
            Directory.Delete(files._folders[i], recursive: false);
        }
    }

    internal static VerifiedPluginFiles Open(string directory, IReadOnlyDictionary<string, string> expected,
        long expandedLimit = SynixPluginPackage.MaxExpanded, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var files = InspectLayout(directory, expected.Keys);
        try
        {
            long remaining = expandedLimit;
            foreach (var (name, hash) in expected)
            {
                token.ThrowIfCancellationRequested();
                if (!files._paths.TryGetValue(name.Replace('/', Path.DirectorySeparatorChar), out var path))
                    throw new FileNotFoundException(PluginErrors.Format("MissingFile", name));
                var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                files._handles.Add(file);
                remaining -= file.Length;
                if (remaining < 0 || !Convert.ToHexString(SHA256.HashData(file)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(PluginErrors.Format("IncompatibleFile", name));
            }
            return files;
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    internal static SafeFileHandle LockDirectory(string directory)
    {
        // FILE_FLAG_BACKUP_SEMANTICS opens the directory itself. Withhold delete
        // sharing to prevent renames while the loader uses absolute paths.
        var handle = CreateFileW(directory, 0, FileShare.Read | FileShare.Write, IntPtr.Zero,
            FileMode.Open, 0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid) throw new IOException(PluginErrors.Get("CannotLock"), new Win32Exception(Marshal.GetLastWin32Error()));
        try
        {
            CheckLocalPath(directory);
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        for (int i = _handles.Count - 1; i >= 0; i--) _handles[i].Dispose();
        _handles.Clear();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);
}

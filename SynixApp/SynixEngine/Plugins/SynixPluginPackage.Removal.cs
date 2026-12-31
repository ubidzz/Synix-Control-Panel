// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixEngine;

internal enum PluginInstallState { NotInstalled, Installed, OtherBuild, RemovalPending, Unavailable, Preparing }

internal sealed partial class SynixPluginPackage
{
    // The marker carries no paths, commands or package names. On the next
    // dashboard launch we only revisit this plug-in's own version directories.
    private string RemovalMarker => Path.Combine(_pluginDirectory, ".remove");

    private bool RemovalPending
    {
        get
        {
            VerifiedPluginFiles.CheckLocalPath(RemovalMarker);
            return File.Exists(RemovalMarker);
        }
    }

    private IEnumerable<string> InstalledBuilds() =>
        Directory.EnumerateDirectories(_pluginDirectory).Where(path =>
            Path.GetFileName(path) is { Length: 64 } name && name.All(char.IsAsciiHexDigit));

    internal PluginInstallState GetInstallState(string entryFile)
    {
        try
        {
            if (RemovalPending) return PluginInstallState.RemovalPending;
            if (!Directory.Exists(_pluginDirectory)) return PluginInstallState.NotInstalled;
            string path = Path.Combine(DirectoryPath, entryFile);
            VerifiedPluginFiles.CheckLocalPath(path);
            if (File.Exists(path)) return PluginInstallState.Installed;
            return InstalledBuilds().Any() ? PluginInstallState.OtherBuild : PluginInstallState.NotInstalled;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return PluginInstallState.Unavailable;
        }
    }

    internal void FinishPendingRemoval()
    {
        if (RemovalPending) Remove();
    }

    internal void Remove(bool currentBuildInUse = false)
    {
        VerifiedPluginFiles.CheckLocalPath(RemovalMarker);
        if (!Directory.Exists(_pluginDirectory)) return;
        using (VerifiedPluginFiles.LockDirectory(_pluginDirectory))
        {
            if (!RemovalPending)
            {
                using var marker = new FileStream(RemovalMarker, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }

            bool locked = false;
            foreach (string build in InstalledBuilds().ToArray())
            {
                if (currentBuildInUse && string.Equals(build, DirectoryPath, StringComparison.OrdinalIgnoreCase))
                {
                    locked = true;
                    continue;
                }
                try
                {
                    VerifiedPluginFiles.RemoveBuild(build, _expected.Keys);
                }
                catch (IOException ex) when (ex.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021))
                {
                    // Windows keeps loaded DLLs locked. Keep the marker so the
                    // dashboard cannot reopen the plug-in before the next launch.
                    locked = true;
                }
            }
            if (locked) return;
            if (Id == "firewall")
            {
                foreach (string name in new[] { ".current.json", ".pending.json" })
                {
                    string path = Path.Combine(_pluginDirectory, name);
                    VerifiedPluginFiles.CheckLocalPath(path);
                    File.Delete(path);
                }
            }
            VerifiedPluginFiles.CheckLocalPath(RemovalMarker);
            File.Delete(RemovalMarker);
        }

        if (!Directory.EnumerateFileSystemEntries(_pluginDirectory).Any())
            Directory.Delete(_pluginDirectory, recursive: false);
    }
}

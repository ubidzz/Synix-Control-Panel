// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace Synix_Control_Panel.SynixEngine;

/// <summary>A first-party plug-in. Only the app can define the package and its allowed files.</summary>
internal sealed partial class SynixPluginPackage
{
    private const int MaxDownload = 48 * 1024 * 1024;
    internal const long MaxExpanded = 96L * 1024 * 1024;
    // The Firewall bundle includes its offline IP location database.
    private int DownloadLimit => Id == "firewall" ? 128 * 1024 * 1024 : MaxDownload;
    private long ExpandedLimit => Id == "firewall" ? 192L * 1024 * 1024 : MaxExpanded;
    private static readonly HttpClient Website = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = MaxDownload };

    private readonly Dictionary<string, string> _expected = new(StringComparer.OrdinalIgnoreCase);
    internal string Id { get; }
    internal string Build { get; }
    internal Uri DownloadUri { get; }
    private readonly string _pluginDirectory;
    internal string PluginDirectory => _pluginDirectory;
    internal string DirectoryPath => Path.Combine(_pluginDirectory, Build);

    internal SynixPluginPackage(string id, string resource)
#if SYNIX_STABLE_RELEASE
        : this(id, resource, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Synix", "Plugins")) { }
#else
        : this(id, resource, Path.Combine(AppContext.BaseDirectory, "Plugins")) { }
#endif

    internal SynixPluginPackage(string id, string resource, string pluginsRoot)
        : this(id, pluginsRoot, typeof(SynixPluginPackage).Assembly.GetManifestResourceStream(resource)) { }

#if !SYNIX_STABLE_RELEASE
    internal static SynixPluginPackage FromTestManifest(string id, string pluginsRoot, Stream manifest)
        => new(id, pluginsRoot, manifest);
#endif

    private SynixPluginPackage(string id, string pluginsRoot, Stream? manifest)
    {
        if (id.Length is < 1 or > 48 || id.Any(c => !(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            throw new ArgumentException(PluginErrors.Get("InvalidId"), nameof(id));
        Id = id;
        _pluginDirectory = Path.Combine(pluginsRoot, Id);
        using var reader = new StreamReader(manifest ?? throw new InvalidDataException(PluginErrors.Get("MissingManifest")));
        Build = reader.ReadLine()?.ToLowerInvariant() ?? "";
        if (Build.Length != 64 || !Build.All(char.IsAsciiHexDigit))
            throw new InvalidDataException(PluginErrors.Get("InvalidDigest"));
        DownloadUri = new Uri($"https://synix.info/plugins/{Id}/{Build}.zip");
        while (reader.ReadLine() is { } line)
        {
            string[] parts = line.Split(' ', 2);
            if (parts.Length != 2) throw new InvalidDataException(PluginErrors.Get("InvalidFileName"));
            string name = parts[1].Replace('\\', '/');
            string[] segments = name.Split('/');
            if (segments.Length > 2 || !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                segments.Any(part => part.Length == 0 || !char.IsAsciiLetterOrDigit(part[0]) ||
                    part.EndsWith('.') || part.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))))
                throw new InvalidDataException(PluginErrors.Get("InvalidFileName"));
            _expected.Add(name, parts[0]);
        }
        if (_expected.Count == 0) throw new InvalidDataException(PluginErrors.Get("EmptyManifest"));
    }

    // A signed Firewall release can replace file hashes, never the host's list of
    // loadable paths, its website, or its install root.
    internal SynixPluginPackage FirewallUpdate(string manifest)
    {
        if (Id != "firewall") throw new InvalidDataException(PluginErrors.Get("InvalidId"));
        var update = new SynixPluginPackage(Id, Path.GetDirectoryName(_pluginDirectory)!,
            new MemoryStream(System.Text.Encoding.UTF8.GetBytes(manifest)));
        if (update._expected.Count != _expected.Count || update._expected.Any(pair =>
            !_expected.ContainsKey(pair.Key) || pair.Value.Length != 64 || !pair.Value.All(char.IsAsciiHexDigit)))
            throw new InvalidDataException(PluginErrors.Get("UnexpectedCount"));
        return update;
    }

    internal VerifiedPluginFiles OpenVerified(string directory, CancellationToken token = default) =>
        VerifiedPluginFiles.Open(directory, _expected, ExpandedLimit, token);

    internal void VerifyFiles(string directory)
    {
        using var verified = OpenVerified(directory);
    }

    internal async Task InstallAsync(CancellationToken cancellation)
    {
        if (RemovalPending) throw new InvalidOperationException(PluginErrors.Get("RemovalPending"));
#if !SYNIX_STABLE_RELEASE
        string localArchive = Path.Combine(AppContext.BaseDirectory, "PluginPackages", Id + ".zip");
        if (File.Exists(localArchive))
        {
            using var local = File.OpenRead(localArchive);
            await InstallAsync(local, DirectoryPath, cancellation).ConfigureAwait(false);
            return;
        }
#endif
        await DownloadAsync(Website, DirectoryPath, cancellation).ConfigureAwait(false);
    }

    internal async Task DownloadAsync(HttpClient client, string destination, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var response = await client.GetAsync(DownloadUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > DownloadLimit)
            throw new HttpRequestException(PluginErrors.Get("InvalidResponse"), null, response.StatusCode);
        using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        await Task.Run(() => InstallAsync(stream, destination, timeout.Token), timeout.Token).ConfigureAwait(false);
    }

    internal async Task InstallAsync(Stream stream, string destination, CancellationToken cancellation)
    {
        // Authenticate the exact bytes before parsing a single archive entry. Use a
        // bounded private copy even for a chunked response or a local publish test.
        // The Firewall includes a large city database. Spool it to a private,
        // delete-on-close file instead of repeatedly resizing a large UI-process buffer.
        cancellation.ThrowIfCancellationRequested();
        using Stream bytes = Id == "firewall"
            ? new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
                FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920,
                FileOptions.DeleteOnClose | FileOptions.Asynchronous)
            : new MemoryStream(stream is FileStream file && file.Length <= DownloadLimit ? (int)file.Length : 0);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer, cancellation).ConfigureAwait(false)) != 0)
        {
            if (bytes.Length + count > DownloadLimit) throw new InvalidDataException(PluginErrors.Get("DownloadTooLarge"));
            hash.AppendData(buffer, 0, count);
            await bytes.WriteAsync(buffer.AsMemory(0, count), cancellation).ConfigureAwait(false);
        }
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != Build)
            throw new InvalidDataException(PluginErrors.Get("WrongBuild"));
        bytes.Position = 0;
        using var zip = new ZipArchive(bytes, ZipArchiveMode.Read);
        if (zip.Entries.Count != _expected.Count) throw new InvalidDataException(PluginErrors.Get("UnexpectedCount"));
        var staging = new DirectoryInfo(destination + ".tmp-" + Guid.NewGuid().ToString("N"));
        VerifiedPluginFiles.CheckLocalPath(destination);
        staging.Create();
        try
        {
            long remaining = ExpandedLimit;
            VerifiedPluginFiles.CheckLocalPath(staging.FullName);
            // Only embedded names become paths. Never extract a path supplied by the website.
            foreach (string name in _expected.Keys)
            {
                cancellation.ThrowIfCancellationRequested();
                var entry = zip.GetEntry(name) ?? throw new InvalidDataException(PluginErrors.Format("MissingFile", name));
                if (entry.Length > remaining) throw new InvalidDataException(PluginErrors.Get("PackageTooLarge"));
                string target = Path.Combine(staging.FullName, name);
                VerifiedPluginFiles.CheckLocalPath(target);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var source = entry.Open();
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                int read;
                while ((read = source.Read(buffer)) != 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (read > remaining || output.Length + read > entry.Length)
                        throw new InvalidDataException(PluginErrors.Get("SizeMismatch"));
                    output.Write(buffer, 0, read);
                    remaining -= read;
                }
            }
            VerifyFiles(staging.FullName);
            cancellation.ThrowIfCancellationRequested();
            // Only a complete, verified directory becomes visible to the dashboard.
            if (Directory.Exists(destination))
            {
                VerifyFiles(destination);
                return;
            }
            VerifiedPluginFiles.CheckLocalPath(destination);
            Directory.Move(staging.FullName, destination);
        }
        finally
        {
            if (Directory.Exists(staging.FullName)) Directory.Delete(staging.FullName, recursive: true);
        }
    }
}

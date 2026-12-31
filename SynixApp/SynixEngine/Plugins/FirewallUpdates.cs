// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Synix_Control_Panel.SynixEngine;

internal enum FirewallUpdateResult { None, Current, Installed, Restart, Failed }

/// <summary>Only the dashboard writes receipts. Monitor and UAC helpers read the same signed active release.</summary>
internal sealed class FirewallUpdates
{
    internal const string Feed = "https://synix.info/plugins/firewall/latest.json";
    private const string EntryFile = "Synix.Firewall.dll";
    private const int MaxReceipt = 64 * 1024;
    private readonly SynixPluginPackage _embedded;
    private readonly Version _minimum;
    private readonly byte[] _publicKey;
    private string Current => Path.Combine(_embedded.PluginDirectory, ".current.json");
    private string Pending => Path.Combine(_embedded.PluginDirectory, ".pending.json");
    internal SynixPluginPackage Package { get; private set; }
    internal Version InstalledVersion { get; private set; }
    internal Version? PendingVersion { get; private set; }

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(FirewallUpdates).Assembly.GetManifestResourceStream("Synix.Firewall." + name)!);
        return reader.ReadToEnd().Trim();
    }

    internal FirewallUpdates(SynixPluginPackage embedded)
        : this(embedded, Version.Parse(Resource("version")), Convert.FromBase64String(Resource("public"))) { }

    internal FirewallUpdates(SynixPluginPackage embedded, Version minimum, byte[] publicKey)
    {
        _embedded = Package = embedded;
        _minimum = InstalledVersion = minimum;
        _publicKey = publicKey;
        var active = ReadLocal(Current);
        if (active is not null && active.Package.GetInstallState(EntryFile) == PluginInstallState.Installed)
        {
            Package = active.Package;
            InstalledVersion = active.Version;
        }
    }

    private sealed record Release(Version Version, SynixPluginPackage Package);

    private Release Verify(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
        var root = document.RootElement;
        var version = root.GetProperty("version").GetString();
        var manifest = root.GetProperty("manifest").GetString();
        var signature = root.GetProperty("signature").GetBytesFromBase64();
        if (!Version.TryParse(version, out var parsed) || parsed.Build < 0 || parsed.Revision >= 0 ||
            parsed.ToString(3) != version || parsed < _minimum || string.IsNullOrEmpty(manifest))
            throw new InvalidDataException(PluginErrors.Get("WrongBuild"));
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(_publicKey, out _);
        byte[] message = Encoding.UTF8.GetBytes($"Synix.Firewall/win-x64/net11/v1\n{version}\n{manifest}");
        if (!key.VerifyData(message, signature, HashAlgorithmName.SHA256))
            throw new InvalidDataException(PluginErrors.Get("WrongBuild"));
        return new(parsed, _embedded.FirewallUpdate(manifest));
    }

    private Release? ReadLocal(string path)
    {
        try
        {
            VerifiedPluginFiles.CheckLocalPath(path);
            if (!File.Exists(path)) return null;
            using var file = File.OpenRead(path);
            if (file.Length is < 1 or > MaxReceipt) return null;
            var data = new byte[(int)file.Length];
            file.ReadExactly(data);
            return Verify(data);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or CryptographicException or JsonException or FormatException or KeyNotFoundException
            or InvalidOperationException or ArgumentException)
        {
            ApplicationLogService.WriteSuppressedException(ex);
            return null;
        }
    }

    private static void Save(string path, byte[] data)
    {
        VerifiedPluginFiles.CheckLocalPath(path);
        using var folder = VerifiedPluginFiles.LockDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N");
        using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            file.Write(data);
            file.Flush(true);
        }
        try { File.Move(temp, path, true); }
        finally { File.Delete(temp); }
    }

    internal void PrepareForStartup(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (Package.GetInstallState(EntryFile) == PluginInstallState.RemovalPending)
            {
                Package.FinishPendingRemoval();
                Reset();
            }
            else ActivatePending(token);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // A damaged or locked update must leave the active release usable.
            ApplicationLogService.WriteSuppressedException(exception);
        }
    }

    // Called on normal dashboard startup only, before loading any plug-in DLL.
    internal void ActivatePending(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var next = ReadLocal(Pending);
        if (next is null || next.Version < InstalledVersion ||
            (next.Version == InstalledVersion && Package.GetInstallState(EntryFile) == PluginInstallState.Installed) ||
            next.Package.GetInstallState(EntryFile) != PluginInstallState.Installed) return;
        // A newly published host can have the same minimum version as a queued
        // website build but a different archive. Use the signed local copy.
        using var verified = next.Package.OpenVerified(next.Package.DirectoryPath, token);
        VerifiedPluginFiles.CheckLocalPath(Current);
        VerifiedPluginFiles.CheckLocalPath(Pending);
        token.ThrowIfCancellationRequested();
        File.Move(Pending, Current, true);
        Package = next.Package;
        InstalledVersion = next.Version;
        PendingVersion = null;
    }

    internal void Reset()
    {
        Package = _embedded;
        InstalledVersion = _minimum;
        PendingVersion = null;
    }

    internal async Task<FirewallUpdateResult> CheckAsync(HttpClient client, bool install, CancellationToken token)
    {
        var state = Package.GetInstallState(EntryFile);
        if (state is PluginInstallState.Unavailable or PluginInstallState.RemovalPending ||
            (!install && state == PluginInstallState.NotInstalled)) return FirewallUpdateResult.None;
        bool running = state == PluginInstallState.Installed;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        using var response = await client.GetAsync(Feed, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException(PluginErrors.Get("InvalidResponse"), null, response.StatusCode);
        await response.Content.LoadIntoBufferAsync(MaxReceipt, limit.Token).ConfigureAwait(false);
        byte[] data = await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false);
        var latest = Verify(data);
        if (PendingVersion != null && latest.Version <= PendingVersion) return FirewallUpdateResult.Restart;
        if (running && latest.Version <= InstalledVersion) return FirewallUpdateResult.Current;
        var next = latest.Package;
        if (next.GetInstallState(EntryFile) == PluginInstallState.Installed)
            next.VerifyFiles(next.DirectoryPath);
        else
            await next.DownloadAsync(client, next.DirectoryPath, token).ConfigureAwait(false);

        token.ThrowIfCancellationRequested();
        if (next.GetInstallState(EntryFile) != PluginInstallState.Installed)
            throw new InvalidDataException(PluginErrors.Get("Unavailable"));
        Save(running ? Pending : Current, data);
        if (running)
        {
            PendingVersion = latest.Version;
            return FirewallUpdateResult.Restart;
        }
        Package = next;
        InstalledVersion = latest.Version;
        return FirewallUpdateResult.Installed;
    }
}

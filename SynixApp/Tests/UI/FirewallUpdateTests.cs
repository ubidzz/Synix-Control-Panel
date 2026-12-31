// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Synix_Control_Panel.SynixApp.UI.Firewall;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class FirewallUpdateTests : IDisposable
{
    private const string Dll = "Synix.Firewall.dll";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("Synix-Firewall-Update-");
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Site _site = new();
    private readonly HttpClient _client;
    private readonly SynixPluginPackage _base;

    public FirewallUpdateTests()
    {
        _client = new HttpClient(_site);
        string manifest = Release("0.1.12");
        _base = SynixPluginPackage.FromTestManifest("firewall", _root.FullName, new MemoryStream(Encoding.UTF8.GetBytes(manifest)));
    }

    private FirewallUpdates Open() => new(_base, new Version(0, 1, 12), _key.ExportSubjectPublicKeyInfo());

    private string Release(string version, string name = Dll)
    {
        using var bytes = new MemoryStream();
        byte[] data = Encoding.UTF8.GetBytes(version);
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, true))
        using (var file = archive.CreateEntry(name).Open()) file.Write(data);
        _site.Package = bytes.ToArray();
        string manifest = Convert.ToHexString(SHA256.HashData(_site.Package)) + "\n" +
            Convert.ToHexString(SHA256.HashData(data)) + " " + name;
        byte[] message = Encoding.UTF8.GetBytes($"Synix.Firewall/win-x64/net11/v1\n{version}\n{manifest}");
        var signature = _key.SignData(message, HashAlgorithmName.SHA256);
        _site.Metadata = JsonSerializer.SerializeToUtf8Bytes(new {version, manifest, signature});
        return manifest;
    }

    [Fact]
    public async Task SlowStartupKeepsTheDashboardResponsiveAndActivatesOnce()
    {
        var installed = Open();
        await installed.CheckAsync(_client, true, default);
        Release("0.1.19");
        await installed.CheckAsync(_client, false, default);

        WorkflowUiTest.Run(() =>
        {
            int ui = Environment.CurrentManagedThreadId;
            using var entered = new ManualResetEventSlim();
            using var resume = new ManualResetEventSlim();
            int reads = 0;
            var startup = new FirewallStartup(() =>
            {
                Assert.NotEqual(ui, Environment.CurrentManagedThreadId);
                Interlocked.Increment(ref reads);
                entered.Set();
                if (!resume.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
                return Open();
            });
            var preparing = startup.PrepareAsync(default);
            try
            {
                WorkflowUiTest.WaitUntil(() => entered.IsSet);
                Assert.Same(preparing, startup.PrepareAsync(default));
                bool handled = false;
                SynchronizationContext.Current!.Post(_ => handled = true, null);
                WorkflowUiTest.WaitUntil(() => handled);
                Assert.False(preparing.IsCompleted);
                Assert.Equal(PluginInstallState.Preparing, startup.State);
                Assert.Equal(_base.Build, Open().Package.Build);
            }
            finally { resume.Set(); }
            WorkflowUiTest.Pump(preparing);
            Assert.Equal(1, reads);
            Assert.Equal(PluginInstallState.Installed, startup.State);
            Assert.Equal(new Version(0, 1, 19), startup.Updates.InstalledVersion);
            Assert.Equal(startup.Updates.Package.Build, Open().Package.Build);
        });
    }

    [Fact]
    public async Task ClosingDuringStartupKeepsThePendingReleaseForNextLaunch()
    {
        var updates = Open();
        await updates.CheckAsync(_client, true, default);
        Release("0.1.19");
        await updates.CheckAsync(_client, false, default);
        using var stop = new CancellationTokenSource();
        var startup = new FirewallStartup(() =>
        {
            var active = Open();
            stop.Cancel();
            return active;
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => startup.PrepareAsync(stop.Token));
        Assert.Equal(_base.Build, Open().Package.Build);
        var retry = new FirewallStartup(Open);
        await retry.PrepareAsync(default);
        Assert.Equal(new Version(0, 1, 19), retry.Updates.InstalledVersion);
    }

    [Fact]
    public async Task DamagedPendingFilesKeepTheWorkingPluginAndRemovalStillWins()
    {
        var updates = Open();
        await updates.CheckAsync(_client, true, default);
        string id = Release("0.1.19").Split('\n')[0].ToLowerInvariant();
        await updates.CheckAsync(_client, false, default);
        var path = Path.Combine(_base.PluginDirectory, id, Dll);
        File.WriteAllText(path, "damaged");
        var startup = new FirewallStartup(Open);
        await startup.PrepareAsync(default);
        Assert.Equal(_base.Build, startup.Updates.Package.Build);
        Assert.Equal(_base.Build, Open().Package.Build);
        startup.Updates.Package.VerifyFiles(_base.DirectoryPath);
        startup.Updates.Package.Remove(currentBuildInUse: true);
        var removal = new FirewallStartup(Open);
        await removal.PrepareAsync(default);
        Assert.Equal(PluginInstallState.NotInstalled, removal.State);
        Assert.False(Directory.Exists(_base.PluginDirectory));
    }

    [Fact]
    public async Task UpdatedHostCanActivateAnAlreadyDownloadedReleaseAtItsMinimumVersion()
    {
        var updates = Open();
        await updates.CheckAsync(_client, true, default);
        string id = Release("0.1.19").Split('\n')[0].ToLowerInvariant();
        await updates.CheckAsync(_client, false, default);
        int requests = _site.Requests.Count;
        var newHost = SynixPluginPackage.FromTestManifest("firewall", _root.FullName,
            new MemoryStream(Encoding.UTF8.GetBytes(Release("0.1.20"))));
        var minimum = new Version(0, 1, 19);
        var startup = new FirewallStartup(() => new(newHost, minimum, _key.ExportSubjectPublicKeyInfo()));
        await startup.PrepareAsync(default);
        Assert.Equal(id, startup.Updates.Package.Build);
        Assert.Equal(minimum, startup.Updates.InstalledVersion);
        Assert.Equal(requests, _site.Requests.Count);
        Assert.Equal(id, Open().Package.Build);
    }

    [Fact]
    public async Task OptionalInstallThenUpdateOnRestartAndUninstall()
    {
        var updates = Open();
        Assert.Equal(FirewallUpdateResult.None, await updates.CheckAsync(_client, false, default));
        Assert.Empty(_site.Requests);
        Assert.Equal(FirewallUpdateResult.Installed, await updates.CheckAsync(_client, true, default));
        Assert.Equal(_base.DownloadUri, _site.Requests[1]);
        Assert.Equal(FirewallUpdateResult.Current, await updates.CheckAsync(_client, false, default));
        Assert.Equal(3, _site.Requests.Count);
        Release("0.1.13");
        Assert.Equal(FirewallUpdateResult.Restart, await updates.CheckAsync(_client, false, default));
        Assert.Equal(new Version(0, 1, 13), updates.PendingVersion);
        Assert.Equal(_base.Build, updates.Package.Build);
        Assert.Equal(_base.Build, Open().Package.Build);
        Assert.Equal(FirewallUpdateResult.Restart, await updates.CheckAsync(_client, false, default));
        Assert.Equal(6, _site.Requests.Count);
        var next = Open();
        next.ActivatePending();
        Assert.NotEqual(_base.Build, next.Package.Build);
        Assert.Equal(next.Package.Build, Open().Package.Build);
        Assert.Equal(new Version(0, 1, 13), Open().InstalledVersion);
        Release("0.1.12");
        Assert.Equal(FirewallUpdateResult.Current, await next.CheckAsync(_client, false, default));
        Assert.Equal(7, _site.Requests.Count);
        next.Package.Remove(true);
        Assert.Equal(FirewallUpdateResult.None, await next.CheckAsync(_client, false, default));
        next.Package.FinishPendingRemoval();
        Assert.False(Directory.Exists(_base.PluginDirectory));
        Assert.Equal(FirewallUpdateResult.None, await Open().CheckAsync(_client, false, default));
        Assert.Equal(7, _site.Requests.Count);
    }

    [Fact]
    public async Task EarlierDesktopBuildGetsLatestEvenWhenItsExactZipIsMissing()
    {
        Directory.CreateDirectory(Path.Combine(_base.PluginDirectory, new string('a', 64)));
        Release("0.2.0");
        var updates = Open();
        Assert.Equal(FirewallUpdateResult.Installed, await updates.CheckAsync(_client, false, default));
        Assert.Equal(new Version(0, 2, 0), Open().InstalledVersion);
        Assert.DoesNotContain(_base.DownloadUri, _site.Requests);
        Assert.Equal(2, _site.Requests.Count);
    }

    [Fact]
    public async Task InvalidSignatureUnexpectedPathsAndBrokenZipKeepWorkingInstall()
    {
        var updates = Open();
        await updates.CheckAsync(_client, true, default);
        Release("0.1.13");
        _site.Metadata = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(_site.Metadata).Replace("0.1.13", "0.1.14"));
        await Assert.ThrowsAsync<InvalidDataException>(() => updates.CheckAsync(_client, false, default));
        Release("0.1.13", "unapproved.dll");
        await Assert.ThrowsAsync<InvalidDataException>(() => updates.CheckAsync(_client, false, default));
        Assert.Equal(4, _site.Requests.Count);
        Release("0.1.13");
        _site.Package = [1, 2, 3];
        await Assert.ThrowsAsync<InvalidDataException>(() => updates.CheckAsync(_client, false, default));
        Assert.Null(updates.PendingVersion);
        var again = Open();
        again.ActivatePending();
        Assert.Equal(_base.Build, again.Package.Build);
        again.Package.VerifyFiles(again.Package.DirectoryPath);
    }

    [Fact]
    public async Task MissingOversizedAndCancelledRequestsDoNotInstall()
    {
        var updates = Open();
        _site.Status = HttpStatusCode.NotFound;
        await Assert.ThrowsAsync<HttpRequestException>(() => updates.CheckAsync(_client, true, default));
        _site.Status = HttpStatusCode.OK;
        _site.Metadata = new byte[65537];
        await Assert.ThrowsAsync<HttpRequestException>(() => updates.CheckAsync(_client, true, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updates.CheckAsync(_client, true, new CancellationToken(true)));
        Assert.False(Directory.Exists(_base.DirectoryPath));
    }

    private sealed class Site : HttpMessageHandler
    {
        internal byte[] Metadata = [], Package = [];
        internal readonly List<Uri> Requests = [];
        internal HttpStatusCode Status = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var url = request.RequestUri!;
            Assert.Equal("https", url.Scheme);
            Assert.Equal("synix.info", url.Host);
            Requests.Add(url);
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new ByteArrayContent(url.AbsoluteUri == FirewallUpdates.Feed ? Metadata : Package)
            });
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _key.Dispose();
        _root.Delete(true);
    }
}

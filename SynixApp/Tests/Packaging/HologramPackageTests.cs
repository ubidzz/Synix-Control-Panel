// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Synix_Control_Panel.SynixApp.UI.Hologram;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class HologramPackageTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("Synix-Plugin-Test-");
    private readonly byte[] _download;
    private readonly byte[]? _fixtureManifest;
    private SynixPluginPackage Package { get; }
    private string Destination => Package.DirectoryPath;
    private PluginInstallState State => Package.GetInstallState(HologramPluginLoader.FileName);

    public HologramPackageTests()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "PluginPackages", "hologram.zip");
        if (File.Exists(local))
        {
            _download = File.ReadAllBytes(local);
        }
        else
        {
            // The public checkout contains no renderer. Test the same package
            // policies with inert bytes, including a nested language resource.
            using var archive = new MemoryStream();
            var hashes = new List<string>();
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (string name in new[] { HologramPluginLoader.FileName, "fr/Example.resources.dll" })
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(name);
                    using var file = zip.CreateEntry(name).Open();
                    file.Write(bytes);
                    hashes.Add($"{Convert.ToHexString(SHA256.HashData(bytes))} {name}");
                }
            }
            _download = archive.ToArray();
            _fixtureManifest = Encoding.UTF8.GetBytes(Convert.ToHexString(SHA256.HashData(_download)) + "\n" + string.Join('\n', hashes));
        }
        Package = OpenPackage();
    }

    private SynixPluginPackage OpenPackage() => _fixtureManifest == null
        ? new SynixPluginPackage("hologram", "Synix.Hologram.files", _root.FullName)
        : SynixPluginPackage.FromTestManifest("hologram", _root.FullName, new MemoryStream(_fixtureManifest));

    private async Task Install()
    {
        using var stream = new MemoryStream(_download);
        await Package.InstallAsync(stream, Destination, CancellationToken.None);
    }
    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public async Task RemovalDeletesAllBuildsPreservesUnrelatedFilesAndAllowsReinstall()
    {
        Assert.Equal(PluginInstallState.NotInstalled, State);
        await Install();
        Assert.Equal(PluginInstallState.Installed, State);
        string parent = Path.GetDirectoryName(Destination)!;
        string earlier = Path.Combine(parent, new string('b', 64));
        Directory.Move(Destination, earlier);
        Assert.Equal(PluginInstallState.OtherBuild, State);
        await Install();
        string unrelated = Path.Combine(parent, "keep.txt");
        File.WriteAllText(unrelated, "preserved");
        string otherPlugin = _root.CreateSubdirectory("other").FullName;
        string sentinel = Path.Combine(otherPlugin, "other.dll");
        File.WriteAllText(sentinel, "preserved");
        Package.Remove();
        Assert.Equal(PluginInstallState.NotInstalled, State);
        Assert.False(Directory.Exists(Destination));
        Assert.False(Directory.Exists(earlier));
        Assert.Equal("preserved", File.ReadAllText(unrelated));
        Assert.Equal("preserved", File.ReadAllText(sentinel));
        await Install();
        Package.VerifyFiles(Destination);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovalDisablesLockedPluginUntilNextLaunch(bool alreadyLoaded)
    {
        await Install();
        using (var files = Package.OpenVerified(Destination))
        {
            Package.Remove(alreadyLoaded);
            Assert.Equal(PluginInstallState.RemovalPending, State);
            Assert.True(Directory.Exists(Destination));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Package.InstallAsync(CancellationToken.None));
        }
        var reopened = OpenPackage();
        reopened.FinishPendingRemoval();
        reopened.FinishPendingRemoval();
        Assert.False(Directory.Exists(Destination));
        Assert.Empty(_root.EnumerateFileSystemInfos());
        Assert.Equal(PluginInstallState.NotInstalled, State);
    }

    [Fact]
    public async Task RemovalRefusesUnrecognizedFilesAndCanCleanDamagedPackages()
    {
        await Install();
        string unrelated = Path.Combine(Destination, "save.dat");
        File.WriteAllText(unrelated, "untouched");
        Assert.Throws<InvalidDataException>(() => Package.Remove());
        Assert.Equal("untouched", File.ReadAllText(unrelated));
        File.Delete(unrelated);
        File.AppendAllText(Path.Combine(Destination, HologramPluginLoader.FileName), "damaged");
        Package.Remove();
        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    [Fact]
    public void PluginDiagnosticsResolveFromTheHostCatalog()
    {
        var error = Assert.Throws<ArgumentException>(() => new SynixPluginPackage("../", "unused"));
        Assert.Contains("Invalid plug-in ID.", error.Message);
        Assert.Contains("Example.dll", PluginErrors.Format("MissingFile", "Example.dll"));
    }

    [Fact]
    public async Task InstallsFromSynixOnlyAndChecksEveryFileBeforeActivation()
    {
        Assert.Matches("^https://synix[.]info/plugins/hologram/[a-f0-9]{64}[.]zip$", Package.DownloadUri.AbsoluteUri);
        byte[] bytes = _download.ToArray();
        Assert.Equal(Package.Build, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var client = new HttpClient(new WebsiteResponse(Package.DownloadUri, HttpStatusCode.OK, bytes));
        await Package.DownloadAsync(client, Destination, CancellationToken.None);
        using var files = Package.OpenVerified(Destination);
        Assert.Contains(HologramPluginLoader.FileName, files.Paths.Keys);
        Assert.Throws<IOException>(() => File.WriteAllText(files.Paths[HologramPluginLoader.FileName], "altered"));
        Assert.Single(_root.EnumerateDirectories());
    }

    [Theory]
    [InlineData("Synix.Hologram.dll")]
    [InlineData("../outside.dll")]
    [InlineData("Other.dll")]
    public async Task WrongBuildOrUnexpectedPathCannotInstall(string name)
    {
        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.WriteByte(7);
        }
        archive.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => Package.InstallAsync(archive, Destination, CancellationToken.None));
        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    [Fact]
    public async Task UnexpectedLocalDllOrEditedFilesBlockActivation()
    {
        using var archive = new MemoryStream(_download);
        await Package.InstallAsync(archive, Destination, CancellationToken.None);
        string extra = Path.Combine(Destination, "Unknown.dll");
        File.WriteAllText(extra, "unexpected");
        Assert.Throws<InvalidDataException>(() => Package.VerifyFiles(Destination));
        File.Delete(extra);
        File.AppendAllText(Path.Combine(Destination, HologramPluginLoader.FileName), "changed");
        Assert.Throws<InvalidDataException>(() => Package.VerifyFiles(Destination));
    }

    [Fact]
    public async Task CancellationAndWrongArchiveHashLeaveNoFiles()
    {
        byte[] bytes = _download.ToArray();
        using var stream = new MemoryStream(bytes);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Package.InstallAsync(stream, Destination, new CancellationToken(true)));
        bytes[^1] ^= 1;
        stream.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => Package.InstallAsync(stream, Destination, CancellationToken.None));
        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    [Fact]
    public async Task JunctionCannotRedirectInstallationOrRemoval()
    {
        string link = Path.Combine(_root.FullName, Package.Id);
        string target = _root.CreateSubdirectory("target").FullName;
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (string arg in new[] { "/d", "/c", "mklink", "/J", link, target }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        Assert.True(process.WaitForExit(10000));
        Assert.Equal(0, process.ExitCode);
        try
        {
            using var archive = new MemoryStream(_download);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                Package.InstallAsync(archive, Path.Combine(link, Package.Build), CancellationToken.None));
            Assert.Throws<InvalidDataException>(() => Package.Remove());
            Assert.Equal(PluginInstallState.Unavailable, State);
            Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        }
        finally { Directory.Delete(link); }
    }

    [Theory]
    [InlineData("other/plugin")]
    [InlineData("external.example")]
    [InlineData("..")]
    [InlineData("")]
    public void InvalidPluginIdCannotChangeTheSource(string id)
    {
        Assert.Throws<ArgumentException>(() => new SynixPluginPackage(id, "Synix.Hologram.files"));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task UnavailablePackagesNeverCreateAnInstallation(HttpStatusCode status)
    {
        using var client = new HttpClient(new WebsiteResponse(Package.DownloadUri, status, []));
        await Assert.ThrowsAsync<HttpRequestException>(() => Package.DownloadAsync(client, Destination, CancellationToken.None));
        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    private sealed class WebsiteResponse(Uri expectedUri, HttpStatusCode status, byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Assert.Equal(expectedUri, request.RequestUri);
            Assert.Equal(HttpMethod.Get, request.Method);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(bytes) });
        }
    }
}

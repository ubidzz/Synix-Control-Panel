// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Synix_Control_Panel.SynixEngine.Minecraft;
using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed partial class MinecraftWorkspaceTests
{
	[Theory]
	[InlineData("Quilt", "0.30.2", "quilt-server-launch.jar")]
	[InlineData("Fabric", "0.11.0", "fabric-server-launch.jar")]
	[InlineData("Fabric", "0.16.14", "server.jar")]
	public void LaunchCommandStartsTheSelectedLoader(string loader, string build, string launcher)
	{
		_server.MinecraftLoader = loader;
		_server.MinecraftLoaderVersion = build;
		_server.MaxRam = 2048;
		var game = GameDatabase.GetGame("Minecraft")!;
		Assert.True(GameLaunchCommandBuilder.TryBuildArguments(_server, game, game.AppID, new SynixServerPasswords("", "", ""),
			out string arguments, out string error), error);
		Assert.Contains(launcher, arguments, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("nogui", arguments, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void LegacyNeoForgeLauncherIsRecognizedWithoutAllowingArbitraryScripts()
	{
		const string script = "@echo off\r\njava %* @\"libraries\\net\\neoforged\\forge\\1.20.1-47.1.106\\win_args.txt\" nogui\r\nexit /b %errorlevel%";
		Assert.True(OwnedGameConsole.TryReadJavaLauncher(script, out _, out _));
		Assert.False(OwnedGameConsole.TryReadJavaLauncher(script.Replace("nogui", "nogui & echo unsafe"), out _, out _));
	}

	[Theory]
	[InlineData("1.21.1", ">= 1.20.4 <1.22", true)]
	[InlineData("1.20.6", "1.20.x || 1.21.X", true)]
	[InlineData("1.20.6", "1.20.1 || >=1.21", false)]
	[InlineData("0.16.3", "^0.14.1", true)]
	[InlineData("1.21.1", "~1.20.4", false)]
	[InlineData("1.21.1", "~1.21", true)]
	[InlineData("26.4.1.7-beta", "[26.4.1.6-beta,26.4.1.7)", true)]
	[InlineData("0.28.1-beta.10", ">=0.28.1-beta.2", true)]
	[InlineData("0.28.1-beta.2", ">=0.28.1", false)]
	[InlineData("1.9", "(,1.0],[2.0,)", false)]
	[InlineData("21", "[21,)", true)]
	[InlineData("1.21.1", "[1.20.6],[1.21.1]", true)]
	[InlineData("1.21.1", "[1.21.1,1.21.1]", true)]
	[InlineData("1.21.1", "[1.21.1,1.21.1)", false)]
	[InlineData("0.116.19+1.21.1", ">=0.100.0", true)]
	[InlineData("1.2", "1.2 - 1.5", true)]
	[InlineData("?", "[1.0,)", null)]
	[InlineData("1.20", "unknown", null)]
	[InlineData("1.20", "[1,2", null)]
	[InlineData("1.20", "", true)]
	public void CommonModVersionPredicates(string current, string range, bool? expected) =>
		Assert.Equal(expected, MinecraftCompatibility.MatchesVersion(current, range));

	[Fact]
	public void LoaderListKeepsHistoricalAndPreviewBuilds()
	{
		using var list = JsonDocument.Parse("""[{"loader":{"version":"0.9.5","stable":false}},{"loader":{"version":"0.20.2-beta.2","stable":false}},{"loader":{"version":"0.20.1","stable":true}},{"loader":{"version":"0.16.10","stable":false}},{"loader":{"version":"0.16.9","stable":false}},{"loader":{"version":"../oops","stable":true}}]""");
		Assert.Equal(["0.20.1", "0.16.10", "0.16.9", "0.9.5", "0.20.2-beta.2"],
			MinecraftMetadataService.ParseLoaderList(list.RootElement, false));
		Assert.True(MinecraftMetadataService.NeedsFullInstaller("Fabric", "0.11.7"));
		Assert.False(MinecraftMetadataService.NeedsFullInstaller("Fabric", "0.12.0"));
		Assert.True(MinecraftMetadataService.NeedsFullInstaller("Quilt", "0.30.2"));
		Assert.Equal("Quilt", MinecraftMetadataService.NormalizeLoader("quilt"));
		Assert.Equal("quilt-server-launch.jar", MinecraftLoaderInstaller.Launcher("Quilt"));
	}

	[Fact]
	public void ForgeOnlyMatchesExactVersionsAndUnambiguousBranches()
	{
		Assert.Equal(["8.9.0.753"], MinecraftMetadataService.ForgeBuilds(
			["1.6.1-8.9.0.749", "1.6.1-8.9.0.751", "1.6.1-8.9.0.753"], "1.6.1"));
		var builds = MinecraftMetadataService.ForgeBuilds(["1.7.10-10.13.4.9", "1.7.10-10.13.4.10-1.7.10",
			"1.7.10_pre4-10.13.4.82", "1.7.10-10.13.4.12-../", "1.7-10.13.4.1"], "1.7.10");
		Assert.Equal(["10.13.4.10-1.7.10", "10.13.4.9"], builds);
		Assert.Equal("10.13.4.10-1.7.10", MinecraftMetadataService.ResolveSelectedBuild("10.13.4.10", builds, "Forge"));
		Assert.Throws<InvalidOperationException>(() => MinecraftMetadataService.ResolveSelectedBuild("10.13.4.10",
			["10.13.4.10-a", "10.13.4.10-b"], "Forge"));
		Assert.Equal(["68.0.10", "68.0.9"], MinecraftMetadataService.ForgeBuilds(
			["default-26.4.1-68.0.9", "26.4.1-68.0.10", "26.4-68.0.11"], "26.4.1"));
	}

	private string Jar(string name, params (string Path, string Text)[] entries)
	{
		string path = Path.Combine(_root, name);
		File.Move(Archive(entries), path);
		return path;
	}

	private static void Embed(string archive, string path, string source)
	{
		using var zip = ZipFile.Open(archive, ZipArchiveMode.Update);
		zip.CreateEntryFromFile(source, path);
	}

	[Fact]
	public async Task MultipleJarsUpgradeByIdAndUndoRestoresTheOriginal()
	{
		string first = Jar("original.jar", ("fabric.mod.json", """{"id":"demo","version":"1.0"}"""));
		string second = Jar("renamed.jar", ("fabric.mod.json", """{"id":"demo","version":"1.1","depends":{"lib":"^2"}}"""));
		string dependency = Jar("library.jar", ("fabric.mod.json", """{"id":"lib","version":"2.3"}"""));
		using var original = await MinecraftModpacks.PrepareAsync(_server, first);
		Assert.Equal("mods", original.Kind);
		MinecraftContentTransactions.Apply(_server, original.Name, original.Kind, original.Changes);
		string unrelated = FileAt("config/user.toml", "preserve");
		using var update = await MinecraftModpacks.PrepareFilesAsync(_server, [second, dependency]);
		var review = MinecraftCompatibility.Review(_server, update);
		Assert.Empty(review.Findings);
		Assert.Contains("1.0 → 1.1", review.Versions["mods/renamed.jar"]);
		Assert.Contains(update.Changes, file => file.RelativePath == "mods/original.jar" && file.Source == null);
		string oldPath = Path.Combine(_server.InstallPath, "mods/original.jar");
		Assert.True(File.Exists(oldPath));
		var receipt = MinecraftContentTransactions.Apply(_server, update.Name, update.Kind, update.Changes);
		Assert.False(File.Exists(oldPath));
		Assert.Equal(2, MinecraftCompatibility.Scan(_server).AddOns.Count);
		MinecraftContentTransactions.Undo(_server, receipt.Id);
		Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(oldPath));
		Assert.Equal("1.0", Assert.Single(MinecraftCompatibility.Scan(_server).AddOns).Version);
		Assert.Equal("preserve", File.ReadAllText(unrelated));
	}

	[Fact]
	public async Task ZipOfLooseJarsSkipsServerAndInstallerAndNeverRunsScripts()
	{
		var file = Archive(("README.txt", "read"), ("Download/start.bat", "unused"));
		Embed(file, "Download/a.jar", Archive(("fabric.mod.json", """{"id":"a","version":"1"}""")));
		Embed(file, "Download/launcher.jar", Archive(("Main.class", "not a mod")));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, file);
		Assert.Equal("mods/a.jar", Assert.Single(pack.Changes).RelativePath);
		Assert.Equal("mods", pack.Kind);
		Assert.Contains("launcher.jar", pack.Notes);
		Assert.Empty(MinecraftCompatibility.Review(_server, pack).Findings);
		Assert.Empty(Directory.EnumerateFileSystemEntries(_server.InstallPath));
	}

	[Fact]
	public async Task MixedManifestsAndArbitraryJarsAreRejected()
	{
		var unknown = Jar("not-a-mod.jar", ("META-INF/MANIFEST.MF", "Main-Class: Example"));
		await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareAsync(_server, unknown));
		await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareFilesAsync(_server, [unknown, Archive()]));
		Assert.False(MinecraftModInstaller.CanImport(["a.mrpack","b.jar"]));
		Assert.False(MinecraftModInstaller.CanImport(["a.exe","b.jar"]));
		Assert.True(MinecraftModInstaller.CanImport(["a.zip","b.jar"]));
		Assert.True(MinecraftModInstaller.CanImport(["a.jar","b.JAR"]));
		Assert.True(MinecraftModInstaller.CanImport(["a.mrpack"]));
	}

	[Fact]
	public async Task ClientModuleInsideUniversalJarIsSkippedButDirectClientModBlocks()
	{
		string client = Jar("client.jar", ("fabric.mod.json", """{"id":"client","version":"1","environment":"client"}"""));
		string common = Jar("api.jar", ("fabric.mod.json", """{"id":"api","version":"1","jars":[{"file":"nested/client.jar"}],"depends":{"minecraft":["1.20.X","~1.21.1"]}}"""));
		Embed(common, "nested/client.jar", client);
		using var ok = await MinecraftModpacks.PrepareAsync(_server, common);
		Assert.Empty(MinecraftCompatibility.Review(_server, ok).Findings);
		using var bad = await MinecraftModpacks.PrepareAsync(_server, client);
		Assert.True(Assert.Single(MinecraftCompatibility.Review(_server, bad).Findings).DefiniteProblem);
	}

	[Fact]
	public async Task VersionAndConflictChecksRunBeforeWritingAnything()
	{
		var file = Jar("conflicts.jar", ("fabric.mod.json", """{"id":"demo","version":"1","depends":{"minecraft":"1.20.x","java":">=25","fabricloader":">=0.17"},"breaks":{"minecraft":"1.21.8"}}"""));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, file);
		var review = MinecraftCompatibility.Review(_server, pack);
		Assert.Equal(4, review.Findings.Count(f => f.DefiniteProblem));
		Assert.Empty(Directory.EnumerateFileSystemEntries(_server.InstallPath));
	}

	[Fact]
	public async Task WrapperAndQuiltTargetAreReadBeforeDownloads()
	{
		string index = """{"formatVersion":1,"game":"minecraft","name":"Wrapped","versionId":"2","dependencies":{"minecraft":"1.21.1","quilt-loader":"0.30.2"},"files":[]}""";
		string file = Archive(("folder/modrinth.index.json", index), ("folder/server-overrides/config/a.toml", "server"));
		Assert.Equal(new MinecraftPackTarget("1.21.1", "Quilt", "0.30.2"), MinecraftPackTarget.Read(file));
		var mismatch = await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareAsync(_server, file));
		Assert.Contains("1.21.8", mismatch.Message);
		Assert.Contains("Quilt 0.30.2", mismatch.Message);
		_server.MinecraftLoader = "Quilt";
		_server.GameVersion = "1.21.1";
		_server.MinecraftLoaderVersion = "0.30.2";
		using var pack = await MinecraftModpacks.PrepareAsync(_server, file);
		Assert.Equal("config/a.toml", Assert.Single(pack.Changes).RelativePath);
		MinecraftRuntimeUpdater.WriteInstalled(_server);
		Assert.Equal("Quilt", MinecraftRuntimeUpdater.ReadInstalled(_server)!.Loader);
	}

	[Fact]
	public async Task QuiltVersionAndLoaderChecksWorkWithOptionalAndRequiredDependencies()
	{
		string jar = Jar("example.jar", ("quilt.mod.json", """{"quilt_loader":{"id":"test","version":"1.0.1","depends":[{"id":"quilt_loader","versions":">=0.25"},{"id":"foo","optional":true},{"id":"minecraft","versions":["1.20.x","1.21.x"]}]}}"""));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, jar);
		Assert.Contains(MinecraftCompatibility.Review(_server, pack).Findings, f => f.DefiniteProblem);
		_server.MinecraftLoader = "Quilt";
		_server.MinecraftLoaderVersion = "0.30.2";
		Assert.Empty(MinecraftCompatibility.Review(_server, pack).Findings);
	}

	[Fact]
	public async Task LegacyForgeMetadataAndModernNeoForgeManifestAreRecognized()
	{
		_server.MinecraftLoader = "Forge";
		_server.MinecraftLoaderVersion = "14.23.5.2860";
		_server.GameVersion = "1.12.2";
		var legacy = Jar("legacy.jar", ("mcmod.info", """{"modList":[{"modid":"classic","version":"1.4","mcversion":"1.12.2","requiredMods":["forge@[14.0,)"]}]}"""));
		using var classic = await MinecraftModpacks.PrepareAsync(_server, legacy);
		Assert.Empty(MinecraftCompatibility.Review(_server, classic).Findings);
		_server.MinecraftLoader = "NeoForge";
		_server.MinecraftLoaderVersion = "20.4.234";
		_server.GameVersion = "1.20.4";
		var modern = Jar("modern.jar", ("META-INF/MANIFEST.MF", "Implementation-Version: 9.4.2\r\n"),
			("META-INF/mods.toml", """
			[[mods]]
			modId = "alpha"
			version = "${file.jarVersion}"
			[[mods]]
			modId = "beta"
			version = "2.0"
			[[dependencies.alpha]]
			modId = "neoforge"
			versionRange = "[20.4,20.5)"
			[[dependencies.alpha]]
			modId = "minecraft"
			versionRange = "[1.21,)"
			[[dependencies.beta]]
			modId = "other"
			side = "CLIENT"
			"""));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, modern);
		var scan = MinecraftCompatibility.Scan(_server, pack.Changes);
		Assert.All(scan.AddOns, item => Assert.Equal("NeoForge", item.Loader));
		Assert.Equal("9.4.2", scan.AddOns.First().Version);
		Assert.True(Assert.Single(scan.Findings).DefiniteProblem);
		Assert.Empty(scan.AddOns.Last().Dependencies);
	}

	[Fact]
	public async Task CurseForgeUsesThePrimaryBuildAndCustomOverrides()
	{
		const string json = """{"manifestType":"minecraftModpack","manifestVersion":1,"name":"Example","version":"2","minecraft":{"version":"1.21.8","modLoaders":[{"id":"fabric-0.16.14","primary":true},{"id":"forge-1","primary":false}]},"overrides":"common","files":[{"fileID":1,"projectID":2,"required":false}]}""";
		string zip = Archive(("Pack/manifest.json", json), ("Pack/common/config/demo.cfg", "A"), ("Pack/common/server.properties", "B"));
		Assert.Equal(new MinecraftPackTarget("1.21.8", "Fabric", "0.16.14"), MinecraftPackTarget.Read(zip));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, zip);
		Assert.Equal("config/demo.cfg", Assert.Single(pack.Changes).RelativePath);
		Assert.Contains("CurseForge 2/1", pack.Notes);
	}

	[Fact]
	public void CurseForgeOnlyAcceptsOfficialAvailableFilesWithMatchingProject()
	{
		string json = """{"gameId":432,"modId":3,"fileName":"a.jar","isAvailable":true,"fileLength":8,"downloadUrl":"https://mediafilez.forgecdn.net/files/1/a.jar","hashes":[{"algo":1,"value":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}]}""";
		using var data = JsonDocument.Parse(json);
		Assert.Equal("mods/a.jar", MinecraftModpacks.CurseForgeFile(data.RootElement, 3).Path);
		Assert.Throws<InvalidDataException>(() => MinecraftModpacks.CurseForgeFile(data.RootElement, 4));
		Assert.False(MinecraftModpacks.IsCurseForgeDownload(new Uri("https://edge.forgecdn.net.other.org/file")));
		Assert.False(MinecraftModpacks.IsCurseForgeDownload(new Uri("http://media.forgecdn.net/file")));
		using var blocked = JsonDocument.Parse(json.Replace("true", "false"));
		Assert.Throws<InvalidDataException>(() => MinecraftModpacks.CurseForgeFile(blocked.RootElement, 3));
	}
}

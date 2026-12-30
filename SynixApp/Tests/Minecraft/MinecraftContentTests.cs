// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;
using static Synix_Control_Panel.SynixEngine.Minecraft.MinecraftContentKind;

namespace Synix_Control_Panel.Tests;

public sealed partial class MinecraftWorkspaceTests
{
	private const string PackHeader = """{"pack":{"pack_format":48,"description":"test"}}""";

	[Fact]
	public void EveryInstallableRuntimeHasCompatibleLibraryOptions()
	{
		foreach (string loader in MinecraftMetadataService.JavaLoaders)
		{
			_server.MinecraftLoader = loader;
			Assert.True(MinecraftPacks.Supports(_server, Data));
			Assert.True(MinecraftPacks.Supports(_server, Shader));
			Assert.True(MinecraftPacks.Supports(_server, Resource));
			bool plugins = loader is "Paper" or "Purpur" or "Folia";
			Assert.Equal(plugins, MinecraftPluginRuntime.IsPluginRuntime(loader));
			Assert.Equal(loader != "Vanilla", MinecraftPacks.Supports(_server, AddOn));
			Assert.Equal(!plugins && loader != "Vanilla", MinecraftPacks.Supports(_server, Modpack));
			Assert.False(MinecraftPacks.Supports(_server, Bedrock));
		}
		_server.GameVersion = "1.12.2";
		Assert.False(MinecraftPacks.Supports(_server, Data));
		_server.MinecraftEdition = "Bedrock";
		Assert.Equal([Bedrock], Enum.GetValues<MinecraftContentKind>().Where(k => MinecraftPacks.Supports(_server, k)));
	}

	[Theory]
	[InlineData("Shader", "shader", "iris", "pack.zip", true)]
	[InlineData("Resource", "resourcepack", "minecraft", "pack.zip", true)]
	[InlineData("Data", "mod", "datapack", "pack.zip", false)]
	[InlineData("Modpack", "modpack", "fabric", "pack.mrpack", false)]
	public async Task PackDownloadsMatchGameFormatAndCategory(string kindName, string type, string loader, string name, bool visual)
	{
		var kind = Enum.Parse<MinecraftContentKind>(kindName);
		var bytes = File.ReadAllBytes(Archive(("shaders/terrain.fsh", "test")));
		static HttpResponseMessage Json(object value) => new(System.Net.HttpStatusCode.OK)
			{ Content = new StringContent(JsonSerializer.Serialize(value)) };
		object Release(string game, string category, string file) => new
		{
			project_id = "Example", id = "release", status = "listed", version_number = "1.0", version_type = "release",
			date_published = "2026-01-01T01:01:01Z", loaders = new[] { category }, game_versions = new[] { game },
			files = new[] { new { primary = true, filename = file, size = bytes.Length,
				url = "https://cdn.modrinth.com/" + file, hashes = new { sha512 = Convert.ToHexStringLower(SHA512.HashData(bytes)) } } },
			dependencies = Array.Empty<object>()
		};
		using var client = new HttpClient(new FixtureHttpHandler(request =>
		{
			var uri = request.RequestUri!;
			if (uri.Host == "cdn.modrinth.com")
				return new(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
			if (uri.AbsolutePath == "/v2/search")
			{
				string query = Uri.UnescapeDataString(uri.Query);
				Assert.Contains("project_type:" + type, query);
				Assert.Contains("categories:" + loader, query);
				Assert.Equal(!visual, query.Contains("server_side!=unsupported", StringComparison.Ordinal));
				return Json(new { total_hits = 1, hits = new[] { new { project_id = "Example", server_side = visual ? "unsupported" : "required" } } });
			}
			return Json(new[] { Release("1.12", loader, name), Release("1.21.8", "wrong", name),
				Release("1.21.8", loader, "server.jar"), Release("1.21.8", loader, name) });
		}));
		var catalog = new MinecraftModrinthCatalog(_server, client, kind);
		var project = Assert.Single((await catalog.SearchAsync("", 0, default)).Items);
		var release = Assert.Single(await catalog.VersionsAsync(project.Id, default));
		using var scratch = new MinecraftStaging();
		var path = await catalog.DownloadPackAsync(_server, release, scratch, default);
		Assert.Equal(name, Path.GetFileName(path));
		Assert.Equal(bytes, File.ReadAllBytes(path));
		_server.GameVersion = "1.21.9";
		await Assert.ThrowsAsync<InvalidDataException>(() => catalog.DownloadPackAsync(_server, release, scratch, default));
	}

	[Fact]
	public void WorldPackTargetsTheActiveWorldAndCanBeRecovered()
	{
		var props = FileAt("server.properties", "level-name=North Woods");
		string zip = Archive(("pack.mcmeta", PackHeader), ("data/test/function/hello.mcfunction", "say hello"));
		Assert.Equal(Data, MinecraftPacks.Detect(_server, zip));
		using var plan = MinecraftPackPlan.Prepare(_server, Data, zip);
		string path = Path.Combine(_server.InstallPath, "North Woods", "datapacks", Path.GetFileName(zip));
		Assert.False(File.Exists(path));
		File.WriteAllText(props, "level-name=other");
		Assert.Throws<InvalidDataException>(() => plan.Apply(_server));
		File.WriteAllText(props, "level-name=North Woods");
		plan.Apply(_server);
		Assert.Equal(File.ReadAllBytes(zip), File.ReadAllBytes(path));
		Assert.Equal(Path.GetFileName(zip), Assert.Single(MinecraftLibrary.List(_server, Data, null)).File);
		MinecraftContentTransactions.Undo(_server, Assert.Single(MinecraftContentTransactions.History(_server)).Id);
		Assert.False(File.Exists(path));
	}

	[Theory]
	[InlineData("data/example/run.bat")]
	[InlineData("../escape")]
	[InlineData("data/example/run.jar")]
	[InlineData("assets/client.png")]
	public void InvalidDataPackCannotWriteToServer(string entry)
	{
		string file = Archive(("pack.mcmeta", PackHeader), (entry, "test"));
		Assert.Throws<InvalidDataException>(() => MinecraftPackPlan.Prepare(_server, Data, file));
		Assert.Empty(Directory.EnumerateFiles(_server.InstallPath, "*", SearchOption.AllDirectories));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void VisualPackOnlyWritesToTheSelectedClientAndNeverReplacesFiles(bool shader)
	{
		var kind = shader ? Shader : Resource;
		string zip = Archive(("pack.mcmeta", PackHeader), (shader ? "shaders/weather.fsh" : "assets/test/lang/en_us.json", "{}"));
		Assert.Equal(kind, MinecraftPacks.Detect(_server, zip));
		string profile = Directory.CreateDirectory(Path.Combine(_root, ".minecraft")).FullName;
		string serverProfile = Directory.CreateDirectory(Path.Combine(_server.InstallPath, ".minecraft")).FullName;
		Assert.Throws<InvalidDataException>(() => MinecraftPackPlan.Prepare(_server, kind, zip, serverProfile));
		Assert.Throws<InvalidDataException>(() => MinecraftPackPlan.Prepare(_server, kind, zip));
		_server.Status = "Running";
		using var plan = MinecraftPackPlan.Prepare(_server, kind, zip, profile);
		plan.Apply(_server);
		string installed = Path.Combine(profile, shader ? "shaderpacks" : "resourcepacks", Path.GetFileName(zip));
		Assert.Equal(File.ReadAllBytes(zip), File.ReadAllBytes(installed));
		Assert.Single(MinecraftLibrary.List(_server, kind, profile));
		Assert.Throws<InvalidDataException>(() => MinecraftPackPlan.Prepare(_server, kind, zip, profile));
		Assert.Empty(Directory.EnumerateFiles(_server.InstallPath, "*", SearchOption.AllDirectories));
	}

	[Fact]
	public void ServerPackOfferStoresTheExactHashAndRequiresOptIn()
	{
		string settings = FileAt("server.properties", "motd=Original\nrequire-resource-pack=true");
		string zip = Archive(("pack.mcmeta", PackHeader), ("assets/test/sounds.json", "{}"));
		foreach (string url in new[] { "http://example.org/assets.zip", "https://localhost/a.zip", "https://user:x@example.org/a.zip" })
			Assert.Throws<InvalidDataException>(() => MinecraftPackPlan.Prepare(_server, Resource, zip, offer: new Uri(url)));
		var link = new Uri("https://example.org/assets.zip");
		using var plan = MinecraftPackPlan.Prepare(_server, Resource, zip, offer: link);
		plan.Apply(_server);
		var props = MinecraftConfigurationSync.ReadProperties(File.ReadAllText(settings));
		Assert.Equal("Original", props["motd"]);
		Assert.Equal(link.AbsoluteUri, props["resource-pack"]);
		Assert.Equal(Convert.ToHexStringLower(SHA1.HashData(File.ReadAllBytes(zip))), props["resource-pack-sha1"]);
		Assert.Equal("false", props["require-resource-pack"]);
		using var required = MinecraftPackPlan.Prepare(_server, Resource, zip, offer: link, requirePack: true);
		required.Apply(_server);
		Assert.Equal("true", MinecraftConfigurationSync.ReadProperties(File.ReadAllText(settings))["require-resource-pack"]);
	}

	[Fact]
	public void BedrockBundleRegistersBothKindsAndUndoKeepsOtherPacks()
	{
		_server.MinecraftEdition = "Bedrock";
		FileAt("server.properties", "level-name=Bedrock World");
		string original = JsonSerializer.Serialize(new[] { new { pack_id = Guid.NewGuid(), version = new[] { 1, 0, 0 } } });
		string list = FileAt("worlds/Bedrock World/world_behavior_packs.json", original);
		string addon = Path.Combine(_root, "both.mcaddon");
		var data = Guid.NewGuid();
		var textures = Guid.NewGuid();
		using (var zip = ZipFile.Open(addon, ZipArchiveMode.Create))
		{
			foreach (var (type, id) in new[] { ("data", data), ("resources", textures) })
			{
				string manifest = JsonSerializer.Serialize(new { header = new { uuid = id, name = "Demo " + type, version = new[] { 1, 2, 0 } },
					modules = new[] { new { type } } });
				zip.CreateEntryFromFile(Archive(("manifest.json", manifest), ("texts/en_US.lang", "test")), type + ".mcpack");
			}
		}
		using var plan = MinecraftPackPlan.Prepare(_server, Bedrock, addon);
		Assert.Equal(6, plan.Changes.Count);
		plan.Apply(_server);
		Assert.Contains(data.ToString(), File.ReadAllText(list));
		Assert.Contains(textures.ToString(), File.ReadAllText(Path.Combine(Path.GetDirectoryName(list)!, "world_resource_packs.json")));
		var inventory = MinecraftLibrary.List(_server, Bedrock, null);
		Assert.Equal(3, inventory.Count);
		Assert.Contains(inventory, item => item.File == "Demo resources" && item.Id == textures.ToString());
		MinecraftContentTransactions.Undo(_server, Assert.Single(MinecraftContentTransactions.History(_server)).Id);
		Assert.Equal(original, File.ReadAllText(list));
		Assert.Single(MinecraftLibrary.List(_server, Bedrock, null));
	}

	[Theory]
	[InlineData("folia-supported: true", true)]
	[InlineData("folia-supported: false", false)]
	[InlineData("  folia-supported: true", false)]
	[InlineData("", false)]
	public async Task FoliaRequiresDeclaredPluginSupport(string declaration, bool compatible)
	{
		_server.MinecraftLoader = "Folia";
		using var builds = JsonDocument.Parse("""[{"channel":"STABLE","id":3},{"channel":"ALPHA","id":4}]""");
		Assert.Equal(["3"], MinecraftPluginRuntime.ParseBuilds("Folia", builds.RootElement));
		var jar = Jar("plugin.jar", ("plugin.yml", $"name: Example\nversion: 1.2.3\n{declaration}\n"));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, jar);
		Assert.Equal(compatible, !MinecraftCompatibility.Review(_server, pack).Findings.Any(f => f.DefiniteProblem));
	}

	[Fact]
	public void DisableAndReenableJarKeepTheOriginalBytesAndRecoveryHistory()
	{
		string file = FileAt("mods/example.jar", "");
		File.Copy(Jar("example.jar", ("fabric.mod.json", """{"id":"example","version":"1.0"}""")), file, true);
		byte[] expected = File.ReadAllBytes(file);
		using var staging = new MinecraftStaging();
		foreach (string name in new[] { "mods/example.jar", "mods/example.jar.disabled" })
		{
			Assert.Equal(name, Assert.Single(MinecraftLibrary.List(_server, AddOn, null)).File);
			var changes = MinecraftLibrary.ToggleChanges(_server, name, staging);
			MinecraftContentTransactions.Apply(_server, name, "toggle", changes);
		}
		Assert.Equal(expected, File.ReadAllBytes(file));
		Assert.False(File.Exists(file + ".disabled"));
		Assert.Equal(2, MinecraftContentTransactions.History(_server).Count);
		Assert.Throws<InvalidDataException>(() => MinecraftLibrary.ToggleChanges(_server, "mods/../example.jar", staging));
	}
}

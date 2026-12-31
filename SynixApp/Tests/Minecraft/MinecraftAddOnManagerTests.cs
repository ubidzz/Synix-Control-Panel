// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Synix_Control_Panel.SynixEngine.Minecraft;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Forms;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed partial class MinecraftWorkspaceTests
{
	[Theory]
	[InlineData("NeoForge", "mods", "META-INF/neoforge.mods.toml", "[[mods]]\nmodId=\"{0}\"\nversion=\"1.0\"\n")]
	[InlineData("Fabric", "mods", "fabric.mod.json", "{{\"id\":\"{0}\",\"version\":\"1.0\"}}")]
	[InlineData("Paper", "plugins", "plugin.yml", "name: {0}\nversion: 1.0\n")]
	[InlineData("Folia", "plugins", "plugin.yml", "name: {0}\nversion: 1.0\nfolia-supported: true\n")]
	public async Task MultipleAddOnZipsAndJarsShareOnePreviewAndRollback(string loader, string area, string metadata, string format)
	{
		_server.MinecraftLoader = loader;
		string Make(string name) => Jar(name + ".jar", (metadata, string.Format(format, name)));
		string loose = Make("first");
		string zipped = Archive(("readme.txt", "File list"));
		Embed(zipped, "second.jar", Make("second"));
		string wrapped = Archive();
		Embed(wrapped, "release/" + area + "/third.jar", Make("third"));
		using var pack = await MinecraftModpacks.PrepareFilesAsync(_server, [loose, zipped, wrapped]);
		Assert.True(pack.LooseFiles);
		var review = MinecraftCompatibility.Review(_server, pack);
		Assert.DoesNotContain(review.Findings, issue => issue.DefiniteProblem);
		Assert.Equal(3, review.Versions.Count);
		Assert.Equal(3, pack.Changes.Count);
		Assert.All(pack.Changes, change => Assert.StartsWith(area + "/", change.RelativePath));
		var receipt = MinecraftContentTransactions.Apply(_server, pack.Name, pack.Kind, pack.Changes);
		Assert.All(pack.Changes, c => Assert.True(File.Exists(Path.Combine(_server.InstallPath, c.RelativePath))));
		MinecraftContentTransactions.Undo(_server, receipt.Id);
		Assert.All(pack.Changes, c => Assert.False(File.Exists(Path.Combine(_server.InstallPath, c.RelativePath))));
	}

	[Fact]
	public async Task MixedImportsRejectPackManifestsConfigurationCollisionsAndForeignTargetsBeforeWriting()
	{
		var jar = Jar("first.jar", ("fabric.mod.json", """{"id":"first","version":"1.0"}"""));
		foreach (var zip in new[] { Archive(("manifest.json", "{}")), Archive(("pack.mcmeta", "{}")),
			Archive(("config/shared.toml", "x = 1")), Archive(("release/modrinth.index.json", "{}")),
			Archive(("overrides/config/settings.json", "{}")), Archive(("../escape.jar", "invalid")) })
		{
			Embed(zip, "mods/second.jar", jar);
			await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareFilesAsync(_server, [jar, zip]));
		}
		foreach (string name in new[] { "plugins/other.jar", "mods/First.jar" })
		{
			var zip = Archive();
			Embed(zip, name, jar);
			await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareFilesAsync(_server, [jar, zip]));
		}
		Assert.False(File.Exists(Path.Combine(_server.InstallPath, "mods", "first.jar")));
	}

	[Fact]
	public async Task LoaderLogKeepsProcessorDetailsOffTheDashboardAndBoundsTheErrorSummary()
	{
		string transcript = string.Join("\r\n", Enumerable.Range(1, 5093).Select(i => $"Processing resource {i}")) +
			"\r\n" + new string('X', 10000) + "\r\nLast failure";
		List<string> batches = [];
		string tail = await MinecraftServerInstaller.ReadLoaderLogAsync(new StringReader(transcript), "NEOFORGE", batches.Add, default);
		Assert.InRange(batches.Count, 2, 30);
		string log = string.Join("\r\n", batches);
		Assert.Contains("[NEOFORGE] Processing resource 1\r\n", log);
		Assert.Contains("[NEOFORGE] Processing resource 5093", log);
		Assert.Contains("Last failure", tail);
		Assert.DoesNotContain("Processing resource 1", tail);
		Assert.Equal(6, tail.Split(Environment.NewLine).Length);
		Assert.True(tail.Length < 2100);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
			MinecraftServerInstaller.ReadLoaderLogAsync(new StringReader(transcript), "FORGE", batches.Add, new CancellationToken(true)));
	}

	[Theory]
	[InlineData("Fabric", "mods", "fabric.mod.json", """{"id":"example","version":"1.2.3"}""")]
	[InlineData("Quilt", "mods", "fabric.mod.json", """{"id":"example","version":"1.2.3"}""")]
	[InlineData("Forge", "mods", "META-INF/mods.toml", "[[mods]]\nmodId=\"example\"\nversion=\"1.2.3\"\n")]
	[InlineData("NeoForge", "mods", "META-INF/neoforge.mods.toml", "[[mods]]\nmodId=\"example\"\nversion=\"1.2.3\"\n")]
	[InlineData("Paper", "plugins", "paper-plugin.yml", "name: Example\nversion: 1.2.3\napi-version: '1.21'\n")]
	[InlineData("Purpur", "plugins", "plugin.yml", "name: Example\nversion: 1.2.3\n")]
	[InlineData("Spigot", "plugins", "plugin.yml", "name: Example\nversion: 1.2.3\n")]
	[InlineData("Bukkit", "plugins", "plugin.yml", "name: Example\nversion: 1.2.3\n")]
	[InlineData("Sponge", "plugins", "META-INF/sponge_plugins.json", """{"plugins":[{"id":"example","version":"1.2.3"}]}""")]
	public async Task FolderImportUsesTheCurrentLoaderAndCanBeUndone(string loader, string area, string descriptor, string text)
	{
		_server.MinecraftLoader = loader;
		string source = Path.Combine(_root, "pack");
		Directory.CreateDirectory(Path.Combine(source, "mods"));
		Directory.CreateDirectory(Path.Combine(source, "plugins"));
		File.Move(Jar("Example.jar", (descriptor, text)), Path.Combine(source, area, "Example.jar"));
		File.WriteAllText(Path.Combine(source, "server.jar"), "Never import the launcher");
		File.WriteAllText(Path.Combine(source, area == "mods" ? "plugins" : "mods", "Other.jar"), "Not a match");
		Assert.True(MinecraftModInstaller.CanImport([source]));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, source);
		var review = MinecraftCompatibility.Review(_server, pack);
		string destination = area + "/Example.jar";
		Assert.Equal(destination, Assert.Single(pack.Changes).RelativePath);
		Assert.Contains("1.2.3", review.Versions[destination]);
		Assert.DoesNotContain(review.Findings, finding => finding.DefiniteProblem);
		var receipt = MinecraftContentTransactions.Apply(_server, pack.Name, pack.Kind, pack.Changes);
		Assert.True(File.Exists(Path.Combine(_server.InstallPath, destination)));
		MinecraftContentTransactions.Undo(_server, receipt.Id);
		Assert.False(File.Exists(Path.Combine(_server.InstallPath, destination)));
	}

	[Theory]
	[InlineData("[ViaVersion]", true)]
	[InlineData("\n  - ViaVersion # required", true)]
	[InlineData("[]", false)]
	public async Task PluginListsAndMultilineDescriptionsDoNotHideGameOrDependencyMetadata(string depends, bool required)
	{
		_server.MinecraftLoader = "Paper";
		string file = Jar("bridge.jar", ("plugin.yml", "name: Bridge\nversion: 5.13.2\napi-version: 1.13\n" +
			"authors: [First, Second]\ndescription: |\n  Example\n  name: not the plugin\ndepend: " + depends + "\n"),
			("fabric.mod.json", """{"id":"other","version":"1"}"""));
		using var pack = await MinecraftModpacks.PrepareAsync(_server, file);
		var report = MinecraftCompatibility.Scan(_server, pack.Changes);
		var plugin = Assert.Single(report.AddOns);
		Assert.Equal("Bridge", plugin.Id);
		Assert.Equal("5.13.2", plugin.Version);
		Assert.Equal(required, plugin.Dependencies.Any(dep => dep.Id == "ViaVersion"));
		Assert.Contains(plugin.Dependencies, dep => dep.Id == "minecraft" && dep.Range == ">=1.13");
		Assert.DoesNotContain(report.Findings, issue => issue.DefiniteProblem);
	}

	[Fact]
	public async Task PluginMetadataMatchesRuntimeAndUsesTheMinimumMinecraftVersion()
	{
		var jar = Jar("hybrid.jar", ("fabric.mod.json", """{"id":"fabricexample","version":"1"}"""),
			("paper-plugin.yml", "name: PaperExample\nversion: 4.2\napi-version: '1.21.9'\ndependencies:\n  server:\n    Core:\n      required: true\n    Helper:\n      required: false\n"));
		_server.MinecraftLoader = "Purpur";
		using var pack = await MinecraftModpacks.PrepareAsync(_server, jar);
		var report = MinecraftCompatibility.Scan(_server, pack.Changes);
		var plugin = Assert.Single(report.AddOns);
		Assert.Equal("PaperExample", plugin.Id);
		Assert.Contains(plugin.Dependencies, dep => dep.Id == "Core");
		Assert.DoesNotContain(plugin.Dependencies, dep => dep.Id == "Helper");
		Assert.Contains(report.Findings, finding => finding.DefiniteProblem);
		_server.GameVersion = "1.21.10";
		Assert.DoesNotContain(MinecraftCompatibility.Scan(_server, pack.Changes).Findings, finding => finding.DefiniteProblem);
	}

	[Fact]
	public async Task VanillaAndBedrockCannotAcceptJavaLoaderFiles()
	{
		string jar = Jar("test.jar", ("fabric.mod.json", """{"id":"test","version":"1"}"""));
		_server.MinecraftLoader = "Vanilla";
		Assert.Null(MinecraftAddOnTarget.For(_server));
		await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareAsync(_server, jar));
		_server.MinecraftLoader = "Fabric";
		_server.MinecraftEdition = "Bedrock";
		Assert.Null(MinecraftAddOnTarget.For(_server));
		await Assert.ThrowsAsync<InvalidDataException>(() => MinecraftModpacks.PrepareAsync(_server, jar));
	}

	private HttpClient CatalogClient(bool corrupt = false)
	{
		byte[] main = File.ReadAllBytes(Jar("main.jar", ("fabric.mod.json", """{"id":"main","version":"1","depends":{"core":"2"}}""")));
		byte[] core = File.ReadAllBytes(Jar("core.jar", ("fabric.mod.json", """{"id":"core","version":"2"}""")));
		static HttpResponseMessage Json(object result) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(result)) };
		object Build(string project, string version, string game = "1.21.8", string loader = "fabric", string channel = "release",
			string host = "cdn.modrinth.com")
		{
			byte[] content = project == "Main" ? main : core;
			return new
			{
				project_id = project, id = version, version_number = version, version_type = channel, status = "listed",
				date_published = "2026-01-01T01:01:01Z", loaders = new[] { loader }, game_versions = new[] { game },
				files = new[] { new { primary = true, filename = project + ".jar", size = content.Length,
					url = "https://" + host + "/" + project + ".jar",
					hashes = new { sha512 = Convert.ToHexString(SHA512.HashData(content)).ToLowerInvariant() } } },
				dependencies = new[] { new { project_id = project == "Main" ? "Core" : "Main",
					version_id = project == "Main" ? "two" : "one", dependency_type = "required" } }
			};
		}
		return new HttpClient(new FixtureHttpHandler(request =>
		{
			Uri uri = request.RequestUri!;
			if (uri.Host == "cdn.modrinth.com")
			{
				byte[] bytes = (byte[])(uri.AbsolutePath == "/Main.jar" ? main : core).Clone();
				if (corrupt) bytes[0] ^= 1;
				return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
			}
			Assert.Equal("api.modrinth.com", uri.Host);
			if (uri.AbsolutePath == "/v2/search")
			{
				string query = Uri.UnescapeDataString(uri.Query);
				Assert.Contains("versions:1.21.8", query);
				Assert.Contains("categories:fabric", query);
				Assert.DoesNotContain(_server.ServerName, query);
				return Json(new { total_hits = 26, hits = new[] {
					new { project_id = "Main", title = "Example", author = "Example", description = "Server mod", server_side = "required" },
					new { project_id = "Client", title = "Client", author = "Client", description = "Client mod", server_side = "unsupported" } } });
			}
			return uri.AbsolutePath switch
			{
				"/v2/project/Main/version" => Json(new[] { Build("Main", "other", game: "1.21.1"),
					Build("Main", "wrong", loader: "neoforge"), Build("Main", "bad", host: "example.com"),
					Build("Main", "preview", channel: "beta"), Build("Main", "one") }),
				"/v2/project/Core" => Json(new { id = "Core", server_side = "required" }),
				"/v2/project/Core/version" => Json(new[] { Build("Core", "newer"), Build("Core", "two") }),
				_ => throw new InvalidOperationException(uri.AbsolutePath)
			};
		}));
	}

	[Fact]
	public async Task CatalogChecksEachReleaseResolvesPinnedDependenciesAndStagesBeforeCommit()
	{
		using var client = CatalogClient();
		var catalog = new MinecraftModrinthCatalog(_server, client);
		var results = await catalog.SearchAsync("test", 0, default);
		Assert.True(results.More);
		var versions = await catalog.VersionsAsync(Assert.Single(results.Items).Id, default);
		Assert.Equal(["one", "preview"], versions.Select(v => v.Id));
		Assert.Single(await catalog.ResolveAsync(versions[0], false, default));
		Assert.Equal(["one", "two"], (await catalog.ResolveAsync(versions[0], true, default)).Select(v => v.Id));
		using var pack = await catalog.PrepareAsync(_server, versions[0], true, null, default);
		Assert.Equal(2, pack.Changes.Count);
		Assert.Empty(MinecraftCompatibility.Review(_server, pack).Findings);
		Assert.False(Directory.Exists(Path.Combine(_server.InstallPath, "mods")));
		_server.GameVersion = "1.21.9";
		await Assert.ThrowsAsync<InvalidDataException>(() => catalog.PrepareAsync(_server, versions[0], true, null, default));
	}

	[Fact]
	public async Task CatalogRejectsChangedBytesBeforeInstallation()
	{
		using var client = CatalogClient(corrupt: true);
		var catalog = new MinecraftModrinthCatalog(_server, client);
		var version = (await catalog.VersionsAsync("Main", default)).First();
		await Assert.ThrowsAnyAsync<InvalidDataException>(() => catalog.PrepareAsync(_server, version, false, null, default));
		Assert.Empty(Directory.GetFiles(_server.InstallPath));
	}

	[Fact]
	public void MissingServerFolderKeepsImportsAndTheCatalogDisabled() => WorkflowUiTest.Run(() =>
	{
		_server.InstallPath = Path.Combine(_root, "not-installed");
		using ModPluginManager manager = new(_server);
		foreach (string name in new[] { "importAddOnPackage", "browseAddOnCatalog", "openAddOnFolder" })
			Assert.False(Assert.Single(manager.Controls.Find(name, true)).Enabled);
		Assert.Empty(manager.Controls.Find("minecraftImportFolder", true));
		Assert.False(Directory.Exists(_server.InstallPath));
	});

	[Fact]
	public void MinecraftManagerOffersFilesFolderSearchAndUndoForTheRightTarget() => WorkflowUiTest.Run(() =>
	{
		using ModPluginManager manager = new(_server);
		using var pack = MinecraftModpacks.PrepareAsync(_server,
			Jar("first.jar", ("fabric.mod.json", """{"id":"first","version":"1.23"}"""))).GetAwaiter().GetResult();
		MinecraftContentTransactions.Apply(_server, pack.Name, pack.Kind, pack.Changes);
		WorkflowUiTest.Pump((Task)WorkflowUiTest.Invoke(manager, "RefreshInventory", false)!);
		Control Find(string name) => Assert.Single(manager.Controls.Find(name, true));
		Assert.Equal("Choose files…", Find("importAddOnPackage").Text);
		Assert.Equal("Choose folder…", Find("minecraftImportFolder").Text);
		Assert.Equal("Browse Modrinth", Find("browseAddOnCatalog").Text);
		Assert.Equal("Undo last import", Find("removeAddOnPackage").Text);
		Assert.False(Find("modInstallAreaSelector").Enabled);
		var grid = Assert.IsType<DataGridView>(Find("addOnInventoryGrid"));
		Assert.True(grid.AllowDrop);
		Assert.Equal("1.23", grid.Rows[0].Cells[2].Value);
	});

	[Fact]
	public void CatalogScreenOnlyOffersMatchingFiles() => WorkflowUiTest.Run(() =>
	{
		using var client = CatalogClient();
		using MinecraftCatalogDialog dialog = new(_server, client);
		dialog.StartPosition = FormStartPosition.Manual;
		dialog.Location = new(-20000, -20000);
		dialog.Show();
		Control Find(string name) => Assert.Single(dialog.Controls.Find(name, true));
		var download = Find("modrinthDownload");
		Assert.False(download.Enabled);
		var grid = (DataGridView)Find("modrinthProjects");
		WorkflowUiTest.WaitUntil(() => grid.Rows.Count > 0);
		Assert.Equal(1, grid.Rows.Count);
		grid.CurrentCell = grid.Rows[0].Cells[0];
		grid.Rows[0].Selected = true;
		WorkflowUiTest.WaitUntil(() => download.Enabled);
		Assert.Equal(2, ((ComboBox)Find("modrinthVersions")).Items.Count);
		((IButtonControl)download).PerformClick();
		Assert.Equal("one", dialog.Selection?.Version.Id);
		Assert.True(dialog.Selection?.Required);
	});
}

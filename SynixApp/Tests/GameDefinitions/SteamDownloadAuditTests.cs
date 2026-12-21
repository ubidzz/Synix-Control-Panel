// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Text.Json;
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Synix_Control_Panel.SynixApp.Database.GameDefinitions;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.SteamCMDHandler;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class SteamDownloadAuditTests
{
	[Fact]
	public void EveryBuiltInDownloadMatchesItsReviewedIdentityAndSelectors()
	{
		using Stream stream = typeof(SteamDownloadAuditTests).Assembly
			.GetManifestResourceStream("Synix.Tests.SteamDownloadAudit.json")!;
		using JsonDocument document = JsonDocument.Parse(stream);
		JsonElement[] entries = document.RootElement.GetProperty("entries").EnumerateArray().ToArray();
		Assert.Equal(307, entries.Length);
		Assert.Equal(entries.Length, entries.Select(entry => entry.GetProperty("id").GetString()).Distinct().Count());
		JsonElement[] active = entries.Where(entry => entry.GetProperty("disposition").GetString() != "Removed").ToArray();
		Assert.Equal(GameDatabase.GetGames.Select(game => game.DefinitionId).Order(),
			active.Select(entry => entry.GetProperty("id").GetString()).Order());
		Assert.Equal(295, active.Count(entry => entry.GetProperty("downloadType").GetString() == "server-package"));

		foreach (JsonElement entry in entries)
		{
			string name = entry.GetProperty("game").GetString()!;
			GameInfo? game = GameDatabase.GetGame(name);
			Assert.NotEmpty(entry.GetProperty("evidence").EnumerateArray());
			if (entry.GetProperty("disposition").GetString() == "Removed")
			{
				Assert.Null(game);
				Assert.Equal(JsonValueKind.Null, entry.GetProperty("appId").ValueKind);
				continue;
			}
			Assert.NotNull(game);
			Assert.Equal(entry.GetProperty("appId").GetString(), game.AppID);
			Assert.Equal(entry.GetProperty("steamBranch").GetString(), game.SteamBranch);
			Assert.Equal(entry.GetProperty("steamAppConfig").GetString(), game.SteamAppConfig);
			Assert.Equal(entry.GetProperty("requiresSteamLogin").GetBoolean(), game.RequiresSteamLogin);
			Assert.Equal(entry.GetProperty("id").GetString(), game.DefinitionId);
			Assert.Equal(entry.GetProperty("executable").GetString(), game.ExeName);
			string? download = entry.GetProperty("downloadType").GetString();
			if (game.AppID == "0")
			{
				Assert.Contains(game.DefinitionId, new[] { "minecraft", "beammp", "terraria" });
				Assert.Equal("direct-server", download);
				Assert.Equal(entry.GetProperty("downloadUrl").GetString(), game.DownloadUrl);
				Assert.False(game.RequiresSteamLogin);
				continue;
			}
			if (BundledServerDownload.For(game) is { } bundled)
			{
				Assert.Equal("shared-download", download);
				Assert.Contains(game.AppID, new[] { "573090", "730" });
				Assert.True(bundled.Matches(game, game.RequiredArgs), name);
			}
			else
			{
				Assert.Equal("server-package", download);
				Assert.Contains("server", entry.GetProperty("steamName").GetString()!, StringComparison.OrdinalIgnoreCase);
			}

			var args = ServerInstaller.CreateSteamProcessStartInfo(new GameServer
			{
				InstallPath = @"C:\Synix\Test server",
				SteamAccountName = "test-account"
			}, game, null).ArgumentList.ToList();
			var downloads = args.Select((arg, i) => arg == "+app_update" ? args[i + 1] : null).OfType<string>();
			Assert.Equal(game.DefinitionId == "darkest-hour-europe-44-45"
				? new[] { "223240", "1290" } : new[] { game.AppID }, downloads);
			int update = args.LastIndexOf("+app_update");
			if (game.SteamAppConfig.Length > 0)
			{
				int config = args.IndexOf("+app_set_config");
				Assert.InRange(config, 0, update - 1);
				Assert.Equal(game.SteamAppConfig, args[config + 1]);
			}
		}
	}

	[Fact]
	public void EveryNewServerHasAReviewedWindowsEntryAndDownloadRoute()
	{
		using Stream stream = typeof(SteamDownloadAuditTests).Assembly
			.GetManifestResourceStream("Synix.Tests.SteamDownloadAudit.json")!;
		using JsonDocument document = JsonDocument.Parse(stream);
		var added = document.RootElement.GetProperty("entries").EnumerateArray()
			.Where(entry => entry.GetProperty("disposition").GetString() == "Added").ToArray();
		Assert.Equal(80, added.Length);
		Assert.Equal(9, added.Count(entry => entry.GetProperty("requiresSteamLogin").GetBoolean()));
		foreach (var entry in added)
		{
			bool login = entry.GetProperty("requiresSteamLogin").GetBoolean();
			Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("executable").GetString()));
			Assert.True(ulong.TryParse(entry.GetProperty(login ? "ownerPackage" : "manifest").GetString(), out ulong id) && id > 0);
		}
	}

	[Theory]
	[InlineData("Bellwright", "4664430", "BellwrightServer.exe")]
	[InlineData("Everlast: Undying Tale", "4268160", "Raptor.Game.exe")]
	[InlineData("Kaironia", "5077800", "Kaironia Dedicated Server.exe")]
	[InlineData("LIMP MODE", "5602990", "server-start.bat")]
	[InlineData("Counter-Strike 2", "730", @"game\bin\win64\cs2.exe")]
	[InlineData("Starbound", "533830", @"win64\starbound_server.exe")]
	public void ServerLaunchersMatchTheWindowsPackage(string game, string id, string executable)
	{
		var definition = GameDatabase.GetGame(game)!;
		Assert.Equal(id, definition.AppID);
		Assert.Equal(executable, definition.ExeName);
	}

	[Fact]
	public void Cure2RepairsMissingPortsWithoutCollidingWithOtherServersOrChangingCustomPorts()
	{
		const string name = "Codename CURE II";
		GameServer[] saved =
		[
			new() { Game = name },
			new() { Game = "Chivalry: Deadliest Warrior", Port = 7778, QueryPort = 7779 },
			new() { Game = "Chivalry: Medieval Warfare", Port = 7780, QueryPort = 27021 },
			new() { Game = name, Port = 9000, QueryPort = 27017 },
			new() { Game = name, Port = 9001 },
			new() { Game = name, QueryPort = 27019 },
			new() { Game = "BRICK 2 - Rags 2 Riches", Port = 7777 }
		];
		foreach (GameServer server in saved)
			server.DataSchemaVersion = ServerDataMigrator.CurrentVersion;
		var servers = Core.DeserializeServersAndMigrate(JsonSerializer.Serialize(saved), out ServerDataMigrationSummary summary);
		Assert.Equal(3, summary.MigratedServerCount);
		Assert.Equal((7781, 27016), (servers[0].Port, servers[0].QueryPort));
		Assert.Equal((9000, 27017), (servers[3].Port, servers[3].QueryPort));
		Assert.Equal((9001, 27018), (servers[4].Port, servers[4].QueryPort));
		Assert.Equal((7782, 27019), (servers[5].Port, servers[5].QueryPort));
		Assert.Equal(0, servers[6].QueryPort);
		Core.DeserializeServersAndMigrate(Core.SerializeServersForStorage(servers), out ServerDataMigrationSummary next);
		Assert.Equal(0, next.MigratedServerCount);
	}

	[Fact]
	public void Cure2ExposesBothEditablePortsAndPassesThemToTheDedicatedServer() => WorkflowUiTest.Run(() =>
	{
		GameInfo game = GameDatabase.GetGame("Codename CURE II")!;
		Assert.Equal((7778, 27016), (game.Port, game.QueryPort));
		GameServer server = new() { Game = game.Game, Port = 7781, QueryPort = 27016 };
		using var page = new SynixApp.UI.ServerSetup.ServerSettingsNetworkPage();
		page.ConfigureForGame(game, isMinecraftBedrock: false, editMode: true);
		page.LoadServer(server, game);
		page.ApplyAvailability(hasGame: true);
		Assert.True(page.GamePortEnabled);
		Assert.True(page.QueryPortEnabled);
		Assert.Equal((7781, 27016), (page.GamePort, page.QueryPort));
		Assert.True(GameLaunchCommandBuilder.TryBuildArguments(server, game, game.LaunchBehavior.SteamAppId,
			new SynixServerPasswords("", "", ""), out string arguments, out string error), error);
		Assert.Equal(["-log", "-port=7781", "-QueryPort=27016"], WindowsLaunchArguments.Parse(arguments).ToArray());
	});

	[Fact]
	public void UnspecifiedPortsAreNeverManagedOrProbed()
	{
		foreach (var game in GameDatabase.GetGames.Where(g => g.Port == 0 || g.QueryPort == 0))
		{
			Assert.False(game.IsQueryable);
			Assert.False(game.SupportsManualConnectionTesting);
			var capabilities = GameFix.GetManagementCapabilities(game);
			if (game.Port == 0)
				Assert.False(capabilities.HasFlag(GameManagementCapability.Port));
			if (game.QueryPort == 0)
				Assert.False(capabilities.HasFlag(GameManagementCapability.QueryPort));
		}
	}

	[Theory]
	[InlineData("-port {port}", false)]
	[InlineData("-query {query}", false)]
	[InlineData("", true)]
	public void ManagedEndpointsStillRequirePositivePorts(string arguments, bool probe)
	{
		string json = JsonSerializer.Serialize(new
		{
			id = "port-test", game = "Port Test", appId = "1234", executable = "Server.exe",
			catalogOrder = 0, port = 0, queryPort = 0, arguments, isQueryable = probe,
			supportsManualConnectionTesting = false
		});
		Assert.Throws<InvalidDataException>(() => TrustedGameDefinitionCatalog.ParsePackage(json, "port-test.game.json"));
	}

	[Fact]
	public void SharedSteamDownloadsHaveDistinctExplicitSelections()
	{
		var shared = GameDatabase.GetGames.Where(game => game.AppID != "0")
			.GroupBy(game => game.AppID).Where(group => group.Count() > 1).ToArray();
		Assert.Equal(new[] { "412680", "90" }, shared.Select(group => group.Key).Order());
		foreach (var group in shared)
		{
			Assert.All(group, game => Assert.True(game.SteamAppConfig.Length > 0 || game.SteamBranch.Length > 0));
			Assert.Equal(group.Count(), group.Select(game => (game.SteamAppConfig, game.SteamBranch)).Distinct().Count());
		}
		Assert.Equal(8, shared.Single(group => group.Key == "90").Count());
	}

	[Theory]
	[InlineData("The Isle", "public")]
	[InlineData("The Isle (Evrima)", "evrima")]
	public void IsleInstallationAndUpdatesSelectTheIntendedBranch(string gameName, string branch)
	{
		GameInfo game = GameDatabase.GetGame(gameName)!;
		Assert.Equal(branch, game.SteamBranch);
		var args = ServerInstaller.CreateSteamProcessStartInfo(
			new GameServer { InstallPath = @"C:\Synix\The Isle" }, game, null).ArgumentList.ToList();
		int update = args.IndexOf("+app_update");
		Assert.Equal(new[] { "+app_update", "412680", "-beta", branch, "validate", "+quit" }, args.Skip(update));
	}

	[Theory]
	[InlineData("evrima +quit")]
	[InlineData("-beta")]
	[InlineData("public\n+quit")]
	[InlineData("evrima\"")]
	[InlineData("../private")]
	[InlineData(" ")]
	[InlineData("a;quit")]
	public void UnsafeSteamBranchesCannotReachSteamCmd(string branch)
	{
		GameInfo game = new() { Game = "Test", AppID = "412680", SteamBranch = branch };
		Assert.Throws<InvalidDataException>(() => ServerInstaller.CreateSteamProcessStartInfo(new GameServer(), game, null));
		string json = JsonSerializer.Serialize(new
		{
			id = "branch-test", game = "Branch Test", appId = "412680", steamBranch = branch,
			executable = "Server.exe", catalogOrder = 0, port = 7777, queryPort = 27015
		});
		Assert.Throws<InvalidDataException>(() => TrustedGameDefinitionCatalog.ParsePackage(json, "branch-test.game.json"));
	}

	[Theory]
	[InlineData("")]
	[InlineData("public")]
	[InlineData("evrima")]
	[InlineData("spiro0.11.59.04")]
	public void DefinitionAuthoringPreservesValidBranches(string branch)
	{
		string json = GameDefinitionAuthoring.CreateDefinitionJson(new GameDefinitionDraft
		{
			Id = "branch-test", Game = "Branch Test", AppId = "412680", SteamBranch = branch,
			Executable = "Server.exe"
		});
		Assert.Equal(branch, TrustedGameDefinitionCatalog.ParsePackage(json, "branch-test.game.json").Definition.SteamBranch);
	}

	[Fact]
	public void OrdinarySteamDownloadsDoNotAddBetaOptions()
	{
		GameInfo game = GameDatabase.GetGame("Palworld")!;
		Assert.DoesNotContain("-beta", ServerInstaller.CreateSteamProcessStartInfo(new GameServer(), game, null).ArgumentList);
	}

	[Fact]
	public void BranchValidationRejectsNullAndOverlongNames()
	{
		Assert.Throws<InvalidDataException>(() => TrustedGameDefinitionCatalog.ValidateSteamBranch(null, "test"));
		Assert.Throws<InvalidDataException>(() => TrustedGameDefinitionCatalog.ValidateSteamBranch(new string('a', 65), "test"));
		TrustedGameDefinitionCatalog.ValidateSteamBranch(new string('a', 64), "test");
	}

	[Theory]
	[InlineData("en")]
	[InlineData("de")]
	[InlineData("es")]
	[InlineData("fr")]
	public void BuilderKeepsBranchSelectionAndDoesNotOverlapSteamFields(string language) => WorkflowUiTest.Run(() =>
	{
		string previous = SynixApp.Localization.LocalizationManager.CurrentLanguageCode;
		try
		{
			SynixApp.Localization.LocalizationManager.SetLanguage(language);
			using SynixApp.UI.GameDefinitions.GameDefinitionBuilder builder = new();
			var branch = Assert.IsType<System.Windows.Forms.TextBox>(Assert.Single(builder.Controls.Find("txtSteamBranch", true)));
			var config = Assert.Single(builder.Controls.Find("txtSteamAppConfig", true));
			var label = Assert.Single(builder.Controls.Find("lblSteamBranch", true));
			var next = Assert.Single(builder.Controls.Find("lblRuntimeSection", true));
			Assert.True(branch.Top >= config.Bottom);
			Assert.True(branch.Bottom <= next.Top);
			Assert.True(label.Right <= branch.Left);
			branch.Text = "evrima";
			GameDefinitionDraft draft = Assert.IsType<GameDefinitionDraft>(WorkflowUiTest.Invoke(builder, "BuildDraft"));
			Assert.Equal("evrima", draft.SteamBranch);
		}
		finally { SynixApp.Localization.LocalizationManager.SetLanguage(previous); }
	});

	[Fact]
	public void RemovedCatalogEntriesDoNotErasePersistedServerRecords()
	{
		GameServer saved = new() { Game = "Deadside", ServerName = "Keep my server", InstallPath = @"C:\Synix\Existing Deadside" };
		string json = Core.SerializeServersForStorage([saved]);
		GameServer restored = Assert.Single(Core.DeserializeServersAndMigrate(json, out int _));
		Assert.Equal(saved.Game, restored.Game);
		Assert.Equal(saved.ServerName, restored.ServerName);
		Assert.Equal(saved.InstallPath, restored.InstallPath);
	}
}

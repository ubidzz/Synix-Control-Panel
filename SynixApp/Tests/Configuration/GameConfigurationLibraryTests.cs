// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class GameConfigurationLibraryTests
{
	[Theory]
	[InlineData("7 Days to Die", "serverconfig.xml")]
	[InlineData("Abiotic Factor", "GameUserSettings.ini")]
	[InlineData("Action: Source", "server.cfg")]
	[InlineData("Age of Chivalry", "server.cfg")]
	[InlineData("Alien Swarm: Reactive Drop", "server.cfg")]
	[InlineData("American Truck Simulator", "server_config.sii")]
	[InlineData("Angels Fall First", "PCServer-AFFGame.ini")]
	[InlineData("ARK: Survival Ascended", "GameUserSettings.ini")]
	[InlineData("ARK: Survival Evolved", "GameUserSettings.ini")]
	[InlineData("Arma 3", "server.cfg")]
	[InlineData("Arma Reforger", "server.json")]
	[InlineData("ASKA", "server properties.txt")]
	[InlineData("Assetto Corsa", "server_cfg.ini")]
	[InlineData("Astro Colony", "ServerSettings.ini")]
	[InlineData("ASTRONEER", "AstroServerSettings.ini|Engine.ini|GameUserSettings.ini")]
	[InlineData("Barotrauma", "serversettings.xml")]
	[InlineData("Bellwright", "Engine.ini|modloadorder.json")]
	[InlineData("Beyond the Wire", "GameUserSettings.ini|Server.cfg")]
	[InlineData("Birthright", "Game.ini|GameUserSettings.ini")]
	[InlineData("Black Mesa", "server.cfg")]
	[InlineData("Blackwake", "Server.cfg")]
	[InlineData("BrainBread 2", "server.cfg|server_core.cfg|server_custom.cfg|server_game.cfg|server_workshop.cfg")]
	[InlineData("BRICK 2 - Rags 2 Riches", "BrickServer.json|GameUserSettings.ini")]
	[InlineData("Chivalry: Deadliest Warrior", "PCServer-CDWEngine.ini|PCServer-CDWGame.ini|PCServer-CDWInput.ini|PCServer-CDWSystemSettings.ini|PCServer-CDWUI.ini")]
	[InlineData("Chivalry: Medieval Warfare", "PCServer-UDKEngine.ini|PCServer-UDKGame.ini|PCServer-UDKInput.ini|PCServer-UDKSystemSettings.ini|PCServer-UDKUI.ini")]
	[InlineData("Codename CURE", "server.cfg")]
	[InlineData("Codename CURE II", "ServerSettings.ini")]
	[InlineData("Colony Survival", "server.config.json")]
	[InlineData("Conan Exiles", "Engine.ini|Game.ini|Input.ini|ServerSettings.ini")]
	[InlineData("Contagion", "server.cfg|server_debug.cfg|server_gungame.cfg|server_reserve.cfg")]
	[InlineData("Craftopia", "ServerSetting.ini")]
	[InlineData("Creativerse", "config_world.json")]
	[InlineData("CryoFall", "SettingsServer.xml")]
	[InlineData("Cubic Odyssey", "server_config.txt")]
	[InlineData("Dysterra", "Engine.ini|GameUserSettings.ini|MyServer.json")]
	[InlineData("Eco", "Difficulty.eco|Exhaustion.eco|Network.eco|Users.eco|WorldGenerator.eco")]
	[InlineData("Empyrion - Galactic Survival", "dedicated.yaml")]
	[InlineData("Enshrouded", "enshrouded_server.json")]
	[InlineData("Foundry", "app.cfg")]
	[InlineData("HumanitZ", "Engine.ini|GameServerSettings.ini|GameUserSettings.ini")]
	[InlineData("Icarus", "ServerSettings.ini")]
	[InlineData("Minecraft", "server.properties")]
	[InlineData("Palworld", "Engine.ini|GameUserSettings.ini|PalWorldSettings.ini")]
	[InlineData("Rust", "server.cfg")]
	[InlineData("Satisfactory", "Engine.ini|Game.ini|GameUserSettings.ini")]
	[InlineData("Soulmask", "Engine.ini|GameUserSettings.ini|GameXishu.json")]
	[InlineData("Windrose", "ServerDescription.json")]
	public void CatalogIncludesReviewedDefaults(string game, string expected)
	{
		var files = GameConfigurationLibrary.GetFiles(game);
		foreach (string name in expected.Split('|'))
		{
			Assert.True(files.TryGetValue(name, out var body), $"{game} is missing {name}");
			Assert.False(string.IsNullOrWhiteSpace(body));
		}
		Assert.DoesNotContain(files.Keys, name => name.Equals("manifest.ini", StringComparison.OrdinalIgnoreCase) ||
			name.Equals("ConsoleHistory.ini", StringComparison.OrdinalIgnoreCase) ||
			name.Equals("DebugConsole.ini", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void DefaultsDoNotTransferOwnership()
	{
		var world = JsonNode.Parse(GameConfigurationLibrary.GetFiles("Creativerse")["config_world.json"])!;
		Assert.Equal(0L, world["WorldOwnerSteamId"]!.GetValue<long>());
		Assert.Equal("", world["WorldKey"]!.GetValue<string>());
		Assert.Equal("", world["TemplateKey"]!.GetValue<string>());
		Assert.Equal(500, world["ClaimCountByModLevel"]!["Owner"]!.GetValue<int>());
		Assert.Equal(200, world["StartingClaimCountByModLevel"]!["Owner"]!.GetValue<int>());
		var network = JsonNode.Parse(GameConfigurationLibrary.GetFiles("Eco")["Network.eco"])!;
		Assert.Equal("", network["ID"]!.GetValue<string>());
		Assert.Equal("", network["Passport"]!.GetValue<string>());
	}

	[Fact]
	public void CryoFallOnlyEditsSettingsAfterTheGameGeneratesItsOwnIdentity()
	{
		using var installation = new TestInstallation("CryoFall");
		var definition = installation.Definition;
		string path = definition.ResolveFullPath(installation.Server);
		Assert.False(definition.SupportsFullReset);
		definition.Apply(installation.CreateContext());
		Assert.False(File.Exists(path));

		var source = XDocument.Parse(GameConfigurationLibrary.GetFiles("CryoFall")["SettingsServer.xml"]);
		var network = source.Root!.Element("network")!;
		Assert.Empty(network.Element("server_private_guid")!.Value);
		Assert.Empty(network.Element("server_public_guid")!.Value);
		network.SetElementValue("server_private_guid", "local-private");
		network.SetElementValue("server_public_guid", "local-public");
		network.SetElementValue("port", 6000);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		source.Save(path);
		installation.Apply();

		var root = XDocument.Load(path).Root!;
		Assert.Equal("local-private", root.Element("network")!.Element("server_private_guid")!.Value);
		Assert.Equal("local-public", root.Element("network")!.Element("server_public_guid")!.Value);
		Assert.Equal("6004", root.Element("network")!.Element("port")!.Value);
		Assert.Equal("Test Lobby", root.Element("server")!.Element("name")!.Value);
		Assert.Equal("12", root.Element("server")!.Element("players_max_count")!.Value);

		string capture = Path.Combine(installation.Server.InstallPath, "test-capture");
		var result = GeneratedConfigurationCollector.CollectServer(installation.Server, capture);
		Assert.Empty(result.Errors);
		Assert.Equal(1, result.CopiedFiles);
		string copy = File.ReadAllText(Path.Combine(capture, "CryoFall", "SettingsServer.xml"));
		Assert.DoesNotContain("local-private", copy);
		Assert.DoesNotContain("local-public", copy);
		Assert.Contains("local-private", File.ReadAllText(path));
	}

	[Theory]
	[InlineData("Assetto Corsa", "NAME=Second Lobby")]
	[InlineData("Astro Colony", "MaxPlayers=16")]
	[InlineData("Birthright", "ServerName=\"Second Lobby\"")]
	[InlineData("Chivalry: Deadliest Warrior", "ServerName=Second Lobby")]
	[InlineData("Chivalry: Medieval Warfare", "ServerName=Second Lobby")]
	public void ManagedChangesPreserveUnrelatedSettings(string game, string expected)
	{
		using var installation = new TestInstallation(game);
		string path = installation.Definition.ResolveFullPath(installation.Server);
		installation.Apply();
		File.AppendAllText(path, "\n[Custom]\nKeepMe=42\n");
		installation.Server.ServerName = "Second Lobby";
		installation.Server.MaxPlayers = 16;
		installation.Apply();
		string text = File.ReadAllText(path);
		Assert.Contains(expected, text);
		Assert.Contains("KeepMe=42", text);
		if (game == "Assetto Corsa")
		{
			Assert.Contains("NAME=Race", text);
			Assert.Contains("HTTP_PORT=8081", text);
			Assert.Contains("UDP_PORT=6004", text);
			Assert.Contains("TCP_PORT=6004", text);
		}
		if (game == "Astro Colony")
			Assert.Contains("ServerPassword=join-test", text);
		if (game.StartsWith("Chivalry:", StringComparison.Ordinal))
		{
			string engine = File.ReadAllText(path.Replace("Game.ini", "Engine.ini", StringComparison.Ordinal));
			Assert.Contains("Port=6004", engine);
			Assert.Contains("QueryPort=8081", engine);
			Assert.DoesNotMatch(@"(?im)^EncryptedProductKey=[^\r\n]+", engine);
		}
		installation.Apply();
		Assert.Equal(text, File.ReadAllText(path));
	}

	private sealed class TestInstallation : IDisposable
	{
		private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("SynixConfigTest-");
		public GameServer Server { get; }
		public ConfigurationDefinition Definition { get; }
		public ConfigurationContext CreateContext() => new(Server, new SynixServerPasswords("join-test", "admin-test", ""),
			"example", "127.0.0.1", "203.0.113.2");

		public TestInstallation(string game)
		{
			Assert.True(GameFix.TryGetConfiguration(game, out var definition));
			Assert.NotNull(definition);
			Definition = definition;
			Server = new GameServer
			{
				Game = game, InstallPath = _folder.FullName, ServerName = "Test Lobby",
				Port = 6004, QueryPort = 8081, MaxPlayers = 12
			};
		}

		public void Apply()
		{
			var result = Definition.Apply(CreateContext());
			Assert.True(result.Succeeded && result.Complete, result.Message);
		}

		public void Dispose() => _folder.Delete(recursive: true);
	}
}

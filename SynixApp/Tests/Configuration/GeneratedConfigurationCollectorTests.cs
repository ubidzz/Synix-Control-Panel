// ============================================================================
// PROJECT: Synix Game Server Control Panel
// AUTHOR: Jason Turner (ubidzz)
// COPYRIGHT: © 2026 All Rights Reserved.
//
// LEGAL NOTICE:
// This source code is proprietary and confidential.
// 1. Permission is granted for PERSONAL, NON-COMMERCIAL use only.
// 2. You may modify this code for your own use, but you may NOT redistribute,
//    rebrand, or sell this code or derivative works without written consent.
// 3. The "Synix" brand and logic remain the property of Jason Turner.
// ============================================================================
using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class GeneratedConfigurationCollectorTests : IDisposable
{
	private readonly string _testRoot = Path.Combine(
		Path.GetTempPath(),
		"SynixGeneratedConfigurationTests",
		Guid.NewGuid().ToString("N"));

	public GeneratedConfigurationCollectorTests()
	{
		Directory.CreateDirectory(_testRoot);
	}

	[Fact]
	public void CollectServer_CopiesGameGeneratedJsonAndRedactsSecrets()
	{
		string installPath = Path.Combine(_testRoot, "server");
		string configPath = Path.Combine(
			installPath,
			"WS",
			"Saved",
			"GameplaySettings",
			"GameXishu.json");
		Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
		const string original =
			"{\"name\":\"Keep Me\",\"password\":\"server-secret\",\"admin_password\":\"admin-secret\",\"rcon\":{\"password\":\"rcon-secret\"}}";
		File.WriteAllText(configPath, original);
		GameServer server = new()
		{
			Game = "Soulmask",
			ServerName = "Capture Test",
			InstallPath = installPath
		};
		string destinationRoot = Path.Combine(_testRoot, "captures");

		GeneratedConfigurationCaptureResult result =
			GeneratedConfigurationCollector.CollectServer(server, destinationRoot);

		Assert.Equal(1, result.CopiedFiles);
		Assert.Empty(result.Errors);
		Assert.Equal(original, File.ReadAllText(configPath));
		string capturedPath = Path.Combine(
			destinationRoot,
			"Soulmask",
			"GameXishu.json");
		string captured = File.ReadAllText(capturedPath);
		Assert.Contains("Keep Me", captured, StringComparison.Ordinal);
		Assert.Contains("{Password}", captured, StringComparison.Ordinal);
		Assert.Contains("{AdminPassword}", captured, StringComparison.Ordinal);
		Assert.Contains("{RCONPassword}", captured, StringComparison.Ordinal);
		Assert.DoesNotContain("server-secret", captured, StringComparison.Ordinal);
		Assert.DoesNotContain("admin-secret", captured, StringComparison.Ordinal);
		Assert.DoesNotContain("rcon-secret", captured, StringComparison.Ordinal);
	}

	[Fact]
	public void CollectServer_CollectsEveryGeneratedConfigurationPath()
	{
		string installPath = Path.Combine(_testRoot, "astroneer");
		string configFolder = Path.Combine(
			installPath,
			"Astro",
			"Saved",
			"Config",
			"WindowsServer");
		Directory.CreateDirectory(configFolder);
		File.WriteAllText(
			Path.Combine(configFolder, "AstroServerSettings.ini"),
			"OwnerName=Synix Test\r\nOwnerGuid=987654321\r\nServerGuid=local-server\r\n");
		File.WriteAllText(
			Path.Combine(configFolder, "Engine.ini"),
			"[URL]\r\nPort=8777\r\n");
		GameServer server = new()
		{
			Game = "ASTRONEER",
			ServerName = "Two Files",
			InstallPath = installPath
		};
		string destinationRoot = Path.Combine(_testRoot, "captures");

		GeneratedConfigurationCaptureResult result =
			GeneratedConfigurationCollector.CollectServer(server, destinationRoot);

		Assert.Empty(result.Errors);
		Assert.Equal(2, result.CopiedFiles);
		string captured = File.ReadAllText(Path.Combine(destinationRoot, "ASTRONEER", "AstroServerSettings.ini"));
		Assert.Contains("OwnerGuid=0", captured);
		Assert.DoesNotContain("987654321", captured);
		Assert.DoesNotContain("local-server", captured);
		Assert.True(File.Exists(Path.Combine(
			destinationRoot,
			"ASTRONEER",
			"Engine.ini")));
	}

	[Fact]
	public void CollectServer_PreservesXmlLayoutWhileRedactingPasswords()
	{
		string installPath = Path.Combine(_testRoot, "seven-days");
		string configPath = Path.Combine(installPath, "serverconfig.xml");
		Directory.CreateDirectory(installPath);
		const string original =
			"<?xml version=\"1.0\"?><ServerSettings><property name=\"ServerName\" value=\"Keep Me\"/><property name=\"ServerPassword\" value=\"private-value\"/></ServerSettings>";
		File.WriteAllText(configPath, original);
		GameServer server = new()
		{
			Game = "7 Days to Die",
			ServerName = "XML Test",
			InstallPath = installPath
		};
		string destinationRoot = Path.Combine(_testRoot, "captures");

		GeneratedConfigurationCaptureResult result =
			GeneratedConfigurationCollector.CollectServer(
				server,
				destinationRoot,
				includeAllGeneratedFiles: true);

		Assert.Equal(1, result.CopiedFiles);
		Assert.Empty(result.Errors);
		Assert.Equal(original, File.ReadAllText(configPath));
		string captured = File.ReadAllText(Path.Combine(
			destinationRoot,
			"7 Days to Die",
			"serverconfig.xml"));
		Assert.Contains("Keep Me", captured, StringComparison.Ordinal);
		Assert.Contains("{Password}", captured, StringComparison.Ordinal);
		Assert.DoesNotContain("private-value", captured, StringComparison.Ordinal);
	}

	[Fact]
	public void CollectServer_DoesNotCaptureSynixCreatedTemplates()
	{
		string installPath = Path.Combine(_testRoot, "palworld");
		string configPath = Path.Combine(
			installPath,
			"Pal",
			"Saved",
			"Config",
			"WindowsServer",
			"PalWorldSettings.ini");
		Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
		File.WriteAllText(configPath, "ServerName=Test");
		GameServer server = new()
		{
			Game = "Palworld",
			ServerName = "Template Game",
			InstallPath = installPath
		};

		GeneratedConfigurationCaptureResult result =
			GeneratedConfigurationCollector.CollectServer(
				server,
				Path.Combine(_testRoot, "captures"));

		Assert.False(result.FoundFiles);
		Assert.Equal(0, result.CopiedFiles);
		Assert.Empty(result.Errors);
	}

	[Fact]
	public void CollectServer_CapturesServerJsonNextToSavedConfigForLaunchOnlyGames()
	{
		string saved = Path.Combine(_testRoot, "brick", "BRICK_2", "Saved");
		Directory.CreateDirectory(Path.Combine(saved, "Config", "WindowsServer"));
		string path = Path.Combine(saved, "BrickServer.json");
		const string original = """{"name":"Example","password":"private","appKey":"private","appCertificate":"private","maxPlayers":16}""";
		File.WriteAllText(path, original);
		File.WriteAllText(Path.Combine(saved, "SaveGame.json"), "{}");
		File.WriteAllText(Path.Combine(saved, "Config", "WindowsServer", "Game.ini"), "MaxPlayers=16");
		// Use a launch-only profile to prove that discovery works without a registered JSON path.
		GameServer server = new() { Game = "Astro Colony", InstallPath = Path.Combine(_testRoot, "brick") };
		string capture = Path.Combine(_testRoot, "capture");
		var result = GeneratedConfigurationCollector.CollectServer(server, capture, includeAllGeneratedFiles: true);
		Assert.Empty(result.Errors);
		Assert.Equal(2, result.CopiedFiles);
		string text = File.ReadAllText(Path.Combine(capture, server.Game, "BrickServer.json"));
		Assert.DoesNotContain("private", text);
		Assert.Contains("{Password}", text);
		Assert.Contains("{Secret}", text);
		Assert.Contains("Example", text);
		Assert.Equal(original, File.ReadAllText(path));
	}

	[Fact]
	public void CollectServer_FindsSiblingUnrealServerFilesWithoutCopyingClientOrBetaSettings()
	{
		string root = Path.Combine(_testRoot, "chivalry");
		string config = Path.Combine(root, "UDKGame", "Config");
		Directory.CreateDirectory(Path.Combine(config, "Beta"));
		File.WriteAllText(Path.Combine(config, "PCServer-UDKGame.ini"), "GamePassword=private");
		File.WriteAllText(Path.Combine(config, "PCServer-UDKEngine.ini"), "[URL]\r\nPort=7777");
		File.WriteAllText(Path.Combine(config, "DefaultGame.ini"), "GamePassword=unused");
		File.WriteAllText(Path.Combine(config, "Beta", "PCServer-UDKInput.ini"), "Beta=True");
		GameServer server = new() { Game = "Chivalry: Medieval Warfare", InstallPath = root };
		string capture = Path.Combine(_testRoot, "capture");
		var result = GeneratedConfigurationCollector.CollectServer(server, capture, includeAllGeneratedFiles: true);
		Assert.Empty(result.Errors);
		Assert.Equal(2, result.CopiedFiles);
		Assert.True(File.Exists(Path.Combine(capture, "Chivalry- Medieval Warfare", "PCServer-UDKEngine.ini")));
		Assert.DoesNotContain("private", File.ReadAllText(Path.Combine(capture, "Chivalry- Medieval Warfare", "PCServer-UDKGame.ini")));
	}

	[Fact]
	public void CollectServer_KeepsShippedDefaultsAndAddsSourceConfigsAfterStop()
	{
		string root = Path.Combine(_testRoot, "source");
		string cfg = Path.Combine(root, "brainbread2", "cfg");
		Directory.CreateDirectory(cfg);
		string path = Path.Combine(cfg, "server.cfg");
		File.WriteAllText(path, "hostname Original");
		GameServer server = new() { Game = "BrainBread 2", InstallPath = root };
		string capture = Path.Combine(_testRoot, "capture");
		var before = GeneratedConfigurationCollector.CollectServer(server, capture, includeAllGeneratedFiles: true);
		Assert.Equal(1, before.CopiedFiles);
		File.WriteAllText(path, "hostname Managed");
		File.WriteAllText(Path.Combine(cfg, "server_core.cfg"), "sv_password \"private=123\"\r\nsv_setsteamaccount private\r\nrcon_password \"=private\"");
		File.WriteAllText(Path.Combine(cfg, "server_custom.cfg"), "rcon_password=private\r\npassword = private");
		File.WriteAllText(Path.Combine(cfg, "config_default.cfg"), "bind x y");
		File.WriteAllText(Path.Combine(cfg, "listenserver.cfg"), "hostname client");
		Directory.CreateDirectory(Path.Combine(root, "Backups"));
		File.WriteAllText(Path.Combine(root, "Backups", "server.ini"), "old=true");
		var after = GeneratedConfigurationCollector.CollectServer(server, capture, includeAllGeneratedFiles: true, skipManagedFiles: true);
		Assert.Empty(after.Errors);
		Assert.Equal(2, after.CopiedFiles);
		Assert.Equal("hostname Original", File.ReadAllText(Path.Combine(capture, server.Game, "server.cfg")));
		Assert.Equal("hostname Managed", File.ReadAllText(path));
		Assert.DoesNotContain("private", File.ReadAllText(Path.Combine(capture, server.Game, "server_core.cfg")));
		Assert.Contains("{RCONPassword}", File.ReadAllText(Path.Combine(capture, server.Game, "server_custom.cfg")));
		Assert.Contains("password = {Password}", File.ReadAllText(Path.Combine(capture, server.Game, "server_custom.cfg")));
	}

	[Fact]
	public void CollectServer_CollectsAllConanGeneratedFilesWhenRequested()
	{
		string installPath = Path.Combine(_testRoot, "conan");
		string configFolder = Path.Combine(
			installPath,
			"ConanSandbox",
			"Saved",
			"Config",
			"WindowsServer");
		Directory.CreateDirectory(configFolder);
		File.WriteAllText(
			Path.Combine(configFolder, "Engine.ini"),
			"[OnlineSubsystemSteam]\r\nServerName=Test\r\n");
		File.WriteAllText(
			Path.Combine(configFolder, "Game.ini"),
			"[/Script/Engine.GameSession]\r\nMaxPlayers=10\r\n");
		File.WriteAllText(
			Path.Combine(configFolder, "ServerSettings.ini"),
			"[ServerSettings]\r\nAdminPassword=private-value\r\n");
		File.WriteAllText(
			Path.Combine(configFolder, "GameUserSettings.ini"),
			"[ServerSettings]\r\nServerRegion=0\r\nbSavePassword=False\r\n");
		File.WriteAllText(Path.Combine(configFolder, "Blank.ini"), " \r\n");
		foreach (string file in new[] { "DebugConsole.ini", "ConsoleHistory.ini", "Manifest.ini", "WindowsServer_Manifest.ini" })
			File.WriteAllText(Path.Combine(configFolder, file), "[History]\r\nCommand=local-only\r\n");
		string crashFolder = Path.Combine(
			installPath,
			"ConanSandbox",
			"Saved",
			"Config",
			"CrashReportClient");
		Directory.CreateDirectory(crashFolder);
		File.WriteAllText(Path.Combine(crashFolder, "Crash.ini"), "[Crash]");

		GameServer server = new()
		{
			Game = "Conan Exiles",
			ServerName = "Conan Capture",
			InstallPath = installPath
		};
		string destinationRoot = Path.Combine(_testRoot, "captures");

		GeneratedConfigurationCaptureResult result =
			GeneratedConfigurationCollector.CollectServer(
				server,
				destinationRoot,
				includeAllGeneratedFiles: true);

		Assert.Equal(4, result.CopiedFiles);
		Assert.Empty(result.Errors);
		Assert.True(File.Exists(Path.Combine(
			destinationRoot,
			"Conan Exiles",
			"Engine.ini")));
		Assert.True(File.Exists(Path.Combine(
			destinationRoot,
			"Conan Exiles",
			"Game.ini")));
		Assert.True(File.Exists(Path.Combine(
			destinationRoot,
			"Conan Exiles",
			"ServerSettings.ini")));
		Assert.True(File.Exists(Path.Combine(
			destinationRoot,
			"Conan Exiles",
			"GameUserSettings.ini")));
		Assert.Contains(
			"bSavePassword=False",
			File.ReadAllText(Path.Combine(
				destinationRoot,
				"Conan Exiles",
				"GameUserSettings.ini")),
			StringComparison.Ordinal);
		Assert.False(File.Exists(Path.Combine(
			destinationRoot,
			"Conan Exiles",
			"Crash.ini")));
		string capturedSettings = File.ReadAllText(Path.Combine(
			destinationRoot,
			"Conan Exiles",
			"ServerSettings.ini"));
		Assert.Contains("{AdminPassword}", capturedSettings, StringComparison.Ordinal);
		Assert.DoesNotContain("private-value", capturedSettings, StringComparison.Ordinal);
	}

	[Fact]
	public void CollectServer_DoesNotRewriteAnUnchangedCapture()
	{
		string installPath = Path.Combine(_testRoot, "repeat");
		string configPath = Path.Combine(
			installPath,
			"WS",
			"Saved",
			"GameplaySettings",
			"GameXishu.json");
		Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
		File.WriteAllText(configPath, "{\"password\":\"secret\"}");
		GameServer server = new()
		{
			Game = "Soulmask",
			ServerName = "Repeat",
			InstallPath = installPath
		};
		string destinationRoot = Path.Combine(_testRoot, "captures");

		GeneratedConfigurationCollector.CollectServer(server, destinationRoot);
		GeneratedConfigurationCaptureResult second =
			GeneratedConfigurationCollector.CollectServer(server, destinationRoot);

		Assert.Equal(0, second.CopiedFiles);
		Assert.Equal(1, second.UnchangedFiles);
		Assert.Empty(second.Errors);
	}

	public void Dispose()
	{
		if (Directory.Exists(_testRoot))
		{
			Directory.Delete(_testRoot, true);
		}
	}
}

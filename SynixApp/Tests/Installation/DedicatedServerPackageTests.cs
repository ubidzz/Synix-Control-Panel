// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.IO.Compression;
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.SteamCMDHandler;
using Synix_Control_Panel.SynixEngine;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class DedicatedServerPackageTests
{
	[Theory]
	[InlineData("105600")]
	[InlineData("105610")]
	[InlineData("1247090")]
	public void OldDownloadsCannotBeRequested(string appId)
	{
		Assert.Throws<InvalidOperationException>(() => ServerInstaller.CreateSteamProcessStartInfo(
			new GameServer(), new GameInfo { AppID = appId }, null));
	}

	[Fact]
	public void TerrariaUsesTheCurrentPcServerInsteadOfSteamOrTheMobileRelease()
	{
		var game = GameDatabase.GetGame("Terraria")!;
		Assert.Equal("0", game.AppID);
		Assert.False(game.RequiresSteamLogin);
		Assert.Equal(TerrariaServerPackage.IndexUrl, game.DownloadUrl);
		Assert.Equal("TerrariaServer.exe", game.ExeName);
		Assert.Equal("-config \"serverconfig.txt\"", game.RequiredArgs);
		Assert.Equal("https://terraria.org/api/download/pc-dedicated-server/terraria-server-1462.zip",
			TerrariaServerPackage.ResolveArchive("""["terraria-server-1462.zip","terraria-server-2000.zip"]"""));
	}

	[Theory]
	[InlineData("[]")]
	[InlineData("""["../terraria-server-1462.zip"]""")]
	[InlineData("""["https://example.invalid/terraria-server-1462.zip"]""")]
	[InlineData("""["Terraria.exe","terraria-server-1462.zip"]""")]
	public void TerrariaIndexCannotRedirectTheInstaller(string index) =>
		Assert.Throws<InvalidDataException>(() => TerrariaServerPackage.ResolveArchive(index));

	[Fact]
	public void OnlyWindowsServerRuntimeIsExtractedAndBadUpdatesLeaveItIntact()
	{
		var root = Directory.CreateTempSubdirectory("Synix-Terraria-");
		try
		{
			string config = Path.Combine(root.FullName, "serverconfig.txt");
			string program = Path.Combine(root.FullName, "TerrariaServer.exe");
			File.WriteAllText(config, "port=7778");
			foreach (string version in new[] { "1462", "1463", "1464" })
			{
				using MemoryStream data = new();
				using (var zip = new ZipArchive(data, ZipArchiveMode.Create, leaveOpen: true))
				{
					void Add(string name)
					{
						using var writer = new StreamWriter(zip.CreateEntry($"{version}/{name}").Open());
						writer.Write(version);
					}
					foreach (string file in new[] { "Terraria.exe", "GNS_Wrapper.dll", "OpenNAT.dll", "ReLogic.Native.dll",
						"steamnetworkingsockets.dll", "start-server.bat", "serverconfig.txt", "../unwanted.txt" })
						Add("Windows/" + file);
					Add("Linux/TerrariaServer.exe");
					if (version != "1463") Add("Windows/TerrariaServer.exe");
					if (version == "1464") Add("Windows/TerrariaServer.exe");
				}
				data.Position = 0;
				void Extract() => TerrariaServerPackage.ExtractWindows(data, $"terraria-server-{version}.zip", root.FullName);
				if (version == "1462") Extract();
				else Assert.Throws<InvalidDataException>(Extract);
				Assert.Equal("1462", File.ReadAllText(program));
				Assert.Equal("port=7778", File.ReadAllText(config));
				Assert.Equal(6, root.GetFiles().Length);
				Assert.All(root.GetFiles("*.dll"), file => Assert.Equal("1462", File.ReadAllText(file.FullName)));
				Assert.Equal(4, root.GetFiles("*.dll").Length);
			}
		}
		finally { root.Delete(recursive: true); }
	}

	[Theory]
	[InlineData("stormworks-build-and-rescue", "573090", "stormworks64.exe", "")]
	[InlineData("counter-strike-2", "730", "csgo.exe", "-dedicated")]
	[InlineData("counter-strike-2", "730", @"game\bin\win64\cs2.exe", "-steam")]
	[InlineData("counter-strike-2", "730", @"game\bin\win64\cs2.exe", "+hostname \"-dedicated\"")]
	[InlineData("counter-strike-2", "730", @"game\bin\win64\cs2.exe", "-dedicatedFake")]
	public void ClientLaunchesAreRejectedBeforeDownloadAndAtStart(string id, string appId, string exe, string args)
	{
		GameInfo game = new() { DefinitionId = id, AppID = appId, Game = "Fixture", ExeName = exe, RequiredArgs = args };
		GameServer server = new() { Game = game.Game, InstallPath = Path.GetTempPath() };
		Assert.Throws<InvalidOperationException>(() => ServerInstaller.CreateSteamProcessStartInfo(server, game, null));
		Assert.False(GameLaunchCommandBuilder.TryBuildArguments(server, game, appId,
			new SynixServerPasswords("", "", ""), out string command, out string error));
		Assert.Empty(command);
		Assert.NotEmpty(error);
	}

	[Theory]
	[InlineData("Counter-Strike 2", @"game\bin\win64\cs2.exe", "-dedicated")]
	[InlineData("Stormworks: Build and Rescue", "server64.exe", "+server_name")]
	[InlineData("Killing Floor", @"System\UCC.exe", "server")]
	[InlineData("Darkest Hour: Europe '44-'45", @"System\ucc.exe", "server")]
	[InlineData("The Haunted: Hell's Reach", @"Binaries\Win32\HauntedGame.exe", "server")]
	[InlineData("Monday Night Combat", @"Binaries\Win32\MNCDS.exe", "server")]
	public void ServerModeSurvivesArgumentExpansion(string name, string exe, string mode)
	{
		GameInfo game = GameDatabase.GetGame(name)!;
		GameServer server = new() { Game = name, ServerName = "Test Server", InstallPath = Path.GetTempPath(),
			WorldName = game.Maps.FirstOrDefault() ?? "", Port = game.Port };
		Assert.Equal(exe, game.ExeName);
		Assert.True(GameLaunchCommandBuilder.TryBuildArguments(server, game, game.AppID,
			new SynixServerPasswords("", "", ""), out string arguments, out string error), error);
		Assert.Equal(mode, WindowsLaunchArguments.Parse(arguments).First());
	}

	[Fact]
	public void DarkestHourRequiresBothServerPackagesAndSetsTheRuntimeIdOnlyAfterVerification()
	{
		GameInfo game = GameDatabase.GetGame("Darkest Hour: Europe '44-'45")!;
		var root = Directory.CreateTempSubdirectory("Synix-DarkestHour-");
		try
		{
			GameServer server = new() { Game = game.Game, InstallPath = root.FullName, SteamAccountName = "test" };
			var args = ServerInstaller.CreateSteamProcessStartInfo(server, game, null).ArgumentList;
			Assert.Equal(["+app_update", "223240", "validate", "+app_update", "1290", "validate", "+quit"], args.TakeLast(7));
			string system = root.CreateSubdirectory("System").FullName;
			string marker = Path.Combine(system, "steam_appid.txt");
			File.WriteAllText(marker, "1200");
			File.WriteAllText(Path.Combine(system, "RedOrchestra.exe"), "client");
			File.WriteAllText(Path.Combine(system, "dh_server_launcher.bat"), "mod");
			Assert.Equal(ServerInstaller.MissingSharedContent, ServerInstaller.VerifySteamServer(server, game, _ => { }));
			Assert.Equal("1200", File.ReadAllText(marker));
			File.WriteAllText(Path.Combine(system, "ucc.exe"), "server");
			Assert.Equal(0, ServerInstaller.VerifySteamServer(server, game, _ => { }));
			Assert.Equal("1280", File.ReadAllText(marker));
			Assert.Equal("1200", File.ReadAllText(marker + ".synix.bak"));
		}
		finally { root.Delete(recursive: true); }
	}
}

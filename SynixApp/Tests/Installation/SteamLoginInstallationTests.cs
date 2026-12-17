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
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.SteamCMDHandler;
using Synix_Control_Panel.SynixApp.UI.ServerSetup;
using Synix_Control_Panel.SynixEngine;
using System.Windows.Forms;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class SteamLoginInstallationTests
{
	[Fact]
	public void CreativerseOwnerUsesAnIdInsteadOfTheSteamCmdAccountPrompt() => WorkflowUiTest.Run(() =>
	{
		using var dialog = new SteamAccountLoginDialog();
		dialog.ConfigureCreativerseOwner("Save");
		LocalizationManager.Apply(dialog);
		var input = Assert.IsType<TextBox>(dialog.Controls.Find("accountNameTextBox", true).Single());
		Assert.Equal(17, input.MaxLength);
		Assert.Empty(input.PlaceholderText);
		Assert.Equal("Creativerse", dialog.Text);
		Assert.Contains("Save", dialog.Controls.Find("descriptionLabel", true).Single().Text);
		Assert.Contains("WorldOwnerSteamId", dialog.Controls.Find("descriptionLabel", true).Single().Text);
		Assert.Contains("PrivateServer = true", dialog.Controls.Find("privacyMessageLabel", true).Single().Text);
		input.Text = "accountname";
		WorkflowUiTest.Invoke(dialog, "ValidateAndClose");
		Assert.NotEqual(DialogResult.OK, dialog.DialogResult);
		Assert.Equal(LocalizationManager.Get("GameDefinition.Error.InvalidFieldValue", "Creativerse", "SteamID64 (17)"),
			dialog.Controls.Find("validationLabel", true).Single().Text);
	});

	[Fact]
	public void GameDatabaseMarksEveryAuthenticatedSteamInstallation()
	{
		Dictionary<string, string> expected = new(StringComparer.Ordinal)
		{
			["Arma 3"] = "233780",
			["Assetto Corsa"] = "302550",
			["Assetto Corsa Competizione"] = "1430110",
			["Assetto Corsa EVO"] = "4564210",
			["Blade Symphony"] = "228780",
			["Chivalry: Deadliest Warrior"] = "258680",
			["Dark Messiah of Might & Magic Dedicated Server"] = "2145",
			["Darkest Hour: Europe '44-'45"] = "1290",
			["DayZ"] = "223350",
			["Dino D-Day"] = "70010",
			["E.Y.E: Divine Cybermancy"] = "91720",
			["Gang Beasts"] = "497110",
			["Industrial Legion"] = "4297530",
			["Killing Floor"] = "215350",
			["Legends of Aria Eternal"] = "3976640",
			["Monday Night Combat"] = "63220",
			["Operation Valor"] = "1565820",
			["Over The Top: WWI"] = "3052620",
			["Painkiller: Hell & Damnation"] = "230030",
			["Past Fate"] = "5449900",
			["Project CARS 2"] = "413770",
			["Red Orchestra 2: Heroes of Stalingrad"] = "212542",
			["Serious Sam HD: The First Encounter"] = "41005",
			["Serious Sam HD: The Second Encounter"] = "41015",
			["Starbound"] = "533830",
			["Stormworks: Build and Rescue"] = "573090",
			["Takedown: Red Sabre"] = "261020",
			["The Haunted: Hell's Reach"] = "43210",
			["Ultimate Poker"] = "1050410"
		};
		Dictionary<string, string> actual = GameDatabase.GetGames
			.Where(game => game.RequiresSteamLogin)
			.ToDictionary(
				game => game.Game,
				game => game.AppID,
				StringComparer.Ordinal);

		Assert.Equal(
			expected.OrderBy(pair => pair.Key),
			actual.OrderBy(pair => pair.Key));
	}

	[Fact]
	public void BladeSymphonyRequiresTheSharedGameFilesEvenWithAnInstalledLauncher()
	{
		GameInfo game = GameDatabase.GetGame("Blade Symphony")!;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("Synix-Blade-");
		try
		{
			GameServer server = new() { InstallPath = folder.FullName, Game = game.Game, SteamAccountName = "saved_account" };
			string launcher = Path.Combine(folder.FullName, @"bin\win32\srcds.exe");
			Directory.CreateDirectory(Path.GetDirectoryName(launcher)!);
			File.WriteAllText(launcher, "launcher");
			Assert.Equal([@"berimbau\GameInfo.txt", @"berimbau\maps\duel_winter.bsp"],
				ServerInstaller.GetMissingSteamInstallFiles(server, game));
			Assert.True(Core.ShouldConfirmSteamAccountForRetry(server, game, interactive: true));
			Assert.Contains("225600", ServerInstaller.GetSteamError(ServerInstaller.MissingSharedContent, game));
			Directory.CreateDirectory(Path.Combine(folder.FullName, @"berimbau\maps"));
			File.WriteAllText(Path.Combine(folder.FullName, @"berimbau\GameInfo.txt"), "GameInfo");
			string map = Path.Combine(folder.FullName, @"berimbau\maps\duel_winter.bsp");
			File.WriteAllText(map, "");
			Assert.Equal([@"berimbau\maps\duel_winter.bsp"], Core.PrepareRequiredLaunchFiles(server, game, []).MissingFiles);
			File.WriteAllText(map, "map");
			Assert.Empty(ServerInstaller.GetMissingSteamInstallFiles(server, game));
			Assert.False(Core.ShouldConfirmSteamAccountForRetry(server, game, interactive: true));
			Assert.Empty(Core.PrepareRequiredLaunchFiles(server, game, []).MissingFiles);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	public void CompetizioneLicenseDenialExplainsWhichGameAndSteamAppAreRequired()
	{
		GameInfo game = GameDatabase.GetGame("Assetto Corsa Competizione")!;
		const string denied = "[2026-12-12 16:40:16] ERROR! Failed to install app '1430110' (No subscription)";
		const string log = "Logging in user 'private_account'\r\nWaiting for user info...OK\r\n" + denied;
		int? result = ServerInstaller.GetAuthenticatedInstallLogResult(log, game.AppID);

		Assert.NotNull(result);
		Assert.Equal(ServerInstaller.MissingSteamLicense, result);
		string detail = ServerInstaller.GetSteamError(result.Value, game);
		Assert.Contains("No subscription", detail);
		Assert.Contains("1430110", detail);
		Assert.Contains("Assetto Corsa Competizione", detail);
		Assert.DoesNotContain("private_account", detail);
		Assert.NotEqual(ServerInstaller.GetSteamError(98), detail);
		Assert.NotEqual(ServerInstaller.GetSteamError(8), detail);
	}

	[Fact]
	public void SteamLicenseDiagnosticUsesTheLastResultForTheRequestedApp()
	{
		const string installed = "Success! App '1430110' fully installed.";
		const string denied = "ERROR! Failed to install app '1430110' (No subscription)";
		const string other = "ERROR! Failed to install app '302550' (No subscription)";
		const string id = "1430110";
		Assert.Equal(ServerInstaller.MissingSteamLicense,
			ServerInstaller.GetAuthenticatedInstallLogResult(installed + "\n" + denied, id));
		Assert.Equal(0, ServerInstaller.GetAuthenticatedInstallLogResult(denied + "\n" + installed, id));
		Assert.Equal(0, ServerInstaller.GetAuthenticatedInstallLogResult(installed + "\n" + other, id));
		Assert.NotEqual(ServerInstaller.MissingSteamLicense, ServerInstaller.GetAuthenticatedInstallLogResult(other, id));
		Assert.Equal(98, ServerInstaller.GetAuthenticatedInstallLogResult("Login Failure", id));
		Assert.Equal(98, ServerInstaller.GetAuthenticatedInstallLogResult("ERROR! Failed to install app '1430110' (Missing configuration)", id));
		Assert.Null(ServerInstaller.GetAuthenticatedInstallLogResult("", id));
	}

	[Fact]
	public void OnlyInteractiveRetriesOfIncompleteLicensedInstallsReconfirmTheSavedAccount()
	{
		GameInfo game = GameDatabase.GetGame("Assetto Corsa Competizione")!;
		GameInfo anonymousGame = GameDatabase.GetGame("Palworld")!;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("Synix-SteamRetry-");
		try
		{
			GameServer server = new() { InstallPath = folder.FullName, SteamAccountName = "saved_account" };
			Assert.True(Core.ShouldConfirmSteamAccountForRetry(server, game, interactive: true));
			Assert.False(Core.ShouldConfirmSteamAccountForRetry(server, game, interactive: false));
			Assert.False(Core.ShouldConfirmSteamAccountForRetry(server, anonymousGame, interactive: true));

			string executable = Path.Combine(folder.FullName, game.ExeName);
			Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
			File.WriteAllText(executable, "");
			Assert.True(Core.ShouldConfirmSteamAccountForRetry(server, game, interactive: true));
			File.WriteAllText(executable, "server");
			Assert.False(Core.ShouldConfirmSteamAccountForRetry(server, game, interactive: true));
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	public void AuthenticatedSteamInstallUsesVisibleSecurePrompt()
	{
		GameInfo game = GameDatabase.GetGame("Arma 3")!;
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Arma_3\Test",
			SteamAccountName = "server_account",
			Password = "game-server-password",
			AdminPassword = "game-admin-password"
		};

		var startInfo = ServerInstaller.CreateSteamProcessStartInfo(server, game);
		string arguments = string.Join(" ", startInfo.ArgumentList);

		Assert.False(startInfo.CreateNoWindow);
		Assert.False(startInfo.RedirectStandardOutput);
		Assert.False(startInfo.RedirectStandardError);
		Assert.Contains("server_account", startInfo.ArgumentList);
		Assert.DoesNotContain("anonymous", startInfo.ArgumentList);
		Assert.DoesNotContain(server.Password, arguments);
		Assert.DoesNotContain(server.AdminPassword, arguments);
	}

	[Fact]
	public void AuthenticatedSteamInstallRejectsMissingAccountName()
	{
		GameInfo game = GameDatabase.GetGame("Arma 3")!;
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Arma_3\Test"
		};

		Assert.Throws<InvalidOperationException>(() =>
			ServerInstaller.CreateSteamProcessStartInfo(server, game));
	}

	[Fact]
	public void AnonymousGamesKeepSilentInstallation()
	{
		GameInfo game = GameDatabase.GetGame("Palworld")!;
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Palworld\Test"
		};

		var startInfo = ServerInstaller.CreateSteamProcessStartInfo(server, game);

		Assert.True(startInfo.CreateNoWindow);
		Assert.True(startInfo.RedirectStandardOutput);
		Assert.True(startInfo.RedirectStandardError);
		Assert.Contains("anonymous", startInfo.ArgumentList);
	}

	[Fact]
	public void LimitedSteamDownloadAddsSessionOnlyThrottleBeforeUpdate()
	{
		GameInfo game = GameDatabase.GetGame("Palworld")!;
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Palworld\Test"
		};

		var startInfo = ServerInstaller.CreateSteamProcessStartInfo(
			server,
			game,
			ServerInstaller.ConvertDownloadLimitToKbps(25));
		List<string> arguments = startInfo.ArgumentList.ToList();
		int throttleIndex = arguments.IndexOf("+set_download_throttle");
		int updateIndex = arguments.IndexOf("+app_update");

		Assert.True(throttleIndex >= 0);
		Assert.Equal("25000", arguments[throttleIndex + 1]);
		Assert.Equal("false", arguments[throttleIndex + 2]);
		Assert.True(throttleIndex < updateIndex);
	}

	[Fact]
	public void UnlimitedSteamDownloadDoesNotAddThrottle()
	{
		GameInfo game = GameDatabase.GetGame("Palworld")!;
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Palworld\Test"
		};

		var startInfo = ServerInstaller.CreateSteamProcessStartInfo(
			server,
			game,
			downloadThrottleKbps: null);

		Assert.DoesNotContain(
			"+set_download_throttle",
			startInfo.ArgumentList);
	}

	[Fact]
	public void SharedSteamAppAddsSafeAppConfigurationBeforeUpdate()
	{
		GameInfo game = new()
		{
			Game = "Counter-Strike 1.6",
			AppID = "90",
			SteamAppConfig = "90 mod cstrike"
		};
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Counter_Strike_1_6\Test"
		};

		var startInfo = ServerInstaller.CreateSteamProcessStartInfo(
			server,
			game,
			downloadThrottleKbps: null);
		List<string> arguments = startInfo.ArgumentList.ToList();
		int configIndex = arguments.IndexOf("+app_set_config");
		int updateIndex = arguments.IndexOf("+app_update");

		Assert.True(configIndex >= 0);
		Assert.Equal("90 mod cstrike", arguments[configIndex + 1]);
		Assert.True(configIndex < updateIndex);
	}

	[Theory]
	[InlineData(0, 1000)]
	[InlineData(25, 25000)]
	[InlineData(10001, 10000000)]
	public void DownloadLimitConversionStaysInsideSupportedUiRange(
		int megabitsPerSecond,
		int expectedKbps)
	{
		Assert.Equal(
			expectedKbps,
			ServerInstaller.ConvertDownloadLimitToKbps(megabitsPerSecond));
	}

	[Fact]
	public void ImportedServerAuthorizationUsesLoginWithoutReinstalling()
	{
		GameInfo game = GameDatabase.GetGame("Arma 3")!;
		GameServer server = new()
		{
			InstallPath = @"C:\Synix\Games\Arma_3\Test",
			SteamAccountName = "server_account",
			Password = "game-server-password",
			AdminPassword = "game-admin-password",
			SteamAuthenticationRequired = true
		};

		var startInfo = ServerInstaller.CreateSteamAuthenticationStartInfo(
			server,
			game);
		string arguments = string.Join(" ", startInfo.ArgumentList);

		Assert.False(startInfo.CreateNoWindow);
		Assert.False(startInfo.RedirectStandardOutput);
		Assert.False(startInfo.RedirectStandardError);
		Assert.Contains("+login", startInfo.ArgumentList);
		Assert.Contains("server_account", startInfo.ArgumentList);
		Assert.Contains("+quit", startInfo.ArgumentList);
		Assert.DoesNotContain("+app_update", startInfo.ArgumentList);
		Assert.DoesNotContain(server.InstallPath, arguments);
		Assert.DoesNotContain(server.Password, arguments);
		Assert.DoesNotContain(server.AdminPassword, arguments);
	}

	[Fact]
	public void ImportMarksOnlyGamesThatRequireSteamAuthentication()
	{
		GameServer authenticatedServer = new()
		{
			Game = "Arma 3"
		};
		GameServer anonymousServer = new()
		{
			Game = "Palworld",
			SteamAuthenticationRequired = true
		};

		int authenticationCount = Core.MarkImportedSteamAuthenticationRequired(
			[authenticatedServer, anonymousServer]);

		Assert.Equal(1, authenticationCount);
		Assert.True(authenticatedServer.SteamAuthenticationRequired);
		Assert.False(anonymousServer.SteamAuthenticationRequired);
	}
}

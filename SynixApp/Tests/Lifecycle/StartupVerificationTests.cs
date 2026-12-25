// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using System.Diagnostics;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class StartupVerificationTests
{
	private static readonly DateTime Started = new(2026, 12, 12, 17, 24, 26);

	[Fact]
	public async Task WatchdogEndsTheWaitEvenDuringAnOutstandingProbeWithoutStoppingTheProcess()
	{
		string folder = Path.Combine(AppContext.BaseDirectory, "ConsoleFixture");
		using Process process = Process.Start(new ProcessStartInfo(Path.Combine(folder, "bedrock_server.exe"))
		{
			UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
		})!;
		try
		{
			GameServer server = new()
			{
				Game = "Bellwright", ServerName = "Startup check", InstallPath = folder, PID = process.Id,
				RunningProcess = process, Status = "Starting", StartTime = DateTime.Now.AddMinutes(-2),
				Port = 0, QueryPort = 0, LastProbeTime = DateTime.Now, StartupProbe = new TaskCompletionSource<bool>().Task
			};
			Core.Instance.CheckServerStartup(server, GameDatabase.GetGame(server.Game), external: false);
			Assert.Equal("Running", server.Status);
			Assert.Null(server.StartupProbe);
			Assert.False(server.HasAnnouncedOnline);
			Assert.False(process.HasExited);
		}
		finally
		{
			process.StandardInput.Close();
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
		}
	}

	[Fact]
	public void SlowProbeCannotKeepALiveServerStartingBeyondTwoMinutes()
	{
		var late = new TaskCompletionSource<bool>();
		GameServer server = new() { Status = "Starting", StartTime = Started, StartupProbe = late.Task };
		Assert.False(Core.TryFinishStartup(server, Started.AddMinutes(2).AddTicks(-1), alive: true, ready: false));
		Assert.Equal("Starting", server.Status);
		Assert.True(Core.TryFinishStartup(server, Started.AddSeconds(120), alive: true, ready: false));
		Assert.Equal("Running", server.Status);
		Assert.Null(server.StartupProbe);
		late.SetResult(true);
		Assert.False(server.HasAnnouncedOnline);
		Assert.False(Core.TryFinishStartup(server, Started.AddSeconds(121), alive: true, ready: true));
		Assert.False(server.HasAnnouncedOnline);
	}

	[Theory]
	[InlineData(15, true, true, "Running", true)]
	[InlineData(120, true, true, "Running", true)]
	[InlineData(10, false, false, "Stopped", false)]
	[InlineData(120, false, true, "Stopped", false)]
	public void ReadinessAndExitTakeEffectImmediately(int seconds, bool alive, bool ready, string status, bool online)
	{
		GameServer server = new() { Status = "Starting", StartTime = Started };
		Assert.True(Core.TryFinishStartup(server, Started.AddSeconds(seconds), alive, ready));
		Assert.Equal(status, server.Status);
		Assert.Equal(online, server.HasAnnouncedOnline);
	}

	[Fact]
	public void BellwrightUsesConfiguredPortAndWaitsForTheCurrentMatch()
	{
		DirectoryInfo root = Directory.CreateTempSubdirectory("Synix-Bellwright-");
		try
		{
			CheckBellwright(root.FullName);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	private static void CheckBellwright(string root)
	{
		GameInfo game = GameDatabase.GetGame("Bellwright")!;
		GameServer server = new()
		{
			Game = game.Game, Port = 7779, QueryPort = 0, InstallPath = root, StartTime = DateTime.Now
		};
		Assert.True(GameLaunchCommandBuilder.TryBuildArguments(server, game, game.AppID,
			default, out string args, out string error), error);
		Assert.Equal("-port=7779", args);
		string directory = Directory.CreateDirectory(Path.Combine(root, "Bellwright", "Saved", "Logs")).FullName;
		string log = Path.Combine(directory, "Bellwright.log");
		string readyText = game.LaunchBehavior.ReadyLogText;
		File.WriteAllText(log, "LogNet: Name:GameNetDriver SteamSocketsNetDriver_0 started listening on 7779\r\n");
		Assert.False(GameLogDiscovery.ContainsCurrentStartupText(server, readyText));
		File.AppendAllText(log, "LogGameState: Match State Changed from WaitingToStart to InProgress\r\n");
		Assert.True(GameLogDiscovery.ContainsCurrentStartupText(server, readyText));
		File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddMinutes(-10));
		Assert.False(GameLogDiscovery.ContainsCurrentStartupText(server, readyText));
	}
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using System.Diagnostics;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class ProcessRecoveryTests
{
	[Theory]
	[InlineData("missing", false)]
	[InlineData("matching", true)]
	[InlineData("different start time", false)]
	[InlineData("different path", false)]
	public void ScriptRecovery_RequiresTheRecordedLauncherIdentity(string identityKind, bool expected)
	{
		using ProcessFixture fixture = new("cmd.exe");
		GameServer server = new()
		{
			Game = "Minecraft",
			ServerName = "Isolated launcher recovery test",
			InstallPath = Path.Combine(fixture.Root, "minecraft-server"),
			PID = fixture.Process.Id
		};
		if (identityKind != "missing")
		{
			server.ServerProcesses.Add(new ServerProcessIdentity
			{
				ProcessId = fixture.Process.Id,
				ExecutablePath = identityKind == "different path"
					? Path.Combine(fixture.Root, "other", "cmd.exe") : fixture.Executable,
				StartTimeUtc = fixture.Process.StartTime.ToUniversalTime()
					.AddTicks(identityKind == "different start time" ? -1 : 0)
			});
		}
		GameInfo game = Assert.IsType<GameInfo>(GameDatabase.GetGame(server.Game));
		Assert.Equal(expected, ProcessRecovery.IsRecordedProcessValid(server, game));
		Assert.False(fixture.Process.HasExited);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void NativeRecovery_RequiresTheExactInstallationPath(bool correctInstallation)
	{
		using ProcessFixture fixture = new("WindroseServer.exe");
		GameServer server = new()
		{
			Game = "Windrose",
			ServerName = "Isolated native recovery test",
			InstallPath = correctInstallation ? fixture.Root : Path.Combine(fixture.Root, "other"),
			PID = fixture.Process.Id
		};
		GameInfo game = Assert.IsType<GameInfo>(GameDatabase.GetGame(server.Game));
		Assert.Equal(correctInstallation, ProcessRecovery.IsRecordedProcessValid(server, game));
		using Process? recovered = ProcessRecovery.FindInstalledServerProcess(server, game);
		Assert.Equal(correctInstallation ? fixture.Process.Id : (int?)null, recovered?.Id);
		using Process? excluded = ProcessRecovery.FindInstalledServerProcess(server, game, fixture.Process.Id);
		Assert.Null(excluded);
		Assert.False(fixture.Process.HasExited);
	}

	private sealed class ProcessFixture : IDisposable
	{
		internal string Root { get; } = Path.Combine(Path.GetTempPath(), "SynixRecoveryTests", Guid.NewGuid().ToString("N"));
		internal string Executable { get; }
		internal Process Process { get; }

		internal ProcessFixture(string executableName)
		{
			Directory.CreateDirectory(Root);
			Executable = Path.Combine(Root, executableName);
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Executable);
			Process = System.Diagnostics.Process.Start(new ProcessStartInfo
			{
				FileName = Executable,
				Arguments = "/d /c ping 127.0.0.1 -n 120 > nul",
				UseShellExecute = false,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden
			}) ?? throw new InvalidOperationException("Could not start the isolated recovery fixture.");
		}

		public void Dispose()
		{
			try
			{
				if (!Process.HasExited)
				{
					Process.Kill(entireProcessTree: true);
					if (!Process.WaitForExit(5000))
						throw new TimeoutException("The isolated recovery fixture did not exit within five seconds.");
				}
			}
			finally
			{
				Process.Dispose();
			}

			// Windows can briefly keep the copied executable mapped after process exit.
			// Retry only fixture cleanup and propagate the final error if the lock persists.
			for (int attempt = 0; ; attempt++)
			{
				try
				{
					File.Delete(Executable);
					Directory.Delete(Root);
					break;
				}
				catch (Exception error) when (attempt < 10 && error is IOException or UnauthorizedAccessException)
				{
					Thread.Sleep(50 * (attempt + 1));
				}
			}
		}
	}
}

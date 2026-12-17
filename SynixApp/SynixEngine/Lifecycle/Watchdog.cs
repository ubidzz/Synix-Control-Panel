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
using Synix_Control_Panel.SynixApp.ServerHandler;
using System.Diagnostics;

namespace Synix_Control_Panel.SynixEngine
{
	public partial class Core
	{
		private static PerformanceCounter? _cpuCounter = null;
		private long _lastTotalBytes = 0;
		private static System.Net.NetworkInformation.NetworkInterface[]? _activeInterfaces = null;
		private bool _isAlertActive = false;

		private void PerformWatchdogCheck()
		{
			foreach (var server in ServerRegistry.Snapshot())
			{
				using var historyScope = ServerDiagnosticScope.Begin(server);
				var dbEntry = GameDatabase.GetGame(server.Game);
				bool usesExternalLifecycle = dbEntry?.LaunchBehavior.LifecycleTracking ==
					GameLifecycleTrackingMode.ExternalDeployment;

				if (server.Status == StatusManager.GetStatus(ServerState.Starting))
				{
					CheckServerStartup(server, dbEntry, usesExternalLifecycle);
					continue;
				}

				if (server.Status == StatusManager.GetStatus(ServerState.Running))
				{
					if (!usesExternalLifecycle)
					{
						if (!Servers.ReconcileActiveServerProcesses(server))
						{
							_ = ExecuteStartSequence(server, "WATCHDOG");
						}
					}
				}
			}
		}

		internal void CheckServerStartup(GameServer server, GameInfo? game, bool external)
		{
			DateTime now = DateTime.Now;
			DateTime started = server.StartTime ??= now;
			bool expired = StartupLimitReached(started, now);
			if (!expired && !external && !server.PID.HasValue && server.ServerProcesses.Count == 0)
				return; // The launcher has not returned a process yet.

			// Only the heartbeat changes state. A slow probe cannot extend the deadline or 
			// mark a stopped/restarted server online when it eventually completes.
			Task<bool>? probe = server.StartupProbe;
			bool ready = probe?.IsCompletedSuccessfully == true && probe.Result;
			bool alive = (external && (!expired || ready)) || Servers.ReconcileActiveServerProcesses(server);
			if (alive && expired && !ready)
				ready = game?.DefinitionId == "cubic-odyssey"
					? CubicOdysseySession.Current(server)?.LobbyKey != null
					: HasReadyLog(server, game) || HasLocalPortBinding(server);

			if (server.Status != StatusManager.GetStatus(ServerState.Starting) || server.StartTime != started)
				return;

			if (TryFinishStartup(server, now, alive, ready))
			{
				if (!alive)
				{
					CleanupStoppedState(server);
					LogLocalized("Watchdog.Activity.StartupTerminated", arguments: [server.Game]);
					return;
				}
				UpdateGridStatus();
				if (ready)
				{
					RecordSuccessfulProbe(server, duringStartup: true);
					_ = SendDiscordNotification(
						server,
						DiscordNotificationEvent.ServerOnline,
						LocalizationManager.Get("Watchdog.Notification.Online.Title"),
						LocalizationManager.Get("Watchdog.Notification.Online.Body"),
						Color.LimeGreen);
				}
				else
				{
					LogLocalized("ServerSetup.Verification.Unverified", Color.Orange, false,
						$"{server.ServerName} · {LocalizationManager.Get("Status.Running")} · " +
						$"{LocalizationManager.Get("Text.1744B96470B51BF30935")} ({StartupVerificationLimit:mm\\:ss})");
				}
				return;
			}

			if (server.LastProbeTime is DateTime last)
			{
				if (now - last < TimeSpan.FromSeconds(5)) return;
				if (probe is { IsCompleted: false })
				{
					if (now - last < TimeSpan.FromSeconds(45)) return;
					LogLocalized("Watchdog.Activity.ProbeReset", Color.OrangeRed, false, server.ServerName);
				}
			}
			else
			{
				LogLocalized("Watchdog.Activity.ProbeWaiting", Color.Cyan, false, server.ServerName);
			}

			server.LastProbeTime = now;
			server.StartupProbe = Task.Run(() => ProbeStartupAsync(server, started, now));
		}

		internal static bool TryFinishStartup(GameServer server, DateTime now, bool alive, bool ready)
		{
			if (server.Status != StatusManager.GetStatus(ServerState.Starting)) return false;
			if (alive && !ready && !StartupLimitReached(server.StartTime, now)) return false;

			server.StartupProbe = null;
			server.HasAnnouncedOnline = alive && ready;
			server.Status = StatusManager.GetStatus(alive ? ServerState.Running : ServerState.Stopped);
			return true;
		}

		private async Task<bool> ProbeStartupAsync(GameServer server, DateTime started, DateTime attempt)
		{
			bool Active() => server.Status == StatusManager.GetStatus(ServerState.Starting) &&
				server.StartTime == started && server.LastProbeTime == attempt &&
				!StartupLimitReached(started, DateTime.Now);

			try
			{
				if (!Active()) return false;
				// An idle EOS lobby has no reliable TCP or query listener.
				if (GameDatabase.GetGame(server.Game)?.DefinitionId == "cubic-odyssey")
					return CubicOdysseySession.Current(server)?.Probe() == true;
				if (await ProbeAddressAsync(server, "127.0.0.1")) return true;
				if (!Active()) return false;
				string localIp = await GetLocalIP();
				if (!string.IsNullOrEmpty(localIp) && Active() && await ProbeAddressAsync(server, localIp))
					return true;

				if (!Active()) return false;
				string publicIp = await GetPublicIP().WaitAsync(TimeSpan.FromSeconds(3));
				return !string.IsNullOrEmpty(publicIp) && Active() && await ProbeAddressAsync(server, publicIp);
			}
			catch (Exception ex)
			{
				if (Active()) LogLocalized("Watchdog.Activity.Error", arguments: [server.Game, ex.Message]);
				return false;
			}
		}

		private void CheckForDDoS()
		{
			const long ATTACK_THRESHOLD_BYTES = 20971520;

			long currentBps = GetBytesPerSecond();

			if (currentBps > ATTACK_THRESHOLD_BYTES)
			{
				float cpuUsage = GetSystemCpuUsage();

				Process[] steamProcesses = Process.GetProcessesByName("steamcmd");
				bool isSteamActive;
				try
				{
					isSteamActive = steamProcesses.Length > 0;
				}
				finally
				{
					foreach (Process steamProcess in steamProcesses)
						steamProcess.Dispose();
				}

				if (!isSteamActive && cpuUsage > 90 && !_isAlertActive)
				{
					_isAlertActive = true;

					TriggerGlobalDDoSAlert();

					ApplicationLogService.WriteLocalized(
						"Watchdog.Activity.NetworkFlood",
						Color.Maroon,
						false,
						currentBps / 1024 / 1024,
						cpuUsage);
				}
			}
			else
			{
				_isAlertActive = false;
			}
		}

		private void TriggerGlobalDDoSAlert()
		{
			System.Threading.Tasks.Task.Run(() =>
			{
				LocalizedMessageBox.Show(
					LocalizationManager.Get(
						"NetworkGuard.Flood.Body"),
					LocalizationManager.Get(
						"NetworkGuard.Flood.Title"),
					MessageBoxButtons.OK,
					MessageBoxIcon.Stop,
					MessageBoxDefaultButton.Button1,
					MessageBoxOptions.ServiceNotification
				);
			});
		}

		private static bool _isInitializingCpu = false;

		private float GetSystemCpuUsage()
		{
			try
			{
				if (_cpuCounter == null)
				{
					if (!_isInitializingCpu)
					{
						_isInitializingCpu = true;

						Task.Run(() =>
						{
							_cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
							_cpuCounter.NextValue();
						});
					}
					return 0f;
				}

				return _cpuCounter.NextValue();
			}
			catch (Exception exception)
			{
				ApplicationLogService.WriteSuppressedException(exception);
				return 0f;
			}
		}

		private long GetBytesPerSecond()
		{
			try
			{
				if (_activeInterfaces == null)
				{
					_activeInterfaces = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
						.Where(ni => ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
									 ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
						.ToArray();
				}

				long currentTotalBytes = 0;

				foreach (var ni in _activeInterfaces)
				{
					currentTotalBytes += ni.GetIPv4Statistics().BytesReceived;
				}

				if (_lastTotalBytes == 0)
				{
					_lastTotalBytes = currentTotalBytes;
					return 0;
				}

				long bytesPerSecond = currentTotalBytes - _lastTotalBytes;
				_lastTotalBytes = currentTotalBytes;

				return bytesPerSecond;
			}
			catch (Exception exception)
			{
				ApplicationLogService.WriteSuppressedException(exception);
				return 0;
			}
		}
	}
}

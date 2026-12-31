// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixEngine.ModManagement;
using Synix_Control_Panel.SynixApp.Database.GameDefinitions;
using Synix_Control_Panel.SynixApp.FileFolderHandler;
using Synix_Control_Panel.SynixApp.ServerHandler;
using System.Diagnostics;
using System.Text;
using System.Threading.Channels;

namespace Synix_Control_Panel.SynixApp.SteamCMDHandler
{
	public static class ServerInstaller
	{
		private static readonly HttpClient _httpClient = new HttpClient();
		// Synix result for an explicit Steam license denial. SteamCMD also uses
		// exit code 8 for unrelated problems, so the exit code alone isn't enough.
		internal const int MissingSteamLicense = -2;
		internal const int MissingSharedContent = -3;
		internal const int MissingServerProgram = -4;

		// SteamCMD can report a complete server tool while its shared game depot is empty.
		internal static string[] GetMissingSteamInstallFiles(GameServer server, GameInfo game)
		{
			string[] missing = game.RequiresSharedSteamContent ? Core.GetMissingLaunchFiles(server, game) : [];
			var program = new FileInfo(Path.Combine(server.InstallPath, game.ExeName));
			return program.Exists && program.Length > 0 && !BundledServerDownload.IsRetiredLauncher(game, program)
				? missing : [game.ExeName, .. missing];
		}

		internal static int VerifySteamServer(GameServer server, GameInfo game, Action<string> log)
		{
			string[] missing = GetMissingSteamInstallFiles(server, game);
			if (missing.Length > 0)
			{
				int code = game.RequiresSharedSteamContent ? MissingSharedContent : MissingServerProgram;
				log(LocalizationManager.Get("RequiredFiles.Activity.Missing",
					string.Join(", ", missing), GetSteamError(code, game)));
				return code;
			}

			// The Red Orchestra base server supplies UCC. Darkest Hour's runtime
			// identity belongs in System, never in a SteamCMD app_update command.
			if (game.BaseServerAppId != null)
			{
				string marker = ModPathSafety.Resolve(server.InstallPath, @"System\steam_appid.txt");
				string id = game.LaunchBehavior.SteamAppId;
				if (!File.Exists(marker))
				{
					using FileStream created = new(marker, FileMode.CreateNew);
					created.Write(Encoding.ASCII.GetBytes(id));
				}
				else if (File.ReadAllText(marker).Trim() != id)
				{
					ModPathSafety.EnsureNoLinks(marker + ".synix.bak");
					ConfigurationFileWriter.WriteAtomically(marker, Encoding.ASCII.GetBytes(id));
				}
			}
			return 0;
		}

		public static int Install(GameServer server, GameInfo blueprint, Action<string> logCallback, Action<int>? onPidStarted = null)
			=> InstallAsync(server, blueprint, logCallback, onPidStarted).GetAwaiter().GetResult();

		// Start on a worker even on cache hits. Extraction, verification and launching Java
		// may do substantial synchronous work before or between awaits.
		internal static Task<int> InstallAsync(GameServer server, GameInfo blueprint, Action<string> logCallback, Action<int>? onPidStarted = null)
		{
			ArgumentNullException.ThrowIfNull(logCallback);
			// Keep legacy callers of the public installer on the dedicated runtime path.
			if (GameCapabilityResolver.UsesMinecraftLifecycle(blueprint) || GameCapabilityResolver.UsesMinecraftLifecycle(server))
				return MinecraftServerInstaller.InstallAsync(server, logCallback);
			return blueprint.AppID == "0"
				? Task.Run(() => InstallDirectDownloadAsync(server, blueprint, logCallback))
				: Task.Run(() => InstallSteam(server, blueprint, logCallback, onPidStarted));
		}

		private static int InstallSteam(GameServer server, GameInfo blueprint, Action<string> logCallback, Action<int>? onPidStarted)
		{
			ProcessStartInfo startInfo;
			int? downloadThrottleKbps = GetConfiguredDownloadThrottleKbps();
			try
			{
				startInfo = CreateSteamProcessStartInfo(
					server,
					blueprint,
					downloadThrottleKbps);
			}
			catch (InvalidOperationException ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.CriticalDetail", ex.Message));
				return 97;
			}

			if (downloadThrottleKbps.HasValue)
			{
				logCallback?.Invoke(
					LocalizationManager.Get(
						"Installer.Activity.DownloadLimited",
						downloadThrottleKbps.Value / 1000));
			}

			if (blueprint.RequiresSteamLogin)
			{
				return InstallWithSteamAccount(
					server,
					blueprint,
					startInfo,
					logCallback!,
					onPidStarted);
			}

			int hasInternalError = 0;
			string lastLoggedLine = "";
			object lineSync = new();

			using Process process = new()
			{
				StartInfo = startInfo
			};

			Channel<string> logQueue = Channel.CreateBounded<string>(
				new BoundedChannelOptions(4096)
				{
					SingleReader = true,
					SingleWriter = false,
					AllowSynchronousContinuations = false,
					FullMode = BoundedChannelFullMode.DropOldest
				});

			Task dashboardWriter = Task.Run(async () =>
			{
				await foreach (string line in
					logQueue.Reader.ReadAllAsync())
				{
					try
					{
						logCallback?.Invoke(line);
					}
					catch (Exception suppressedException)
					{
						Synix_Control_Panel.SynixEngine.ApplicationLogService.WriteSuppressedException(suppressedException);
					}
				}
			});

			DateTime lastProgressTime = DateTime.MinValue;

			void QueueSteamLine(string text)
			{
				string line = text.Trim();

				if (line.Length == 0)
					return;

				if (line.Contains(
						"ERROR!",
						StringComparison.OrdinalIgnoreCase) ||
					line.Contains(
						"subscription",
						StringComparison.OrdinalIgnoreCase) ||
					line.Contains(
						"AppID not found",
						StringComparison.OrdinalIgnoreCase) ||
					line.Contains(
						"FAILED",
						StringComparison.OrdinalIgnoreCase))
				{
					Interlocked.Exchange(ref hasInternalError, 1);
				}

				bool isProgressLine =
					line.Contains(
						"progress:",
						StringComparison.OrdinalIgnoreCase) ||
					line.Contains(
						"downloading",
						StringComparison.OrdinalIgnoreCase);

				lock (lineSync)
				{
					if (isProgressLine)
					{
						DateTime now = DateTime.UtcNow;

						if ((now - lastProgressTime).TotalMilliseconds < 250)
							return;

						lastProgressTime = now;
					}

					if (line.Equals(
							lastLoggedLine,
							StringComparison.Ordinal))
					{
						return;
					}

					lastLoggedLine = line;
				}

				logQueue.Writer.TryWrite(line);
			}

			void SetMainWindowTitle(string title)
			{
				ApplicationUiService.SetMainWindowTitle(title);
			}

			CancellationTokenSource heartbeatCts =
				new CancellationTokenSource();

			Stopwatch installTimer = new Stopwatch();
			Task heartbeatTask = Task.CompletedTask;
			int resultCode = -1;

			try
			{
				process.Start();
				onPidStarted?.Invoke(process.Id);

				installTimer.Start();

				heartbeatTask = Task.Run(async () =>
				{
					try
					{
						while (true)
						{
							await Task.Delay(
								1000,
								heartbeatCts.Token).ConfigureAwait(false);

							TimeSpan elapsed = installTimer.Elapsed;

							SetMainWindowTitle(
								LocalizationManager.Get(
									"Installer.Window.Working",
									elapsed.Minutes,
									elapsed.Seconds));
						}
					}
					catch (OperationCanceledException)
						when (heartbeatCts.IsCancellationRequested)
					{

					}
				});

				Task outputReader = PumpStreamAsync(
					process.StandardOutput,
					QueueSteamLine);

				Task errorReader = PumpStreamAsync(
					process.StandardError,
					QueueSteamLine);

				process.WaitForExit();

				Task.WhenAll(outputReader, errorReader)
					.GetAwaiter()
					.GetResult();

				resultCode =
					Volatile.Read(ref hasInternalError) == 1
						? 99
						: process.ExitCode;
				if (resultCode == 0)
					resultCode = VerifySteamServer(server, blueprint, logCallback!);
			}
			catch (Exception ex)
			{
				logQueue.Writer.TryWrite(
					LocalizationManager.Get("Installer.Activity.LauncherError", ex.Message));

				resultCode = -1;
			}
			finally
			{

				heartbeatCts.Cancel();

				try
				{
					heartbeatTask.GetAwaiter().GetResult();
				}
				catch (OperationCanceledException suppressedException)
				{
					Synix_Control_Panel.SynixEngine.ApplicationLogService.WriteSuppressedException(suppressedException);
				}
				catch (Exception ex)
				{
					logQueue.Writer.TryWrite(
						LocalizationManager.Get("Installer.Activity.HeartbeatError", ex.Message));
				}

				installTimer.Stop();
				heartbeatCts.Dispose();

				logQueue.Writer.TryComplete();

				try
				{
					dashboardWriter.GetAwaiter().GetResult();
				}
				catch (Exception suppressedException)
				{
					Synix_Control_Panel.SynixEngine.ApplicationLogService.WriteSuppressedException(suppressedException);
				}

				SetMainWindowTitle(LocalizationManager.Get("App.Title"));
				Core.Instance.UpdateGridStatus();
			}

			return resultCode;
		}

		internal static ProcessStartInfo CreateSteamProcessStartInfo(
			GameServer server,
			GameInfo blueprint)
		{
			return CreateSteamProcessStartInfo(
				server,
				blueprint,
				GetConfiguredDownloadThrottleKbps());
		}

		internal static ProcessStartInfo CreateSteamProcessStartInfo(
			GameServer server,
			GameInfo blueprint,
			int? downloadThrottleKbps)
		{
			ArgumentNullException.ThrowIfNull(server);
			ArgumentNullException.ThrowIfNull(blueprint);
			TrustedGameDefinitionCatalog.ValidateSteamBranch(blueprint.SteamBranch, blueprint.Game);
			if (blueprint.DefinitionId == "terraria" || blueprint.AppID is "105600" or "105610" or "1247090")
				throw new InvalidOperationException(LocalizationManager.Get("Validator.GameFilesMissing"));
			if (BundledServerDownload.For(blueprint) is { } bundled && !bundled.Matches(blueprint, blueprint.RequiredArgs))
				throw new InvalidOperationException(bundled.InvalidLaunchMessage(blueprint));

			if (blueprint.RequiresSteamLogin &&
				string.IsNullOrWhiteSpace(server.SteamAccountName))
			{
				throw new InvalidOperationException(
					LocalizationManager.Get("Installer.Error.SteamAccountRequiredForInstall", blueprint.Game));
			}

			bool authenticated = blueprint.RequiresSteamLogin;
			ProcessStartInfo startInfo = new()
			{
				FileName = Core.SteamCmdExe,
				WorkingDirectory = Core.SteamCmdPath,
				UseShellExecute = false,
				RedirectStandardOutput = !authenticated,
				RedirectStandardError = !authenticated,
				CreateNoWindow = !authenticated,
				WindowStyle = authenticated
					? ProcessWindowStyle.Normal
					: ProcessWindowStyle.Hidden
			};

			startInfo.ArgumentList.Add("+force_install_dir");
			startInfo.ArgumentList.Add(server.InstallPath);
			startInfo.ArgumentList.Add("+login");
			startInfo.ArgumentList.Add(authenticated
				? server.SteamAccountName.Trim()
				: "anonymous");
			if (downloadThrottleKbps is > 0)
			{
				startInfo.ArgumentList.Add("+set_download_throttle");
				startInfo.ArgumentList.Add(downloadThrottleKbps.Value.ToString());
				startInfo.ArgumentList.Add("false");
			}
			if (!string.IsNullOrWhiteSpace(blueprint.SteamAppConfig))
			{
				startInfo.ArgumentList.Add("+app_set_config");
				startInfo.ArgumentList.Add(blueprint.SteamAppConfig);
			}
			if (blueprint.BaseServerAppId is string baseServer)
			{
				startInfo.ArgumentList.Add("+app_update");
				startInfo.ArgumentList.Add(baseServer);
				startInfo.ArgumentList.Add("validate");
			}
			startInfo.ArgumentList.Add("+app_update");
			startInfo.ArgumentList.Add(blueprint.AppID);
			if (!string.IsNullOrEmpty(blueprint.SteamBranch))
			{
				startInfo.ArgumentList.Add("-beta");
				startInfo.ArgumentList.Add(blueprint.SteamBranch);
			}
			startInfo.ArgumentList.Add("validate");
			startInfo.ArgumentList.Add("+quit");

			return startInfo;
		}

		internal static int ConvertDownloadLimitToKbps(int megabitsPerSecond)
		{
			return Math.Clamp(megabitsPerSecond, 1, 10000) * 1000;
		}

		private static int? GetConfiguredDownloadThrottleKbps()
		{
			if (!Properties.Settings.Default.LimitSteamCmdDownloadSpeed)
			{
				return null;
			}

			return ConvertDownloadLimitToKbps(
				Properties.Settings.Default.SteamCmdDownloadLimitMbps);
		}

		internal static ProcessStartInfo CreateSteamAuthenticationStartInfo(
			GameServer server,
			GameInfo blueprint)
		{
			ArgumentNullException.ThrowIfNull(server);
			ArgumentNullException.ThrowIfNull(blueprint);

			if (!blueprint.RequiresSteamLogin)
			{
				throw new InvalidOperationException(
					LocalizationManager.Get("Installer.Error.AuthorizationNotRequired", blueprint.Game));
			}

			if (string.IsNullOrWhiteSpace(server.SteamAccountName))
			{
				throw new InvalidOperationException(
					LocalizationManager.Get("Installer.Error.SteamAccountRequiredForAuthorization", blueprint.Game));
			}

			ProcessStartInfo startInfo = new()
			{
				FileName = Core.SteamCmdExe,
				WorkingDirectory = Core.SteamCmdPath,
				UseShellExecute = false,
				RedirectStandardOutput = false,
				RedirectStandardError = false,
				CreateNoWindow = false,
				WindowStyle = ProcessWindowStyle.Normal
			};

			startInfo.ArgumentList.Add("+login");
			startInfo.ArgumentList.Add(server.SteamAccountName.Trim());
			startInfo.ArgumentList.Add("+quit");

			return startInfo;
		}

		public static int AuthenticateSteamAccount(
			GameServer server,
			GameInfo blueprint,
			Action<string> logCallback,
			Action<int>? onPidStarted = null)
		{
			ProcessStartInfo startInfo;
			try
			{
				startInfo = CreateSteamAuthenticationStartInfo(server, blueprint);
			}
			catch (InvalidOperationException ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.CriticalDetail", ex.Message));
				return 97;
			}

			string consoleLogPath = Path.Combine(
				Core.SteamCmdPath,
				"logs",
				"console_log.txt");
			long consoleLogStart = GetFileLength(consoleLogPath);
			Stopwatch authenticationTimer = Stopwatch.StartNew();

			using Process process = new()
			{
				StartInfo = startInfo
			};

			try
			{
				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.CheckingAuthorization", blueprint.Game));
				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.AuthorizationInstructions"));

				process.Start();
				onPidStarted?.Invoke(process.Id);

				while (!process.WaitForExit(1000))
				{
					TimeSpan elapsed = authenticationTimer.Elapsed;
					SetMainWindowTitle(
						LocalizationManager.Get(
							"Installer.Window.Authorization",
							elapsed.Minutes,
							elapsed.Seconds));
				}

				string newConsoleLog = ReadFileSince(
					consoleLogPath,
					consoleLogStart);

				if (ContainsSteamFailure(newConsoleLog) || process.ExitCode != 0)
				{
					logCallback?.Invoke(
						LocalizationManager.Get("Installer.Activity.AuthorizationFailed"));
					return 96;
				}

				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.AuthorizationReady", blueprint.Game));
				return 0;
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.AuthorizationError", ex.Message));
				return 96;
			}
			finally
			{
				authenticationTimer.Stop();
				SetMainWindowTitle(LocalizationManager.Get("App.Title"));
				Core.Instance.UpdateGridStatus();
			}
		}

		private static int InstallWithSteamAccount(
			GameServer server,
			GameInfo blueprint,
			ProcessStartInfo startInfo,
			Action<string> logCallback,
			Action<int>? onPidStarted)
		{
			string consoleLogPath = Path.Combine(
				Core.SteamCmdPath,
				"logs",
				"console_log.txt");
			long consoleLogStart = GetFileLength(consoleLogPath);
			Stopwatch installTimer = Stopwatch.StartNew();

			using Process process = new()
			{
				StartInfo = startInfo
			};

			try
			{
				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.OpeningSteamCmd", blueprint.Game));
				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.LoginInstructions"));

				process.Start();
				onPidStarted?.Invoke(process.Id);

				while (!process.WaitForExit(1000))
				{
					TimeSpan elapsed = installTimer.Elapsed;
					SetMainWindowTitle(
						LocalizationManager.Get(
							"Installer.Window.LoginInstall",
							elapsed.Minutes,
							elapsed.Seconds));
				}

				string newConsoleLog = ReadFileSince(
					consoleLogPath,
					consoleLogStart);

				int? logResult = GetAuthenticatedInstallLogResult(newConsoleLog, blueprint.AppID);
				if (blueprint.BaseServerAppId is string baseServer &&
					GetAuthenticatedInstallLogResult(newConsoleLog, baseServer) is int baseResult &&
					baseResult != 0 && logResult != MissingSteamLicense)
					logResult = baseResult;
				if (logResult == MissingSteamLicense)
					return MissingSteamLicense;

				if (logResult == 98)
				{
					logCallback?.Invoke(
						LocalizationManager.Get("Installer.Activity.AuthenticatedInstallFailed"));
					return 98;
				}

				if (logResult == null && process.ExitCode != 0)
					return process.ExitCode;

				int verified = VerifySteamServer(server, blueprint, logCallback!);
				if (verified != 0)
					return verified;
				logCallback?.Invoke(logResult == 0
					? LocalizationManager.Get("Installer.Activity.AuthenticatedDownloadComplete", blueprint.Game)
					: LocalizationManager.Get("Installer.Activity.ExecutablePresentWithoutCompletion"));
				return 0;
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(
					LocalizationManager.Get("Installer.Activity.LoginInstallerError", ex.Message));
				return -1;
			}
			finally
			{
				installTimer.Stop();
				SetMainWindowTitle(LocalizationManager.Get("App.Title"));
				Core.Instance.UpdateGridStatus();
			}
		}

		private static long GetFileLength(string filePath)
		{
			try
			{
				return File.Exists(filePath)
					? new FileInfo(filePath).Length
					: 0;
			}
			catch (Exception suppressedException)
			{
				ApplicationLogService.WriteSuppressedException(suppressedException);
				return 0;
			}
		}

		private static string ReadFileSince(string filePath, long offset)
		{
			try
			{
				using FileStream stream = new(
					filePath,
					FileMode.Open,
					FileAccess.Read,
					FileShare.ReadWrite | FileShare.Delete);

				if (offset > 0 && offset <= stream.Length)
					stream.Seek(offset, SeekOrigin.Begin);

				using StreamReader reader = new(stream, Encoding.UTF8, true);
				return reader.ReadToEnd();
			}
			catch (Exception suppressedException)
			{
				ApplicationLogService.WriteSuppressedException(suppressedException);
				return string.Empty;
			}
		}

		internal static int? GetAuthenticatedInstallLogResult(string output, string appId)
		{
			// Only use the current app's result. A shared SteamCMD log may also
			// contain other tools or a previous attempt after log rotation.
			int denied = output.LastIndexOf(
				$"Failed to install app '{appId}' (No subscription)", StringComparison.OrdinalIgnoreCase);
			int installed = output.LastIndexOf(
				$"Success! App '{appId}' fully installed.", StringComparison.OrdinalIgnoreCase);
			if (denied > installed) return MissingSteamLicense;
			if (installed >= 0) return 0;
			return ContainsSteamFailure(output) ? 98 : null;
		}

		private static bool ContainsSteamFailure(string output)
		{
			return output.Contains("ERROR!", StringComparison.OrdinalIgnoreCase) ||
				output.Contains("FAILED", StringComparison.OrdinalIgnoreCase) ||
				output.Contains("No subscription", StringComparison.OrdinalIgnoreCase) ||
				output.Contains("AppID not found", StringComparison.OrdinalIgnoreCase) ||
				output.Contains("Invalid Password", StringComparison.OrdinalIgnoreCase) ||
				output.Contains("Account Logon Denied", StringComparison.OrdinalIgnoreCase) ||
				output.Contains("Login Failure", StringComparison.OrdinalIgnoreCase);
		}

		private static void SetMainWindowTitle(string title)
		{
			ApplicationUiService.SetMainWindowTitle(title);
		}

		private static async Task<int> InstallDirectDownloadAsync(GameServer server, GameInfo blueprint, Action<string> logCallback)
		{
			string downloadUrl = "";
			string fileName = "";
			bool isTerraria = blueprint.DefinitionId == "terraria";
			if (isTerraria)
			{
				try
				{
					if (blueprint.DownloadUrl != TerrariaServerPackage.IndexUrl || blueprint.ExeName != "TerrariaServer.exe")
						throw new InvalidDataException(LocalizationManager.Get("Validator.GameFilesMissing"));
					string index = await TerrariaServerPackage.Client.GetStringAsync(TerrariaServerPackage.IndexUrl);
					downloadUrl = TerrariaServerPackage.ResolveArchive(index);
					fileName = Path.GetFileName(new Uri(downloadUrl).AbsolutePath);
				}
				catch (Exception ex)
				{
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.MetadataResolutionFailed", ex.Message));
					return -1;
				}
			}
			else if (!string.IsNullOrWhiteSpace(blueprint.DownloadUrl))
			{
				downloadUrl = blueprint.DownloadUrl;
				fileName = Path.GetFileName(new Uri(downloadUrl).AbsolutePath);
				if (string.IsNullOrWhiteSpace(fileName)) fileName = "server_files.zip";
			}
			else
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.DownloadUrlMissing", blueprint.Game));
				return 1;
			}

			string fullFilePath = "";
			try
			{
				if (!Directory.Exists(server.InstallPath))
					Directory.CreateDirectory(server.InstallPath);

				fullFilePath = Path.Combine(server.InstallPath, fileName);
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.DownloadStarting", fileName));

				if (isTerraria)
				{
					await using var archive = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew,
						FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
					await ServerPackageDownload.CopyAsync(TerrariaServerPackage.Client, downloadUrl, archive, fileName, logCallback!, TerrariaServerPackage.MaxArchiveSize);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.Extracting", fileName));
					archive.Position = 0;
					TerrariaServerPackage.ExtractWindows(archive, fileName, server.InstallPath);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ExtractionComplete"));
					return 0;
				}
				await using (var output = new FileStream(fullFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
					await ServerPackageDownload.CopyAsync(_httpClient, downloadUrl, output, fileName, logCallback!);
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.DownloadComplete", fullFilePath));
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.DownloadError", ex.Message));
				return -1;
			}

			try
			{
				if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
				{
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.Extracting", fileName));

					System.IO.Compression.ZipFile.ExtractToDirectory(fullFilePath, server.InstallPath, overwriteFiles: true);
					File.Delete(fullFilePath);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ExtractionComplete"));
				}
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ExtractionFailed", ex.Message));
				return -1;
			}

			Core.Instance.UpdateGridStatus();
			return 0;
		}

		private static async Task PumpStreamAsync(StreamReader reader, Action<string> queueLine)
		{
			Stream stream = reader.BaseStream;
			byte[] buffer = new byte[256];
			StringBuilder pending = new();
			bool previousWasCarriageReturn = false;

			while (true)
			{
				int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
				if (bytesRead == 0)
					break;

				string chunk = Encoding.UTF8.GetString(buffer, 0, bytesRead);

				foreach (char character in chunk)
				{
					if (character == '\r')
					{
						FlushPending(pending, queueLine);
						previousWasCarriageReturn = true;
						continue;
					}

					if (character == '\n')
					{
						if (!previousWasCarriageReturn)
							FlushPending(pending, queueLine);

						previousWasCarriageReturn = false;
						continue;
					}

					previousWasCarriageReturn = false;
					pending.Append(character);
				}
			}

			FlushPending(pending, queueLine);
		}

		private static void FlushPending(
			StringBuilder pending,
			Action<string> queueLine)
		{
			if (pending.Length == 0)
				return;

			string line = pending.ToString();
			pending.Clear();
			queueLine(line);
		}

		public static string GetSteamError(int code, GameInfo? game = null)
		{
			return code switch
			{
				0 => LocalizationManager.Get("Installer.SteamError.Success"),
				MissingSteamLicense when game != null => LocalizationManager.Get(
					"Installer.SteamError.NoSubscription", game.Game, game.AppID),
				MissingSharedContent when game != null => Core.GetLaunchFileInstructions(game),
				MissingServerProgram => LocalizationManager.Get("Validator.GameFilesMissing"),
				96 => LocalizationManager.Get("Installer.SteamError.AuthorizationFailed"),
				97 => LocalizationManager.Get("Installer.SteamError.AccountRequired"),
				98 => LocalizationManager.Get("Installer.SteamError.LoginFailed"),
				99 => LocalizationManager.Get("Installer.SteamError.AppFailure"),
				5 => LocalizationManager.Get("Installer.SteamError.InvalidArguments"),
				7 => LocalizationManager.Get("Installer.SteamError.DiskFull"),
				8 => LocalizationManager.Get("Installer.SteamError.NetworkLost"),
				_ => LocalizationManager.Get("Installer.SteamError.Code", code)
			};
		}
	}
}

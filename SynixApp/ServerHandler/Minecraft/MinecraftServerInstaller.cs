// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.FileFolderHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Synix_Control_Panel.SynixApp.ServerHandler
{
	internal static class MinecraftServerInstaller
	{
		private static readonly HttpClient _httpClient = new();

		// Java setup, archive verification and loader processes must stay off the UI thread.
		internal static Task<int> InstallAsync(GameServer server, Action<string> logCallback)
		{
			ArgumentNullException.ThrowIfNull(logCallback);
			if (!GameCapabilityResolver.UsesMinecraftLifecycle(server))
				throw new ArgumentException(nameof(server));
			return Task.Run(() => InstallRuntimeAsync(server, logCallback));
		}

		private static async Task<int> InstallRuntimeAsync(GameServer server, Action<string> logCallback)
		{
			string downloadUrl = "";
			string fileName = "";
			int requiredJava = 8;
			string javaExeCmd = "java";
			string javaExecutable = "java";
			int systemJava = 0;
			string minecraftLoader = MinecraftMetadataService.VanillaLoader;
			string minecraftLoaderVersion = "Official";
			string forgeArtifactVersion = "";
			string neoForgeArtifactVersion = "";
			string expectedDownloadSha1 = "";
			MinecraftRuntimeArtifact? pluginArtifact = null;
			MinecraftMetadataService.MinecraftVersionMetadata? minecraftMetadata = null;
			bool isBedrock = MinecraftControlProfile.IsBedrock(server);

			try
			{
				if (isBedrock)
				{
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.QueryingBedrock"));
					MinecraftMetadataService.BedrockServerMetadata bedrockMetadata =
						await MinecraftMetadataService.GetBedrockServerMetadataAsync();
					server.MinecraftEdition = MinecraftControlProfile.BedrockEdition;
					server.GameVersion = bedrockMetadata.Version;
					server.MinecraftLoader = MinecraftMetadataService.VanillaLoader;
					server.MinecraftLoaderVersion = "Official";
					server.RequiredJavaVersion = 0;
					downloadUrl = bedrockMetadata.DownloadUri.AbsoluteUri;
					fileName = $"bedrock-server-{bedrockMetadata.Version}.zip";
					logCallback?.Invoke(
						LocalizationManager.Get("Installer.Activity.ResolvedBedrock", bedrockMetadata.Version));
				}
				else
				{
					string gameVersion = server.GameVersion;
					string requestedBuild = server.MinecraftLoaderVersion;
					minecraftLoader = MinecraftMetadataService.ValidateLoaderSelection(
						server.MinecraftLoader, gameVersion, requestedBuild);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.QueryingMinecraftJava", minecraftLoader));
					minecraftMetadata = await MinecraftMetadataService.GetVersionMetadataAsync(gameVersion);
					minecraftLoaderVersion = await MinecraftMetadataService.ResolveLoaderVersionAsync(
						minecraftLoader, minecraftMetadata.Version, requestedBuild);
					requiredJava = minecraftMetadata.JavaMajorVersion;

					if (MinecraftPluginRuntime.IsPluginRuntime(minecraftLoader))
					{
						pluginArtifact = await MinecraftPluginRuntime.GetArtifactAsync(minecraftLoader, minecraftMetadata.Version, minecraftLoaderVersion);
						downloadUrl = pluginArtifact.Url.AbsoluteUri;
						fileName = "server.jar";
					}
					else if (minecraftLoader == MinecraftMetadataService.FabricLoader &&
						!MinecraftMetadataService.NeedsFullInstaller(minecraftLoader, minecraftLoaderVersion))
					{
						downloadUrl = (await MinecraftMetadataService.GetFabricServerJarUriAsync(
							minecraftMetadata.Version,
							minecraftLoaderVersion)).AbsoluteUri;
						fileName = "server.jar";
					}
					else if (minecraftLoader == MinecraftMetadataService.ForgeLoader)
					{
						Uri forgeInstallerUri = await MinecraftMetadataService.GetForgeInstallerUriAsync(
							minecraftMetadata.Version,
							minecraftLoaderVersion);
						downloadUrl = forgeInstallerUri.AbsoluteUri;
						forgeArtifactVersion = Uri.UnescapeDataString(
							forgeInstallerUri.Segments[^2].TrimEnd('/'));
						fileName = "forge-installer.jar";
						try
						{
							expectedDownloadSha1 = (await _httpClient.GetStringAsync(downloadUrl + ".sha1"))
								.Trim()
								.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)[0];
						}
						catch (Exception suppressedException)
						{
							ApplicationLogService.WriteSuppressedException(suppressedException);
							logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ForgeChecksumUnavailable"));
						}
					}
					else if (minecraftLoader == MinecraftMetadataService.NeoForgeLoader)
					{
						Uri neoForgeInstallerUri = await MinecraftMetadataService.GetNeoForgeInstallerUriAsync(
							minecraftMetadata.Version,
							minecraftLoaderVersion);
						downloadUrl = neoForgeInstallerUri.AbsoluteUri;
						neoForgeArtifactVersion = Uri.UnescapeDataString(
							neoForgeInstallerUri.Segments[^2].TrimEnd('/'));
						fileName = "neoforge-installer.jar";
						try
						{
							expectedDownloadSha1 = (await _httpClient.GetStringAsync(downloadUrl + ".sha1"))
								.Trim()
								.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)[0];
						}
						catch (Exception suppressedException)
						{
							ApplicationLogService.WriteSuppressedException(suppressedException);
							logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.NeoForgeChecksumUnavailable"));
						}
					}
					else
					{
						downloadUrl = minecraftMetadata.ServerDownloadUrl;
						expectedDownloadSha1 = minecraftMetadata.ServerSha1;
						fileName = "server.jar";
					}
					server.MinecraftEdition = MinecraftControlProfile.JavaEdition;
					server.GameVersion = minecraftMetadata.Version;
					server.RequiredJavaVersion = requiredJava;
					server.MinecraftLoader = minecraftLoader;
					server.MinecraftLoaderVersion = minecraftLoaderVersion;

					logCallback?.Invoke(
						LocalizationManager.Get(
							"Installer.Activity.ResolvedMinecraftJava",
							server.GameVersion,
							minecraftLoader,
							minecraftLoaderVersion,
							requiredJava));
				}
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.MetadataResolutionFailed", ex.Message));
				return -1;
			}

			string fullFilePath = "";
			try
			{
				if (!Directory.Exists(server.InstallPath))
					Directory.CreateDirectory(server.InstallPath);

				fullFilePath = Path.Combine(server.InstallPath, fileName);
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.DownloadStarting", fileName));

				await using (var output = new FileStream(fullFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
					await ServerPackageDownload.CopyAsync(_httpClient, downloadUrl, output, fileName, logCallback!, progressStep: 10);

				if (minecraftMetadata != null &&
					(minecraftLoader == MinecraftMetadataService.VanillaLoader ||
					 MinecraftMetadataService.NeedsFullInstaller(minecraftLoader, minecraftLoaderVersion)) &&
					minecraftMetadata.ServerSize > 0 &&
					new FileInfo(fullFilePath).Length != minecraftMetadata.ServerSize)
				{
					File.Delete(fullFilePath);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.MinecraftSizeMismatch"));
					return -1;
				}

				if (pluginArtifact != null)
				{
					using FileStream artifactStream = File.OpenRead(fullFilePath);
					using IncrementalHash hasher = IncrementalHash.CreateHash(pluginArtifact.Algorithm);
					byte[] hashBuffer = new byte[81920];
					int hashRead;
					while ((hashRead = artifactStream.Read(hashBuffer)) > 0) hasher.AppendData(hashBuffer, 0, hashRead);
					if (!Convert.ToHexString(hasher.GetHashAndReset()).Equals(pluginArtifact.Hash, StringComparison.OrdinalIgnoreCase))
						throw new InvalidDataException(LocalizationManager.Get("Installer.Activity.ChecksumFailed"));
				}

				if (!string.IsNullOrWhiteSpace(expectedDownloadSha1) &&
					!VerifyFileSha1(fullFilePath, expectedDownloadSha1))
				{
					File.Delete(fullFilePath);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ChecksumFailed"));
					return -1;
				}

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

					ExtractBedrockArchive(fullFilePath, server.InstallPath);
					File.Delete(fullFilePath);
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ExtractionComplete"));
				}
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ExtractionFailed", ex.Message));
				return -1;
			}

			try
			{
				if (isBedrock &&
					!File.Exists(Path.Combine(
						server.InstallPath,
						MinecraftControlProfile.BedrockExecutableName)))
				{
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.BedrockExecutableMissing"));
					return -1;
				}

				if (!isBedrock)
				{
					string runtimeFolder = Path.Combine(Core.RuntimesPath, $"Java{requiredJava}");

					string[] existingExecutables = Directory.Exists(runtimeFolder)
						? Directory.GetFiles(runtimeFolder, "java.exe", SearchOption.AllDirectories)
						: Array.Empty<string>();

					if (existingExecutables.Length > 0)
					{
						javaExecutable = existingExecutables[0];
						javaExeCmd = QuoteCommandArgument(javaExecutable);
						logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.UsingCachedJava", requiredJava));
					}
					else
					{
						systemJava = await Core.GetSystemJavaVersionAsync();

						if (systemJava < requiredJava || (requiredJava == 8 && systemJava != 8))
						{
							string javaStatus = systemJava == 0
								? LocalizationManager.Get("Installer.JavaStatus.None")
								: LocalizationManager.Get("Installer.JavaStatus.Version", systemJava);

							System.Windows.Forms.DialogResult result = System.Windows.Forms.DialogResult.No;

							if (ApplicationUiService.IsAvailable)
							{
								result = ApplicationUiService.Invoke(() =>
									LocalizedMessageBox.Show(
										ApplicationUiService.DialogOwner,
										LocalizationManager.Get(
											"Installer.JavaMismatch.Body",
											requiredJava,
											javaStatus),
										LocalizationManager.Get(
											"Installer.JavaMismatch.Title"),
										System.Windows.Forms.MessageBoxButtons.YesNo,
										System.Windows.Forms.MessageBoxIcon.Question));
							}

							if (result == System.Windows.Forms.DialogResult.Yes)
							{
								logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.DownloadingJava", requiredJava));

								string jreUrl = $"https://api.adoptium.net/v3/binary/latest/{requiredJava}/ga/windows/x64/jre/hotspot/normal/eclipse?project=jdk";
								string zipPath = Path.Combine(Core.RuntimesPath, $"java{requiredJava}_temp.zip");
								Directory.CreateDirectory(runtimeFolder);

								using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, jreUrl))
								{
									req.Version = new Version(1, 1);
									using (HttpResponseMessage resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead))
									{
										resp.EnsureSuccessStatusCode();
										using (Stream cStream = await resp.Content.ReadAsStreamAsync())
										using (FileStream fStream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
										{
											await cStream.CopyToAsync(fStream);
										}
									}
								}

								logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ExtractingJava"));
								System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, runtimeFolder, overwriteFiles: true);
								File.Delete(zipPath);

								string[] newlyExtracted = Directory.GetFiles(runtimeFolder, "java.exe", SearchOption.AllDirectories);
								if (newlyExtracted.Length > 0)
								{
									javaExecutable = newlyExtracted[0];
									javaExeCmd = QuoteCommandArgument(javaExecutable);
									logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.JavaInstalled"));
								}
							}
							else
							{
								logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.JavaSkipped"));
							}
						}
					}

					if (MinecraftMetadataService.NeedsFullInstaller(minecraftLoader, minecraftLoaderVersion))
					{
						await MinecraftLoaderInstaller.InstallAsync(server.InstallPath, javaExecutable,
							server.GameVersion, minecraftLoader, minecraftLoaderVersion);
					}
					else if (minecraftLoader == MinecraftMetadataService.ForgeLoader)
					{
						if (systemJava < requiredJava && javaExecutable.Equals("java", StringComparison.OrdinalIgnoreCase))
						{
							logCallback?.Invoke(
								LocalizationManager.Get("Installer.Activity.ForgeJavaRequired", requiredJava));
							return -1;
						}

						int forgeResult = await InstallForgeServerAsync(
							server,
							javaExecutable,
							fullFilePath,
							forgeArtifactVersion,
							logCallback!);
						if (forgeResult != 0)
							return forgeResult;
					}
					else if (minecraftLoader == MinecraftMetadataService.NeoForgeLoader)
					{
						if (systemJava < requiredJava && javaExecutable.Equals("java", StringComparison.OrdinalIgnoreCase))
						{
							logCallback?.Invoke(
								LocalizationManager.Get("Installer.Activity.NeoForgeJavaRequired", requiredJava));
							return -1;
						}

						int neoForgeResult = await InstallNeoForgeServerAsync(
							server,
							javaExecutable,
							fullFilePath,
							neoForgeArtifactVersion,
							logCallback!);
						if (neoForgeResult != 0)
							return neoForgeResult;
					}

					if (MinecraftPluginRuntime.IsPluginRuntime(minecraftLoader))
					{
						Directory.CreateDirectory(Path.Combine(server.InstallPath, "plugins"));
					}
					else if (minecraftLoader != MinecraftMetadataService.VanillaLoader)
					{
						Directory.CreateDirectory(Path.Combine(server.InstallPath, "mods"));
						logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ModsFolderReady"));
					}

					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.GeneratingLauncher", minecraftLoader));
					string batPath = Path.Combine(server.InstallPath, "Start.bat");

					string launchCommand = minecraftLoader switch
					{
						MinecraftMetadataService.ForgeLoader =>
							BuildForgeLaunchCommand(server, javaExeCmd, forgeArtifactVersion),
						MinecraftMetadataService.NeoForgeLoader =>
							BuildNeoForgeLaunchCommand(server, javaExeCmd, neoForgeArtifactVersion),
						_ => $"{javaExeCmd} %*"
					};
					File.WriteAllText(
						batPath,
						$"@echo off\r\n{launchCommand}\r\nexit /b %errorlevel%\r\n");
				}
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.PostInstallFailed", ex.Message));
				return -1;
			}

			MinecraftRuntimeUpdater.WriteInstalled(server);
			return 0;
		}

		private static void ExtractBedrockArchive(string archivePath, string installPath)
		{
			Dictionary<string, byte[]> protectedFiles = new(StringComparer.OrdinalIgnoreCase);
			foreach (string relativePath in new[]
			{
				"server.properties",
				"allowlist.json",
				"permissions.json"
			})
			{
				string fullPath = Path.Combine(installPath, relativePath);
				if (File.Exists(fullPath))
					protectedFiles[relativePath] = File.ReadAllBytes(fullPath);
			}

			System.IO.Compression.ZipFile.ExtractToDirectory(
				archivePath,
				installPath,
				overwriteFiles: true);
			foreach ((string relativePath, byte[] content) in protectedFiles)
				File.WriteAllBytes(Path.Combine(installPath, relativePath), content);
		}

		private static async Task<int> InstallForgeServerAsync(
			GameServer server,
			string javaExecutable,
			string installerPath,
			string forgeArtifactVersion,
			Action<string> logCallback)
		{
			if (!File.Exists(installerPath))
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ForgeInstallerMissing"));
				return -1;
			}

			logCallback?.Invoke(
				LocalizationManager.Get("Installer.Activity.InstallingForge", server.MinecraftLoaderVersion, server.GameVersion));
			ProcessStartInfo startInfo = new()
			{
				FileName = javaExecutable,
				WorkingDirectory = server.InstallPath,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			startInfo.ArgumentList.Add("-jar");
			startInfo.ArgumentList.Add(installerPath);
			startInfo.ArgumentList.Add("--installServer");

			try
			{
				using Process installer = new() { StartInfo = startInfo };
				if (!installer.Start())
					throw new InvalidOperationException(LocalizationManager.Get("Installer.Error.ForgeStart"));

				await WaitForLoaderInstallerAsync(installer, "FORGE", "Installer.Error.ForgeTimeout", logCallback);

				if (installer.ExitCode != 0)
				{
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ForgeExitCode", installer.ExitCode));
					return installer.ExitCode;
				}

				_ = BuildForgeLaunchCommand(server, QuoteCommandArgument(javaExecutable), forgeArtifactVersion);
				try { File.Delete(installerPath); } catch (Exception suppressedException) { Synix_Control_Panel.SynixEngine.ApplicationLogService.WriteSuppressedException(suppressedException); }
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ForgeInstalled"));
				return 0;
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.ForgeFailed", ex.Message));
				return -1;
			}
		}

		private static async Task<int> InstallNeoForgeServerAsync(
			GameServer server,
			string javaExecutable,
			string installerPath,
			string neoForgeArtifactVersion,
			Action<string> logCallback)
		{
			if (!File.Exists(installerPath))
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.NeoForgeInstallerMissing"));
				return -1;
			}

			logCallback?.Invoke(
				LocalizationManager.Get("Installer.Activity.InstallingNeoForge", server.MinecraftLoaderVersion, server.GameVersion));
			ProcessStartInfo startInfo = new()
			{
				FileName = javaExecutable,
				WorkingDirectory = server.InstallPath,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			startInfo.ArgumentList.Add("-jar");
			startInfo.ArgumentList.Add(installerPath);
			startInfo.ArgumentList.Add("--installServer");

			try
			{
				using Process installer = new() { StartInfo = startInfo };
				if (!installer.Start())
					throw new InvalidOperationException(LocalizationManager.Get("Installer.Error.NeoForgeStart"));

				await WaitForLoaderInstallerAsync(installer, "NEOFORGE", "Installer.Error.NeoForgeTimeout", logCallback);
				if (installer.ExitCode != 0)
				{
					logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.NeoForgeExitCode", installer.ExitCode));
					return installer.ExitCode;
				}

				_ = BuildNeoForgeLaunchCommand(
					server,
					QuoteCommandArgument(javaExecutable),
					neoForgeArtifactVersion);
				try { File.Delete(installerPath); } catch (Exception suppressedException) { Synix_Control_Panel.SynixEngine.ApplicationLogService.WriteSuppressedException(suppressedException); }
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.NeoForgeInstalled"));
				return 0;
			}
			catch (Exception ex)
			{
				logCallback?.Invoke(LocalizationManager.Get("Installer.Activity.NeoForgeFailed", ex.Message));
				return -1;
			}
		}

		private static string BuildNeoForgeLaunchCommand(
			GameServer server,
			string javaExeCmd,
			string neoForgeArtifactVersion)
		{
			string argsPath = Path.Combine(
				server.InstallPath,
				"libraries",
				"net",
				"neoforged",
				server.GameVersion == "1.20.1" ? "forge" : "neoforge",
				neoForgeArtifactVersion,
				"win_args.txt");
			if (!File.Exists(argsPath))
			{
				throw new FileNotFoundException(
					LocalizationManager.Get("Installer.Error.NeoForgeArgumentsMissing"),
					argsPath);
			}

			string relativeArgsPath = Path.GetRelativePath(server.InstallPath, argsPath);
			return $"{javaExeCmd} %* @\"{relativeArgsPath}\" nogui";
		}

		private static string BuildForgeLaunchCommand(
			GameServer server,
			string javaExeCmd,
			string forgeArtifactVersion)
		{
			string modernArgsPath = Path.Combine(
				server.InstallPath,
				"libraries",
				"net",
				"minecraftforge",
				"forge",
				forgeArtifactVersion,
				"win_args.txt");

			if (File.Exists(modernArgsPath))
			{
				string relativeArgsPath = Path.GetRelativePath(server.InstallPath, modernArgsPath);
				return $"{javaExeCmd} %* @\"{relativeArgsPath}\" nogui";
			}

			string? legacyJar = Directory
				.EnumerateFiles(server.InstallPath, "forge-*.jar", SearchOption.TopDirectoryOnly)
				.Where(path => !path.EndsWith("-installer.jar", StringComparison.OrdinalIgnoreCase))
				.OrderByDescending(path => Path.GetFileName(path).Contains(
					forgeArtifactVersion,
					StringComparison.OrdinalIgnoreCase))
				.FirstOrDefault();

			if (legacyJar != null)
				return $"{javaExeCmd} %* -jar {QuoteCommandArgument(Path.GetFileName(legacyJar))} nogui";

			throw new InvalidOperationException(
				LocalizationManager.Get("Installer.Error.ForgeLauncherMissing"));
		}

		private static async Task WaitForLoaderInstallerAsync(Process installer, string source,
			string timeoutKey, Action<string>? logCallback)
		{
			using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(10));
			void WriteBatch(string batch) => FileHandler.QueueLog("Synix_Log", batch);
			var output = ReadLoaderLogAsync(installer.StandardOutput, source, WriteBatch, timeout.Token);
			var errors = ReadLoaderLogAsync(installer.StandardError, source, WriteBatch, timeout.Token);
			try
			{
				await Task.WhenAll(installer.WaitForExitAsync(timeout.Token), output, errors).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				try { if (!installer.HasExited) installer.Kill(entireProcessTree: true); }
				catch (Exception ex) { ApplicationLogService.WriteSuppressedException(ex); }
				throw new TimeoutException(LocalizationManager.Get(timeoutKey));
			}
			if (installer.ExitCode == 0) return;
			foreach (string tail in new[] { await output, await errors })
				if (tail.Length > 0) logCallback?.Invoke(tail);
		}

		// Forge can write thousands of processor lines in a second. Keep the transcript in
		// the redacted file log and give the dashboard only a bounded tail on failure.
		internal static async Task<string> ReadLoaderLogAsync(TextReader reader, string source,
			Action<string> writeBatch, CancellationToken token)
		{
			StringBuilder batch = new();
			Queue<string> tail = new();
			while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } raw)
			{
				string line = raw.Trim();
				if (line.Length == 0) continue;
				if (batch.Length > 0) batch.AppendLine();
				batch.Append($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] ").Append(line);
				if (batch.Length >= 16 * 1024)
				{
					writeBatch(batch.ToString());
					batch.Clear();
				}
				if (tail.Count == 6) tail.Dequeue();
				tail.Enqueue(line);
			}
			if (batch.Length > 0) writeBatch(batch.ToString());
			return string.Join(Environment.NewLine, tail.Select(line =>
			{
				string safe = SecretRedactor.Redact(line);
				return $"[{source}] " + (safe.Length <= 320 ? safe : safe[..320] + "…");
			}));
		}

		private static string QuoteCommandArgument(string value)
		{
			return $"\"{value.Replace("\"", "\"\"")}\"";
		}

		private static bool VerifyFileSha1(string filePath, string expectedSha1)
		{
			using FileStream stream = File.OpenRead(filePath);
			string actualSha1 = Convert.ToHexString(SHA1.HashData(stream));
			return actualSha1.Equals(expectedSha1.Trim(), StringComparison.OrdinalIgnoreCase);
		}

	}
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.FileFolderHandler;
using Synix_Control_Panel.SynixApp.Design;
using static Synix_Control_Panel.SynixEngine.Core;

namespace Synix_Control_Panel.SynixEngine
{
	internal sealed record ExistingServerDetection(
		GameInfo Game,
		string ExecutablePath,
		string MinecraftEdition = "Java")
	{
		internal string DisplayName => GameCapabilityResolver.UsesMinecraftLifecycle(Game)
			? $"Minecraft {MinecraftControlProfile.NormalizeEdition(MinecraftEdition)}"
			: Game.Game;
	}

	internal static class ExistingServerImport
	{
		internal static IReadOnlyList<ExistingServerDetection> Detect(string? folder)
		{
			if (string.IsNullOrWhiteSpace(folder))
				return [];

			string normalizedFolder;
			try
			{
				normalizedFolder = Path.GetFullPath(folder.Trim());
			}
			catch
			{
				return [];
			}

			if (!Directory.Exists(normalizedFolder))
				return [];

			return GameDatabase.GeneralSetupGames
				.Where(game => !string.IsNullOrWhiteSpace(game.ExeName))
				.Select(game => new ExistingServerDetection(
					game, Path.GetFullPath(Path.Combine(normalizedFolder, game.ExeName))))
				.Where(detection => File.Exists(detection.ExecutablePath))
				.Concat(DetectMinecraft(normalizedFolder))
				.OrderBy(detection => detection.Game.CatalogOrder)
				.ThenBy(detection => detection.Game.Game, StringComparer.OrdinalIgnoreCase)
				.ToArray();
		}

		internal static IReadOnlyList<ExistingServerDetection> DetectMinecraft(string folder)
		{
			if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder) ||
				GameDatabase.GetGame("Minecraft") is not { } game) return [];
			var matches = new List<ExistingServerDetection>();
			string java = Path.Combine(folder, game.ExeName);
			string bedrock = Path.Combine(folder, MinecraftControlProfile.BedrockExecutableName);
			if (File.Exists(java)) matches.Add(new(game, java));
			if (File.Exists(bedrock)) matches.Add(new(game, bedrock, MinecraftControlProfile.BedrockEdition));
			return matches;
		}

		internal static string MakeUniqueName(string game)
		{
			string baseName = LocalizationManager.Get(
				"Onboarding.Import.DefaultServerName",
				game);
			string candidate = baseName;
			for (int suffix = 2; ServerRegistry.Servers.Any(server => server.ServerName.Equals(
				candidate,
				StringComparison.OrdinalIgnoreCase)); suffix++)
			{
				candidate = $"{baseName} {suffix}";
			}
			return candidate;
		}

		internal static async Task RegisterAsync(GameServer server)
		{
			ServerRegistry.Servers.Add(server);
			try
			{
				await Core.RefreshServerIconAsync(server);
				if (!FileHandler.SaveServers())
					throw new IOException(LocalizationManager.Get("Onboarding.Import.SaveFailed"));
			}
			catch
			{
				ServerRegistry.Servers.Remove(server);
				throw;
			}

			try { await Core.Instance.RebindProcesses(); }
			catch (Exception ex)
			{
				// The entry was already saved. Process discovery can be retried on the dashboard.
				ApplicationLogService.WriteLocalized("Dashboard.Activity.RebindError", SettingsPalette.Warning, true, ex.Message);
			}
			ApplicationLogService.WriteLocalized("Onboarding.Import.Activity.Registered", SettingsPalette.Success, true, server.ServerName);
		}

		internal static GameServer Create(
			string folder,
			GameInfo game,
			string serverName,
			int gamePort,
			int queryPort,
			IEnumerable<GameServer> existingServers,
			string minecraftEdition = MinecraftControlProfile.JavaEdition)
		{
			ArgumentNullException.ThrowIfNull(game);
			ArgumentNullException.ThrowIfNull(existingServers);

			string normalizedFolder = Path.GetFullPath(
				folder?.Trim() ?? throw new ArgumentNullException(nameof(folder)));
			if (!Directory.Exists(normalizedFolder))
				throw new DirectoryNotFoundException(LocalizationManager.Get(
					"Onboarding.Import.Error.FolderMissing"));

			GameServer editionProbe = new()
			{
				Game = game.Game,
				MinecraftEdition = minecraftEdition
			};
			string executablePath = Path.GetFullPath(Path.Combine(
				normalizedFolder,
				MinecraftControlProfile.ResolveExecutableName(editionProbe, game)));
			if (!File.Exists(executablePath))
			{
				throw new FileNotFoundException(
					LocalizationManager.Get(
						"Onboarding.Import.Error.ProgramMissing",
						game.Game),
					executablePath);
			}

			GameServer[] registeredServers = existingServers.ToArray();
			if (registeredServers.Any(server => PathsEqual(server.InstallPath, normalizedFolder)))
				throw new InvalidOperationException(LocalizationManager.Get(
					"Onboarding.Import.Error.FolderRegistered"));

			string requestedName = string.IsNullOrWhiteSpace(serverName)
				? LocalizationManager.Get(
					"Onboarding.Import.DefaultServerName",
					game.Game)
				: serverName.Trim();
			if (registeredServers.Any(server => server.ServerName.Equals(
				requestedName,
				StringComparison.OrdinalIgnoreCase)))
			{
				throw new InvalidOperationException(LocalizationManager.Get(
					"Onboarding.Import.Error.NameRegistered"));
			}

			bool creativerse = game.DefinitionId == "creativerse";
			if (creativerse)
			{
				if (gamePort is < 1024 or > CreativerseConfiguration.MaxGamePort)
					throw new ArgumentOutOfRangeException(nameof(gamePort));
				queryPort = gamePort + 1;
				GameServer? appOwner = registeredServers.FirstOrDefault(server => Core.HasConfiguredPort(server, gamePort + 2));
				if (appOwner != null)
					throw new InvalidOperationException(LocalizationManager.Get(
						"ServerSetup.Validation.PortBlocked", LocalizationManager.Get("PortRole.App"), gamePort + 2, appOwner.ServerName));
			}
			if (game.Port != 0 || gamePort != 0)
				ValidatePort(gamePort, "gamePort", LocalizationManager.Get("ServerSetup.Port.Game"));
			if (game.QueryPort != 0 || queryPort != 0)
				ValidatePort(queryPort, "queryPort", LocalizationManager.Get("ServerSetup.Port.Query"));
			if (gamePort == queryPort && gamePort > 0 && !GameCapabilityResolver.UsesMinecraftLifecycle(game))
				throw new InvalidOperationException(LocalizationManager.Get(
					"Onboarding.Import.Error.PortsDifferent"));
			GameServer? gamePortOwner = gamePort == 0 ? null : registeredServers.FirstOrDefault(server =>
				Core.HasConfiguredPort(server, gamePort));
			if (gamePortOwner != null)
			{
				throw new InvalidOperationException(
					LocalizationManager.Get(
						"Onboarding.Import.Error.GamePortUsed",
						gamePort,
						gamePortOwner.ServerName));
			}
			GameServer? queryPortOwner = queryPort == 0 ? null : registeredServers.FirstOrDefault(server =>
				Core.HasConfiguredPort(server, queryPort));
			if (queryPortOwner != null)
			{
				throw new InvalidOperationException(
					LocalizationManager.Get(
						"Onboarding.Import.Error.QueryPortUsed",
						queryPort,
						queryPortOwner.ServerName));
			}

			return new GameServer
			{
				DataSchemaVersion = ServerDataMigrator.CurrentVersion,
				Game = game.Game,
				MinecraftEdition = GameCapabilityResolver.UsesMinecraftLifecycle(game)
					? MinecraftControlProfile.NormalizeEdition(minecraftEdition)
					: MinecraftControlProfile.JavaEdition,
				ServerName = requestedName,
				InstallPath = normalizedFolder,
				Port = gamePort,
				QueryPort = queryPort,
				AppPort = creativerse ? gamePort + 2 : game.AppPort,
				WorldSize = game.WorldSize,
				WorldSeed = game.WorldSeed,
				WorldName = game.Maps.FirstOrDefault() ?? "NewWorld",
				GameMode = game.GameModes.FirstOrDefault() ?? "PVE",
				MaxPlayers = 10,
				CrossplayEnabled = false,
				RconPort = FindAvailablePort(
					Math.Clamp(queryPort + 1, 1, 65535),
					registeredServers),
				IsDefaultPath = false,
				IsFirstBoot = false,
				PreserveImportedConfiguration = true,
				Status = StatusManager.GetStatus(ServerState.Stopped)
			};
		}

		internal static int FindAvailablePort(
			int preferredPort,
			IEnumerable<GameServer> existingServers,
			int consecutivePorts = 1)
		{
			HashSet<int> usedPorts = existingServers
				.SelectMany(server => new[]
				{
					server.Port,
					server.QueryPort,
					server.EnableRcon ? server.RconPort : 0,
					server.AppPort ?? 0,
					MinecraftControlProfile.IsJava(server)
						? server.MinecraftManagementPort
						: 0
				})
				.Where(port => port is >= 1 and <= 65535)
				.ToHashSet();

			ArgumentOutOfRangeException.ThrowIfLessThan(consecutivePorts, 1);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(consecutivePorts, 65536 - 1024);
			int minimum = consecutivePorts > 1 ? 1024 : 1;
			int maximum = 65536 - consecutivePorts;
			int start = Math.Clamp(preferredPort, minimum, maximum);
			int port = start;
			do
			{
				int offset = 0;
				while (offset < consecutivePorts && !usedPorts.Contains(port + offset))
					offset++;
				if (offset == consecutivePorts) return port;
				port = port == maximum ? minimum : port + 1;
			} while (port != start);

			throw new InvalidOperationException(LocalizationManager.Get(
				"Onboarding.Import.Error.NoPortAvailable"));
		}

		private static bool PathsEqual(string? first, string second)
		{
			if (string.IsNullOrWhiteSpace(first))
				return false;

			try
			{
				return Path.GetFullPath(first.Trim())
					.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
					.Equals(
						second.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
						StringComparison.OrdinalIgnoreCase);
			}
			catch
			{
				return false;
			}
		}

		private static void ValidatePort(
			int port,
			string parameterName,
			string displayName)
		{
			if (port is < 1 or > 65535)
				throw new ArgumentOutOfRangeException(
					parameterName,
					LocalizationManager.Get(
						"Onboarding.Import.Error.PortRange",
						displayName));
		}
	}
}

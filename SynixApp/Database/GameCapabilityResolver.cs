// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database
{
	public static class GameCapabilityResolver
	{
		private static readonly GameControlCapabilities DefaultCapabilities = new();

		public static GameControlCapabilities Resolve(GameDefinition? game)
		{
			return game?.ControlCapabilities ?? DefaultCapabilities;
		}

		public static GameControlCapabilities Resolve(GameServer? server)
		{
			return server == null
				? DefaultCapabilities
				: Resolve(GameDatabase.GetGame(server.Game));
		}

		public static bool UsesMinecraftLifecycle(GameDefinition? game) =>
			Resolve(game).Lifecycle == GameLifecycleControllerKind.Minecraft;

		public static bool UsesMinecraftLifecycle(GameServer? server) =>
			Resolve(server).Lifecycle == GameLifecycleControllerKind.Minecraft;

		public static bool UsesMinecraftConsole(GameServer? server) =>
			Resolve(server).Console == GameConsoleControllerKind.Minecraft;

		public static bool UsesMinecraftConfiguration(GameServer? server) =>
			Resolve(server).Configuration == GameConfigurationControllerKind.Minecraft;

		public static bool UsesMinecraftConfiguration(GameDefinition? game) =>
			Resolve(game).Configuration == GameConfigurationControllerKind.Minecraft;

		public static bool UsesMinecraftPlayers(GameServer? server) =>
			Resolve(server).Players == GamePlayerControllerKind.Minecraft;
	}
}

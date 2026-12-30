// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

// A previous server type can leave both directories behind. Use the selected runtime.
internal sealed record MinecraftAddOnTarget(string Folder, string[] CatalogLoaders)
{
	internal bool Plugins => Folder == "plugins";

	internal static MinecraftAddOnTarget? For(GameServer server)
	{
		if (!MinecraftControlProfile.IsJava(server)) return null;
		return MinecraftMetadataService.NormalizeLoader(server.MinecraftLoader) switch
		{
			"Fabric" => new("mods", ["fabric"]),
			"Quilt" => new("mods", ["quilt", "fabric"]),
			"Forge" => new("mods", ["forge"]),
			"NeoForge" when server.GameVersion == "1.20.1" => new("mods", ["neoforge", "forge"]),
			"NeoForge" => new("mods", ["neoforge"]),
			"Paper" => new("plugins", ["paper", "spigot", "bukkit"]),
			"Folia" => new("plugins", ["folia"]),
			"Purpur" => new("plugins", ["purpur", "paper", "spigot", "bukkit"]),
			// Profiles imported from existing servers can also use these plugin runtimes.
			"Spigot" => new("plugins", ["spigot", "bukkit"]),
			"Bukkit" => new("plugins", ["bukkit"]),
			"Sponge" => new("plugins", ["sponge"]),
			_ => null
		};
	}

	internal static MinecraftAddOnTarget Require(GameServer server) =>
		For(server) ?? throw MinecraftContentTransactions.Error("LoaderMismatch");
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.IO.Compression;
using System.Text.Json;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

// A manifest pins an exact pair. A plain archive of mods has no authoritative game version.
internal sealed record MinecraftPackTarget(string Game, string Loader, string Build)
{
	public override string ToString() => $"Minecraft {Game}  ·  {Loader} {Build}";

	internal static MinecraftPackTarget Read(string file)
	{
		ModPathSafety.EnsureNoLinks(file);
		if (new FileInfo(file).Length > MinecraftStaging.MaxTotalBytes) throw MinecraftContentTransactions.Error("Size");
		using var zip = ZipFile.OpenRead(file);
		MinecraftStaging.ValidateArchive(zip);
		var index = Index(zip) ?? throw MinecraftContentTransactions.Error("Layout");
		using var document = JsonDocument.Parse(MinecraftStaging.ReadSmall(index));
		return index.Name == "manifest.json" ? CurseForge(document.RootElement)
			: Modrinth(document.RootElement.GetProperty("dependencies"));
	}

	internal static ZipArchiveEntry? Index(ZipArchive zip)
	{
		// Only accept a top-level index, or one inside a single wrapper folder.
		// A mod's own config/manifest.json must never become a pack manifest.
		var roots = zip.Entries.Where(entry => entry.FullName is "modrinth.index.json" or "manifest.json")
			.Take(2).ToArray();
		if (roots.Length > 1) throw MinecraftContentTransactions.Error("Layout");
		if (roots.Length == 1) return roots[0];
		var wrapped = zip.Entries.Where(entry => entry.Name is "modrinth.index.json" or "manifest.json" &&
			entry.FullName.Count(c => c == '/') == 1 &&
			!MinecraftModpacks.IsContentPath(entry.FullName)).Take(2).ToArray();
		if (wrapped.Length > 1) throw MinecraftContentTransactions.Error("Layout");
		return wrapped.SingleOrDefault();
	}

	internal static MinecraftPackTarget Modrinth(JsonElement dependencies)
	{
		var loaders = dependencies.EnumerateObject().Where(dep => dep.Name != "minecraft").ToArray();
		if (loaders.Length > 1) throw MinecraftContentTransactions.Error("PackVersion");
		return Target(dependencies.GetProperty("minecraft").GetString(), loaders.Length == 0 ? "vanilla" : loaders[0].Name,
			loaders.Length == 0 ? "Official" : loaders[0].Value.GetString());
	}

	internal static MinecraftPackTarget CurseForge(JsonElement manifest)
	{
		var minecraft = manifest.GetProperty("minecraft");
		var choices = minecraft.GetProperty("modLoaders").EnumerateArray().ToArray();
		var selected = choices.Length == 1 ? choices : choices.Where(item =>
			item.TryGetProperty("primary", out var primary) && primary.ValueKind == JsonValueKind.True).ToArray();
		if (selected.Length != 1) throw MinecraftContentTransactions.Error("PackVersion");
		var id = selected[0].GetProperty("id").GetString()?.Split('-', 2);
		if (id?.Length != 2) throw MinecraftContentTransactions.Error("PackVersion");
		return Target(minecraft.GetProperty("version").GetString(), id[0], id[1]);
	}

	private static MinecraftPackTarget Target(string? game, string name, string? build)
	{
		string loader = name.ToLowerInvariant() switch
		{
			"fabric" or "fabric-loader" => "Fabric", "quilt" or "quilt-loader" => "Quilt",
			"forge" => "Forge", "neoforge" => "NeoForge", "vanilla" when build == "Official" => "Vanilla",
			_ => throw MinecraftContentTransactions.Error("PackVersion")
		};
		if (game == null || build == null || !MinecraftMetadataService.IsBuildId(game) ||
			(loader != "Vanilla" && !MinecraftMetadataService.IsBuildId(build)))
			throw MinecraftContentTransactions.Error("PackVersion");
		return new(game, loader, build);
	}

	internal void Validate(GameServer server)
	{
		var current = new MinecraftPackTarget(server.GameVersion, server.MinecraftLoader, server.MinecraftLoaderVersion);
		if (Game == current.Game && Loader == current.Loader &&
			(Build == current.Build || Loader == "Vanilla" ||
			 Loader == "Forge" && !Build.Contains('-') && current.Build.StartsWith(Build + "-", StringComparison.Ordinal))) return;
		throw new InvalidDataException(MinecraftContentTransactions.Error("PackVersion").Message + Environment.NewLine +
			$"Server   ·   {current}{Environment.NewLine}Pack      ·   {this}");
	}
}

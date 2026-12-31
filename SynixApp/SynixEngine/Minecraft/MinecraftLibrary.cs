// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.Text.Json;
using static Synix_Control_Panel.SynixEngine.Minecraft.MinecraftContentKind;
using static Synix_Control_Panel.SynixEngine.Minecraft.MinecraftContentTransactions;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

internal sealed record MinecraftLibraryItem(string File, string Id, string Version, string Type, string Status, bool Toggle = false);

internal static class MinecraftLibrary
{
	internal static List<MinecraftLibraryItem> List(GameServer server, MinecraftContentKind kind, string? client,
		CancellationToken token = default)
	{
		if (!MinecraftPacks.Supports(server, kind)) throw Error("LoaderMismatch");
		List<MinecraftLibraryItem> items = [];
		if (kind is AddOn or Modpack)
		{
			var report = MinecraftCompatibility.Scan(server, token: token);
			var byArea = report.Findings.ToLookup(finding => finding.Area);
			HashSet<string> shown = [];
			foreach (var addon in report.AddOns.Where(addon => !addon.Bundled))
			{
				shown.Add(addon.File);
				shown.Add(addon.Id);
				string status = string.Join(" · ", byArea[addon.File].Concat(byArea[addon.Id]).Select(finding => finding.Detail));
				items.Add(new(addon.File, addon.Id, addon.Version, addon.Loader, status.Length == 0 ? "✓" : status, true));
			}
			foreach (var finding in report.Findings.Where(finding => !shown.Contains(finding.Area)))
				items.Add(new(finding.Area, "?", "?", "?", finding.Detail, finding.Area.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)));
			string folder = MinecraftAddOnTarget.Require(server).Folder;
			foreach (var file in Files(server.InstallPath, folder, "*.jar.disabled"))
				items.Add(new(folder + "/" + file, "—", "—", server.MinecraftLoader, "Disabled", true));
		}
		else if (kind == Bedrock)
		{
			foreach (string folder in new[] { "behavior_packs", "resource_packs" })
			{
				string path = ModPathSafety.Resolve(server.InstallPath, $"{MinecraftPacks.World(server)}/world_{folder}.json");
				if (!File.Exists(path)) continue;
				if (new FileInfo(path).Length > 1024 * 1024) throw Error("Size");
				using var list = JsonDocument.Parse(File.ReadAllText(path));
				foreach (var pack in list.RootElement.EnumerateArray())
				{
					token.ThrowIfCancellationRequested();
					if (items.Count >= 5000) throw Error("Size");
					string id = pack.GetProperty("pack_id").GetString() ?? "";
					string version = string.Join(".", pack.GetProperty("version").EnumerateArray());
					string name = Path.GetFileName(path);
					if (Guid.TryParse(id, out var uuid) && version.Split('.') is { Length: 3 } parts &&
						parts.All(part => int.TryParse(part, out int n) && n >= 0))
					{
						string manifest = ModPathSafety.Resolve(server.InstallPath,
							$"{folder}/Synix_{uuid:N}_{string.Join('_', parts)}/manifest.json");
						if (File.Exists(manifest) && new FileInfo(manifest).Length <= 1024 * 1024)
						{
							using var metadata = JsonDocument.Parse(File.ReadAllText(manifest),
								new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
							if (metadata.RootElement.TryGetProperty("header", out var header) &&
								header.TryGetProperty("name", out var title) && title.ValueKind == JsonValueKind.String &&
								title.GetString() is { Length: > 0 and <= 200 } label) name = label;
						}
					}
					items.Add(new(name, id, version, folder, "Registered"));
				}
			}
		}
		else
		{
			if (kind != Data && client == null) return items;
			string folder = kind switch { Shader => "shaderpacks", Resource => "resourcepacks", _ => MinecraftPacks.World(server) + "/datapacks" };
			string root = kind == Data ? server.InstallPath : MinecraftPacks.ClientRoot(client!, server.InstallPath);
			foreach (string file in Files(root, folder, "*.zip"))
				items.Add(new(file, Path.GetFileNameWithoutExtension(file), "—", folder, "Installed"));
		}
		return items;

		static IEnumerable<string> Files(string root, string folder, string pattern)
		{
			string path = ModPathSafety.Resolve(root, folder);
			if (!Directory.Exists(path)) yield break;
			foreach (var file in Directory.EnumerateFiles(path, pattern).Take(5000))
			{
				ModPathSafety.EnsureNoLinks(file);
				yield return Path.GetFileName(file);
			}
		}
	}

	internal static MinecraftFileChange[] ToggleChanges(GameServer server, string file, MinecraftStaging staging)
	{
		ModPackageManager.EnsureStopped(server);
		EnsureReadyToStart(server);
		string folder = MinecraftAddOnTarget.Require(server).Folder;
		if (!file.StartsWith(folder + "/", StringComparison.Ordinal) ||
			file != folder + "/" + Path.GetFileName(file) ||
			!(file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)))
			throw Error("Layout");
		string next = file.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) ? file[..^9] : file + ".disabled";
		string source = ModPathSafety.Resolve(server.InstallPath, file);
		string hash = HashFile(source) ?? throw Error("Changed");
		if (File.Exists(ModPathSafety.Resolve(server.InstallPath, next))) throw Error("Changed");
		if (next.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
		{
			// Review an isolated copy before making a disabled file loadable again.
			using var input = File.OpenRead(source);
			staging.Add(next, input, input.Length);
			source = staging.Files[next];
			if (HashFile(source) != hash) throw Error("Changed");
		}
		return [new(next, source, hash, null), new(file, null, null, hash)];
	}
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

internal sealed record MinecraftDependency(string Id, string Range, bool Incompatible = false, bool Advisory = false);
internal sealed record MinecraftAddOn(string File, string Id, string Version, string Loader,
	bool ClientOnly, IReadOnlyList<MinecraftDependency> Dependencies, bool Bundled = false);
internal sealed record MinecraftFinding(string Area, string Detail, bool DefiniteProblem = false);
internal sealed record MinecraftCompatibilityReport(IReadOnlyList<MinecraftAddOn> AddOns, IReadOnlyList<MinecraftFinding> Findings);

internal sealed record MinecraftPackReview(IReadOnlyDictionary<string, string> Versions, IReadOnlyList<MinecraftFinding> Findings);

internal static class MinecraftCompatibility
{
	private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

	internal static MinecraftCompatibilityReport Scan(GameServer server, IReadOnlyList<MinecraftFileChange>? changes = null, CancellationToken token = default)
	{
		var report = ReadInstalled(server, changes, token);
		return new(report.AddOns, report.Findings.Concat(Evaluate(server, report.AddOns)).ToArray());
	}

	internal static MinecraftPackReview Review(GameServer server, MinecraftPreparedPack pack, CancellationToken token = default)
	{
		var installed = ReadInstalled(server, null, token);
		var incoming = Inspect(server, pack.Changes.Where(file => file.Source != null &&
			file.RelativePath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
			.ToDictionary(file => file.RelativePath, file => file.Source!, StringComparer.OrdinalIgnoreCase), token);
		var changed = pack.Changes.Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (pack.Changes.Count != changed.Count) throw MinecraftContentTransactions.Error("Layout");
		var oldMods = installed.AddOns.Where(addon => !addon.Bundled).ToLookup(addon => addon.Id, StringComparer.OrdinalIgnoreCase);
		var oldFiles = installed.AddOns.Where(addon => !addon.Bundled).ToLookup(addon => addon.File, StringComparer.OrdinalIgnoreCase);
		var newMods = incoming.AddOns.Where(addon => !addon.Bundled).ToLookup(addon => addon.Id, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> comparisons = new(StringComparer.OrdinalIgnoreCase);
		foreach (var file in incoming.AddOns.Where(addon => !addon.Bundled).GroupBy(addon => addon.File))
		{
			List<string> versions = [];
			foreach (var addon in file)
			{
				var previous = oldMods[addon.Id];
				var old = previous.Count() == 1 ? previous.First() : null;
				string version = old != null && old.Version != addon.Version ? $"{old.Version} → {addon.Version}" : addon.Version;
				versions.Add($"{addon.Id}  {version}");
				// A filename change is an upgrade only when both files have one unambiguous identity.
				// Keep multiple-mod JARs and duplicates for explicit review.
				if (old == null || old.Loader != addon.Loader || changed.Contains(old.File) || file.Count() != 1 ||
					newMods[addon.Id].Count() != 1 || oldFiles[old.File].Count() != 1) continue;
				string path = ModPathSafety.Resolve(server.InstallPath, old.File);
				string hash = MinecraftContentTransactions.HashFile(path) ?? throw MinecraftContentTransactions.Error("Changed");
				pack.Changes.Add(new(old.File, null, null, hash));
				changed.Add(old.File);
			}
			comparisons[file.Key] = string.Join(", ", versions);
		}

		var active = installed.AddOns.Where(addon => !changed.Contains(addon.File.Split('!')[0]))
			.Concat(incoming.AddOns).ToArray();
		var findings = installed.Findings.Where(item => !changed.Contains(item.Area)).Concat(incoming.Findings)
			.Concat(Evaluate(server, active)).ToArray();
		return new(comparisons, findings);
	}

	private static MinecraftCompatibilityReport ReadInstalled(GameServer server, IReadOnlyList<MinecraftFileChange>? changes, CancellationToken token)
	{
		Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
		if (MinecraftAddOnTarget.For(server) is { } target)
		{
			string folder = target.Folder;
			string root = ModPathSafety.Resolve(server.InstallPath, folder);
			foreach (string file in Directory.Exists(root) ? Directory.EnumerateFiles(root, "*.jar").Take(5001) : [])
			{
				if (files.Count >= 5000) throw MinecraftContentTransactions.Error("Size");
				ModPathSafety.EnsureNoLinks(file);
				files[folder + "/" + Path.GetFileName(file)] = file;
			}
		}
		foreach (MinecraftFileChange change in changes ?? [])
		{
			if (!change.RelativePath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) continue;
			if (change.Source == null) files.Remove(change.RelativePath);
			else files[change.RelativePath] = change.Source;
		}
		return Inspect(server, files, token);
	}

	private static MinecraftCompatibilityReport Inspect(GameServer server, Dictionary<string, string> files, CancellationToken token)
	{
		List<MinecraftAddOn> addons = [];
		List<MinecraftFinding> findings = [];
		foreach ((string relative, string path) in files)
		{
			token.ThrowIfCancellationRequested();
			bool opened = false;
			try
			{
				ModPathSafety.EnsureNoLinks(path);
				using ZipArchive zip = ZipFile.OpenRead(path);
				opened = true;
				IReadOnlyList<MinecraftAddOn> metadata = ReadJar(zip, relative, MinecraftMetadataService.NormalizeLoader(server.MinecraftLoader), 0, new ReadBudget());
				if (metadata.Any(item => string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 200 || item.Id.Any(char.IsControl) ||
					string.IsNullOrWhiteSpace(item.Version) || item.Version.Length > 200 || item.Dependencies.Count > 5000 ||
					item.Dependencies.Any(dependency => string.IsNullOrWhiteSpace(dependency.Id) || dependency.Id.Length > 200 || dependency.Range.Length > 4096)))
					throw MinecraftContentTransactions.Error("Layout");
				addons.AddRange(metadata);
			}
			catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException or RegexMatchTimeoutException)
			{
				findings.Add(new(relative, Text("MetadataUnknown"), !opened));
			}
		}
		return new(addons, findings);
	}

	internal static IReadOnlyList<MinecraftFinding> Evaluate(GameServer server, IReadOnlyList<MinecraftAddOn> addons)
	{
		List<MinecraftFinding> findings = [];
		var target = MinecraftAddOnTarget.For(server);
		string loaderId = MinecraftMetadataService.NormalizeLoader(server.MinecraftLoader) switch
		{
			"Fabric" => "fabricloader", "Quilt" => "quilt_loader", _ => server.MinecraftLoader.ToLowerInvariant()
		};
		Dictionary<string, string> versions = new(StringComparer.OrdinalIgnoreCase)
		{
			["minecraft"] = server.GameVersion, ["java"] = server.RequiredJavaVersion > 0 ? server.RequiredJavaVersion.ToString() : "?",
			[loaderId] = server.MinecraftLoaderVersion
		};
		bool legacyNeo = loaderId == "neoforge" && server.GameVersion == "1.20.1";
		if (legacyNeo) versions["forge"] = server.MinecraftLoaderVersion;
		if (loaderId == "quilt_loader") versions["fabricloader"] = "?";
		foreach (var addon in addons.OrderBy(item => item.Bundled))
			versions.TryAdd(addon.Id, addon.Version);
		foreach (var duplicates in addons.Where(item => !item.Bundled)
			.GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
			findings.Add(new(duplicates.Key, Text("Duplicate") + " " + string.Join(", ", duplicates.Select(item => item.File)), true));
		foreach (MinecraftAddOn addon in addons)
		{
			if (addon.ClientOnly) findings.Add(new(addon.File, Text("ClientOnly"), true));
			bool loaderMatches = addon.Loader == "Plugin" ? target?.CatalogLoaders.Contains("bukkit") == true :
				addon.Loader == "Paper" ? target?.CatalogLoaders.Contains("paper") == true :
				addon.Loader.Equals(server.MinecraftLoader, StringComparison.OrdinalIgnoreCase) ||
				addon.Loader == "Fabric" && loaderId == "quilt_loader" || addon.Loader == "Forge" && legacyNeo;
			if (!loaderMatches) findings.Add(new(addon.File, Text("WrongLoader") + $" ({addon.Loader} → {server.MinecraftLoader})", true));
			foreach (MinecraftDependency dependency in addon.Dependencies)
			{
				if (!versions.TryGetValue(dependency.Id, out string? version))
				{
					if (!dependency.Incompatible)
						findings.Add(new(addon.File, Text("DependencyMissing", dependency.Id) + " " + dependency.Range));
					continue;
				}
				bool? matches = MatchesVersion(version, dependency.Range);
				if (dependency.Incompatible) matches = !matches;
				if (matches == true) continue;
				bool definite = matches == false && !dependency.Advisory;
				string range = dependency.Incompatible ? $"! ({dependency.Range})" : dependency.Range;
				findings.Add(new(addon.File, Text(definite ? "DependencyVersion" : "DependencyReview",
					dependency.Id, range, version), definite));
			}
		}
		return findings;
	}

	internal static bool HasMetadata(ZipArchive zip) =>
		zip.GetEntry("fabric.mod.json") != null || zip.GetEntry("quilt.mod.json") != null ||
		zip.GetEntry("META-INF/neoforge.mods.toml") != null || zip.GetEntry("META-INF/mods.toml") != null ||
		zip.GetEntry("mcmod.info") != null || zip.GetEntry("plugin.yml") != null || zip.GetEntry("paper-plugin.yml") != null ||
		zip.GetEntry("META-INF/sponge_plugins.json") != null || HasLegacyCorePlugin(zip);

	private static bool HasLegacyCorePlugin(ZipArchive zip) =>
		zip.GetEntry("META-INF/MANIFEST.MF") is { Length: <= 65536 } manifest &&
		Regex.IsMatch(MinecraftStaging.ReadSmall(manifest), @"(?im)^FMLCorePlugin:\s*\S+", RegexOptions.None, RegexTimeout);

	private static string ReadRange(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.Array => string.Join(" || ", value.EnumerateArray().Select(part =>
			part.ValueKind == JsonValueKind.String ? part.GetString() : "?")),
		JsonValueKind.String => value.GetString() ?? "?",
		_ => "?"
	};

	private static void ReadChildren(ZipArchive zip, string file, string loader, int depth, ReadBudget budget,
		List<MinecraftAddOn> result, JsonElement jars, string pathKey)
	{
		if (jars.GetArrayLength() > 256) throw MinecraftContentTransactions.Error("Size");
		foreach (JsonElement jar in jars.EnumerateArray())
		{
			string nestedName = (jar.ValueKind == JsonValueKind.String ? jar : jar.GetProperty(pathKey)).GetString() ?? "";
			if (!ModPathSafety.IsSafeRelativePath(nestedName)) throw MinecraftContentTransactions.Error("Layout");
			ZipArchiveEntry? nested = zip.GetEntry(nestedName);
			if (nested == null || nested.Length > 32 * 1024 * 1024) continue;
			if ((budget.Bytes += nested.Length) > 128 * 1024 * 1024) throw MinecraftContentTransactions.Error("Size");
			using Stream input = nested.Open();
			using MemoryStream memory = new();
			ModPackageFiles.CopyExactBounded(input, memory, nested.Length);
			memory.Position = 0;
			using ZipArchive child = new(memory, ZipArchiveMode.Read);
			if (!HasMetadata(child)) continue;
			var contents = ReadJar(child, file + "!" + nestedName, loader, depth + 1, budget);
			// Universal libraries such as Fabric API bundle optional client modules. The
			// dedicated loader skips their entire subtree, including provided aliases.
			if (contents.Count > 0 && !contents[0].ClientOnly) result.AddRange(contents);
		}
	}

	private sealed class ReadBudget { internal long Bytes; internal int Count; }

	private static IReadOnlyList<MinecraftAddOn> ReadJar(ZipArchive zip, string file, string selectedLoader, int depth, ReadBudget budget)
	{
		if (zip.Entries.Count > 50000 || depth > 3 || ++budget.Count > 256) throw MinecraftContentTransactions.Error("Size");
		// Multi-platform JARs can carry both mod and plugin descriptors.
		if (selectedLoader is "Paper" or "Purpur" or "Folia" or "Spigot" or "Bukkit" &&
			(zip.GetEntry("plugin.yml") != null || zip.GetEntry("paper-plugin.yml") != null))
			return ReadPlugin(zip, file, selectedLoader);
		if (zip.GetEntry("META-INF/sponge_plugins.json") is { } sponge && (selectedLoader == "Sponge" ||
			(zip.GetEntry("META-INF/mods.toml") == null && zip.GetEntry("META-INF/neoforge.mods.toml") == null)))
		{
			using var document = JsonDocument.Parse(MinecraftStaging.ReadSmall(sponge));
			return document.RootElement.GetProperty("plugins").EnumerateArray().Select(entry =>
				new MinecraftAddOn(file, entry.GetProperty("id").GetString()!, entry.GetProperty("version").GetString()!,
					"Sponge", false, [], depth > 0)).ToArray();
		}
		ZipArchiveEntry? fabric = zip.GetEntry("fabric.mod.json");
		ZipArchiveEntry? toml = zip.GetEntry(selectedLoader == "NeoForge" ? "META-INF/neoforge.mods.toml" : "META-INF/mods.toml")
			?? zip.GetEntry("META-INF/neoforge.mods.toml") ?? zip.GetEntry("META-INF/mods.toml");
		List<MinecraftAddOn> result = [];
		ZipArchiveEntry? quilt = zip.GetEntry("quilt.mod.json");
		if (quilt != null && (selectedLoader == "Quilt" || fabric == null && toml == null))
		{
			using var document = JsonDocument.Parse(MinecraftStaging.ReadSmall(quilt));
			JsonElement root = document.RootElement;
			var data = root.GetProperty("quilt_loader");
			List<MinecraftDependency> depends = [];
			foreach (string key in new[] { "depends", "breaks" })
			{
				if (!data.TryGetProperty(key, out var dependencies)) continue;
				foreach (var entry in dependencies.EnumerateArray())
				{
					if (entry.ValueKind == JsonValueKind.String)
						depends.Add(new(entry.GetString()!, "*", key == "breaks"));
					else if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("id", out var id))
					{
						if (entry.TryGetProperty("optional", out var optional) && optional.ValueKind == JsonValueKind.True) continue;
						depends.Add(new(id.GetString()!, entry.TryGetProperty("versions", out var range) ? ReadRange(range) : "*",
							key == "breaks", entry.TryGetProperty("unless", out _)));
					}
					else depends.Add(new("quilt_loader", "?", Advisory: true));
				}
			}
			bool clientOnly = root.TryGetProperty("minecraft", out var mc) && mc.TryGetProperty("environment", out var env)
				&& env.GetString() == "client";
			string version = data.GetProperty("version").GetString()!;
			result.Add(new(file, data.GetProperty("id").GetString()!, version, "Quilt", clientOnly, depends, depth > 0));
			if (data.TryGetProperty("provides", out var aliases))
				foreach (var alias in aliases.EnumerateArray())
				{
					string? id = alias.ValueKind == JsonValueKind.String ? alias.GetString() : alias.GetProperty("id").GetString();
					string? provided = alias.ValueKind == JsonValueKind.Object && alias.TryGetProperty("version", out var v) ? v.GetString() : version;
					result.Add(new(file, id!, provided!, "Quilt", false, [], true));
				}
			if (data.TryGetProperty("jars", out var jars)) ReadChildren(zip, file, selectedLoader, depth, budget, result, jars, "file");
			return result;
		}
		if (fabric != null && (selectedLoader is "Fabric" or "Quilt" || toml == null))
		{
			using JsonDocument document = JsonDocument.Parse(MinecraftStaging.ReadSmall(fabric));
			JsonElement root = document.RootElement;
			List<MinecraftDependency> depends = [];
			foreach (string key in new[] { "depends", "breaks", "requires" })
				if (root.TryGetProperty(key, out JsonElement dependencies))
					foreach (JsonProperty dependency in dependencies.EnumerateObject())
						depends.Add(new(dependency.Name, ReadRange(dependency.Value), key == "breaks"));
			string version = root.GetProperty("version").GetString() ?? "?";
			result.Add(new(file, root.GetProperty("id").GetString()!, version, "Fabric",
				(root.TryGetProperty("environment", out var env) || root.TryGetProperty("side", out env)) &&
				env.GetString() == "client", depends, depth > 0));
			if (root.TryGetProperty("provides", out JsonElement provides))
				foreach (JsonElement alias in provides.EnumerateArray())
					result.Add(new(file, alias.GetString()!, version, "Fabric", false, [], true));
			if (root.TryGetProperty("jars", out var jars)) ReadChildren(zip, file, selectedLoader, depth, budget, result, jars, "file");
			return result;
		}
		if (toml != null)
		{
			string text = MinecraftStaging.ReadSmall(toml);
			var dependencies = new Dictionary<string, List<MinecraftDependency>>(StringComparer.OrdinalIgnoreCase);
			bool neo = toml.FullName == "META-INF/neoforge.mods.toml";
			foreach (Match section in Regex.Matches(text, @"(?ms)^[ \t]*\[\[dependencies\.([^\]]+)\]\](.*?)(?=^[ \t]*\[|\z)", RegexOptions.None, RegexTimeout))
			{
				string owner = section.Groups[1].Value.Trim('"', '\'', ' ');
				string body = section.Groups[2].Value;
				string id = TomlValue(body, "modId");
				string type = TomlValue(body, "type");
				if (id.Length == 0 || TomlValue(body, "side") == "CLIENT" || type is "optional" or "discouraged" ||
					Regex.IsMatch(body, @"(?m)^\s*mandatory\s*=\s*false\b", RegexOptions.None, RegexTimeout)) continue;
				if (id == "neoforge" && type != "incompatible") neo = true;
				if (!dependencies.TryGetValue(owner, out var list)) dependencies[owner] = list = [];
				list.Add(new(id, TomlValue(body, "versionRange"), type == "incompatible"));
			}
			string loader = neo ? "NeoForge" : "Forge";
			string? implementation = null;
			foreach (Match section in Regex.Matches(text, @"(?ms)^[ \t]*\[\[mods\]\](.*?)(?=^[ \t]*\[|\z)", RegexOptions.None, RegexTimeout))
			{
				string id = TomlValue(section.Groups[1].Value, "modId");
				string version = TomlValue(section.Groups[1].Value, "version");
				if (version.Contains("${file.jarVersion}", StringComparison.Ordinal))
				{
					if (implementation == null && zip.GetEntry("META-INF/MANIFEST.MF") is { } manifest)
						implementation = Regex.Match(MinecraftStaging.ReadSmall(manifest), @"(?mi)^Implementation-Version:[ \t]*(.+)$",
							RegexOptions.None, RegexTimeout).Groups[1].Value.Trim();
					version = version.Replace("${file.jarVersion}", string.IsNullOrEmpty(implementation) ? "?" : implementation);
				}
				result.Add(new(file, id, version, loader, false, dependencies.GetValueOrDefault(id) ?? [], depth > 0));
			}
			if (result.Count > 0 && result.All(item => item.Id.Length > 0))
			{
				if (zip.GetEntry("META-INF/jarjar/metadata.json") is { } nested)
				{
					using var index = JsonDocument.Parse(MinecraftStaging.ReadSmall(nested));
					ReadChildren(zip, file, selectedLoader, depth, budget, result, index.RootElement.GetProperty("jars"), "path");
				}
				return result;
			}
		}
		if (zip.GetEntry("mcmod.info") is { } legacy)
		{
			using var document = JsonDocument.Parse(MinecraftStaging.ReadSmall(legacy), new() { AllowTrailingCommas = true });
			var mods = document.RootElement;
			if (mods.ValueKind == JsonValueKind.Object) mods = mods.GetProperty("modList");
			foreach (var mod in mods.EnumerateArray())
			{
				List<MinecraftDependency> dependencies = [];
				if (mod.TryGetProperty("mcversion", out var mc) && mc.GetString() is { Length: > 0 } game)
					dependencies.Add(new("minecraft", game, Advisory: true));
				if (mod.TryGetProperty("requiredMods", out var required) && required.ValueKind == JsonValueKind.Array)
					foreach (var item in required.EnumerateArray())
					{
						string[] parts = (item.GetString() ?? "").Split('@', 2);
						dependencies.Add(new(parts[0], parts.ElementAtOrDefault(1) ?? "*"));
					}
				result.Add(new(file, mod.GetProperty("modid").GetString()!,
					mod.TryGetProperty("version", out var v) && v.GetString() is { Length: > 0 } value ? value : "?",
					"Forge", mod.TryGetProperty("clientSideOnly", out var client) && client.ValueKind == JsonValueKind.True,
					dependencies, depth > 0));
			}
			if (result.Count > 0) return result;
		}
		if (HasLegacyCorePlugin(zip))
			return [new(file, Path.GetFileNameWithoutExtension(file), "?", "Forge", false, [], depth > 0)];
		return ReadPlugin(zip, file, selectedLoader);
	}

	private static IReadOnlyList<MinecraftAddOn> ReadPlugin(ZipArchive zip, string file, string selectedLoader)
	{
		ZipArchiveEntry? plugin = (selectedLoader is "Paper" or "Purpur" or "Folia" ? zip.GetEntry("paper-plugin.yml") : null)
			?? zip.GetEntry("plugin.yml") ?? zip.GetEntry("paper-plugin.yml");
		if (plugin != null)
		{
			string text = MinecraftStaging.ReadSmall(plugin);
			// Read only the top-level scalar fields. Real plugin descriptors can also
			// contain inline YAML lists, which the editable config reader disallows.
			string headers = string.Join('\n', text.TrimStart('\uFEFF').Split('\n').Where(line =>
				line.StartsWith("name:", StringComparison.Ordinal) ||
				line.StartsWith("version:", StringComparison.Ordinal) ||
				line.StartsWith("api-version:", StringComparison.Ordinal)));
			List<ConfigLine> values = ConfigHandler.LoadConfigText(headers, ConfigFormat.YAML);
			string id = values.FirstOrDefault(value => value.Key == "name")?.Value ?? Path.GetFileNameWithoutExtension(file);
			string version = values.FirstOrDefault(value => value.Key == "version")?.Value ?? "?";
			List<MinecraftDependency> dependencies = [];
			foreach (Match match in Regex.Matches(text, @"(?m)^depend:\s*\[([^\]]*)\]", RegexOptions.None, RegexTimeout))
				dependencies.AddRange(match.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
					.Select(value => new MinecraftDependency(value.Trim('\'', '"'), "*")));
			Match block = Regex.Match(text, @"(?m)^depend:\s*\r?\n((?:[ \t]*-[^\n]*\n?)+)", RegexOptions.None, RegexTimeout);
			if (block.Success)
				dependencies.AddRange(block.Groups[1].Value.Split('\n', StringSplitOptions.RemoveEmptyEntries)
					.Select(value => new MinecraftDependency(value.Split('#', 2)[0].Trim().TrimStart('-').Trim().Trim('\'', '"'), "*")));
			string? api = values.FirstOrDefault(value => value.Key == "api-version")?.Value?.Trim('\'', '"');
			if (Version.TryParse(api, out _)) dependencies.Add(new("minecraft", ">=" + api));
			bool paper = plugin.FullName == "paper-plugin.yml";
			if (paper) ReadPaperDependencies(text, dependencies);
			bool folia = selectedLoader == "Folia" && Regex.IsMatch(text.TrimStart('\uFEFF'),
				@"(?im)^folia-supported:[ \t]*true[ \t]*(?:#.*)?\r?$", RegexOptions.CultureInvariant, RegexTimeout);
			return [new(file, id.Trim('\'', '"'), version.Trim('\'', '"'), folia ? "Folia" : paper ? "Paper" : "Plugin", false, dependencies)];
		}
		throw MinecraftContentTransactions.Error("Layout");
	}

	private static void ReadPaperDependencies(string yaml, List<MinecraftDependency> dependencies)
	{
		// Only direct children of dependencies.server and dependencies.bootstrap are plugins.
		int sectionIndent = -1, nameIndent = -1;
		string? name = null;
		bool inside = false;
		void Finish()
		{
			if (!string.IsNullOrWhiteSpace(name) && !dependencies.Any(dep => dep.Id == name))
				dependencies.Add(new(name, "*"));
			name = null;
		}
		foreach (string raw in yaml.Split('\n'))
		{
			string line = raw.Split('#', 2)[0].TrimEnd();
			if (line.Length == 0) continue;
			int indent = line.Length - line.TrimStart().Length;
			string value = line.TrimStart();
			if (indent == 0)
			{
				Finish();
				inside = value == "dependencies:";
				sectionIndent = nameIndent = -1;
			}
			else if (inside && (sectionIndent < 0 || indent <= sectionIndent))
			{
				Finish();
				sectionIndent = indent;
				nameIndent = value is "server:" or "bootstrap:" ? -1 : 0;
			}
			else if (inside && (nameIndent == -1 || indent == nameIndent))
			{
				Finish();
				nameIndent = indent;
				if (value.EndsWith(':')) name = value.TrimEnd(':').Trim('\'', '"');
			}
			else if (inside && value.StartsWith("required:", StringComparison.Ordinal) && value[9..].Trim() == "false")
				name = null;
		}
		Finish();
	}

	private static string TomlValue(string text, string key)
	{
		Match value = Regex.Match(text, "(?m)^\\s*" + Regex.Escape(key) + "\\s*=\\s*[\\\"']([^\\\"'\\r\\n]*)[\\\"']", RegexOptions.None, RegexTimeout);
		return value.Success ? value.Groups[1].Value : "";
	}

	internal static bool? MatchesVersion(string version, string range) => MinecraftVersionRanges.Matches(version, range);

	private static string Text(string key, params object[] args) => LocalizationManager.Get("MinecraftWorkspace.Check." + key, args);
}

internal static class MinecraftLogDiagnostics
{
	internal static IReadOnlyList<MinecraftFinding> Analyze(string log)
	{
		List<MinecraftFinding> result = [];
		foreach ((string key, string[] patterns) in new (string, string[])[]
		{
			("Java", ["UnsupportedClassVersionError", "class file version"]),
			("Memory", ["OutOfMemoryError", "Could not reserve enough space"]),
			("Dependency", ["Missing mandatory dependencies", "Incompatible mod set", "Missing or unsupported mandatory dependencies"]),
			("Port", ["FAILED TO BIND TO PORT", "Address already in use"]),
			("Eula", ["agree to the EULA"]),
			("Tick", ["Can't keep up!", "A single server tick took"]),
			("Mixin", ["MixinApplyError", "MixinTransformerError"]),
			("World", ["Failed to load level.dat", "Failed to read chunk", "Exception reading region"])
		})
			if (patterns.Any(pattern => log.Contains(pattern, StringComparison.OrdinalIgnoreCase)))
				result.Add(new(LocalizationManager.Get("MinecraftWorkspace.Diagnostics"), LocalizationManager.Get("MinecraftWorkspace.Log." + key)));
		return result;
	}
}

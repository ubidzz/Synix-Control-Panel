// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Synix_Control_Panel.SynixEngine.Minecraft.MinecraftContentTransactions;
using static Synix_Control_Panel.SynixEngine.Minecraft.MinecraftContentKind;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

internal enum MinecraftContentKind { AddOn, Modpack, Data, Resource, Shader, Bedrock }

internal static class MinecraftPacks
{
	internal static bool ValidOffer(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps && !uri.IsLoopback &&
		uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 && uri.AbsoluteUri.Length <= 2048;

	internal static bool Supports(GameServer server, MinecraftContentKind kind)
	{
		if (MinecraftControlProfile.IsBedrock(server)) return kind == Bedrock;
		if (!MinecraftControlProfile.IsJava(server)) return false;
		return kind switch
		{
			AddOn => MinecraftAddOnTarget.For(server) != null,
			Modpack => MinecraftAddOnTarget.For(server) is { Plugins: false },
			Data => !Version.TryParse(server.GameVersion, out var game) || game >= new Version(1, 13),
			Resource or Shader => true,
			_ => false
		};
	}

	internal static string Label(GameServer server, MinecraftContentKind kind) => kind == AddOn
		? MinecraftAddOnTarget.Require(server).Plugins ? "Plugins" : "Mods" : kind.ToString();

	internal static string World(GameServer server)
	{
		string name = MinecraftWorlds.ActiveName(server);
		if (!ModPathSafety.IsSafeRelativePath(name) || name.Contains('/') || name.Contains('\\'))
			throw Error("WorldName");
		return MinecraftControlProfile.IsBedrock(server) ? "worlds/" + name : name;
	}

	internal static string ClientRoot(string client, string serverRoot)
	{
		string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(client));
		ModPathSafety.EnsureNoLinks(root);
		if (!Directory.Exists(root) || !Path.IsPathFullyQualified(client) ||
			(root + Path.DirectorySeparatorChar).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(serverRoot)) +
				Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
			File.Exists(Path.Combine(root, "server.properties")) ||
			!(Path.GetFileName(root).Equals(".minecraft", StringComparison.OrdinalIgnoreCase) ||
				File.Exists(Path.Combine(root, "options.txt")) || Directory.Exists(Path.Combine(root, "versions"))))
			throw Error("Layout");
		return root;
	}

	internal static MinecraftContentKind Detect(GameServer server, string file)
	{
		if (MinecraftControlProfile.IsBedrock(server)) return Bedrock;
		if (file.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase)) return Modpack;
		if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return AddOn;
		ModPathSafety.EnsureNoLinks(file);
		using var zip = ZipFile.OpenRead(file);
		MinecraftStaging.ValidateArchive(zip);
		if (zip.GetEntry("modrinth.index.json") != null || zip.GetEntry("manifest.json") != null &&
			MinecraftAddOnTarget.For(server) is { Plugins: false }) return Modpack;
		if (zip.GetEntry("pack.mcmeta") != null)
		{
			if (zip.Entries.Any(e => e.FullName.StartsWith("data/", StringComparison.Ordinal))) return Data;
			if (zip.Entries.Any(e => e.FullName.StartsWith("assets/", StringComparison.Ordinal))) return Resource;
		}
		return zip.Entries.Any(e => e.FullName.StartsWith("shaders/", StringComparison.Ordinal)) ? Shader : AddOn;
	}

	internal static void ValidateVisualOrData(ZipArchive archive, MinecraftContentKind kind)
	{
		MinecraftStaging.ValidateArchive(archive);
		string root = kind switch { Shader => "shaders/", Resource => "assets/", Data => "data/", _ => throw Error("Layout") };
		if (!archive.Entries.Any(entry => entry.Length > 0 && entry.FullName.StartsWith(root, StringComparison.Ordinal)) ||
			archive.Entries.Any(entry => MinecraftModpacks.IsExecutableFile(entry.FullName) ||
				Path.GetExtension(entry.FullName).ToLowerInvariant() is ".jar" or ".class"))
			throw Error("Layout");
		if (kind == Shader) return;
		using var meta = JsonDocument.Parse(MinecraftStaging.ReadSmall(archive.GetEntry("pack.mcmeta") ?? throw Error("Layout")).TrimStart('\uFEFF'),
			new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
		if (!meta.RootElement.TryGetProperty("pack", out var pack) || pack.ValueKind != JsonValueKind.Object ||
			!(pack.TryGetProperty("pack_format", out _) || pack.TryGetProperty("min_format", out _)))
			throw Error("Layout");
	}
}

// Prepare everything in a private directory. Neither a download nor a preview writes to a game folder.
internal sealed class MinecraftPackPlan : IDisposable, IAsyncDisposable
{
	private readonly MinecraftInstalledRuntime _runtime;
	private readonly string _root;
	private readonly string? _world;
	private readonly Dictionary<string, string?> _originals = new(StringComparer.OrdinalIgnoreCase);
	private readonly MinecraftStaging _staging;
	internal string StagingRoot => _staging.Root;
	internal string? Client { get; }
	internal IReadOnlyList<MinecraftFileChange> Changes { get; private set; } = [];
	internal MinecraftContentKind Kind { get; }
	internal string Name { get; }

	private MinecraftPackPlan(GameServer server, MinecraftContentKind kind, string name, string? client)
	{
		_runtime = MinecraftInstalledRuntime.Capture(server);
		_root = server.InstallPath;
		Kind = kind;
		Name = name;
		Client = client;
		if (kind is Data or Bedrock) _world = MinecraftPacks.World(server);
		_staging = new();
	}

	internal static MinecraftPackPlan Prepare(GameServer server, MinecraftContentKind kind, string file,
		string? client = null, Uri? offer = null, bool requirePack = false, CancellationToken token = default)
	{
		if (!MinecraftPacks.Supports(server, kind) || kind is AddOn or Modpack ||
			(offer != null && (kind != Resource || client != null)) ||
			(client != null) != (kind == Shader || kind == Resource && offer == null))
			throw Error("LoaderMismatch");
		if (client != null) client = MinecraftPacks.ClientRoot(client, server.InstallPath);
		else
		{
			ModPackageManager.EnsureStopped(server);
			EnsureReadyToStart(server);
		}
		token.ThrowIfCancellationRequested();
		ModPathSafety.EnsureNoLinks(file);
		if (!Directory.Exists(server.InstallPath) || new FileInfo(file).Length > MinecraftStaging.MaxFileBytes)
			throw Error("Layout");
		string name = Path.GetFileName(file);
		string extension = Path.GetExtension(name).ToLowerInvariant();
		if (extension != ".zip" && !(kind == Bedrock && extension is ".mcpack" or ".mcaddon"))
			throw Error("Layout");
		var plan = new MinecraftPackPlan(server, kind, name, client);
		try
		{
			using var input = File.OpenRead(file);
			using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
			if (kind == Bedrock)
				plan.ReadBedrock(archive, token);
			else
			{
				MinecraftPacks.ValidateVisualOrData(archive, kind);
				token.ThrowIfCancellationRequested();
				input.Position = 0;
				if (offer != null)
					plan.OfferResource(input, offer, requirePack);
				else
				{
					string folder = kind switch { Data => plan._world + "/datapacks", Resource => "resourcepacks", _ => "shaderpacks" };
					plan._staging.Add(folder + "/" + name, input, input.Length);
				}
			}
			token.ThrowIfCancellationRequested();
			plan.Changes = plan._staging.Files.Select(pair =>
			{
				string? previous = HashFile(ModPathSafety.Resolve(client ?? server.InstallPath, pair.Key));
				if (client != null && previous != null) throw Error("Changed");
				if (plan._originals.TryGetValue(pair.Key, out string? original) && previous != original) throw Error("Changed");
				return new MinecraftFileChange(pair.Key, pair.Value, HashFile(pair.Value), previous);
			}).ToArray();
			return plan;
		}
		catch { plan.Dispose(); throw; }
	}

	private ConfigurationTextSnapshot? ReadExisting(string relative)
	{
		string file = ModPathSafety.Resolve(_root, relative);
		if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024) throw Error("Size");
		_originals[relative] = HashFile(file);
		return _originals[relative] == null ? null : ConfigurationTextSnapshot.Read(file);
	}

	private void AddText(string relative, byte[] bytes)
	{
		using var content = new MemoryStream(bytes, writable: false);
		_staging.Add(relative, content, content.Length);
	}

	private void OfferResource(Stream input, Uri uri, bool required)
	{
		if (!MinecraftPacks.ValidOffer(uri)) throw Error("DownloadSource");
		const string path = "server.properties";
		var settings = ReadExisting(path) ?? throw Error("Properties");
		string text = MinecraftConfigurationSync.SetProperty(settings.Text, "resource-pack", uri.AbsoluteUri);
		// Minecraft uses this digest to identify the pack in the client cache.
		text = MinecraftConfigurationSync.SetProperty(text, "resource-pack-sha1", Convert.ToHexStringLower(SHA1.HashData(input)));
		text = MinecraftConfigurationSync.SetProperty(text, "require-resource-pack", required ? "true" : "false");
		AddText(path, settings.Encode(text));
	}

	internal void Apply(GameServer server)
	{
		if (_runtime != MinecraftInstalledRuntime.Capture(server) || _root != server.InstallPath) throw Error("RuntimeMismatch");
		if (Client == null)
		{
			EnsureReadyToStart(server);
			if (_world != null && _world != MinecraftPacks.World(server)) throw Error("Changed");
			MinecraftContentTransactions.Apply(server, Name, "content:" + Kind, Changes);
			return;
		}

		// A player profile is a different installation. Never replace a player's files or
		// record an external path in a server recovery journal.
		var change = Changes.Single();
		string path = ModPathSafety.Resolve(MinecraftPacks.ClientRoot(Client, _root), change.RelativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.Copy(change.Source!, temporary, overwrite: false);
			if (HashFile(temporary) != change.SourceHash) throw Error("Changed");
			ModPathSafety.EnsureNoLinks(path);
			File.Move(temporary, path, overwrite: false);
		}
		finally { if (File.Exists(temporary)) File.Delete(temporary); }
	}

	public void Dispose() => _staging.Dispose();
	public ValueTask DisposeAsync() => _staging.DisposeAsync();

	private void ReadBedrock(ZipArchive archive, CancellationToken token)
	{
		Dictionary<string, JsonArray> lists = [];
		HashSet<Guid> ids = [];
		long budget = MinecraftStaging.MaxFileBytes;
		ReadContainer(archive, false);
		if (ids.Count == 0) throw Error("Layout");
		foreach ((string relative, JsonArray packs) in lists)
			AddText(relative, Encoding.UTF8.GetBytes(packs.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));

		void ReadContainer(ZipArchive zip, bool nested)
		{
			MinecraftStaging.ValidateArchive(zip);
			var manifests = zip.Entries.Where(entry => entry.Name == "manifest.json" &&
				entry.FullName.Count(c => c == '/') <= 2).ToArray();
			foreach (var manifest in manifests)
			{
				token.ThrowIfCancellationRequested();
				string prefix = manifest.FullName[..^"manifest.json".Length];
				if (manifests.Any(other => other != manifest && other.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
					throw Error("Layout");
				using var json = JsonDocument.Parse(MinecraftStaging.ReadSmall(manifest).TrimStart('\uFEFF'),
					new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
				var header = json.RootElement.GetProperty("header");
				Guid id = header.GetProperty("uuid").GetGuid();
				int[] version = header.GetProperty("version").EnumerateArray().Select(n => n.GetInt32()).ToArray();
				if (id == Guid.Empty || !ids.Add(id) || ids.Count > 64 || version.Length != 3 || version.Any(n => n < 0))
					throw Error("Layout");
				var types = json.RootElement.GetProperty("modules").EnumerateArray()
					.Select(m => m.GetProperty("type").GetString()).ToArray();
				bool resource = types.Contains("resources");
				if (types.Length == 0 || types.Any(type => resource ? type != "resources" : type is not ("data" or "script")))
					throw Error("Layout");
				string folder = resource ? "resource_packs" : "behavior_packs";
				string target = $"{folder}/Synix_{id:N}_{string.Join('_', version)}/";
				foreach (var entry in zip.Entries)
				{
					token.ThrowIfCancellationRequested();
					if (entry.Name.Length == 0 || !entry.FullName.StartsWith(prefix, StringComparison.Ordinal)) continue;
					string relative = entry.FullName[prefix.Length..];
					if (MinecraftModpacks.IsExecutableFile(relative) || Path.GetExtension(relative).ToLowerInvariant() is
						".jar" or ".class" or ".psm1" or ".msix" or ".mcpack" or ".mcaddon") throw Error("Layout");
					if ((budget -= entry.Length) < 0) throw Error("Size");
					using var stream = entry.Open();
					_staging.Add(target + relative, stream, entry.Length);
				}

				string list = $"{_world}/world_{folder}.json";
				if (!lists.TryGetValue(list, out var entries))
				{
					var current = ReadExisting(list);
					entries = current == null ? new JsonArray() : JsonNode.Parse(current.Text) as JsonArray ?? throw Error("Layout");
					lists.Add(list, entries);
				}
				var previous = entries.SingleOrDefault(item => Guid.TryParse(item?["pack_id"]?.GetValue<string>(), out Guid key) && key == id);
				if (previous == null)
					entries.Add(new JsonObject { ["pack_id"] = id.ToString(), ["version"] = JsonSerializer.SerializeToNode(version) });
				else previous["version"] = JsonSerializer.SerializeToNode(version);
			}
			if (nested && manifests.Length == 0 || manifests.Length > 0 &&
				zip.Entries.Any(e => e.Name.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase))) throw Error("Layout");
			if (manifests.Length != 0 || nested) return;
			foreach (var file in zip.Entries.Where(e => e.Name.EndsWith(".mcpack", StringComparison.OrdinalIgnoreCase)))
			{
				token.ThrowIfCancellationRequested();
				if (file.Length > 128 * 1024 * 1024 || (budget -= file.Length) < 0) throw Error("Size");
				using var compressed = file.Open();
				using var content = new MemoryStream((int)file.Length);
				ModPackageFiles.CopyExactBounded(compressed, content, file.Length);
				content.Position = 0;
				using var inner = new ZipArchive(content, ZipArchiveMode.Read);
				ReadContainer(inner, true);
			}
		}
	}
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.IO.Compression;
using System.Text.Json;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

internal sealed record MinecraftCatalogProject(string Id, string Name, string Author, string Description);
internal sealed record MinecraftCatalogDependency(string Project, string? Version);
internal sealed record MinecraftCatalogVersion(string Project, string Id, string Number, string Channel, DateTime Published,
	MinecraftModpacks.Download Download, IReadOnlyList<MinecraftCatalogDependency> Required)
{
	public override string ToString() => $"{Number}   ·   {Channel}   ·   {Published:d}";
}

internal sealed class MinecraftModrinthCatalog
{
	internal const int PageSize = 25;
	private const string Api = "https://api.modrinth.com/v2/";
	private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
	{
		Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 16 * 1024 * 1024
	};
	private readonly HttpClient _client;
	private readonly MinecraftAddOnTarget _target;
	private readonly MinecraftInstalledRuntime _runtime;
	internal MinecraftContentKind Kind { get; }
	private bool Visual => Kind is MinecraftContentKind.Shader or MinecraftContentKind.Resource;

	internal MinecraftModrinthCatalog(GameServer server, HttpClient? client = null, MinecraftContentKind kind = MinecraftContentKind.AddOn)
	{
		_runtime = MinecraftInstalledRuntime.Capture(server);
		Kind = kind;
		if (!MinecraftPacks.Supports(server, kind)) throw MinecraftContentTransactions.Error("LoaderMismatch");
		_target = kind switch
		{
			MinecraftContentKind.Shader => new("shaderpacks", ["iris", "optifine"]),
			MinecraftContentKind.Resource => new("resourcepacks", ["minecraft"]),
			MinecraftContentKind.Data => new("datapacks", ["datapack"]),
			MinecraftContentKind.Modpack => new("packs", [server.MinecraftLoader.ToLowerInvariant()]),
			_ => MinecraftAddOnTarget.Require(server)
		};
		_client = client ?? Client;
		if (!MinecraftMetadataService.IsBuildId(_runtime.Version)) throw MinecraftContentTransactions.Error("RuntimeMismatch");
	}

	private static string EscapeList(string[] entries) => Uri.EscapeDataString(JsonSerializer.Serialize(entries));

	private async Task<JsonDocument> GetAsync(string route, CancellationToken token)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, Api + route);
		request.Headers.UserAgent.ParseAdd("Synix-Control-Panel/" +
			typeof(MinecraftModrinthCatalog).Assembly.GetName().Version + " (https://synix.info)");
		using var response = await _client.SendAsync(request, token).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
		return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
	}

	private static string Field(JsonElement row, string key) =>
		row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

	private static bool ValidId(string id) => id.Length is > 0 and <= 64 && id.All(char.IsAsciiLetterOrDigit);

	internal async Task<(MinecraftCatalogProject[] Items, bool More)> SearchAsync(string query, int page, CancellationToken token)
	{
		string type = Kind switch
		{
			MinecraftContentKind.Resource => "resourcepack",
			MinecraftContentKind.Shader => "shader",
			MinecraftContentKind.Modpack => "modpack",
			_ => "mod"
		};
		List<string[]> filters = [["project_type:" + type], ["versions:" + _runtime.Version]];
		if (!Visual) filters.Add(["server_side!=unsupported"]);
		filters.Add(_target.CatalogLoaders.Select(name => "categories:" + name).ToArray());
		string url = "search?query=" + Uri.EscapeDataString(query.Trim()) + "&facets=" +
			Uri.EscapeDataString(JsonSerializer.Serialize(filters)) + $"&limit={PageSize}&offset={checked(page * PageSize)}";
		using var document = await GetAsync(url, token).ConfigureAwait(false);
		var root = document.RootElement;
		var projects = root.GetProperty("hits").EnumerateArray()
			.Where(row => ValidId(Field(row, "project_id")) && (Visual || Field(row, "server_side") != "unsupported"))
			.Take(PageSize).Select(row => new MinecraftCatalogProject(Field(row, "project_id"), Field(row, "title"),
				Field(row, "author"), Field(row, "description"))).ToArray();
		return (projects, root.GetProperty("total_hits").GetInt32() > (page + 1) * PageSize);
	}

	internal async Task<MinecraftCatalogVersion[]> VersionsAsync(string project, CancellationToken token)
	{
		if (!ValidId(project)) throw MinecraftContentTransactions.Error("Layout");
		string url = $"project/{project}/version?loaders=" + EscapeList(_target.CatalogLoaders) +
			"&game_versions=" + EscapeList([_runtime.Version]);
		using var document = await GetAsync(url, token).ConfigureAwait(false);
		List<MinecraftCatalogVersion> results = [];
		foreach (var row in document.RootElement.EnumerateArray())
		{
			// Search matches can be from different releases. Require both on the same file.
			if (Field(row, "project_id") != project || !ValidId(Field(row, "id")) || Field(row, "status") != "listed" ||
				!row.GetProperty("game_versions").EnumerateArray().Any(v => v.GetString() == _runtime.Version) ||
				!row.GetProperty("loaders").EnumerateArray().Any(v => _target.CatalogLoaders.Contains(v.GetString()))) continue;
			var file = row.GetProperty("files").EnumerateArray().FirstOrDefault(f => f.GetProperty("primary").GetBoolean());
			if (file.ValueKind != JsonValueKind.Object) continue;
			string name = Field(file, "filename");
			string digest = Field(file.GetProperty("hashes"), "sha512");
			string extension = Kind == MinecraftContentKind.AddOn ? ".jar" : Kind == MinecraftContentKind.Modpack ? ".mrpack" : ".zip";
			if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || name != Path.GetFileName(name) ||
				!ModPathSafety.IsSafeRelativePath(name) || digest.Length != 128 || !digest.All(Uri.IsHexDigit) ||
				!Uri.TryCreate(Field(file, "url"), UriKind.Absolute, out var uri) ||
				uri.Host != "cdn.modrinth.com" || !MinecraftModpacks.IsAllowedDownload(uri) ||
				!file.GetProperty("size").TryGetInt64(out long length) || length is <= 0 or > MinecraftStaging.MaxFileBytes) continue;
			var requirements = row.GetProperty("dependencies").EnumerateArray()
				.Where(d => Field(d, "dependency_type") == "required")
				.Select(d => new MinecraftCatalogDependency(Field(d, "project_id"),
					Field(d, "version_id") is { Length: > 0 } exact ? exact : null)).ToArray();
			results.Add(new(project, Field(row, "id"), Field(row, "version_number"), Field(row, "version_type"),
				row.GetProperty("date_published").GetDateTime(), new(_target.Folder + "/" + name, uri, length, digest), requirements));
		}
		return results.OrderBy(v => v.Channel switch { "release" => 0, "beta" => 1, _ => 2 })
			.ThenByDescending(v => v.Published).ToArray();
	}

	internal async Task<MinecraftCatalogVersion[]> ResolveAsync(MinecraftCatalogVersion selected, bool includeRequired,
		CancellationToken token)
	{
		Dictionary<string, MinecraftCatalogVersion> found = new() { [selected.Project] = selected };
		if (!includeRequired) return [selected];
		Queue<MinecraftCatalogDependency> pending = new(selected.Required);
		while (pending.TryDequeue(out var dependency))
		{
			token.ThrowIfCancellationRequested();
			string id = dependency.Project;
			if (!ValidId(id)) throw MinecraftContentTransactions.Error("Layout");
			if (found.TryGetValue(id, out var already))
			{
				if (dependency.Version != null && dependency.Version != already.Id)
					throw MinecraftContentTransactions.Error("PackVersion");
				continue;
			}
			if (found.Count >= 32 || pending.Count > 512) throw MinecraftContentTransactions.Error("Size");
			using var project = await GetAsync("project/" + id, token).ConfigureAwait(false);
			if (Field(project.RootElement, "id") != id || Field(project.RootElement, "server_side") == "unsupported")
				throw MinecraftContentTransactions.Error("LoaderMismatch");
			var builds = await VersionsAsync(id, token).ConfigureAwait(false);
			var match = builds.FirstOrDefault(build => dependency.Version == null || dependency.Version == build.Id)
				?? throw MinecraftContentTransactions.Error("PackVersion");
			found.Add(id, match);
			foreach (var child in match.Required) pending.Enqueue(child);
		}
		return found.Values.ToArray();
	}

	internal async Task<string> DownloadPackAsync(GameServer server, MinecraftCatalogVersion selected,
		MinecraftStaging scratch, CancellationToken token)
	{
		if (_runtime != MinecraftInstalledRuntime.Capture(server) || Kind == MinecraftContentKind.AddOn)
			throw MinecraftContentTransactions.Error("RuntimeMismatch");
		var download = selected.Download;
		string file = ModPathSafety.Resolve(scratch.Root, Path.GetFileName(download.Path));
		await MinecraftModpacks.DownloadAsync(download.Url, file, download.Size, download.Hash, token, _client).ConfigureAwait(false);
		return file;
	}

	internal async Task<MinecraftPreparedPack> PrepareAsync(GameServer server, MinecraftCatalogVersion selected,
		bool includeRequired, IProgress<string>? progress, CancellationToken token)
	{
		if (_runtime != MinecraftInstalledRuntime.Capture(server)) throw MinecraftContentTransactions.Error("RuntimeMismatch");
		if (Kind == MinecraftContentKind.Modpack)
		{
			using MinecraftStaging scratch = new();
			string file = await DownloadPackAsync(server, selected, scratch, token).ConfigureAwait(false);
			return await MinecraftModpacks.PrepareAsync(server, file, progress, token, includeRequired).ConfigureAwait(false);
		}
		if (Kind != MinecraftContentKind.AddOn) throw MinecraftContentTransactions.Error("Layout");
		var versions = await ResolveAsync(selected, includeRequired, token).ConfigureAwait(false);
		MinecraftPreparedPack pack = new() { LooseFiles = true,
			Name = Path.GetFileNameWithoutExtension(selected.Download.Path), Version = selected.Number };
		try
		{
			await MinecraftModpacks.DownloadAllAsync(pack, versions.Select(item => item.Download).ToList(), progress, token, _client)
				.ConfigureAwait(false);
			foreach (string staged in pack.Staging.Files.Values)
			{
				token.ThrowIfCancellationRequested();
				using var archive = ZipFile.OpenRead(staged);
				if (!MinecraftCompatibility.HasMetadata(archive)) throw MinecraftContentTransactions.Error("PackEmpty");
			}
			pack.Freeze(server);
			return pack;
		}
		catch { pack.Dispose(); throw; }
	}
}

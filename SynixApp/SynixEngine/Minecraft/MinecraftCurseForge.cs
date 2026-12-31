// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

internal static partial class MinecraftModpacks
{
	internal static bool IsCurseForgeDownload(Uri uri) =>
		uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
		uri.Host is "edge.forgecdn.net" or "media.forgecdn.net" or "mediafilez.forgecdn.net" or "mediafiles.forgecdn.net";

	private static async Task ReadCurseForgeAsync(GameServer server, ZipArchive zip, ZipArchiveEntry index,
		MinecraftPreparedPack pack, IProgress<string>? progress, CancellationToken token, bool includeOptional)
	{
		using var document = JsonDocument.Parse(MinecraftStaging.ReadSmall(index));
		var manifest = document.RootElement;
		if (!manifest.TryGetProperty("manifestType", out var type) || type.GetString() != "minecraftModpack" ||
			manifest.GetProperty("manifestVersion").GetInt32() != 1) throw MinecraftContentTransactions.Error("Layout");
		MinecraftPackTarget.CurseForge(manifest).Validate(server);
		pack.Name = manifest.GetProperty("name").GetString() ?? "";
		pack.Version = manifest.GetProperty("version").GetString() ?? "";
		string overrides = manifest.TryGetProperty("overrides", out var folder) ? folder.GetString() ?? "" : "overrides";
		if (pack.Name.Length is 0 or > 200 || pack.Version.Length > 100 || !ModPathSafety.IsSafeRelativePath(overrides))
			throw MinecraftContentTransactions.Error("Layout");
		var files = manifest.GetProperty("files");
		if (files.GetArrayLength() > 5000) throw MinecraftContentTransactions.Error("Size");
		Dictionary<int, int> requested = [];
		foreach (var file in files.EnumerateArray())
		{
			int project = file.GetProperty("projectID").GetInt32();
			int id = file.GetProperty("fileID").GetInt32();
			if (!includeOptional && file.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.False)
			{
				pack.Notes.Add($"CurseForge {project}/{id}");
				continue;
			}
			if (project <= 0 || id <= 0 || !requested.TryAdd(id, project)) throw MinecraftContentTransactions.Error("Layout");
		}

		List<Download> downloads = [];
		foreach (int[] ids in requested.Keys.Chunk(50))
		{
			// Only the official API receives this opt-in key. No credential follows a redirect or reaches a CDN.
			string? key = Environment.GetEnvironmentVariable("SYNIX_CURSEFORGE_API_KEY");
			if (string.IsNullOrWhiteSpace(key)) throw MinecraftContentTransactions.Error("CurseForgeManifest");
			using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.curseforge.com/v1/mods/files");
			request.Headers.Add("x-api-key", key);
			request.Content = JsonContent.Create(new { fileIds = ids });
			using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode) throw MinecraftContentTransactions.Error("CurseForgeManifest");
			await response.Content.LoadIntoBufferAsync(8 * 1024 * 1024, token).ConfigureAwait(false);
			using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
			HashSet<int> pending = [.. ids];
			foreach (var item in result.RootElement.GetProperty("data").EnumerateArray())
			{
				int id = item.GetProperty("id").GetInt32();
				if (!pending.Remove(id)) throw MinecraftContentTransactions.Error("Layout");
				var download = CurseForgeFile(item, requested[id]);
				CheckTarget(server, download.Path);
				downloads.Add(download);
			}
			if (pending.Count > 0) throw MinecraftContentTransactions.Error("CurseForgeManifest");
		}
		await DownloadAllAsync(pack, downloads, progress, token).ConfigureAwait(false);
		ReadOverrides(server, zip, pack, token, index.FullName[..^index.Name.Length] + overrides.TrimEnd('/') + "/");
	}

	internal static Download CurseForgeFile(JsonElement item, int project)
	{
		string path = "mods/" + item.GetProperty("fileName").GetString();
		if (!IsContentPath(path) || item.GetProperty("modId").GetInt32() != project || item.GetProperty("gameId").GetInt32() != 432 ||
			!item.GetProperty("isAvailable").GetBoolean() ||
			!Uri.TryCreate(item.GetProperty("downloadUrl").GetString(), UriKind.Absolute, out var url) || !IsCurseForgeDownload(url))
			throw MinecraftContentTransactions.Error("CurseForgeManifest");
		string? digest = item.GetProperty("hashes").EnumerateArray()
			.Where(entry => entry.GetProperty("algo").GetInt32() == 1)
			.Select(entry => entry.GetProperty("value").GetString()).FirstOrDefault();
		if (digest?.Length != 40 || !digest.All(Uri.IsHexDigit)) throw MinecraftContentTransactions.Error("DownloadHash");
		return new(path, url, item.GetProperty("fileLength").GetInt64(), digest, true);
	}
}

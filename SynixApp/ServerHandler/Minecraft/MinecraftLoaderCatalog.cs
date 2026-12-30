// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Collections.Concurrent;
using System.Text.Json;

namespace Synix_Control_Panel.SynixApp.ServerHandler;

internal static partial class MinecraftMetadataService
{
	private const string LegacyNeoForgeBaseUrl = "https://maven.neoforged.net/releases/net/neoforged/forge";
	internal const string QuiltMetaBaseUrl = "https://meta.quiltmc.org/v3/versions";
	private static readonly ConcurrentDictionary<string, (DateTime Expiry, IReadOnlyList<string> Items)> LoaderCache = new();
	private static readonly SemaphoreSlim LoaderCacheLock = new(1, 1);

	internal static bool IsBuildId(string? value) => value?.Length is > 0 and <= 100 &&
		char.IsAsciiDigit(value[0]) && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '+');

	internal static Version BuildNumber(string build) =>
		Version.TryParse(build.Split('-', '+')[0], out var number) ? number : new Version(0, 0);

	internal static bool NeedsFullInstaller(string loader, string build) =>
		loader == QuiltLoader || loader == FabricLoader && IsBuildId(build) && BuildNumber(build) < new Version(0, 12);

	internal static IReadOnlyList<string> ForgeBuilds(IEnumerable<string> artifacts, string gameVersion) =>
		// These two 1.6.1 Maven entries predate its downloadable server installer.
		artifacts.Where(artifact => artifact is not ("1.6.1-8.9.0.749" or "1.6.1-8.9.0.751"))
			.Select(artifact => TryExtractForgeLoaderVersion(artifact, gameVersion, out string build) ? build : "")
			.Where(IsBuildId).Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderByDescending(BuildNumber).ThenByDescending(build => build, StringComparer.Ordinal).ToArray();

	// A provider can list a game release before it publishes a usable server build.
	// Only the initial server picker may suggest an older game, never an edited selection.
	internal static async Task<(string Game, IReadOnlyList<string> Builds)?> SuggestInitialReleaseAsync(
		string requested, string resolved, IEnumerable<string> choices,
		Func<string, CancellationToken, Task<IReadOnlyList<string>>> buildsFor, CancellationToken token)
	{
		if (requested != "latest") return null;
		foreach (string game in choices.Where(game => game != resolved && IsBuildId(game)).Distinct())
		{
			token.ThrowIfCancellationRequested();
			var builds = await buildsFor(game, token).ConfigureAwait(false);
			if (builds.Count > 0) return (game, builds);
		}
		return null;
	}

	internal static async Task<IReadOnlyList<string>> GetLoaderGamesAsync(string loader,
		CancellationToken token = default)
	{
		if (loader == NeoForgeLoader)
			return (await GetNeoForgeCatalogAsync(token).ConfigureAwait(false)).Keys.ToArray();
		if (loader == ForgeLoader)
		{
			var artifacts = await GetForgeArtifactVersionsAsync(token).ConfigureAwait(false);
			return artifacts.Select(value => value.StartsWith("default-", StringComparison.Ordinal)
					? value[8..] : value)
				.Select(value => value.Split('-')[0])
				.Where(version => Version.TryParse(version, out var number) && number >= new Version(1, 5, 2))
				.Distinct(StringComparer.Ordinal).ToArray();
		}
		if (MinecraftPluginRuntime.IsPluginRuntime(loader))
			return await MinecraftPluginRuntime.GetGamesAsync(loader, token).ConfigureAwait(false);
		if (loader is not (FabricLoader or QuiltLoader)) return [];
		return await GetLoaderListAsync(loader, null, token).ConfigureAwait(false);
	}

	private static async Task<IReadOnlyList<string>> GetLightweightBuildsAsync(string loader, string game,
		CancellationToken token)
	{
		if (!(await GetLoaderGamesAsync(loader, token).ConfigureAwait(false)).Contains(game)) return [];
		return await GetLoaderListAsync(loader, game, token).ConfigureAwait(false);
	}

	private static async Task<IReadOnlyList<string>> GetLoaderListAsync(string loader, string? game,
		CancellationToken token)
	{
		string url = (loader == QuiltLoader ? QuiltMetaBaseUrl : FabricMetaBaseUrl) +
			(game == null ? "/game" : "/loader/" + Uri.EscapeDataString(game));
		if (LoaderCache.TryGetValue(url, out var cached) && cached.Expiry > DateTime.UtcNow) return cached.Items;
		await LoaderCacheLock.WaitAsync(token).ConfigureAwait(false);
		try
		{
			if (LoaderCache.TryGetValue(url, out cached) && cached.Expiry > DateTime.UtcNow) return cached.Items;
			using var document = JsonDocument.Parse(await HttpClient.GetStringAsync(url, token).ConfigureAwait(false));
			var items = ParseLoaderList(document.RootElement, game == null);
			if (items.Count > 0) LoaderCache[url] = (DateTime.UtcNow.AddMinutes(30), items);
			return items;
		}
		finally { LoaderCacheLock.Release(); }
	}

	internal static IReadOnlyList<string> ParseLoaderList(JsonElement list, bool games)
	{
		// Fabric's stable flag identifies the recommended build, not the only usable one.
		List<(string Build, bool Recommended)> results = [];
		foreach (var row in list.EnumerateArray())
		{
			JsonElement item = row;
			if (!games && !row.TryGetProperty("loader", out item)) continue;
			string version = item.GetProperty("version").GetString() ?? "";
			if (!IsBuildId(version)) continue;
			bool stable = item.TryGetProperty("stable", out var flag) && flag.ValueKind == JsonValueKind.True;
			if (!games || stable) results.Add((version, stable));
		}
		return results.OrderByDescending(entry => entry.Recommended)
			.ThenBy(entry => entry.Build.Contains('-'))
			.ThenByDescending(entry => BuildNumber(entry.Build))
			.ThenByDescending(entry => int.TryParse(entry.Build.Split('.')[^1], out int n) ? n : 0)
			.Select(entry => entry.Build).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
	}
}

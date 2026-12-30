// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Collections.Concurrent;
using System.Text.Json;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Synix_Control_Panel.SynixApp.ServerHandler
{
	internal static partial class MinecraftMetadataService
	{
		internal const string VanillaLoader = "Vanilla";
		internal const string QuiltLoader = "Quilt";
		internal const string FabricLoader = "Fabric";
		internal const string ForgeLoader = "Forge";
		internal const string NeoForgeLoader = "NeoForge";

		private const string MojangManifestUrl =
			"https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
		internal const string FabricMetaBaseUrl = "https://meta.fabricmc.net/v2/versions";
		private const string ForgeMavenBaseUrl =
			"https://maven.minecraftforge.net/net/minecraftforge/forge";
		private const string NeoForgeMavenBaseUrl =
			"https://maven.neoforged.net/releases/net/neoforged/neoforge";
		private const string BedrockDownloadPageUrl =
			"https://www.minecraft.net/en-us/download/server/bedrock";
		private const string BedrockDownloadLinksUrl =
			"https://net-secondary.web.minecraft-services.net/api/v1.0/download/links";
		private const string BedrockWindowsDownloadType = "serverBedrockWindows";

		private static readonly HttpClient HttpClient = CreateHttpClient();
		private static readonly SemaphoreSlim CatalogLock = new(1, 1);
		private static readonly SemaphoreSlim ForgeCatalogLock = new(1, 1);
		private static readonly SemaphoreSlim NeoForgeCatalogLock = new(1, 1);
		private static MinecraftVersionCatalog? _cachedCatalog;
		private static DateTime _catalogExpiresUtc = DateTime.MinValue;
		private static IReadOnlyList<string>? _cachedForgeArtifactVersions;
		private static DateTime _forgeCatalogExpiresUtc = DateTime.MinValue;
		private static IReadOnlyDictionary<string, NeoForgeRelease>? _cachedNeoForgeCatalog;
		private static DateTime _neoForgeCatalogExpiresUtc = DateTime.MinValue;

		internal sealed record MinecraftVersionCatalog(
			string LatestRelease,
			IReadOnlyList<string> ReleaseVersions,
			IReadOnlyDictionary<string, string> MetadataUrls);

		internal sealed record MinecraftVersionMetadata(
			string Version,
			string ServerDownloadUrl,
			string ServerSha1,
			long ServerSize,
			int JavaMajorVersion);

		internal sealed record BedrockServerMetadata(
			string Version,
			Uri DownloadUri);

		internal static async Task<BedrockServerMetadata> GetBedrockServerMetadataAsync(
			CancellationToken cancellationToken = default)
		{
			try
			{
				string downloadJson = await HttpClient.GetStringAsync(
					BedrockDownloadLinksUrl,
					cancellationToken).ConfigureAwait(false);
				using JsonDocument document = JsonDocument.Parse(downloadJson);
				if (document.RootElement.TryGetProperty("result", out JsonElement result) &&
					result.TryGetProperty("links", out JsonElement links) &&
					links.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement link in links.EnumerateArray())
					{
						string downloadType = link.TryGetProperty("downloadType", out JsonElement type)
							? type.GetString() ?? string.Empty
							: string.Empty;
						string downloadUrl = link.TryGetProperty("downloadUrl", out JsonElement url)
							? url.GetString() ?? string.Empty
							: string.Empty;
						if (downloadType.Equals(
								BedrockWindowsDownloadType,
								StringComparison.OrdinalIgnoreCase) &&
							TryCreateOfficialBedrockDownload(downloadUrl, out BedrockServerMetadata metadata))
						{
							return metadata;
						}
					}
				}
			}
			catch (HttpRequestException)
			{
				// The public download page remains a safe compatibility fallback.
			}
			catch (JsonException)
			{
				// The public download page remains a safe compatibility fallback.
			}

			string html = await HttpClient.GetStringAsync(
				BedrockDownloadPageUrl,
				cancellationToken).ConfigureAwait(false);
			string normalized = WebUtility.HtmlDecode(html)
				.Replace("\\u002F", "/", StringComparison.OrdinalIgnoreCase)
				.Replace("\\/", "/", StringComparison.Ordinal);
			MatchCollection matches = Regex.Matches(
				normalized,
				@"https://(?:www\.)?minecraft\.net/bedrockdedicatedserver/bin-win/bedrock-server-(?<version>[0-9.]+)\.zip",
				RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			Match? latest = matches
				.Cast<Match>()
				.Where(match => match.Success)
				.OrderByDescending(match => ParseBedrockVersion(match.Groups["version"].Value))
				.FirstOrDefault();
			if (latest == null ||
				!TryCreateOfficialBedrockDownload(
					latest.Value,
					out BedrockServerMetadata fallbackMetadata))
			{
				throw new InvalidOperationException(
					LocalizationManager.Get("Minecraft.Metadata.BedrockPackageMissing"));
			}

			return fallbackMetadata;
		}

		private static bool TryCreateOfficialBedrockDownload(
			string value,
			out BedrockServerMetadata metadata)
		{
			metadata = null!;
			if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? downloadUri) ||
				!downloadUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
				!downloadUri.Host.Equals("www.minecraft.net", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			Match match = Regex.Match(
				downloadUri.AbsolutePath,
				@"^/bedrockdedicatedserver/bin-win/bedrock-server-(?<version>[0-9.]+)\.zip$",
				RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			if (!match.Success)
				return false;

			metadata = new BedrockServerMetadata(match.Groups["version"].Value, downloadUri);
			return true;
		}

		private static Version ParseBedrockVersion(string value) =>
			Version.TryParse(value, out Version? version) ? version : new Version(0, 0);

		internal static IReadOnlyList<string> JavaLoaders { get; } =
			[VanillaLoader, FabricLoader, QuiltLoader, ForgeLoader, NeoForgeLoader,
				MinecraftPluginRuntime.Paper, MinecraftPluginRuntime.Purpur, MinecraftPluginRuntime.Folia];

		internal static string NormalizeLoader(string? loader)
		{
			// Preserve an unrecognized saved loader so setup can ask for a correction.
			string name = loader?.Trim() ?? string.Empty;
			return JavaLoaders.FirstOrDefault(item => item.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;
		}

		internal static string RequireLoader(string? loader)
		{
			string name = NormalizeLoader(loader);
			if (name.Length == 0)
				throw new InvalidOperationException(LocalizationManager.Get("ServerSetup.Validation.MinecraftLoaderRequired"));
			if (!JavaLoaders.Contains(name))
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.CompatibleBuildMissing", name));
			return name;
		}

		internal static string ValidateLoaderSelection(string? loader, string? gameVersion, string? build)
		{
			string name = RequireLoader(loader);
			if (name == VanillaLoader) return name;
			if (string.IsNullOrWhiteSpace(gameVersion))
				throw new InvalidOperationException(LocalizationManager.Get("ServerSetup.Validation.MinecraftVersionRequired"));
			if (!IsBuildId(build?.Trim()))
				throw new InvalidOperationException(LocalizationManager.Get("ServerSetup.Validation.MinecraftLoaderRequired"));
			return name;
		}

		internal static async Task<MinecraftVersionCatalog> GetVersionCatalogAsync(
			CancellationToken cancellationToken = default)
		{
			if (_cachedCatalog != null && DateTime.UtcNow < _catalogExpiresUtc)
				return _cachedCatalog;

			await CatalogLock.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if (_cachedCatalog != null && DateTime.UtcNow < _catalogExpiresUtc)
					return _cachedCatalog;

				string manifestJson = await HttpClient.GetStringAsync(
					MojangManifestUrl,
					cancellationToken).ConfigureAwait(false);

				using JsonDocument document = JsonDocument.Parse(manifestJson);
				JsonElement root = document.RootElement;
				string latestRelease = root.GetProperty("latest").GetProperty("release").GetString() ?? "";
				List<string> releases = [];
				Dictionary<string, string> metadataUrls = new(StringComparer.OrdinalIgnoreCase);

				foreach (JsonElement version in root.GetProperty("versions").EnumerateArray())
				{
					string? id = version.GetProperty("id").GetString();
					string? type = version.GetProperty("type").GetString();
					string? url = version.GetProperty("url").GetString();

					if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(url))
						continue;

					metadataUrls[id] = url;
					if (string.Equals(type, "release", StringComparison.OrdinalIgnoreCase))
						releases.Add(id);
				}

				_cachedCatalog = new MinecraftVersionCatalog(
					latestRelease,
					releases,
					metadataUrls);
				_catalogExpiresUtc = DateTime.UtcNow.AddMinutes(30);
				return _cachedCatalog;
			}
			finally
			{
				CatalogLock.Release();
			}
		}

		internal static async Task<string> ResolveVersionIdAsync(
			string? selectedVersion,
			CancellationToken cancellationToken = default)
		{
			MinecraftVersionCatalog catalog = await GetVersionCatalogAsync(cancellationToken)
				.ConfigureAwait(false);
			string version = selectedVersion?.Trim() ?? "";

			if (version.Length == 0 || version.Equals("latest", StringComparison.OrdinalIgnoreCase))
				return catalog.LatestRelease;

			if (!catalog.MetadataUrls.ContainsKey(version))
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.VersionNotFound", version));

			return version;
		}

		// Mojang gives each version description a content-addressed URL. A manifest
		// refresh that changes the URL automatically invalidates the cached result.
		private static readonly ConcurrentDictionary<string, MinecraftVersionMetadata> GameMetadata = new();

		internal static async Task<MinecraftVersionMetadata> GetVersionMetadataAsync(
			string? selectedVersion,
			CancellationToken cancellationToken = default)
		{
			MinecraftVersionCatalog catalog = await GetVersionCatalogAsync(cancellationToken)
				.ConfigureAwait(false);
			string version = await ResolveVersionIdAsync(selectedVersion, cancellationToken)
				.ConfigureAwait(false);

			if (!catalog.MetadataUrls.TryGetValue(version, out string? metadataUrl) ||
				string.IsNullOrWhiteSpace(metadataUrl))
			{
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.VersionMetadataMissing", version));
			}

			if (GameMetadata.TryGetValue(metadataUrl, out var cached)) return cached;
			string versionJson = await HttpClient.GetStringAsync(metadataUrl, cancellationToken)
				.ConfigureAwait(false);
			using JsonDocument document = JsonDocument.Parse(versionJson);
			JsonElement root = document.RootElement;

			if (!root.TryGetProperty("downloads", out JsonElement downloads) ||
				!downloads.TryGetProperty("server", out JsonElement serverDownload))
			{
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.ServerDownloadMissing", version));
			}

			string downloadUrl = serverDownload.GetProperty("url").GetString() ?? "";
			string sha1 = serverDownload.TryGetProperty("sha1", out JsonElement sha1Element)
				? sha1Element.GetString() ?? ""
				: "";
			long size = serverDownload.TryGetProperty("size", out JsonElement sizeElement)
				? sizeElement.GetInt64()
				: 0;
			int javaMajor = ResolveJavaMajor(root, version);

			if (string.IsNullOrWhiteSpace(downloadUrl))
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.ServerUrlMissing", version));

			return GameMetadata[metadataUrl] = new MinecraftVersionMetadata(version, downloadUrl, sha1, size, javaMajor);
		}

		internal static async Task<IReadOnlyList<string>> GetLoaderVersionsAsync(
			string? loader,
			string? selectedGameVersion,
			CancellationToken cancellationToken = default)
		{
			string normalizedLoader = RequireLoader(loader);
			if (normalizedLoader == VanillaLoader)
				return ["Official"];
			if (string.IsNullOrWhiteSpace(selectedGameVersion))
				throw new InvalidOperationException(LocalizationManager.Get("ServerSetup.Validation.MinecraftVersionRequired"));

			string gameVersion = await ResolveVersionIdAsync(selectedGameVersion, cancellationToken)
				.ConfigureAwait(false);

			return normalizedLoader switch
			{
				MinecraftPluginRuntime.Paper or MinecraftPluginRuntime.Purpur or MinecraftPluginRuntime.Folia =>
					await MinecraftPluginRuntime.GetBuildsAsync(normalizedLoader, gameVersion, cancellationToken).ConfigureAwait(false),
				FabricLoader or QuiltLoader => await GetLightweightBuildsAsync(normalizedLoader, gameVersion, cancellationToken)
					.ConfigureAwait(false),
				ForgeLoader => await GetForgeLoaderVersionsAsync(gameVersion, cancellationToken)
					.ConfigureAwait(false),
				NeoForgeLoader => await GetNeoForgeLoaderVersionsAsync(gameVersion, cancellationToken)
					.ConfigureAwait(false),
				_ => throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.CompatibleBuildMissing", normalizedLoader))
			};
		}

		internal static async Task<string> ResolveLoaderVersionAsync(
			string? loader,
			string? selectedGameVersion,
			string? selectedLoaderVersion,
			CancellationToken cancellationToken = default)
		{
			string normalizedLoader = ValidateLoaderSelection(loader, selectedGameVersion, selectedLoaderVersion);
			if (normalizedLoader == VanillaLoader) return "Official";

			IReadOnlyList<string> compatibleBuilds = await GetLoaderVersionsAsync(
				normalizedLoader,
				selectedGameVersion,
				cancellationToken).ConfigureAwait(false);

			if (compatibleBuilds.Count == 0)
				throw new InvalidOperationException(LocalizationManager.Get(
					"ServerSetup.Minecraft.NoCompatibleBuild", normalizedLoader, selectedGameVersion));
			return ResolveSelectedBuild(selectedLoaderVersion, compatibleBuilds, normalizedLoader);
		}

		internal static async Task<Uri> GetFabricServerJarUriAsync(
			string selectedGameVersion,
			string selectedLoaderVersion,
			CancellationToken cancellationToken = default)
		{
			string gameVersion = await ResolveVersionIdAsync(selectedGameVersion, cancellationToken)
				.ConfigureAwait(false);
			IReadOnlyList<string> compatibleLoaders = await GetLightweightBuildsAsync(
				FabricLoader, gameVersion,
				cancellationToken).ConfigureAwait(false);
			string loaderVersion = ResolveSelectedBuild(selectedLoaderVersion, compatibleLoaders, FabricLoader);

			string installersJson = await HttpClient.GetStringAsync(
				$"{FabricMetaBaseUrl}/installer",
				cancellationToken).ConfigureAwait(false);
			using JsonDocument installerDocument = JsonDocument.Parse(installersJson);
			JsonElement[] installers = installerDocument.RootElement.EnumerateArray().ToArray();
			string installerVersion = "";
			foreach (JsonElement installer in installers)
			{
				if (installer.TryGetProperty("stable", out JsonElement stable) && stable.GetBoolean())
				{
					installerVersion = installer.GetProperty("version").GetString() ?? "";
					break;
				}
			}

			if (installerVersion.Length == 0 && installers.Length > 0)
				installerVersion = installers[0].GetProperty("version").GetString() ?? "";
			if (installerVersion.Length == 0)
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.FabricInstallerMissing"));

			return new Uri(
				$"{FabricMetaBaseUrl}/loader/{Uri.EscapeDataString(gameVersion)}/" +
				$"{Uri.EscapeDataString(loaderVersion)}/{Uri.EscapeDataString(installerVersion)}/server/jar");
		}

		internal static async Task<Uri> GetForgeInstallerUriAsync(
			string selectedGameVersion,
			string selectedLoaderVersion,
			CancellationToken cancellationToken = default)
		{
			string gameVersion = await ResolveVersionIdAsync(selectedGameVersion, cancellationToken)
				.ConfigureAwait(false);
			IReadOnlyList<string> compatibleBuilds = await GetForgeLoaderVersionsAsync(
				gameVersion,
				cancellationToken).ConfigureAwait(false);
			string forgeVersion = ResolveSelectedBuild(selectedLoaderVersion, compatibleBuilds, ForgeLoader);
			IReadOnlyList<string> artifactVersions = await GetForgeArtifactVersionsAsync(cancellationToken)
				.ConfigureAwait(false);
			string? artifactVersion = artifactVersions.FirstOrDefault(version =>
				TryExtractForgeLoaderVersion(version, gameVersion, out string build) &&
				build.Equals(forgeVersion, StringComparison.OrdinalIgnoreCase));
			if (artifactVersion == null)
				throw new InvalidOperationException(
					LocalizationManager.Get("Minecraft.Metadata.ForgeMetadataMissing", forgeVersion, gameVersion));

			string escapedArtifactVersion = Uri.EscapeDataString(artifactVersion);

			return new Uri(
				$"{ForgeMavenBaseUrl}/{escapedArtifactVersion}/forge-{escapedArtifactVersion}-installer.jar");
		}

		internal static async Task<Uri> GetNeoForgeInstallerUriAsync(
			string selectedGameVersion,
			string selectedLoaderVersion,
			CancellationToken cancellationToken = default)
		{
			string gameVersion = await ResolveVersionIdAsync(selectedGameVersion, cancellationToken)
				.ConfigureAwait(false);
			IReadOnlyList<string> compatibleBuilds = await GetNeoForgeLoaderVersionsAsync(
				gameVersion,
				cancellationToken).ConfigureAwait(false);
			string neoForgeVersion = ResolveSelectedBuild(
				selectedLoaderVersion,
				compatibleBuilds,
				NeoForgeLoader);
			if (gameVersion == "1.20.1")
				return new Uri($"{LegacyNeoForgeBaseUrl}/1.20.1-{neoForgeVersion}/forge-1.20.1-{neoForgeVersion}-installer.jar");
			string escapedVersion = Uri.EscapeDataString(neoForgeVersion);
			return new Uri(
				$"{NeoForgeMavenBaseUrl}/{escapedVersion}/neoforge-{escapedVersion}-installer.jar");
		}

		internal static bool IsNeoForgeCompatibleVersion(string? gameVersion)
		{
			string value = gameVersion?.Trim() ?? string.Empty;
			if (value.Equals("latest", StringComparison.OrdinalIgnoreCase))
				return true;

			if (!Version.TryParse(value, out var version) || version.Revision >= 0)
				return false;

			return version.Major >= 26 || (version.Major == 1 &&
				(version.Minor == 21 || version.Minor == 20 && version.Build is >= 1 and <= 6));
		}

		private static async Task<IReadOnlyList<string>> GetForgeLoaderVersionsAsync(
			string gameVersion,
			CancellationToken cancellationToken)
		{
			if (!Version.TryParse(gameVersion, out var number) || number < new Version(1, 5, 2)) return [];
			IReadOnlyList<string> artifactVersions = await GetForgeArtifactVersionsAsync(cancellationToken)
				.ConfigureAwait(false);
			return ForgeBuilds(artifactVersions, gameVersion);
		}

		private static async Task<IReadOnlyList<string>> GetNeoForgeLoaderVersionsAsync(
			string gameVersion,
			CancellationToken cancellationToken)
		{
			if (!IsNeoForgeCompatibleVersion(gameVersion))
				return [];

			var catalog = await GetNeoForgeCatalogAsync(cancellationToken).ConfigureAwait(false);
			return catalog.TryGetValue(gameVersion, out var release) ? release.Builds : [];
		}

		internal static async Task<IReadOnlyDictionary<string, NeoForgeRelease>> GetNeoForgeCatalogAsync(
			CancellationToken cancellationToken = default)
		{
			if (_cachedNeoForgeCatalog != null &&
				DateTime.UtcNow < _neoForgeCatalogExpiresUtc)
			{
				return _cachedNeoForgeCatalog;
			}

			await NeoForgeCatalogLock.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if (_cachedNeoForgeCatalog != null &&
					DateTime.UtcNow < _neoForgeCatalogExpiresUtc)
				{
					return _cachedNeoForgeCatalog;
				}

				var versions = await LoadMavenVersionsAsync(
					$"{NeoForgeMavenBaseUrl}/maven-metadata.xml",
					cancellationToken).ConfigureAwait(false);
				var catalog = BuildNeoForgeCatalog(versions);
				// Before 20.2 NeoForge shipped under a different Maven coordinate.
				try
				{
					var legacy = await LoadMavenVersionsAsync(
						$"{LegacyNeoForgeBaseUrl}/maven-metadata.xml", cancellationToken).ConfigureAwait(false);
					var builds = ForgeBuilds(legacy, "1.20.1");
					if (builds.Count > 0)
						catalog.Add("1.20.1", new("1.20.1", builds));
				}
				catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
					ex is HttpRequestException or XmlException or TaskCanceledException)
				{
					// The independent legacy repository must not take the current catalog offline.
				}
				_cachedNeoForgeCatalog = catalog;
				_neoForgeCatalogExpiresUtc = DateTime.UtcNow.AddMinutes(30);
				return _cachedNeoForgeCatalog;
			}
			finally
			{
				NeoForgeCatalogLock.Release();
			}
		}

		internal sealed record NeoForgeRelease(string GameVersion, IReadOnlyList<string> Builds)
		{
			public string BuildLine => Builds[0][..Builds[0].LastIndexOf('.')] + ".x";
			public bool HasStable => !Builds[0].EndsWith("-beta", StringComparison.OrdinalIgnoreCase);
			public bool HasBeta => Builds[^1].EndsWith("-beta", StringComparison.OrdinalIgnoreCase);
		}

		internal static Dictionary<string, NeoForgeRelease> BuildNeoForgeCatalog(
			IEnumerable<string> versions)
		{
			List<(string Game, string Version, int Number, bool Beta)> builds = [];
			foreach (string version in versions.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				bool beta = version.EndsWith("-beta", StringComparison.OrdinalIgnoreCase);
				string numeric = beta ? version[..^5] : version;
				if (!Version.TryParse(numeric, out Version? parts) || parts.ToString() != numeric)
					continue;

				// minor.patch.build targets 1.minor[.patch]. From 26 onward the hotfix is
				// explicit, even for an unpatched game (26.4.0.build targets 26.4).
				if (parts is { Major: 21, Build: >= 0, Revision: -1 } or
					{ Major: 20, Minor: >= 2 and <= 6, Build: >= 0, Revision: -1 })
				{
					string game = parts.Minor == 0 ? "1.21" : $"1.{parts.Major}.{parts.Minor}";
					builds.Add((game, version, parts.Build, beta));
				}
				else if (parts is { Major: >= 26, Revision: >= 0 })
				{
					string game = parts.ToString(parts.Build == 0 ? 2 : 3);
					builds.Add((game, version, parts.Revision, beta));
				}
			}

			// "latest" selects the first entry. Retain betas for pinned servers and modpacks.
			return builds.GroupBy(build => build.Game).ToDictionary(
				group => group.Key,
				group => new NeoForgeRelease(group.Key, group.OrderBy(build => build.Beta)
					.ThenByDescending(build => build.Number)
					.Select(build => build.Version)
					.ToArray()));
		}

		private static async Task<IReadOnlyList<string>> LoadMavenVersionsAsync(
			string metadataUrl,
			CancellationToken cancellationToken)
		{
			string xml = await HttpClient.GetStringAsync(metadataUrl, cancellationToken)
				.ConfigureAwait(false);
			XmlReaderSettings settings = new()
			{
				DtdProcessing = DtdProcessing.Prohibit,
				XmlResolver = null
			};

			using StringReader stringReader = new(xml);
			using XmlReader xmlReader = XmlReader.Create(stringReader, settings);
			XDocument document = XDocument.Load(xmlReader, LoadOptions.None);
			return document
				.Descendants("version")
				.Select(element => element.Value.Trim())
				.Where(version => version.Length > 0)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();
		}

		private static async Task<IReadOnlyList<string>> GetForgeArtifactVersionsAsync(
			CancellationToken cancellationToken)
		{
			if (_cachedForgeArtifactVersions != null && DateTime.UtcNow < _forgeCatalogExpiresUtc)
				return _cachedForgeArtifactVersions;

			await ForgeCatalogLock.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if (_cachedForgeArtifactVersions != null && DateTime.UtcNow < _forgeCatalogExpiresUtc)
					return _cachedForgeArtifactVersions;

				_cachedForgeArtifactVersions = await LoadMavenVersionsAsync(
					$"{ForgeMavenBaseUrl}/maven-metadata.xml", cancellationToken).ConfigureAwait(false);
				_forgeCatalogExpiresUtc = DateTime.UtcNow.AddMinutes(30);
				return _cachedForgeArtifactVersions;
			}
			finally
			{
				ForgeCatalogLock.Release();
			}
		}

		private static bool TryExtractForgeLoaderVersion(
			string artifactVersion,
			string gameVersion,
			out string loaderVersion)
		{
			string standardPrefix = gameVersion + "-";
			string unobfuscatedPrefix = "default-" + gameVersion + "-";
			string prefix = artifactVersion.StartsWith(
				unobfuscatedPrefix,
				StringComparison.OrdinalIgnoreCase)
				? unobfuscatedPrefix
				: standardPrefix;

			if (!artifactVersion.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				loaderVersion = "";
				return false;
			}

			loaderVersion = artifactVersion[prefix.Length..];
			return IsBuildId(loaderVersion) && char.IsAsciiDigit(loaderVersion[0]);
		}

		internal static string ResolveSelectedBuild(
			string? selectedVersion,
			IReadOnlyList<string> compatibleBuilds,
			string loaderName)
		{
			loaderName = RequireLoader(loaderName);
			if (loaderName == VanillaLoader) return "Official";
			if (compatibleBuilds.Count == 0)
				throw new InvalidOperationException(LocalizationManager.Get("Minecraft.Metadata.CompatibleBuildMissing", loaderName));

			string selected = selectedVersion?.Trim() ?? "";
			if (!IsBuildId(selected))
				throw new InvalidOperationException(LocalizationManager.Get("ServerSetup.Validation.MinecraftLoaderRequired"));

			string? exact = compatibleBuilds.FirstOrDefault(
				build => build.Equals(selected, StringComparison.OrdinalIgnoreCase));
			if (exact == null && loaderName == ForgeLoader && !selected.Contains('-'))
			{
				// Old Forge manifests omit the branch suffix on the Maven artifact.
				var branches = compatibleBuilds.Where(build => build.StartsWith(selected + "-", StringComparison.Ordinal))
					.Take(2).ToArray();
				if (branches.Length == 1) return branches[0];
			}
			if (exact == null)
				throw new InvalidOperationException(
					LocalizationManager.Get("Minecraft.Metadata.BuildIncompatible", loaderName, selected));

			return exact;
		}

		private static int ResolveJavaMajor(JsonElement versionMetadata, string version)
		{
			if (versionMetadata.TryGetProperty("javaVersion", out JsonElement javaVersion) &&
				javaVersion.TryGetProperty("majorVersion", out JsonElement majorVersion) &&
				majorVersion.TryGetInt32(out int javaMajor) && javaMajor > 0)
			{
				return javaMajor;
			}

			string[] versionParts = version.Split('.');
			if (versionParts.Length > 0 && int.TryParse(versionParts[0], out int calendarMajor) && calendarMajor >= 26)
				return 25;
			if (!TryParseReleaseVersion(version, out int minor, out int patch))
				return 8;
			if (minor > 20 || (minor == 20 && patch >= 5))
				return 21;
			if (minor >= 18)
				return 17;
			if (minor == 17)
				return 16;

			return 8;
		}

		private static bool TryParseReleaseVersion(string version, out int minor, out int patch)
		{
			minor = 0;
			patch = 0;
			string[] parts = version.Split('.');
			if (parts.Length < 2 || parts[0] != "1" || !int.TryParse(parts[1], out minor))
				return false;

			if (parts.Length > 2)
				int.TryParse(parts[2].Split('-')[0], out patch);
			return true;
		}

		private static HttpClient CreateHttpClient()
		{
			HttpClient client = new()
			{
				Timeout = TimeSpan.FromSeconds(30)
			};
			client.DefaultRequestHeaders.UserAgent.ParseAdd($"Synix-Control-Panel/{Application.ProductVersion}");
			return client;
		}
	}
}

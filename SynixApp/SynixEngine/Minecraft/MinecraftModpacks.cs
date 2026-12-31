// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace Synix_Control_Panel.SynixEngine.Minecraft;

internal sealed class MinecraftPreparedPack : IDisposable, IAsyncDisposable
{
	internal MinecraftStaging Staging { get; } = new();
	internal string Name { get; set; } = "";
	internal string Version { get; set; } = "";
	internal bool LooseFiles { get; set; }
	internal string Kind => LooseFiles ? "mods" : "pack:" + Name;
	internal List<string> Notes { get; } = [];
	internal List<MinecraftFileChange> Changes { get; } = [];
	internal void Freeze(GameServer server)
	{
		Changes.AddRange(Staging.Changes(server));
		if (LooseFiles) return;
		// A repeat import updates only the same pack's previously managed JARs.
		// Never remove custom configs, worlds, or files modified outside this transaction.
		MinecraftChangeReceipt? previous = MinecraftContentTransactions.History(server)
			.FirstOrDefault(item => item.Kind == "pack:" + Name && item.State == "Applied");
		if (previous == null) return;
		foreach (MinecraftChangedFile file in previous.Files.Where(file => file.After != null &&
			(file.Path.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) ||
			 file.Path.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase)) &&
			file.Path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) && !Staging.Files.ContainsKey(file.Path)))
		{
			if (MinecraftContentTransactions.HashFile(ModPathSafety.Resolve(server.InstallPath, file.Path)) != file.After)
				throw MinecraftContentTransactions.Error("Changed");
			Changes.Add(new(file.Path, null, null, file.After));
		}
	}
	public void Dispose() => Staging.Dispose();
	public ValueTask DisposeAsync() => new(Task.Run(Dispose));
}

internal static partial class MinecraftModpacks
{
	private static readonly HashSet<string> ContentRoots = new(StringComparer.OrdinalIgnoreCase)
		{ "mods", "plugins", "config", "defaultconfigs", "kubejs", "scripts" };
	private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
		{ ".exe", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".wsf", ".wsh", ".hta", ".lnk", ".url", ".msi", ".msp", ".scr", ".reg", ".dll" };
	private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
		{ Timeout = TimeSpan.FromMinutes(3) };

	internal static bool IsExecutableFile(string path) => ExecutableExtensions.Contains(Path.GetExtension(path));

	internal static bool IsContentPath(string path)
	{
		if (!ModPathSafety.IsSafeRelativePath(path) || IsExecutableFile(path)) return false;
		string[] parts = path.Replace('\\', '/').Split('/');
		if (parts.Length < 2 || !ContentRoots.Contains(parts[0])) return false;
		string extension = Path.GetExtension(path).ToLowerInvariant();
		if (parts[0].Equals("mods", StringComparison.OrdinalIgnoreCase)) return parts.Length == 2 && extension == ".jar";
		if (parts[0].Equals("plugins", StringComparison.OrdinalIgnoreCase) && parts.Length == 2 && extension == ".jar") return true;
		if (extension == ".js") return parts[0].Equals("kubejs", StringComparison.OrdinalIgnoreCase);
		return extension is not (".jar" or ".class");
	}

	internal static Task<MinecraftPreparedPack> PrepareAsync(GameServer server, string path,
		IProgress<string>? progress = null, CancellationToken token = default, bool includeOptional = false) =>
		PrepareFilesAsync(server, [path], progress, token, includeOptional);

	internal static async Task<MinecraftPreparedPack> PrepareFilesAsync(GameServer server, IReadOnlyList<string> paths,
		IProgress<string>? progress = null, CancellationToken token = default, bool includeOptional = false)
	{
		if (!MinecraftControlProfile.IsJava(server)) throw MinecraftContentTransactions.Error("JavaOnly");
		if (paths.Count is 0 or > 5000) throw MinecraftContentTransactions.Error("Size");
		if (paths.Count == 1 && Directory.Exists(paths[0]))
		{
			// Only direct add-ons. Never recurse into worlds, backups or server libraries.
			string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths[0]));
			ModPathSafety.EnsureNoLinks(folder);
			string child = ModPathSafety.Resolve(folder, MinecraftAddOnTarget.Require(server).Folder);
			if (Directory.Exists(child)) folder = child;
			paths = Directory.EnumerateFiles(folder, "*.jar", SearchOption.TopDirectoryOnly).Take(5001).ToArray();
			if (paths.Count == 0) throw MinecraftContentTransactions.Error("PackEmpty");
			if (paths.Count > 5000) throw MinecraftContentTransactions.Error("Size");
		}
		bool jars = paths.All(path => path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase));
		if (paths.Count > 1 && paths.Any(path => Path.GetExtension(path).ToLowerInvariant() is not (".zip" or ".jar")))
			throw MinecraftContentTransactions.Error("Layout");
		string file = paths[0];
		MinecraftPreparedPack pack = new() { Name = paths.Count > 1 ? $"{paths.Count} JARs" : Path.GetFileNameWithoutExtension(file) };
		try
		{
			if (jars || paths.Count > 1)
			{
				// A batch has one dependency review and one undo record. It cannot
				// remove files from a previously managed pack.
				pack.LooseFiles = true;
				int entries = 0;
				foreach (string source in paths)
				{
					token.ThrowIfCancellationRequested();
					ModPathSafety.EnsureNoLinks(source);
					using var input = File.OpenRead(source);
					if (source.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
					{
						AddLooseJar(server, pack, Path.GetFileName(source), input, input.Length);
						continue;
					}
					if (input.Length > MinecraftStaging.MaxTotalBytes) throw MinecraftContentTransactions.Error("Size");
					using var zip = new ZipArchive(input, ZipArchiveMode.Read);
					MinecraftStaging.ValidateArchive(zip);
					entries += zip.Entries.Count;
					if (entries > MinecraftStaging.MaxFiles) throw MinecraftContentTransactions.Error("Size");
					if (MinecraftPackTarget.Index(zip) != null || zip.GetEntry("pack.mcmeta") != null)
						throw MinecraftContentTransactions.Error("Layout");
					int before = pack.Staging.Files.Count;
					ReadServerZip(server, zip, pack, token, addOnsOnly: true);
					if (pack.Staging.Files.Count == before) throw MinecraftContentTransactions.Error("PackEmpty");
				}
				if (paths.Count > 1) pack.Name = $"{pack.Staging.Files.Count} JARs";
			}
			else
			{
				ModPathSafety.EnsureNoLinks(file);
				if (new FileInfo(file).Length > MinecraftStaging.MaxTotalBytes) throw MinecraftContentTransactions.Error("Size");
				using ZipArchive zip = ZipFile.OpenRead(file);
				MinecraftStaging.ValidateArchive(zip);
				ZipArchiveEntry? index = MinecraftPackTarget.Index(zip);
				if (index?.Name == "modrinth.index.json")
					await ReadMrpackAsync(server, zip, index, pack, progress, token, includeOptional).ConfigureAwait(false);
				else if (index != null)
					await ReadCurseForgeAsync(server, zip, index, pack, progress, token, includeOptional).ConfigureAwait(false);
				else if (file.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
					throw MinecraftContentTransactions.Error("Layout");
				else
					ReadServerZip(server, zip, pack, token);
			}
			token.ThrowIfCancellationRequested();
			if (pack.Staging.Files.Count == 0) throw MinecraftContentTransactions.Error("PackEmpty");
			pack.Freeze(server);
			return pack;
		}
		catch { pack.Dispose(); throw; }
	}

	private static void AddLooseJar(GameServer server, MinecraftPreparedPack pack, string name, Stream input, long length)
	{
		string path = MinecraftAddOnTarget.Require(server).Folder + "/" + name;
		if (!IsContentPath(path)) throw MinecraftContentTransactions.Error("Layout");
		CheckTarget(server, path);
		pack.Staging.Add(path, input, length);
		// A server distribution can contain installer and launcher JARs beside the real mods.
		// Inspect metadata only, without executing the JAR or trusting its filename.
		string staged = pack.Staging.Files[path];
		bool recognized;
		using (var jar = ZipFile.OpenRead(staged))
			recognized = MinecraftCompatibility.HasMetadata(jar);
		if (!recognized)
		{
			pack.Staging.Files.Remove(path);
			File.Delete(staged);
			pack.Notes.Add(name);
		}
	}

	private static void CheckTarget(GameServer server, string path)
	{
		if ((path.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) ||
			path.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase)) &&
			!path.StartsWith(MinecraftAddOnTarget.Require(server).Folder + "/", StringComparison.OrdinalIgnoreCase))
			throw MinecraftContentTransactions.Error("LoaderMismatch");
	}

	private static void ReadServerZip(GameServer server, ZipArchive zip, MinecraftPreparedPack pack, CancellationToken token,
		bool addOnsOnly = false)
	{
		string[] names = zip.Entries.Where(entry => entry.Name.Length > 0).Select(entry => entry.FullName.Replace('\\', '/'))
			.Where(path => !path.StartsWith("__MACOSX/", StringComparison.Ordinal) && !path.EndsWith(".DS_Store", StringComparison.Ordinal)).ToArray();
		if (names.Length == 0) throw MinecraftContentTransactions.Error("PackEmpty");
		string[] roots = names.Where(name => name.Contains('/')).Select(name => name.Split('/')[0])
			.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
		string wrapper = roots.Length == 1 && !ContentRoots.Contains(roots[0]) &&
			roots[0] is not ("world" or "libraries" or "versions" or "client-overrides" or "overrides" or "server-overrides")
			? roots[0] + "/" : "";
		string Normalize(string name) => name.StartsWith(wrapper, StringComparison.OrdinalIgnoreCase) ? name[wrapper.Length..] : name;
		bool structured = names.Select(Normalize).Any(path => path.StartsWith("mods/", StringComparison.OrdinalIgnoreCase)
			|| path.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase));
		pack.LooseFiles = addOnsOnly || !structured;
		// Server ZIPs can also contain an unwrapped overrides tree.
		bool overrides = names.Select(Normalize).Any(path => path.StartsWith("overrides/", StringComparison.Ordinal) ||
			path.StartsWith("server-overrides/", StringComparison.Ordinal));
		if (addOnsOnly && overrides) throw MinecraftContentTransactions.Error("Layout");
		foreach (ZipArchiveEntry entry in zip.Entries)
		{
			token.ThrowIfCancellationRequested();
			if (entry.Name.Length == 0) continue;
			string path = Normalize(entry.FullName.Replace('\\', '/'));
			if (path.StartsWith("overrides/") || path.StartsWith("server-overrides/")) continue;
			if (!structured && !path.Contains('/') && path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
			{
				using Stream jar = entry.Open();
				AddLooseJar(server, pack, path, jar, entry.Length);
				continue;
			}
			if (!IsContentPath(path)) { pack.Notes.Add(path); continue; }
			CheckTarget(server, path);
			using Stream input = entry.Open();
			if (addOnsOnly)
			{
				if (!path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) throw MinecraftContentTransactions.Error("Layout");
				AddLooseJar(server, pack, Path.GetFileName(path), input, entry.Length);
			}
			else pack.Staging.Add(path, input, entry.Length);
		}
		if (overrides) ReadOverrides(server, zip, pack, token, wrapper + "overrides/", wrapper + "server-overrides/");
	}

	private static async Task ReadMrpackAsync(GameServer server, ZipArchive zip, ZipArchiveEntry index,
		MinecraftPreparedPack pack, IProgress<string>? progress, CancellationToken token, bool includeOptional)
	{
		using JsonDocument document = JsonDocument.Parse(MinecraftStaging.ReadSmall(index));
		JsonElement root = document.RootElement;
		if (root.GetProperty("formatVersion").GetInt32() != 1 || root.GetProperty("game").GetString() != "minecraft")
			throw MinecraftContentTransactions.Error("Layout");
		pack.Name = root.GetProperty("name").GetString() ?? "";
		pack.Version = root.GetProperty("versionId").GetString() ?? "";
		if (pack.Name.Length is 0 or > 200 || pack.Version.Length > 100) throw MinecraftContentTransactions.Error("Layout");
		ValidateDependencies(server, root.GetProperty("dependencies"));
		if (root.GetProperty("files").GetArrayLength() > 10000) throw MinecraftContentTransactions.Error("Size");
		List<Download> downloads = [];
		foreach (JsonElement file in root.GetProperty("files").EnumerateArray())
		{
			token.ThrowIfCancellationRequested();
			string path = file.GetProperty("path").GetString() ?? "";
			if (!ModPathSafety.IsSafeRelativePath(path)) throw MinecraftContentTransactions.Error("Layout");
			if (file.TryGetProperty("env", out JsonElement environment) && environment.TryGetProperty("server", out JsonElement support))
			{
				if (support.GetString() == "unsupported") { pack.Notes.Add(path); continue; }
				if (support.GetString() is not ("required" or "optional")) throw MinecraftContentTransactions.Error("Layout");
				if (support.GetString() == "optional" && !includeOptional) { pack.Notes.Add(path); continue; }
			}
			if (!IsContentPath(path)) { pack.Notes.Add(path); continue; }
			CheckTarget(server, path);
			long length = file.GetProperty("fileSize").GetInt64();
			if (length < 0 || length > MinecraftStaging.MaxFileBytes) throw MinecraftContentTransactions.Error("Size");
			string hash = file.GetProperty("hashes").GetProperty("sha512").GetString() ?? "";
			if (hash.Length != 128 || !hash.All(Uri.IsHexDigit)) throw MinecraftContentTransactions.Error("Layout");
			Uri? url = file.GetProperty("downloads").EnumerateArray()
				.Select(value => Uri.TryCreate(value.GetString(), UriKind.Absolute, out Uri? uri) ? uri : null)
				.FirstOrDefault(uri => uri != null && IsAllowedDownload(uri));
			if (url == null) throw MinecraftContentTransactions.Error("DownloadSource");
			downloads.Add(new(path, url, length, hash));
		}
		await DownloadAllAsync(pack, downloads, progress, token).ConfigureAwait(false);
		string prefix = index.FullName[..^index.Name.Length];
		ReadOverrides(server, zip, pack, token, prefix + "overrides/", prefix + "server-overrides/");
	}

	internal sealed record Download(string Path, Uri Url, long Size, string Hash, bool CurseForge = false);

	internal static async Task DownloadAllAsync(MinecraftPreparedPack pack, List<Download> files,
		IProgress<string>? progress, CancellationToken token, HttpClient? client = null)
	{
		HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
		long size = 0;
		foreach (var file in files)
		{
			if (file.Size is <= 0 or > MinecraftStaging.MaxFileBytes ||
				(size += file.Size) > MinecraftStaging.MaxTotalBytes) throw MinecraftContentTransactions.Error("Size");
			if (!paths.Add(file.Path.Replace('\\', '/'))) throw MinecraftContentTransactions.Error("Layout");
		}
		await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token },
			async (file, cancellation) =>
			{
				progress?.Report(file.Path);
				string temp = ModPathSafety.Resolve(pack.Staging.Root, Guid.NewGuid().ToString("N"));
				try
				{
					await DownloadAsync(file.Url, temp, file.Size, file.Hash, cancellation, client, curseForge: file.CurseForge)
						.ConfigureAwait(false);
					lock (pack.Staging) pack.Staging.AdoptDownload(file.Path, temp, file.Size);
				}
				finally { if (File.Exists(temp)) File.Delete(temp); }
			}).ConfigureAwait(false);
	}

	private static void ReadOverrides(GameServer server, ZipArchive zip, MinecraftPreparedPack pack,
		CancellationToken token, params string[] layers)
	{
		// Server overrides win over common files. Client overrides are never imported.
		foreach (string layer in layers)
			foreach (ZipArchiveEntry entry in zip.Entries)
			{
				token.ThrowIfCancellationRequested();
				string path = entry.FullName.Replace('\\', '/');
				if (entry.Name.Length == 0 || !path.StartsWith(layer, StringComparison.Ordinal)) continue;
				path = path[layer.Length..];
				if (!IsContentPath(path)) { pack.Notes.Add(path); continue; }
				CheckTarget(server, path);
				using Stream input = entry.Open();
				pack.Staging.Add(path, input, entry.Length, replace: true);
			}
	}

	internal static void ValidateDependencies(GameServer server, JsonElement dependencies) =>
		MinecraftPackTarget.Modrinth(dependencies).Validate(server);

	internal static bool IsAllowedDownload(Uri uri) =>
		uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
		uri.Host is "cdn.modrinth.com" or "github.com" or "raw.githubusercontent.com" or "gitlab.com" or
			"release-assets.githubusercontent.com" or "objects.githubusercontent.com";

	internal static async Task DownloadAsync(Uri url, string path, long length, string expectedHash, CancellationToken token, HttpClient? client = null, bool curseForge = false)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
		deadline.CancelAfter(TimeSpan.FromMinutes(3));
		for (int redirects = 0; redirects <= 5; redirects++)
		{
			if (!(curseForge ? IsCurseForgeDownload(url) : IsAllowedDownload(url))) throw MinecraftContentTransactions.Error("DownloadSource");
			using HttpResponseMessage response = await (client ?? Client).GetAsync(url, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
			if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location != null)
			{ url = new Uri(url, response.Headers.Location); continue; }
			response.EnsureSuccessStatusCode();
			if (response.Content.Headers.ContentLength is long declared && declared != length) throw MinecraftContentTransactions.Error("Size");
			using Stream input = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
			using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write);
			using IncrementalHash hash = IncrementalHash.CreateHash(curseForge ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA512);
			byte[] buffer = new byte[81920];
			long received = 0;
			int count;
			while ((count = await input.ReadAsync(buffer, deadline.Token).ConfigureAwait(false)) != 0)
			{
				if ((received += count) > length) throw MinecraftContentTransactions.Error("Size");
				hash.AppendData(buffer, 0, count);
				await output.WriteAsync(buffer.AsMemory(0, count), deadline.Token).ConfigureAwait(false);
			}
			if (received != length || !Convert.ToHexString(hash.GetHashAndReset()).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
				throw MinecraftContentTransactions.Error("DownloadHash");
			return;
		}
		throw MinecraftContentTransactions.Error("DownloadSource");
	}
}

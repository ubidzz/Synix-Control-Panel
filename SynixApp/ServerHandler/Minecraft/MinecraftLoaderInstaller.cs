// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using static Synix_Control_Panel.SynixApp.ServerHandler.MinecraftMetadataService;

namespace Synix_Control_Panel.SynixApp.ServerHandler;

internal static class MinecraftLoaderInstaller
{
	private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
	{
		MaxResponseContentBufferSize = 32 * 1024 * 1024,
		Timeout = TimeSpan.FromMinutes(2)
	};

	internal static string Launcher(string loader) =>
		loader == QuiltLoader ? "quilt-server-launch.jar" : "fabric-server-launch.jar";

	internal static async Task InstallAsync(string directory, string java, string game, string loader, string build)
	{
		if (!NeedsFullInstaller(loader, build) || !IsBuildId(game) || !IsBuildId(build)) throw Unavailable();
		bool quilt = loader == QuiltLoader;
		string meta = quilt ? QuiltMetaBaseUrl : FabricMetaBaseUrl;
		using var feed = JsonDocument.Parse(await Client.GetStringAsync(meta + "/installer").ConfigureAwait(false));
		var row = feed.RootElement.EnumerateArray().First(entry => quilt
			? !entry.GetProperty("version").GetString()!.Contains('-')
			: entry.GetProperty("stable").GetBoolean());
		string version = row.GetProperty("version").GetString() ?? "";
		if (!IsBuildId(version)) throw Unavailable();
		string url = quilt
			? $"https://maven.quiltmc.org/repository/release/org/quiltmc/quilt-installer/{version}/quilt-installer-{version}.jar"
			: $"https://maven.fabricmc.net/net/fabricmc/fabric-installer/{version}/fabric-installer-{version}.jar";
		string hash = quilt ? row.GetProperty("hashes").GetProperty("sha256").GetString() ?? ""
			: (await Client.GetStringAsync(url + ".sha256").ConfigureAwait(false)).Trim().Split(' ')[0];
		byte[] bytes = await Client.GetByteArrayAsync(url).ConfigureAwait(false);
		byte[] digest = SHA256.HashData(bytes);
		if (!Convert.ToHexString(digest).Equals(hash, StringComparison.OrdinalIgnoreCase))
			throw new InvalidDataException(LocalizationManager.Get("Installer.Activity.ChecksumFailed"));

		string file = Path.Combine(Path.GetTempPath(), $"synix-loader-{Guid.NewGuid():N}.jar");
		await using (var installer = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None,
			81920, FileOptions.Asynchronous))
		{
			await installer.WriteAsync(bytes).ConfigureAwait(false);
		}
		try
		{
			using var locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
			if (!SHA256.HashData(locked).SequenceEqual(digest)) throw Unavailable();
			await RunAsync(directory, java, file, loader, game, build).ConfigureAwait(false);
		}
		finally { File.Delete(file); }
	}

	private static async Task RunAsync(string directory, string java, string file, string loader, string game, string build)
	{
		bool quilt = loader == QuiltLoader;
		var start = new ProcessStartInfo(java)
		{
			WorkingDirectory = directory, CreateNoWindow = true, UseShellExecute = false,
			RedirectStandardOutput = true, RedirectStandardError = true
		};
		string[] arguments = quilt
			? ["-jar", file, "install", "server", game, build, "--install-dir=."]
			: ["-jar", file, "server", "-loader", build, "-mcversion", game, "-dir", "."];
		foreach (var argument in arguments) start.ArgumentList.Add(argument);
		using var process = Process.Start(start) ?? throw Unavailable();
		using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
		try
		{
			await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
				process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
				process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			if (!process.HasExited) process.Kill(entireProcessTree: true);
			throw;
		}
		if (process.ExitCode != 0 || !File.Exists(Path.Combine(directory, Launcher(loader)))) throw Unavailable();
	}

	private static InvalidOperationException Unavailable() => new(LocalizationManager.Get("MinecraftWorkspace.Error.Runtime"));
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using Synix_Control_Panel.SynixEngine.ModManagement;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftControlCenter;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal static class MinecraftModInstaller
{
	internal static MinecraftAddOnTarget? InstalledTarget(GameServer server) =>
		Directory.Exists(server.InstallPath) ? MinecraftAddOnTarget.For(server) : null;

	internal static bool CanImport(string[] files) => files.Length > 0 &&
		(files.All(file => Path.GetExtension(file).ToLowerInvariant() is ".jar" or ".zip") ||
		 files.Length == 1 && (Path.GetExtension(files[0]).ToLowerInvariant() is ".zip" or ".mrpack" || Directory.Exists(files[0])));

	internal static async Task<bool> InstallAsync(Form owner, GameServer server, bool includeOptional,
		IProgress<string>? progress = null, CancellationToken token = default, string[]? files = null,
		MinecraftCatalogChoice? catalog = null)
	{
		ModPackageManager.EnsureStopped(server);
		if (!Directory.Exists(server.InstallPath))
			throw new DirectoryNotFoundException(LocalizationManager.Get("GameLogs.Error.ServerFolderMissing"));
		if (ModSecurityScanner.IsCurrentProcessElevated())
			throw new InvalidOperationException(LocalizationManager.Get("ModManager.Error.ElevatedProcess"));
		MinecraftAddOnTarget.Require(server);
		if (files == null && catalog == null)
		{
			using OpenFileDialog picker = new()
			{
				Title = Get("Select", server.MinecraftLoader, server.GameVersion),
				Filter = Get("Filter"),
				CheckFileExists = true, Multiselect = true
			};
			if (picker.ShowDialog(owner) != DialogResult.OK) return false;
			files = picker.FileNames;
		}
		if (catalog == null && !CanImport(files!)) throw new InvalidDataException(Get("BatchHint"));
		string notice = files is { Length: > 1 } ? Get("BatchNotice", files.Length, server.MinecraftLoader, server.GameVersion) :
			catalog == null ? TextFor("PackNotice") :
			Get("CatalogNotice", Path.GetFileName(catalog.Version.Download.Path), Get(catalog.Catalog.Kind == MinecraftContentKind.Modpack ? "PackFiles" : catalog.Required ? "AlsoRequired" : "OnlySelected"));
		if (LocalizedMessageBox.Show(owner, notice, TextFor("ImportPack"),
			MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
		var target = MinecraftInstalledRuntime.Capture(server);
		await Task.Run(() => MinecraftContentTransactions.EnsureReadyToStart(server), token);
		progress?.Report(Get("Downloading"));
		await using var pack = await Task.Run(() => catalog == null
			? MinecraftModpacks.PrepareFilesAsync(server, files!, progress, token, includeOptional)
			: catalog.Catalog.PrepareAsync(server, catalog.Version, catalog.Catalog.Kind == MinecraftContentKind.Modpack ? includeOptional : catalog.Required, progress, token), token);
		progress?.Report(Get("Checking"));
		string antivirus = await Task.Run(() => ModSecurityScanner.ReviewMinecraftContentAsync(pack.Staging.Root, token), token);
		progress?.Report(TextFor("Checks"));
		var review = await Task.Run(() => MinecraftCompatibility.Review(server, pack, token), token);
		token.ThrowIfCancellationRequested();
		if (owner.IsDisposed || owner.Disposing) return false;
		List<string> notes = review.Findings.OrderByDescending(f => f.DefiniteProblem)
			.Select(f => (f.DefiniteProblem ? "✖  " : "⚠  ") + f.Area + "  ·  " + f.Detail).ToList();
		notes.Add(antivirus);
		notes.AddRange(pack.Notes.Select(file => TextFor("Skipped", file)));
		string title = (pack.Name + " " + pack.Version).Trim();
		using MinecraftChangePreview preview = new($"{title}    ·    {new MinecraftPackTarget(target.Version, target.Loader, target.Build)}",
			pack.Changes, notes, !review.Findings.Any(f => f.DefiniteProblem), review.Versions);
		if (preview.ShowDialog(owner) != DialogResult.OK) return false;
		token.ThrowIfCancellationRequested();
		if (target != MinecraftInstalledRuntime.Capture(server)) throw MinecraftContentTransactions.Error("RuntimeMismatch");
		progress?.Report(Get("Apply"));
		await Task.Run(() => MinecraftContentTransactions.Apply(server, title, pack.Kind, pack.Changes), token);
		return true;
	}
}

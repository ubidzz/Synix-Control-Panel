// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using Synix_Control_Panel.SynixEngine.ModManagement;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftControlCenter;
using static Synix_Control_Panel.SynixEngine.Core;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed partial class ModPluginManager
{
	private readonly MinecraftAddOnTarget? _minecraftTarget;
	private MinecraftChangeReceipt? _lastImport;
	private ModernSettingsButton? _chooseFolder, _checkFiles, _cancelImport;
	private CheckBox? _includeOptional;
	private Panel? _minecraftActions;
	private Label? _loaderDescription, _destinationDescription;
	private CancellationTokenSource? _pendingImport;

	private bool IsMinecraftProfile => MinecraftControlProfile.IsJava(_server) &&
		_profileBox.SelectedItem is ModSystemProfile { Id: "minecraft-addons" };
	private bool UsesMinecraftManager => _minecraftTarget != null && IsMinecraftProfile;

	private void ConfigureMinecraftControls(Panel workflow, Control supportCard)
	{
		_loaderDescription = Heading($"{_server.MinecraftLoader} {_server.MinecraftLoaderVersion}".Trim(), 404, 130, 250, 30, 10);
		_destinationDescription = Heading(_minecraftTarget!.Folder + "/", 668, 130, 238, 30, 10);
		_loaderDescription.AutoEllipsis = true;
		Controls.AddRange([_loaderDescription, _destinationDescription]);
		_chooseFolder = Button(Get("ChooseFolder"), 220, 702, 142);
		_chooseFolder.Name = "minecraftImportFolder";
		_chooseFolder.Click += async (_, _) => await ImportMinecraftAsync(folder: true);
		Controls.Add(_chooseFolder);
		_minecraftActions = new Panel { Dock = DockStyle.Fill, BackColor = SettingsPalette.Input };
		_includeOptional = new CheckBox { Name = "includeOptionalPackFiles", Text = TextFor("IncludeOptional"),
			Location = new(16, 10), AutoSize = true, ForeColor = SettingsPalette.PrimaryText };
		_checkFiles = Button(TextFor("Checks"), 971, 2, 205);
		_checkFiles.Name = "minecraftCheckAddOns";
		_checkFiles.Anchor = AnchorStyles.Top | AnchorStyles.Right;
		_checkFiles.Click += async (_, _) => await CheckMinecraftAsync();
		_cancelImport = Button(TextFor("CancelOperation"), 827, 2, 134);
		_cancelImport.Name = "minecraftCancelImport";
		_cancelImport.Anchor = AnchorStyles.Top | AnchorStyles.Right;
		_cancelImport.Click += (_, _) =>
		{
			_cancelImport.Enabled = false;
			_pendingImport?.Cancel();
		};
		workflow.Controls.Add(_minecraftActions);
		_minecraftActions.BringToFront();
		_minecraftActions.Controls.AddRange([_includeOptional, _checkFiles, _cancelImport]);
		foreach (Control area in new[] { supportCard, _supportTitle, _supportDetails, _grid })
		{
			area.AllowDrop = true;
			area.DragEnter += (_, e) => e.Effect = DropFiles(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
			area.DragDrop += async (_, e) =>
			{
				if (DropFiles(e) is { } files) await ImportMinecraftAsync(files);
			};
		}
	}

	private string[]? DropFiles(DragEventArgs e) => !_busy && UsesMinecraftManager && _installFile.Enabled &&
		e.Data?.GetData(DataFormats.FileDrop) is string[] files && MinecraftModInstaller.CanImport(files) ? files : null;

	private bool ShowMinecraftInstructions()
	{
		if (!IsMinecraftProfile) return false;
		if (!Directory.Exists(_server.InstallPath))
		{
			_supportTitle.ForeColor = SettingsPalette.Warning;
			_supportTitle.Text = LocalizationManager.Get("GameLogs.Error.ServerFolderMissing");
			_supportDetails.Text = LocalizationManager.Get("ModManager.NoFilesChanged");
			return true;
		}
		_supportTitle.ForeColor = _minecraftTarget == null ? SettingsPalette.Warning : SettingsPalette.Accent;
		_supportTitle.Text = _minecraftTarget == null ? Get("NoJars") : Get(_minecraftTarget.Plugins ? "DropPlugins" : "DropMods");
		_supportDetails.Text = _minecraftTarget == null ? Get("NeedRuntime") :
			_server.Status != StatusManager.GetStatus(ServerState.Stopped) ? Get("ReadOnly") :
			Get("DropInfo", _server.MinecraftLoader, _server.GameVersion, _minecraftTarget.Folder);
		return true;
	}

	private void UpdateMinecraftControls(bool stopped)
	{
		if (_minecraftActions != null)
		{
			bool active = UsesMinecraftManager;
			foreach (Label step in _minecraftActions.Parent!.Controls.OfType<Label>()) step.Visible = !active;
			_minecraftActions.Visible = _chooseFolder!.Visible = active;
			_loaderDescription!.Visible = active && _profiles.Count == 1;
			_profileBox.Visible = !active || _profiles.Count > 1;
			_destinationDescription!.Visible = active;
			_targetBox.Visible = !active;
		}
		if (!IsMinecraftProfile) return;
		if (_minecraftTarget == null)
		{
			_installFile.Enabled = _browseCatalog.Enabled = false;
			_openFolder.Enabled &= Directory.Exists(_server.InstallPath);
			return;
		}
		_targetBox.Enabled = false;
		_installFile.Text = Get("ChooseFile");
		_installFile.Enabled &= !_scanFailed;
		_chooseFolder!.Enabled = _includeOptional!.Enabled = _installFile.Enabled;
		_browseCatalog.Text = Get("Browse");
		_browseCatalog.Enabled = _installFile.Enabled && MinecraftMetadataService.IsBuildId(_server.GameVersion);
		_checkFiles!.Enabled = !_busy && !_scanFailed;
		_cancelImport!.Visible = _pendingImport != null;
		_cancelImport.Enabled = _pendingImport is { IsCancellationRequested: false };
		if (_lastImport != null || SelectedItem()?.CanRemove != true)
		{
			_remove.Text = Get("Undo");
			_remove.Enabled = _lastImport != null && stopped && _installFile.Enabled;
		}
	}

	private IReadOnlyList<ModInventoryItem> ReadMinecraftVersions(IReadOnlyList<ModInventoryItem> items)
	{
		if (items.Count == 0) return items;
		var versions = MinecraftCompatibility.Scan(_server).AddOns.Where(addOn => !addOn.Bundled)
			.GroupBy(addOn => addOn.File, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(group => group.Key, group => string.Join(", ", group.Select(a => a.Version).Distinct()),
				StringComparer.OrdinalIgnoreCase);
		return items.Select(item => versions.TryGetValue(item.RelativePath.Replace('\\', '/'), out string? version) &&
			!string.IsNullOrWhiteSpace(version) && version != "?" ? item with { Version = version } : item).ToArray();
	}

	private MinecraftChangeReceipt? LatestMinecraftImport() =>
		MinecraftContentTransactions.History(_server).FirstOrDefault(receipt => receipt.State == "Applied" &&
			(receipt.Kind == "mods" || receipt.Kind.StartsWith("pack:", StringComparison.Ordinal)));

	private async Task ImportMinecraftAsync(string[]? files = null, bool folder = false, bool browse = false)
	{
		if (_busy || !UsesMinecraftManager || !_installFile.Enabled) return;
		using var cancellation = new CancellationTokenSource();
		try
		{
			MinecraftCatalogChoice? choice = null;
			if (browse)
			{
				using MinecraftCatalogDialog catalog = new(_server);
				if (catalog.ShowDialog(this) != DialogResult.OK || catalog.Selection == null) return;
				choice = catalog.Selection;
			}
			if (folder)
			{
				using FolderBrowserDialog picker = new() { Description = Get("FolderInfo", _minecraftTarget!.Folder),
					UseDescriptionForTitle = true, ShowNewFolderButton = false };
				if (picker.ShowDialog(this) != DialogResult.OK) return;
				files = [picker.SelectedPath];
			}
			_pendingImport = cancellation;
			SetBusy(true);
			UseWaitCursor = false;
			Progress<string> progress = new(message =>
			{
				if (_pendingImport != cancellation || IsDisposed) return;
				_inventorySummary.Text = message;
				if (message == Get("Apply")) _cancelImport!.Enabled = false;
			});
			bool applied = await MinecraftModInstaller.InstallAsync(this, _server, _includeOptional!.Checked,
				progress, cancellation.Token, files, choice);
			_pendingImport = null;
			if (!applied) { RenderInventory(); return; }
			_search.Clear();
			await RefreshInventory(duringOperation: true);
			if (!_scanFailed) _inventorySummary.Text = Get("ImportDone");
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			_inventorySummary.Text = TextFor("Cancelled");
		}
		catch (Exception error)
		{
			RenderInventory();
			PlainEnglishErrorDialog.ShowError(this, TextFor("ImportPack"), error.Message);
		}
		finally
		{
			_pendingImport = null;
			SetBusy(false);
		}
	}

	private async Task CheckMinecraftAsync()
	{
		if (_busy) return;
		try
		{
			SetBusy(true, "ModManager.Inventory.Scanning");
			var report = await Task.Run(() => MinecraftCompatibility.Scan(_server));
			using MinecraftChangePreview preview = new(TextFor("Checks"), report);
			preview.ShowDialog(this);
		}
		catch (Exception error) { PlainEnglishErrorDialog.ShowError(this, TextFor("Checks"), error.Message); }
		finally { SetBusy(false); RenderInventory(); }
	}

	private async Task UndoMinecraftAsync(MinecraftChangeReceipt receipt)
	{
		using MinecraftChangePreview preview = new(Get("Undo") + "  ·  " + receipt.Title,
			receipt.Files.Select(file => new MinecraftFileChange(file.Path,
				file.Before == null ? null : "previous", file.Before, file.After)).ToArray(), [TextFor("UndoNotice")]);
		if (preview.ShowDialog(this) != DialogResult.OK) return;
		try
		{
			SetBusy(true, "ModManager.Progress.Removing");
			await Task.Run(() => MinecraftContentTransactions.Undo(_server, receipt.Id));
			await RefreshInventory(duringOperation: true);
			if (!_scanFailed) _inventorySummary.Text = Get("Undone");
		}
		catch (Exception error)
		{
			RenderInventory();
			PlainEnglishErrorDialog.ShowError(this, Get("Undo"), error.Message);
		}
		finally { SetBusy(false); }
	}
}

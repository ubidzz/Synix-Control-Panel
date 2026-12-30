// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using Synix_Control_Panel.SynixEngine.ModManagement;
using static Synix_Control_Panel.SynixEngine.Core;
using static Synix_Control_Panel.SynixEngine.Minecraft.MinecraftContentKind;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed partial class MinecraftControlCenter
{
	private readonly FlowLayoutPanel _categories = new();
	private readonly Label _libraryHelp = new(), _libraryCount = new();
	private readonly List<MinecraftLibraryItem> _library = [];
	private readonly TextBox _filter = new();
	private readonly Label _profilePath = new() { Width = 490, Height = 42 };
	private TableLayoutPanel _libraryHeader = null!;
	private ModernSettingsButton _chooseProfile = null!, _importFolder = null!;
	private ModernSettingsButton _toggle = null!, _catalog = null!, _install = null!, _advanced = null!, _check = null!;
	private MinecraftContentKind _kind;
	private MinecraftInstalledRuntime? _libraryIdentity;
	private string? _client;
	private string? _completion;
	private readonly bool _elevated = ModSecurityScanner.IsCurrentProcessElevated();
	private bool _folderExists;
	private bool IsVisual => _kind is Shader or Resource;

	private void BuildLibrary()
	{
		var tab = new TabPage(Get("Library")) { Name = "Mods", BackColor = SettingsPalette.Window };
		_tabs.TabPages.Add(tab);
		var layout = Table(0);
		layout.Padding = new(6, 2, 4, 0);
		layout.RowCount = 6;
		layout.RowStyles.Clear();
		foreach (int height in new[] { 54, 60, 80, 54, 0, 54 })
			layout.RowStyles.Add(height > 0 ? new(SizeType.Absolute, height) : new(SizeType.Percent, 100));
		tab.Controls.Add(layout);
		var top = _libraryHeader = Table(0, 168, 144, 153);
		Place(top, Caption(new() { Text = Get("Library") }, 17, true), 0, gap: 0);
		_catalog = Button("Catalog", () => ImportContentAsync(true), cancellable: true, caption: Get("Browse"));
		_install = Button("ImportPack", () => ImportContentAsync(false), cancellable: true, caption: Get("ChooseFile"));
		_catalog.UseAccentStyle = true;
		Place(top, _catalog, 1);
		Place(top, _install, 2);
		_importFolder = Button("ImportDirectory", async () =>
		{
			using var picker = new FolderBrowserDialog
			{
				Description = Get("FolderInfo", MinecraftAddOnTarget.Require(Server).Folder),
				UseDescriptionForTitle = true, ShowNewFolderButton = false
			};
			if (picker.ShowDialog(this) == DialogResult.OK)
				await ImportContentAsync(false, [picker.SelectedPath]);
		}, cancellable: true, caption: Get("ChooseFolder"));
		Place(top, _importFolder, 3);
		Place(layout, top, 0, gap: 0);
		_categories.WrapContents = false;
		_categories.AutoScroll = true;
		_categories.Name = "minecraftCategories";
		Place(layout, _categories, 0, 1, 0);

		var instructions = new ModernSettingsCard { Padding = new(12, 6, 12, 6) };
		var guidance = Table(0);
		Place(guidance, Caption(_libraryHelp, 10), 0);
		_libraryHelp.Name = "minecraftContentHint";
		instructions.Controls.Add(guidance);
		Place(layout, instructions, 0, 2, 1);
		var searchRow = Table(67, 0, 195);
		Place(searchRow, Caption(new() { Text = Get("Search") }, 10, true), 0);
		_filter.Name = "minecraftContentSearch";
		_filter.PlaceholderText = _filter.AccessibleName = Get("FindContent");
		_filter.TextChanged += (_, _) => FillLibrary();
		Place(searchRow, InputCard(_filter, 260), 1, gap: 6);
		Place(searchRow, Caption(_libraryCount, 9), 2);
		_libraryCount.TextAlign = ContentAlignment.MiddleRight;
		Place(layout, searchRow, 0, 3, 0);
		DataGridView grid = Grid("Mods", "File", "AddOnId", "Version", "Loader", "Status");
		grid.Columns["File"]!.FillWeight = 160;
		grid.Columns["Status"]!.FillWeight = 120;
		grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
		Place(layout, grid, 0, 4, 1);
		foreach (Control drop in new Control[] { grid, instructions, _libraryHelp })
		{
			drop.AllowDrop = true;
			drop.DragEnter += (_, e) => e.Effect = !_busy && e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 }
				? DragDropEffects.Copy : DragDropEffects.None;
			drop.DragDrop += async (_, e) =>
			{
				if (!_busy && e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
					await RunAsync(() => ImportContentAsync(false, files), cancellable: true);
			};
		}
		_optionalMods = new CheckBox { AutoSize = true, Text = TextFor("IncludeOptional"), Margin = new(8, 15, 4, 4) };
		_advanced = Button("ManageAddOns", async () =>
		{
			using ModPluginManager dialog = new(Server);
			dialog.ShowDialog(this);
			await RefreshPageAsync();
		}, caption: Get("Manage"));
		_toggle = Button("ContentToggle", ToggleAsync, cancellable: true, caption: Get("Disable"));
		_toggle.Width = 112;
		_check = Button("Checks", ShowCompatibilityAsync, caption: Get("Check"));
		var actions = new FlowLayoutPanel { WrapContents = false, AutoScroll = true };
		_chooseProfile = Button("ClientFolder", async () =>
		{
			string? folder = PickClientProfile(Server);
			if (folder == null) return;
			_client = folder;
			await LoadLibraryAsync();
		}, caption: Get("LocalAction"));
		actions.Controls.AddRange([_advanced, _toggle, _check, _optionalMods, _chooseProfile, Caption(_profilePath, 9)]);
		Place(layout, actions, 0, 5, 0);
		ResetCategories();
	}

	private void ResetCategories()
	{
		_libraryIdentity = MinecraftInstalledRuntime.Capture(Server);
		while (_categories.Controls.Count > 0) _categories.Controls[0].Dispose();
		var choices = Enum.GetValues<MinecraftContentKind>().Where(kind => MinecraftPacks.Supports(Server, kind)).ToArray();
		_kind = choices.First();
		foreach (var choice in choices)
		{
			var pill = new ModernSettingsButton { Text = Get(MinecraftPacks.Label(Server, choice)),
				Name = "minecraftCategory" + choice, Height = 36, Margin = new Padding(1, 8, 7, 0), Tag = choice };
			pill.Width = Math.Clamp(TextRenderer.MeasureText(pill.Text, pill.Font).Width + 24, 82, 170);
			pill.Click += async (_, _) =>
			{
				if (_busy || choice == _kind) return;
				_kind = choice;
				await RunAsync(LoadLibraryAsync);
			};
			_categories.Controls.Add(pill);
		}
	}

	private bool CanInstallSelection() => !_busy && _folderExists &&
		!_elevated &&
		(IsVisual || Server.Status == StatusManager.GetStatus(ServerState.Stopped));

	private bool CanToggleJar() => _kind is AddOn or Modpack && Selected<MinecraftLibraryItem>("Mods") is { Toggle: true } &&
		!_elevated;

	private void UpdateLibraryAvailability()
	{
		if (_catalog == null || Unavailable || _tabs.SelectedTab?.Name != "Mods" || !MinecraftPacks.Supports(Server, _kind)) return;
		bool jars = _kind is AddOn or Modpack;
		_optionalMods.Enabled = !_busy;
		_chooseProfile.Visible = _profilePath.Visible = IsVisual;
		_profilePath.Text = _client ?? Get("NoClient");
		_tips.SetToolTip(_profilePath, _profilePath.Text);
		bool stopped = Server.Status == StatusManager.GetStatus(ServerState.Stopped);
		_categories.Enabled = _filter.Enabled = !_busy;
		foreach (ModernSettingsButton category in _categories.Controls)
			category.UseAccentStyle = Equals(category.Tag, _kind);
		_catalog.Visible = _kind != Bedrock;
		_libraryHeader.ColumnStyles[1].Width = _kind == Bedrock ? 0 : 168;
		_libraryHeader.ColumnStyles[3].Width = jars ? 153 : 0;
		_catalog.Enabled = CanInstallSelection() && MinecraftMetadataService.IsBuildId(Server.GameVersion);
		_install.UseAccentStyle = !_catalog.Enabled;
		_advanced.Visible = _toggle.Visible = _check.Visible = _importFolder.Visible = jars;
		_optionalMods.Visible = jars && MinecraftAddOnTarget.For(Server) is { Plugins: false };
		_toggle.Text = Get(Selected<MinecraftLibraryItem>("Mods")?.File.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) == true ? "Enable" : "Disable");
		_libraryHelp.Text = _elevated ? LocalizationManager.Get("ModManager.Error.ElevatedProcess") :
			!_folderExists ? LocalizationManager.Get("GameLogs.Error.ServerFolderMissing") :
			!stopped && !IsVisual ? Get("ReadOnly") :
			_kind != Bedrock && !MinecraftMetadataService.IsBuildId(Server.GameVersion) ? Get("ExactRelease") :
			Get("Guide" + MinecraftPacks.Label(Server, _kind), Server.MinecraftLoader, Server.GameVersion);
		_tips.SetToolTip(_libraryHelp, _libraryHelp.Text);
	}

	private async Task LoadLibraryAsync()
	{
		if (_libraryIdentity != MinecraftInstalledRuntime.Capture(Server)) ResetCategories();
		var grid = _grids["Mods"];
		bool jars = _kind is AddOn or Modpack;
		grid.Columns["Loader"]!.HeaderText = jars ? TextFor("Loader") : Get("Folder");
		grid.Columns["File"]!.HeaderText = _kind == Bedrock ? Get("PackName") : TextFor("File");
		grid.Columns["AddOnId"]!.HeaderText = jars ? TextFor("AddOnId") : Get("PackId");
		grid.Columns["AddOnId"]!.Visible = grid.Columns["Version"]!.Visible = jars || _kind == Bedrock;
		_library.Clear();
		_filter.Clear();
		FillLibrary();
		UpdateLibraryAvailability();
		var server = Server;
		var kind = _kind;
		var token = _cancellation?.Token ?? default;
		var (exists, items) = await Task.Run(() =>
		{
			bool found = Directory.Exists(server.InstallPath);
			return (found, found ? MinecraftLibrary.List(server, kind, _client, token) : new List<MinecraftLibraryItem>());
		}, token);
		_folderExists = exists;
		if (Unavailable) return;
		_library.AddRange(items);
		FillLibrary();
	}

	private string LibraryEmptyText() => Get(_filter.Text.Length != 0 ? "NoMatches" : IsVisual && _client == null
		? "ClientEmpty" : "LibraryEmpty");

	private void FillLibrary()
	{
		if (Unavailable || !_grids.TryGetValue("Mods", out var grid)) return;
		string query = _filter.Text.Trim();
		grid.SuspendLayout();
		try
		{
			grid.Rows.Clear();
			var rows = new List<DataGridViewRow>();
			foreach (var item in _library)
			{
				if (query.Length > 0 && !item.File.Contains(query, StringComparison.OrdinalIgnoreCase) &&
					!item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) && !item.Version.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
				var row = new DataGridViewRow { Tag = item, MinimumHeight = 44 };
				string status = item.Status is "Registered" or "Disabled" or "Installed" ? Get(item.Status) : item.Status;
				row.CreateCells(grid, item.File, item.Id, item.Version, item.Type, status);
				rows.Add(row);
			}
			if (rows.Count > 0) grid.Rows.AddRange(rows.ToArray());
			_libraryCount.Text = Get("Count", _library.Count, rows.Count);
			grid.Invalidate();
		}
		finally { grid.ResumeLayout(); }
		UpdateActionAvailability();
	}

	private async Task ToggleAsync()
	{
		if (Selected<MinecraftLibraryItem>("Mods") is not { Toggle: true } item) return;
		var server = Server;
		var target = MinecraftInstalledRuntime.Capture(server);
		var token = _cancellation!.Token;
		bool enabling = item.File.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
		await using var staging = new MinecraftStaging();
		var changes = await Task.Run(() => MinecraftLibrary.ToggleChanges(server, item.File, staging), token);
		List<string> notes = [Get("ToggleInfo")];
		if (enabling)
			notes.Add(await Task.Run(() => ModSecurityScanner.ReviewMinecraftContentAsync(staging.Root, token), token));
		var check = await Task.Run(() => MinecraftCompatibility.Scan(server, changes, token), token);
		notes.AddRange(check.Findings.Select(f => f.Area + "  ·  " + f.Detail));
		token.ThrowIfCancellationRequested();
		using MinecraftChangePreview preview = new(_toggle.Text + "  ·  " + item.File, changes,
			notes, !enabling || !check.Findings.Any(f => f.DefiniteProblem));
		if (preview.ShowDialog(this) != DialogResult.OK) return;
		if (target != MinecraftInstalledRuntime.Capture(Server)) throw MinecraftContentTransactions.Error("RuntimeMismatch");
		token.ThrowIfCancellationRequested();
		_cancel.Visible = false;
		await Task.Run(() => MinecraftContentTransactions.Apply(server, item.File, "toggle", changes));
		await LoadLibraryAsync();
	}

	private string? PickClientProfile(GameServer server)
	{
		using var folder = new FolderBrowserDialog { Description = Get("PickClient"), UseDescriptionForTitle = true,
			ShowNewFolderButton = false, InitialDirectory = _client ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft") };
		return folder.ShowDialog(this) == DialogResult.OK ? MinecraftPacks.ClientRoot(folder.SelectedPath, server.InstallPath) : null;
	}

	private async Task ImportContentAsync(bool browse, string[]? files = null)
	{
		var server = Server;
		var token = _cancellation!.Token;
		MinecraftCatalogChoice? choice = null;
		if (browse)
		{
			using var dialog = new MinecraftCatalogDialog(server, kind: _kind);
			if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Selection == null) return;
			choice = dialog.Selection;
		}
		if (files == null && choice == null)
		{
			using OpenFileDialog picker = new()
			{
				Filter = Get(_kind == Bedrock ? "BedrockFilter" : "JavaFilter"),
				CheckFileExists = true, Multiselect = _kind is AddOn or Modpack
			};
			if (picker.ShowDialog(this) != DialogResult.OK) return;
			files = picker.FileNames;
		}
		if (files is { Length: > 0 })
		{
			if (files.Length > 1 && !MinecraftModInstaller.CanImport(files)) throw new InvalidDataException(Get("BatchHint"));
			var detected = files.Length == 1 ? await Task.Run(() => MinecraftPacks.Detect(server, files[0]), token) : AddOn;
			if (!MinecraftPacks.Supports(server, detected)) throw new InvalidDataException(Get("NeedRuntime"));
			if (!(_kind == Modpack && detected == AddOn) && _kind != detected)
			{
				_kind = detected;
				await LoadLibraryAsync();
			}
		}
		if (_kind is AddOn or Modpack)
		{
			bool installed;
			using (var progress = TrackInstall(server, Get("Downloading")))
				installed = await MinecraftModInstaller.InstallAsync(this, server, _optionalMods.Checked, progress, token, files, choice);
			if (installed)
			{
				await LoadLibraryAsync();
				_completion = Get("ImportDone");
			}
			return;
		}

		if (files is { Length: > 1 }) throw MinecraftContentTransactions.Error("Layout");
		if (_elevated)
			throw new InvalidOperationException(LocalizationManager.Get("ModManager.Error.ElevatedProcess"));
		Uri? offer = null;
		bool required = false;
		if (_kind == Resource)
		{
			using MinecraftResourceDestination destination = new(choice?.Version.Download.Url,
				server.Status == StatusManager.GetStatus(ServerState.Stopped));
			if (destination.ShowDialog(this) != DialogResult.OK) return;
			offer = destination.Offer;
			required = destination.Required;
		}
		string? client = null;
		if (IsVisual && offer == null)
		{
			client = _client ?? PickClientProfile(server);
			if (client == null) return;
		}

		await using var scratch = new MinecraftStaging();
		_status.Text = Get("Downloading");
		string file = choice == null ? files![0] : await choice.Catalog.DownloadPackAsync(server, choice.Version, scratch, token);
		_status.Text = Get("Checking");
		await using var plan = await Task.Run(() => MinecraftPackPlan.Prepare(server, _kind, file, client, offer, required, token), token);
		var scan = await Task.Run(() => ModSecurityScanner.ReviewMinecraftContentAsync(plan.StagingRoot, token), token);
		token.ThrowIfCancellationRequested();
		var notes = new List<string> { scan, Get("TrustPack") };
		if (offer != null) notes.Add(Get(required ? "RequireUrl" : "OfferUrl", offer.AbsoluteUri));
		else if (client != null) notes.Add(Get("ClientPath", client));
		else notes.Add(Get("WorldPath", MinecraftPacks.World(server)));
		if (choice?.Version.Required.Count > 0) notes.Add(Get("MoreRequired", choice.Version.Required.Count));
		using var review = new MinecraftChangePreview(Get(MinecraftPacks.Label(server, _kind)) + "  ·  " + plan.Name, plan.Changes, notes);
		if (review.ShowDialog(this) != DialogResult.OK) return;
		token.ThrowIfCancellationRequested();
		_status.Text = Get("Apply");
		_cancel.Visible = false;
		if (!ReferenceEquals(server, Server)) throw MinecraftContentTransactions.Error("Changed");
		await Task.Run(() => plan.Apply(server));
		if (client != null) _client = client;
		await LoadLibraryAsync();
		_completion = Get(client == null ? "ImportDone" : _kind == Shader ? "ShaderDone" : "ResourceDone");
	}
}

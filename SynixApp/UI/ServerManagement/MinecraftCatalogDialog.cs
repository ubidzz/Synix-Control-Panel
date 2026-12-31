// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed record MinecraftCatalogChoice(MinecraftModrinthCatalog Catalog, MinecraftCatalogVersion Version, bool Required);

internal sealed class MinecraftCatalogDialog : Form
{
	private readonly MinecraftModrinthCatalog _catalog;
	private readonly TextBox _query = new() { Name = "modrinthQuery", MaxLength = 100, PlaceholderText = Get("Prompt"),
		Dock = DockStyle.Fill, BackColor = SettingsPalette.Input, ForeColor = SettingsPalette.PrimaryText, Margin = new Padding(4, 9, 10, 0) };
	private readonly DataGridView _projects = new()
	{
		Name = "modrinthProjects", Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
		AllowUserToDeleteRows = false, AllowUserToResizeRows = false, MultiSelect = false, RowHeadersVisible = false,
		SelectionMode = DataGridViewSelectionMode.FullRowSelect, RowTemplate = { Height = 44 }, AutoGenerateColumns = false
	};
	private readonly ModernSettingsComboBox _versions = new() { Name = "modrinthVersions", Dock = DockStyle.Fill,
		DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = Get("Release"), Margin = new Padding(3, 4, 12, 3) };
	private readonly CheckBox _required = new() { AutoSize = true, Text = Get("IncludeRequired"), Checked = true, Anchor = AnchorStyles.Left };
	private readonly ModernSettingsButton _next = ActionButton("Next");
	private readonly ModernSettingsButton _previous = ActionButton("Previous");
	private readonly ModernSettingsButton _download = ActionButton("Download", true);
	private readonly Label _status = Info(Get("SearchInfo"));
	private readonly Label _pageNumber = Info("");
	private int _page;
	private string _term = "";
	private CancellationTokenSource? _request;
	private bool _changingResults;

	internal MinecraftCatalogChoice? Selection { get; private set; }

	internal MinecraftCatalogDialog(GameServer server, HttpClient? client = null, MinecraftContentKind kind = MinecraftContentKind.AddOn)
	{
		_catalog = new(server, client, kind);
		Text = Get("Browse");
		ClientSize = new(1000, 680);
		MinimumSize = new(850, 590);
		StartPosition = FormStartPosition.CenterParent;
		ShowInTaskbar = false;
		BackColor = SettingsPalette.Window;
		ForeColor = SettingsPalette.PrimaryText;
		Font = new Font("Segoe UI", 10F);
		TableLayoutPanel body = Rows(48, 52, 0, 46, 54, 46, 52, 52);
		body.Padding = new Padding(22, 16, 22, 16);
		Controls.Add(body);
		var heading = Info(Get(MinecraftPacks.Label(server, kind)) + "   /   " +
			(kind is MinecraftContentKind.AddOn or MinecraftContentKind.Modpack
				? new MinecraftPackTarget(server.GameVersion, server.MinecraftLoader, server.MinecraftLoaderVersion).ToString()
				: "Minecraft " + server.GameVersion));
		heading.Font = new Font("Segoe UI", 14, FontStyle.Bold);
		heading.ForeColor = SettingsPalette.PrimaryText;
		body.Controls.Add(heading, 0, 0);
		var search = ActionButton("Search", true);
		body.Controls.Add(Row((_query, 0), (search, 142)), 0, 1);
		foreach (var (column, weight) in new[] { ("Project", 30), ("Author", 19), ("Description", 51) })
			_projects.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = Get(column), FillWeight = weight,
				AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.NotSortable });
		GridStyler.DarkTheme(_projects);
		GridStyler.ApplyDashboardTheme(_projects);
		body.Controls.Add(_projects, 0, 2);
		_required.Visible = _previous.Enabled = _next.Enabled = _download.Enabled = _versions.Enabled = false;
		body.Controls.Add(Row((_pageNumber, 0), (_previous, 124), (_next, 115)), 0, 3);
		body.Controls.Add(_status, 0, 4);
		body.Controls.Add(Row((Info(Get("Release")), 82), (_versions, 0), (_required, 337)), 0, 5);
		body.Controls.Add(Info(Get(kind == MinecraftContentKind.AddOn ? "ReviewInfo" : "PackReview")), 0, 6);
		var cancel = ActionButton("Cancel");
		cancel.DialogResult = DialogResult.Cancel;
		body.Controls.Add(Row((new Panel(), 0), (cancel, 125), (_download, 239)), 0, 7);
		AcceptButton = search;
		CancelButton = cancel;
		search.Click += async (_, _) => { _term = _query.Text.Trim(); await SearchAsync(0); };
		_previous.Click += async (_, _) => await SearchAsync(_page - 1);
		_next.Click += async (_, _) => await SearchAsync(_page + 1);
		_projects.SelectionChanged += async (_, _) =>
		{
			if (_changingResults || !_projects.Enabled) return;
			if (_projects.SelectedRows.Count != 1 || _projects.SelectedRows[0].Tag is not MinecraftCatalogProject selected)
			{
				_request?.Cancel();
				ClearVersions();
				SetStatus(Get("Pick"));
				return;
			}
			await LoadVersionsAsync(selected);
		};
		_versions.SelectedIndexChanged += (_, _) =>
		{
			_download.Enabled = _versions.SelectedItem is MinecraftCatalogVersion;
			if (_versions.SelectedItem is not MinecraftCatalogVersion version) return;
			_required.Visible = kind == MinecraftContentKind.AddOn && version.Required.Count != 0;
			SetStatus(Get("Files", Path.GetFileName(version.Download.Path), version.Download.Size / 1_000_000d, version.Required.Count));
		};
		_download.Click += (_, _) =>
		{
			if (_versions.SelectedItem is not MinecraftCatalogVersion version ||
				_projects.SelectedRows.Count != 1 || _projects.SelectedRows[0].Tag is not MinecraftCatalogProject project ||
				project.Id != version.Project) return;
			Selection = new(_catalog, version, _required.Visible && _required.Checked);
			DialogResult = DialogResult.OK;
		};
		ThemeManager.Apply(this);
		Shown += async (_, _) =>
		{
			_query.Focus();
			if (_request == null && _projects.Rows.Count == 0 && _query.TextLength == 0)
				await SearchAsync(0);
		};
	}

	private async Task SearchAsync(int page)
	{
		if (page < 0) return;
		using var request = BeginRequest();
		_next.Enabled = _previous.Enabled = _projects.Enabled = false;
		_pageNumber.Text = "";
		_projects.Rows.Clear();
		try
		{
			var (items, more) = await _catalog.SearchAsync(_term, page, request.Token);
			if (request.IsCancellationRequested) return;
			_changingResults = true;
			try
			{
				foreach (var item in items)
					_projects.Rows[_projects.Rows.Add(item.Name, item.Author, item.Description)].Tag = item;
				_projects.CurrentCell = null;
				_projects.ClearSelection();
			}
			finally { _changingResults = false; }
			_page = page;
			_pageNumber.Text = Get("Page", page + 1);
			_next.Enabled = more;
			_previous.Enabled = page > 0;
			_projects.Enabled = true;
			SetStatus(Get(items.Length == 0 ? "NoResults" : "Pick"));
		}
		catch (Exception) when (request.IsCancellationRequested) { }
		catch (Exception) { SetStatus(Get("Retry"), true); }
		finally { if (_request == request) _request = null; }
	}

	private async Task LoadVersionsAsync(MinecraftCatalogProject project)
	{
		using var request = BeginRequest();
		try
		{
			var releases = await _catalog.VersionsAsync(project.Id, request.Token);
			if (request.IsCancellationRequested) return;
			if (releases.Length == 0) { SetStatus(Get("NoBuild"), true); return; }
			_versions.Items.AddRange(releases);
			_versions.Enabled = true;
			_versions.SelectedIndex = 0;
		}
		catch (Exception) when (request.IsCancellationRequested) { }
		catch (Exception) { SetStatus(Get("Retry"), true); }
		finally { if (_request == request) _request = null; }
	}

	private void ClearVersions()
	{
		_versions.Items.Clear();
		_download.Enabled = _versions.Enabled = _required.Visible = false;
	}

	private CancellationTokenSource BeginRequest()
	{
		_request?.Cancel();
		ClearVersions();
		SetStatus(Get("Working"));
		return _request = new CancellationTokenSource();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing) _request?.Cancel();
		base.Dispose(disposing);
	}

	private void SetStatus(string value, bool warning = false)
	{
		_status.Text = value;
		_status.ForeColor = warning ? SettingsPalette.Warning : SettingsPalette.Accent;
	}

	private static Label Info(string text) => new() { Dock = DockStyle.Fill, Text = text, UseMnemonic = false,
		AutoEllipsis = true, ForeColor = SettingsPalette.SecondaryText, TextAlign = ContentAlignment.MiddleLeft };

	private static ModernSettingsButton ActionButton(string key, bool primary = false) => new()
		{ Name = "modrinth" + key, Text = Get(key), Dock = DockStyle.Fill, UseAccentStyle = primary };

	private static TableLayoutPanel Rows(params int[] heights)
	{
		TableLayoutPanel layout = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = heights.Length };
		layout.ColumnStyles.Add(new(SizeType.Percent, 100));
		foreach (int height in heights) layout.RowStyles.Add(height == 0 ? new(SizeType.Percent, 100) : new(SizeType.Absolute, height));
		return layout;
	}

	private static TableLayoutPanel Row(params (Control Control, int Width)[] cells)
	{
		TableLayoutPanel row = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = cells.Length, RowCount = 1 };
		row.RowStyles.Add(new(SizeType.Percent, 100));
		foreach (var (control, width) in cells)
		{
			row.ColumnStyles.Add(width == 0 ? new(SizeType.Percent, 100) : new(SizeType.Absolute, width));
			row.Controls.Add(control);
		}
		return row;
	}
}

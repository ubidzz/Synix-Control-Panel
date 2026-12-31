// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

// One window owns the entire Minecraft workflow. Only the active page owns timers and event subscriptions.
internal sealed class MinecraftControlPanel : Form
{
	private readonly TableLayoutPanel _bar = new()
	{
		Dock = DockStyle.Top, Height = 66, ColumnCount = 3, RowCount = 1,
		Padding = new Padding(22, 10, 22, 10), BackColor = SettingsPalette.Sidebar
	};
	private readonly Panel _body = new() { Dock = DockStyle.Fill };
	private readonly ModernSettingsComboBox _servers = new()
	{
		Name = "minecraftServers", AccessibleName = Get("ServerSelector"), DropDownStyle = ComboBoxStyle.DropDownList,
		Dock = DockStyle.Left, Width = 416
	};
	private readonly ModernSettingsButton _new = new()
	{
		Name = "minecraftNewServer", Text = Get("NewServer"), Dock = DockStyle.Fill, UseAccentStyle = true
	};
	private readonly ModernSettingsButton _import = new()
	{
		Name = "minecraftImportServer", Text = Get("ImportServer"), Dock = DockStyle.Fill
	};
	private readonly Label _context = new()
	{
		Name = "minecraftSetupContext", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
		AutoEllipsis = true, UseMnemonic = false, Font = new Font("Segoe UI", 14, FontStyle.Bold)
	};
	private Control? _page;
	private GameServer? _selected;
	private bool _saving;
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<GameServer, Action<string?>, Task<bool>> InstallAsync { get; init; } =
		static (server, report) => Core.Instance.InstallMinecraftServerAsync(server, report);

	internal MinecraftControlPanel(GameServer? server = null, bool openLibrary = false, bool createNew = false)
	{
		if (server != null && !GameDatabase.IsMinecraft(server.Game)) throw new ArgumentException(nameof(server));
		Text = MinecraftControlCenter.TextFor("Title");
		Name = nameof(MinecraftControlPanel);
		StartPosition = FormStartPosition.CenterParent;
		ShowInTaskbar = false;
		MinimumSize = new Size(1080, 636);
		ClientSize = new Size(1220, Math.Min(876, Screen.FromPoint(Cursor.Position).WorkingArea.Height - 56));
		Font = new Font("Segoe UI", 10);
		BackColor = SettingsPalette.Window;
		ForeColor = SettingsPalette.PrimaryText;
		_bar.RowStyles.Add(new(SizeType.Percent, 100));
		_bar.ColumnStyles.Add(new(SizeType.Percent, 100));
		_bar.ColumnStyles.Add(new(SizeType.Absolute, 152));
		_bar.ColumnStyles.Add(new(SizeType.Absolute, 146));
		var selection = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 12, 0) };
		selection.Controls.AddRange([_context, _servers]);
		_bar.Controls.Add(selection, 0, 0);
		_bar.Controls.Add(_import, 1, 0);
		_bar.Controls.Add(_new, 2, 0);
		Controls.AddRange([_body, _bar]);
		ThemeManager.Apply(this);
		_servers.SelectionChangeCommitted += (_, _) =>
		{
			if (!Working && _servers.SelectedItem is ServerChoice item && !ReferenceEquals(item.Server, _selected))
				OpenServer(item.Server);
		};
		_new.Click += (_, _) => ChooseRuntime();
		_import.Click += (_, _) => ImportServer();
		_selected = server ?? MinecraftServers().FirstOrDefault();
		if (createNew || _selected == null) ChooseRuntime();
		else OpenServer(_selected, openLibrary);
	}

	private sealed record ServerChoice(GameServer Server)
	{
		public override string ToString() => Server.ServerName;
	}

	private static IEnumerable<GameServer> MinecraftServers() =>
		ServerRegistry.Servers.Where(server => GameDatabase.IsMinecraft(server.Game))
			.OrderBy(server => server.ServerName, StringComparer.CurrentCultureIgnoreCase);

	private bool Working => _saving || _page is MinecraftControlCenter { IsWorking: true } or MinecraftImportPage { IsImporting: true };

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (e.CloseReason == CloseReason.UserClosing && Working) e.Cancel = true;
		base.OnFormClosing(e);
	}

	private void UpdateActions()
	{
		bool managing = _page is MinecraftControlCenter;
		_bar.Visible = managing || _page is MinecraftRuntimeChoiceDialog;
		_bar.ColumnStyles[2].Width = managing ? 146 : 0;
		_servers.Visible = _new.Visible = managing;
		_context.Visible = !managing;
		_servers.Enabled = managing && !Working && _servers.Items.Count > 1;
		_new.Enabled = managing && !Working;
		_import.Enabled = (managing || _page is MinecraftRuntimeChoiceDialog) && !Working;
	}

	private void Display(Control page, string context = "")
	{
		_body.SuspendLayout();
		try
		{
			_page?.Dispose();
			_page = page;
			_context.Text = context;
			Text = MinecraftControlCenter.TextFor("Title");
			if (page is MinecraftServerSetup or MinecraftSetupProgress or MinecraftImportPage)
				Text += "   ·   " + context;
			if (page is Form child)
			{
				child.TopLevel = false;
				child.FormBorderStyle = FormBorderStyle.None;
				child.MinimumSize = Size.Empty;
			}
			page.Dock = DockStyle.Fill;
			_body.Controls.Add(page);
			UpdateActions();
			page.Show();
		}
		finally { _body.ResumeLayout(true); }
	}

	private void OpenServer(GameServer server, bool openLibrary = false, string? page = null)
	{
		_selected = server;
		_servers.BeginUpdate();
		try
		{
			_servers.Items.Clear();
			foreach (var item in MinecraftServers())
				_servers.Items.Add(new ServerChoice(item));
			var current = new ServerChoice(server);
			if (!_servers.Items.Contains(current)) _servers.Items.Add(current);
			_servers.SelectedItem = current;
		}
		finally { _servers.EndUpdate(); }
		var workspace = new MinecraftControlCenter(server, openLibrary, page, embedded: true);
		workspace.BusyChanged += UpdateActions;
		workspace.SetupRequested += automation =>
		{
			if (Working) return;
			string? previousPage = workspace.CurrentPage;
			BeginInvoke(() =>
			{
				if (!IsDisposed && _page == workspace && !Working && Core.Instance.CanEditServer(server))
					ShowSetup(new MinecraftServerSetup(server, automation), server, previousPage);
			});
		};
		Display(workspace);
	}

	// Allow the child to finish closing before replacing it, especially when saving triggers an install.
	private void AfterClose(Form child, Action next)
	{
		if (IsDisposed || Disposing || !IsHandleCreated) return;
		BeginInvoke(() => { if (!IsDisposed && !Disposing && _page == child) next(); });
	}

	private void ImportServer()
	{
		if (Working) return;
		var workspace = _page as MinecraftControlCenter;
		var previousPage = workspace?.CurrentPage;
		var import = new MinecraftImportPage();
		import.FormClosed += (_, _) => AfterClose(import, () =>
		{
			if (import.ImportedServer is { } imported) OpenServer(imported);
			else if (previousPage != null && _selected != null) OpenServer(_selected, page: previousPage);
			else ChooseRuntime();
		});
		Display(import, Get("ImportTitle"));
	}

	private void ChooseRuntime()
	{
		var picker = new MinecraftRuntimeChoiceDialog(embedded: true);
		picker.FormClosed += (_, _) => AfterClose(picker, () =>
		{
			if (picker.Choice.Length != 0) ShowSetup(new MinecraftServerSetup(picker.Choice));
			else if (_selected != null) OpenServer(_selected);
			else Close();
		});
		Display(picker, Get("NewServerInfo"));
	}

	private void ShowSetup(MinecraftServerSetup editor, GameServer? existing = null, string? previousPage = null)
	{
		editor.FormClosed += (_, _) =>
		{
			GameServer? saved = editor.DialogResult == DialogResult.OK ? editor.NewServer : null;
			AfterClose(editor, () =>
			{
				if (saved != null)
					_ = FinishSetupAsync(saved, existing == null, previousPage);
				else if (existing != null) OpenServer(existing, page: previousPage);
				else ChooseRuntime();
			});
		};
		Display(editor, existing == null ? Get("NewServerInfo") : Get("EditServerInfo", existing.ServerName));
	}

	private async Task FinishSetupAsync(GameServer server, bool install, string? previousPage)
	{
		_saving = true;
		string heading = Get(install ? "Installing" : "Saving", server.ServerName);
		var progress = new MinecraftSetupProgress(heading, install);
		Display(progress, server.ServerName);
		string? error = null;
		try
		{
			if (install)
			{
				if (!await InstallAsync(server, progress.Report))
					error = Get("InstallFailed");
			}
			else await Core.Instance.ApplyManagedServerSettingsAsync(server);
		}
		catch (Exception ex) { error = Core.SanitizeProblemReportText(ex.Message); }
		finally { _saving = false; }
		if (IsDisposed || Disposing) return;
		OpenServer(server, page: previousPage);
		if (error != null) LocalizedMessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
	}
}

internal sealed class MinecraftSetupProgress : TableLayoutPanel
{
	private readonly Label _status = new()
	{
		Name = "minecraftInstallStatus", Dock = DockStyle.Fill, UseMnemonic = false,
		ForeColor = SettingsPalette.Accent, TextAlign = ContentAlignment.MiddleLeft,
		AutoEllipsis = true, Text = Get("PreparingServer")
	};

	internal MinecraftSetupProgress(string heading, bool install = true)
	{
		Name = "minecraftSetupProgress";
		if (!install) _status.Text = Get("WritingServerSettings");
		Padding = new Padding(44, 0, 44, 0);
		ColumnCount = 1;
		RowCount = 5;
		ColumnStyles.Add(new(SizeType.Percent, 100));
		RowStyles.Add(new(SizeType.Percent, 40));
		RowStyles.Add(new(SizeType.Absolute, 160));
		RowStyles.Add(new(SizeType.Absolute, 88));
		RowStyles.Add(new(SizeType.Absolute, 14));
		RowStyles.Add(new(SizeType.Percent, 60));
		var banner = new MinecraftLandscape { Dock = DockStyle.Fill };
		banner.Describe(heading, Get("KeepOpen"));
		Controls.Add(banner, 0, 1);
		Controls.Add(_status, 0, 2);
		Controls.Add(new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee }, 0, 3);
	}

	internal void Report(string? message)
	{
		if (!IsDisposed && message != null) _status.Text = message;
	}
}

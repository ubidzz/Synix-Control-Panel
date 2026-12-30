// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using Synix_Control_Panel.SynixApp.FileFolderHandler;
using static Synix_Control_Panel.SynixEngine.Core;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed partial class MinecraftControlCenter
{
	private readonly MinecraftLandscape _landscape = new();
	private readonly Label _players = new(), _uptime = new(), _memory = new(), _port = new();
	private readonly Label _software = new(), _contentDescription = new();
	private readonly Label _runtimeHint = new();

	private static string SectionIcon(string page) => page switch
	{
		"Overview" => "▦", "Console" => "❯", "Players" => "♙", "Settings" => "⚙", "Worlds" => "◎",
		"Mods" => "❖", "Backups" => "▤", "Schedules" => "◷", "Recovery" => "↶", _ => "⚠"
	};

	private static TableLayoutPanel Table(params int[] widths)
	{
		TableLayoutPanel panel = new() { Dock = DockStyle.Fill, Margin = Padding.Empty,
			ColumnCount = widths.Length, RowCount = 1 };
		foreach (int width in widths) panel.ColumnStyles.Add(width > 0
			? new(SizeType.Absolute, width) : new(SizeType.Percent, 100f / widths.Count(value => value <= 0)));
		panel.RowStyles.Add(new(SizeType.Percent, 100));
		return panel;
	}

	private static void Place(TableLayoutPanel target, Control control, int column, int row = 0, int gap = 4)
	{
		control.Dock = DockStyle.Fill;
		control.Margin = new Padding(gap);
		target.Controls.Add(control, column, row);
	}

	private static Label Caption(Label label, float size, bool bold = false)
	{
		label.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
		label.ForeColor = bold ? SettingsPalette.PrimaryText : SettingsPalette.SecondaryText;
		label.TextAlign = ContentAlignment.MiddleLeft;
		label.AutoEllipsis = true;
		label.UseMnemonic = false;
		return label;
	}

	private Control BuildHeader()
	{
		var header = Table(0, 148, 114, 114, 114);
		header.Padding = new(0, 0, 0, 12);
		var heading = Table(0);
		heading.RowCount = 2;
		heading.RowStyles.Add(new(SizeType.Absolute, 27));
		Place(heading, _summary, 0, gap: 0);
		Place(heading, Caption(_subtitle, 10), 0, 1, 0);
		Place(header, heading, 0, gap: 0);
		Place(header, Caption(_state, 10, true), 1);
		_state.TextAlign = ContentAlignment.MiddleCenter;
		var start = Button("Start", async () =>
		{
			if (Server.Status == StatusManager.GetStatus(ServerState.Crashed) && !await Core.Instance.StopServerAndReport(Server))
				throw MinecraftContentTransactions.Error("StartFailed");
			if (!await Core.Instance.ExecuteStartSequence(Server)) throw MinecraftContentTransactions.Error("StartFailed");
		});
		start.UseAccentStyle = true;
		Place(header, start, 2);
		Place(header, Button("Restart", async () => { if (Confirm("ConfirmRestart")) await Core.Instance.ExecuteStartSequence(Server, "RESTART"); }), 3);
		Place(header, Button("Stop", async () => { if (Confirm("ConfirmStop")) await Core.Instance.StopServerAndReport(Server); }), 4);
		foreach (Control control in header.Controls.OfType<ModernSettingsButton>()) control.Margin = new Padding(4, 13, 4, 13);
		return header;
	}

	private void BuildHome()
	{
		var page = new TabPage(TextFor("Overview")) { Name = "Overview", BackColor = SettingsPalette.Window };
		_tabs.TabPages.Add(page);
		var home = Table(0, 0);
		home.RowCount = 5;
		home.RowStyles.Clear();
		home.RowStyles.Add(new(SizeType.Percent, 38));
		home.RowStyles.Add(new(SizeType.Absolute, 98));
		home.RowStyles.Add(new(SizeType.Percent, 62));
		home.RowStyles.Add(new(SizeType.Absolute, 60));
		home.RowStyles.Add(new(SizeType.Absolute, 56));
		page.Controls.Add(home);
		Place(home, _landscape, 0);
		home.SetColumnSpan(_landscape, 2);

		var stats = Table(0, 0, 0, 0);
		Place(home, stats, 0, 1, 0);
		home.SetColumnSpan(stats, 2);
		void Metric(int column, string key, Label value)
		{
			var card = new ModernSettingsCard { Padding = new Padding(13, 8, 12, 6) };
			var stack = Table(0);
			stack.RowCount = 2;
			stack.RowStyles[0] = new(SizeType.Absolute, 28);
			stack.RowStyles.Add(new(SizeType.Percent, 100));
			Place(stack, Caption(new() { Text = Get(key) }, 9.5f), 0, gap: 0);
			Place(stack, Caption(value, 15, true), 0, 1, 0);
			card.Controls.Add(stack);
			Place(stats, card, column);
		}
		Metric(0, "Online", _players);
		Metric(1, "Listening", _port);
		Metric(2, "Memory", _memory);
		Metric(3, "Uptime", _uptime);

		void Feature(int column, string title, Label detail, Control primary, Control secondary)
		{
			var card = new ModernSettingsCard { Padding = new Padding(14, 12, 14, 12) };
			var body = Table(0);
			body.RowCount = 3;
			body.RowStyles[0] = new(SizeType.Absolute, 36);
			body.RowStyles.Add(new(SizeType.Percent, 100));
			body.RowStyles.Add(new(SizeType.Absolute, 49));
			Place(body, Caption(new() { Text = Get(title) }, 13, true), 0);
			Place(body, Caption(detail, 10), 0, 1);
			detail.TextAlign = ContentAlignment.TopLeft;
			var actions = Table(0, 0);
			Place(actions, primary, 0);
			Place(actions, secondary, 1);
			Place(body, actions, 0, 2, 0);
			card.Controls.Add(body);
			Place(home, card, column, 2);
		}
		Feature(0, "Software", _software,
			Button("Setup", EditRuntimeAsync),
			Button("ApplyRuntime", async () =>
			{
				if (!Confirm("RuntimeNotice")) return;
				using var progress = TrackInstall(Server);
				await MinecraftRuntimeUpdater.ApplyAsync(Server, FileHandler.SaveServers, progress);
			}, caption: Get("ApplyBuild")));
		var content = GoTo("Mods", Get("OpenLibrary"));
		content.UseAccentStyle = true;
		Feature(1, "Library", _contentDescription, content, GoTo("Recovery", TextFor("Recovery")));

		var shortcuts = Table(0, 0, 0, 0);
		Place(shortcuts, GoTo("Console", TextFor("Console")), 0);
		Place(shortcuts, Button("Readiness", () => { using TroubleshooterDialog dialog = new(Server); dialog.ShowDialog(this); return Task.CompletedTask; }), 1);
		Place(shortcuts, Button("Connection", () => { using ConnectionInformationDialog dialog = new(Server); dialog.ShowDialog(this); return Task.CompletedTask; }), 2);
		Place(shortcuts, GoTo("Backups", TextFor("Backups")), 3);
		Place(home, shortcuts, 0, 3, 0);
		home.SetColumnSpan(shortcuts, 2);
		Place(home, Caption(_runtimeHint, 9.5f), 0, 4);
		home.SetColumnSpan(_runtimeHint, 2);
	}

	private ModernSettingsButton GoTo(string page, string title) => Button("Go" + page, () =>
	{
		_tabs.SelectedTab = _tabs.TabPages[page];
		return Task.CompletedTask;
	}, wrap: false, caption: title);

	private async Task EditRuntimeAsync()
	{
		await Core.Instance.EditServerAndReport(Server);
		_console?.Dispose();
		_console = null;
		_libraryIdentity = null;
		await RefreshPageAsync();
	}

	private void UpdateHome(GameServer server)
	{
		bool bedrock = MinecraftControlProfile.IsBedrock(server);
		bool running = server.Status == StatusManager.GetStatus(ServerState.Running);
		string edition = bedrock ? MinecraftControlProfile.BedrockEdition : MinecraftControlProfile.JavaEdition;
		string runtime = bedrock ? edition : server.MinecraftLoader;
		string build = bedrock || runtime == MinecraftMetadataService.VanillaLoader ? "" : "  " + server.MinecraftLoaderVersion;
		_summary.Text = server.ServerName;
		_subtitle.Text = $"Minecraft {edition}   /   {server.GameVersion}" + (bedrock ? "" : $"   /   {runtime}{build}");
		_state.Text = "●  " + LocalizationManager.TranslateRuntimeText(server.Status);
		_state.ForeColor = running ? SettingsPalette.Success : server.Status == StatusManager.GetStatus(ServerState.Stopped)
			? SettingsPalette.SecondaryText : SettingsPalette.Warning;
		_landscape.Describe(string.IsNullOrWhiteSpace(server.WorldName) ? TextFor("World") : server.WorldName,
			string.Join("    •    ", new[] { server.GameMode, runtime, server.GameVersion }.Where(s => !string.IsNullOrWhiteSpace(s))));
		_players.Text = running ? server.PlayerCount : $"0 / {server.MaxPlayers}";
		_port.Text = server.Port > 0 ? server.Port.ToString() : "—";
		_uptime.Text = running ? server.Uptime : "—";
		_memory.Text = bedrock || server.MaxRam <= 0 ? "—" : server.MaxRam + " GB";
		_software.Text = Get(bedrock ? "BedrockInfo" : "JavaInfo", runtime, build, server.GameVersion,
			server.RequiredJavaVersion > 0 ? server.RequiredJavaVersion.ToString() : "—");
		var target = MinecraftAddOnTarget.For(server);
		_contentDescription.Text = Get(bedrock ? "BedrockGuide" : target == null ? "VanillaGuide" :
			target.Plugins ? "PluginGuide" : "ModGuide", runtime);
		_runtimeHint.Text = Get(server.Status == StatusManager.GetStatus(ServerState.Stopped) ? "SetupGuide" : "RunningGuide");
	}
}

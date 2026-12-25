// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.Localization;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using System.Collections.Concurrent;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

// Keep the game's interactive prompt available locally when Show Server Window
// is on. The session continues draining both pipes if the user closes this view.
internal sealed class CubicOdysseyConsoleDialog : Form
{
	internal CubicOdysseyConsoleDialog(GameServer server, CubicOdysseySession session)
	{
		Text = $"Cubic Odyssey · {server.ServerName} · {LocalizationManager.Get("MinecraftWorkspace.Console")}";
		BackColor = SettingsPalette.Window;
		ForeColor = SettingsPalette.PrimaryText;
		MinimumSize = new Size(540, 300);
		ClientSize = new Size(860, 480);
		Padding = new Padding(12);
		var output = new RichTextBox
		{
			Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false,
			BackColor = SettingsPalette.Input, ForeColor = SettingsPalette.PrimaryText,
			Font = new Font("Consolas", 10F), BorderStyle = BorderStyle.None
		};
		var row = new Panel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 10, 0, 0) };
		var input = new TextBox
		{
			Dock = DockStyle.Fill, MaxLength = 512, Font = new Font("Segoe UI", 11F),
			BackColor = SettingsPalette.Input, ForeColor = SettingsPalette.PrimaryText,
			PlaceholderText = LocalizationManager.Get("MinecraftConsole.CommandPlaceholder", "help")
		};
		var send = new ModernSettingsButton
		{
			Dock = DockStyle.Right, Width = 170, UseAccentStyle = true,
			Text = LocalizationManager.Get("Text.93D8CAEF74F07185F0BF")
		};
		send.Click += async (_, _) =>
		{
			if (CubicOdysseySession.Current(server) != session || string.IsNullOrWhiteSpace(input.Text) ||
				input.Text.Any(char.IsControl)) return;
			if (input.Text.Trim().Equals("quit", StringComparison.OrdinalIgnoreCase))
			{
				// Mark an intentional stop before the process exits so the watchdog
				// doesn't interpret the user's command as a crash.
				send.Enabled = false;
				try { await Core.Instance.StopServerAndReport(server); }
				finally { if (!IsDisposed) send.Enabled = true; }
			}
			else if (session.Send(input.Text)) input.Clear();
		};
		row.Controls.Add(input);
		row.Controls.Add(send);
		Controls.Add(output);
		Controls.Add(row);
		AcceptButton = send;
		ThemeManager.Apply(this);

		ConcurrentQueue<string> pending = new();
		void Receive(string line)
		{
			if (pending.Count < 500) pending.Enqueue(line);
		}
		bool privacy = Properties.Settings.Default.PrivacyMode;
		var timer = new System.Windows.Forms.Timer { Interval = 150 };
		timer.Tick += (_, _) =>
		{
			if (CubicOdysseySession.Current(server) != session) { Close(); return; }
			if (privacy != Properties.Settings.Default.PrivacyMode)
			{
				privacy = Properties.Settings.Default.PrivacyMode;
				if (privacy) output.Clear();
			}
			for (int i = 0; i < 50 && pending.TryDequeue(out var line); i++)
			{
				if (privacy && line.Contains("DS-", StringComparison.OrdinalIgnoreCase))
					line = LocalizationManager.Get("Connection.Address.Hidden");
				output.AppendText(line + Environment.NewLine);
			}
			if (output.TextLength > 120000) { output.Select(0, 60000); output.SelectedText = ""; }
		};
		session.Output += Receive;
		Disposed += (_, _) => { timer.Dispose(); session.Output -= Receive; };
		timer.Start();
	}
}

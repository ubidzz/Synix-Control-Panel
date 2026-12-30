// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed class MinecraftResourceDestination : Form
{
	internal Uri? Offer { get; private set; }
	internal bool Required { get; private set; }

	internal MinecraftResourceDestination(Uri? download, bool stopped)
	{
		Text = Get("Resource");
		Font = new Font("Segoe UI", 10);
		BackColor = SettingsPalette.Window;
		ForeColor = SettingsPalette.PrimaryText;
		StartPosition = FormStartPosition.CenterParent;
		ClientSize = new(660, 420);
		MinimumSize = new(640, 450);
		ShowInTaskbar = false;

		var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(20, 12, 20, 16), ColumnCount = 2, RowCount = 7 };
		layout.ColumnStyles.Add(new(SizeType.Percent, 100));
		layout.ColumnStyles.Add(new(SizeType.Absolute, 178));
		foreach (int h in new[] { 48, 78, 42, 0, 44, 50, 50 })
			layout.RowStyles.Add(h == 0 ? new(SizeType.Percent, 100) : new(SizeType.Absolute, h));
		void Line(string key, int row, bool title = false)
		{
			var label = new Label { Dock = DockStyle.Fill, Text = Get(key), TextAlign = ContentAlignment.MiddleLeft,
				Font = title ? new Font(Font.FontFamily, 13, FontStyle.Bold) : Font,
				ForeColor = title ? SettingsPalette.PrimaryText : SettingsPalette.SecondaryText };
			layout.Controls.Add(label, 0, row);
			if (row != 1) layout.SetColumnSpan(label, 2);
		}
		Line("LocalResource", 0, true);
		Line("LocalDescription", 1);
		var client = new ModernSettingsButton { Text = Get("LocalAction"), UseAccentStyle = true, DialogResult = DialogResult.OK,
			Name = "minecraftUseClient", Dock = DockStyle.Fill, Margin = new(3, 18, 3, 18) };
		layout.Controls.Add(client, 1, 1);
		Line("ServerResource", 2, true);
		Line(!stopped ? "StopToShare" : download == null ? "UrlDescription" : "HostedDescription", 3);
		var url = new TextBox { Name = "minecraftPackUrl", PlaceholderText = Get("PackUrlExample"), Text = download?.AbsoluteUri ?? "",
			Enabled = stopped, ReadOnly = download != null, Anchor = AnchorStyles.Left | AnchorStyles.Right, AccessibleName = Get("ServerResource") };
		layout.Controls.Add(url, 0, 4);
		layout.SetColumnSpan(url, 2);
		var required = new CheckBox { Text = Get("RequiredPack"), Dock = DockStyle.Fill, Enabled = stopped };
		layout.Controls.Add(required, 0, 5);
		layout.SetColumnSpan(required, 2);
		var share = new ModernSettingsButton { Text = Get("ShareAction"), Dock = DockStyle.Fill, Name = "minecraftSharePack" };
		void ValidateUrl() => share.Enabled = stopped && Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var link)
			&& MinecraftPacks.ValidOffer(link);
		url.TextChanged += (_, _) => ValidateUrl();
		ValidateUrl();
		share.Click += (_, _) =>
		{
			Offer = new Uri(url.Text.Trim(), UriKind.Absolute);
			Required = required.Checked;
			DialogResult = DialogResult.OK;
		};
		var cancel = new ModernSettingsButton { Text = Get("Cancel"), DialogResult = DialogResult.Cancel, Width = 118,
			Anchor = AnchorStyles.Left, Height = 42 };
		layout.Controls.Add(cancel, 0, 6);
		layout.Controls.Add(share, 1, 6);
		CancelButton = cancel;
		Controls.Add(layout);
		ThemeManager.Apply(this);
	}
}

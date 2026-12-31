// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using System.Drawing.Drawing2D;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed class MinecraftRuntimeChoiceDialog : Form
{
	internal string Choice { get; private set; } = "";

	internal MinecraftRuntimeChoiceDialog(bool embedded = false)
	{
		if (embedded) FormBorderStyle = FormBorderStyle.None;
		Text = Get("CreateTitle");
		Font = new Font("Segoe UI", 10);
		BackColor = SettingsPalette.Window;
		ForeColor = SettingsPalette.PrimaryText;
		StartPosition = FormStartPosition.CenterParent;
		ClientSize = new(970, 640);
		MinimumSize = new(860, 600);
		ShowInTaskbar = false;
		string[] options = [.. MinecraftMetadataService.JavaLoaders, MinecraftControlProfile.BedrockEdition];
		var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(20), ColumnCount = 3, RowCount = 5 };
		for (int i = 0; i < 3; i++) body.ColumnStyles.Add(new(SizeType.Percent, 100f / 3));
		body.RowStyles.Add(new(SizeType.Absolute, 112));
		for (int i = 0; i < 3; i++) body.RowStyles.Add(new(SizeType.Percent, 100f / 3));
		body.RowStyles.Add(new(SizeType.Absolute, 50));
		var banner = new MinecraftLandscape { Dock = DockStyle.Fill, Margin = new(5, 2, 5, 10) };
		banner.Describe(Get("ChooseTitle"), Get("ChooseGuide"));
		body.Controls.Add(banner, 0, 0);
		body.SetColumnSpan(banner, 3);
		for (int i = 0; i < options.Length; i++)
		{
			string runtime = options[i];
			string type = runtime == MinecraftControlProfile.BedrockEdition ? "BedrockType" :
				MinecraftPluginRuntime.IsPluginRuntime(runtime) ? "PluginType" : runtime == "Vanilla" ? "JavaType" : "ModType";
			var tile = new RuntimeButton(runtime, Get(type), Get("Why" + runtime))
				{ Dock = DockStyle.Fill, Name = "pick" + runtime, Margin = new(5), TabIndex = i };
			tile.Click += (_, _) =>
			{
				Choice = runtime;
				DialogResult = DialogResult.OK;
				if (!TopLevel) Close();
			};
			body.Controls.Add(tile, i % 3, 1 + i / 3);
		}
		var cancel = new ModernSettingsButton { Text = Get("Cancel"), DialogResult = DialogResult.Cancel,
			Anchor = AnchorStyles.Right, Margin = new(5, 7, 5, 0), Size = new(120, 38) };
		cancel.Name = "cancelMinecraftChoice";
		cancel.Click += (_, _) => { if (!TopLevel) Close(); };
		body.Controls.Add(cancel, 2, 4);
		CancelButton = cancel;
		Controls.Add(body);
		ThemeManager.Apply(this);
	}

	private sealed class RuntimeButton : Button
	{
		private readonly string _type;
		private readonly string _detail;
		private bool _hover;
		internal RuntimeButton(string name, string type, string detail)
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			Text = name;
			AccessibleDescription = detail;
			_type = type;
			_detail = detail;
			Cursor = Cursors.Hand;
		}

		protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
		protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
		protected override void OnPaint(PaintEventArgs e)
		{
			var g = e.Graphics;
			bool active = Focused || _hover;
			g.Clear(SettingsPalette.Window);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var path = RoundedGeometry.CreateThemed(new(1, 1, Width - 3, Height - 3), 12);
			using var fill = new SolidBrush(active ? SettingsPalette.CardHover : SettingsPalette.Card);
			using var border = new Pen(active ? SettingsPalette.Accent : SettingsPalette.Border, active ? 2 : 1);
			g.FillPath(fill, path);
			g.DrawPath(border, path);
			using var label = new Font(Font.FontFamily, 8.5f, FontStyle.Bold);
			using var heading = new Font(Font.FontFamily, 14, FontStyle.Bold);
			const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
			TextRenderer.DrawText(g, _type, label, new Rectangle(15, 12, Width - 52, 20), SettingsPalette.Accent, flags);
			TextRenderer.DrawText(g, "→", heading, new Point(Width - 40, 10), SettingsPalette.Accent);
			TextRenderer.DrawText(g, Text, heading, new Rectangle(14, 32, Width - 28, 31), SettingsPalette.PrimaryText, flags);
			TextRenderer.DrawText(g, _detail, Font, new Rectangle(15, 65, Width - 30, Height - 68),
				SettingsPalette.SecondaryText, flags | TextFormatFlags.WordBreak);
		}
	}
}

// An original stepped landscape drawn at the current window size. No remote artwork or browser.
internal sealed class MinecraftLandscape : Control
{
	private string _detail = "";
	internal MinecraftLandscape()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
	}

	internal void Describe(string title, string detail)
	{
		if (Text == title && _detail == detail) return;
		Text = title;
		_detail = detail;
		AccessibleName = title;
		AccessibleDescription = detail;
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		if (Width < 10 || Height < 10) return;
		var g = e.Graphics;
		g.Clear(Parent?.BackColor ?? SettingsPalette.Window);
		using var frame = RoundedGeometry.CreateThemed(new(0, 0, Width, Height), 13);
		g.SetClip(frame);
		using var sky = new LinearGradientBrush(ClientRectangle, Color.FromArgb(21, 70, 105), Color.FromArgb(62, 174, 178), 8f);
		g.FillRectangle(sky, ClientRectangle);
		int unit = Math.Max(3, Height / 23);
		void Block(int x, int y, int width, int height, Color color)
		{
			using SolidBrush brush = new(color);
			g.FillRectangle(brush, Width - x * unit, Height - y * unit, width * unit, height * unit);
		}
		Block(30, 19, 9, 9, Color.FromArgb(28, 255, 248, 188));
		Block(29, 18, 7, 7, Color.FromArgb(40, 255, 248, 188));
		Block(28, 17, 5, 5, Color.FromArgb(255, 236, 170));
		for (int layer = 0; layer < 3; layer++)
		{
			Color land = layer switch { 0 => Color.FromArgb(45, 129, 151), 1 => Color.FromArgb(21, 94, 114), _ => Color.FromArgb(11, 59, 78) };
			for (int x = 1; x <= 80; x += 2)
			{
				int height = 12 - 4 * layer + (int)(2.8 * Math.Cos(x * .17 + layer) + 1.5 * Math.Sin(x * .34 + layer));
				Block(x, Math.Max(height, 1), 2, Math.Max(height, 1), land);
			}
		}
		foreach (int x in new[] { 6, 13, 36, 42, 52 })
		{
			int top = x is 6 or 42 ? 19 : x == 13 ? 14 : 11;
			Color pine = Color.FromArgb(8, 48, 64);
			Block(x, top, 1, top, pine);
			for (int j = 1; j <= 3; j++) Block(x + j, top - j * 2, 2 * j + 1, 3, pine);
		}
		using var shade = new LinearGradientBrush(ClientRectangle, Color.FromArgb(15, 33, 60), Color.Transparent, 0f)
		{
			InterpolationColors = new ColorBlend { Positions = [0, .45f, .84f, 1],
				Colors = [Color.FromArgb(18, 40, 65), Color.FromArgb(248, 17, 50, 76), Color.FromArgb(0, 10, 48, 70), Color.FromArgb(0, 10, 48, 70)] }
		};
		g.FillRectangle(shade, ClientRectangle);
		using Font heading = new("Segoe UI", 17, FontStyle.Bold);
		int y = Math.Max(4, (Height - 66) / 2);
		const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
		TextRenderer.DrawText(g, Text, heading, new Rectangle(21, y, Width * 2 / 3, 38), Color.White, flags);
		TextRenderer.DrawText(g, _detail, Font, new Rectangle(23, y + 42, Width * 3 / 4, 26), Color.FromArgb(190, 237, 242), flags);
	}
}

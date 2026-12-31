// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal static class MinecraftSetupLayout
{
	internal static TableLayoutPanel Grid(int[] columns, params int[] rows)
	{
		var grid = new TableLayoutPanel
		{
			Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = columns.Length, RowCount = rows.Length
		};
		foreach (int size in columns) grid.ColumnStyles.Add(size > 0 ? new(SizeType.Absolute, size) : new(SizeType.Percent, 1));
		foreach (int size in rows) grid.RowStyles.Add(size > 0 ? new(SizeType.Absolute, size) : new(SizeType.Percent, 1));
		return grid;
	}

	internal static void Add(this TableLayoutPanel grid, Control item, int row, int column = 0, int span = 1)
	{
		item.Dock = DockStyle.Fill;
		grid.Controls.Add(item, column, row);
		if (span > 1) grid.SetColumnSpan(item, span);
	}

	internal static Label Caption(string text, bool heading = false) => new()
	{
		Text = text, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
		Font = new Font("Segoe UI", heading ? 13 : 10, heading ? FontStyle.Bold : FontStyle.Regular),
		ForeColor = heading ? SettingsPalette.PrimaryText : SettingsPalette.SecondaryText
	};

	internal static Control Field(string text, Control input)
	{
		input.AccessibleName = text;
		var box = Grid([0], 26, 0);
		box.Margin = new Padding(1, 2, 6, 2);
		box.Add(Caption(text), 0);
		input.Margin = new Padding(3, 2, 3, 5);
		box.Add(input, 1);
		return box;
	}

	internal static Control Card(string heading, Control contents)
	{
		var card = new ModernSettingsCard { BackColor = SettingsPalette.Card, Padding = new(19, 12, 16, 17), Margin = new(6) };
		var grid = Grid([0], 40, 0);
		grid.Add(Caption(heading, true), 0);
		grid.Add(contents, 1);
		card.Controls.Add(grid);
		return card;
	}

	internal static TextBox Entry(string name) => new()
	{
		Name = name, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 11),
		BackColor = SettingsPalette.Window, ForeColor = SettingsPalette.PrimaryText, MaxLength = 255
	};

	internal static ModernSettingsNumericUpDown Number(string name, int minimum = 1024, int maximum = 65535) =>
		new() { Name = name, Maximum = maximum, Minimum = minimum };

	internal static ModernSettingsComboBox Choices(string name) => new()
	{
		Name = name, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 10),
		MaxDropDownItems = 14, IntegralHeight = false, DropDownHeight = 320
	};

	internal static ModernSettingsButton Command(string name, string key, Action click)
	{
		var button = new ModernSettingsButton { Text = Get(key), Name = name, Margin = new(4, 5, 4, 5) };
		button.Click += (_, _) => click();
		return button;
	}
}

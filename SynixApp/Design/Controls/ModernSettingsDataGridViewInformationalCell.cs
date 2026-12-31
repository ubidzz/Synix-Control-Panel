// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using Synix_Control_Panel.SynixApp.Design;

namespace Synix_Control_Panel.SynixApp.Design.Controls
{
	[ToolboxItem(false)]
	public sealed class ModernSettingsDataGridViewInformationalCell :
   DataGridViewTextBoxCell
	{
		protected override void Paint(
			Graphics graphics,
			Rectangle clipBounds,
			Rectangle cellBounds,
			int rowIndex,
			DataGridViewElementStates cellState,
			object? value,
			object? formattedValue,
			string? errorText,
			DataGridViewCellStyle cellStyle,
			DataGridViewAdvancedBorderStyle advancedBorderStyle,
			DataGridViewPaintParts paintParts)
		{
			DataGridViewElementStates informationalState =
				cellState & ~DataGridViewElementStates.Selected;
			DataGridViewPaintParts informationalPaintParts =
				paintParts & ~DataGridViewPaintParts.Focus;

			base.Paint(
				graphics,
				clipBounds,
				cellBounds,
				rowIndex,
				informationalState,
				value,
				formattedValue,
				errorText,
				cellStyle,
				advancedBorderStyle,
				informationalPaintParts);
		}
	}
}

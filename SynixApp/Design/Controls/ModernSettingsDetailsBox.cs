// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Design.Controls;

// Selectable, wrapping guidance text. Unlike a log console, this uses the
// settings input surface when the application reapplies its theme.
internal sealed class ModernSettingsDetailsBox : RichTextBox
{
	internal ModernSettingsDetailsBox()
	{
		ReadOnly = Multiline = WordWrap = true;
		DetectUrls = false;
		BorderStyle = BorderStyle.None;
		ScrollBars = RichTextBoxScrollBars.Vertical;
		BackColor = SettingsPalette.Input;
		ForeColor = SettingsPalette.PrimaryText;
	}
}

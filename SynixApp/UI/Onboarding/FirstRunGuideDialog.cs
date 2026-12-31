// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;

namespace Synix_Control_Panel.SynixApp.UI.Onboarding
{
	internal sealed partial class FirstRunGuideDialog : Form
	{
		internal FirstRunGuideDialog()
		{
			InitializeComponent();
			ThemeManager.Apply(this);
		}

		private void TroubleshooterButton_Click(object? sender, EventArgs eventArgs)
		{
			using TroubleshooterDialog dialog = new();
			dialog.ShowDialog(this);
		}
	}
}

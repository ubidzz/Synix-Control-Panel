// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;

namespace Synix_Control_Panel.SynixApp.UI.Transfers
{
	internal sealed partial class TransferPasswordDialog : Form
	{
		public string TransferPassword => passwordTextBox.Text;

		public TransferPasswordDialog()
		{
			InitializeComponent();
		}

		public TransferPasswordDialog(bool confirmPassword) : this()
		{
			Text = LocalizationManager.Get(confirmPassword
				? "TransferPassword.Protect.WindowTitle"
				: "TransferPassword.Open.WindowTitle");
			LocalizationManager.BindText(
				titleLabel,
				confirmPassword
					? "TransferPassword.Protect.Title"
					: "TransferPassword.Open.Title");
			LocalizationManager.BindText(
				descriptionLabel,
				confirmPassword
					? "TransferPassword.Protect.Description"
					: "TransferPassword.Open.Description");

			int buttonTop;
			if (confirmPassword)
			{
				confirmTextBox.Visible = true;
				buttonTop = 222;
			}
			else
			{
				confirmTextBox.Visible = false;
				buttonTop = 162;
			}

			validationLabel.Location = new Point(24, buttonTop - 25);
			cancelButton.Location = new Point(232, buttonTop);
			continueButton.Location = new Point(328, buttonTop);
			LocalizationManager.BindText(
				continueButton,
				confirmPassword
					? "TransferPassword.Button.Export"
					: "TransferPassword.Button.Import");
			continueButton.Click += (_, _) => ValidateAndClose(confirmPassword);
			ClientSize = new Size(440, confirmPassword ? 282 : 222);
			ThemeManager.Apply(this);
		}

		private void ValidateAndClose(bool confirmPassword)
		{
			if (passwordTextBox.Text.Length < 8)
			{
				LocalizationManager.BindText(
					validationLabel,
					"Text.9B15CE9E25E944D6F42D");
				passwordTextBox.Focus();
				return;
			}

			if (confirmPassword &&
				confirmTextBox.Text != passwordTextBox.Text)
			{
				LocalizationManager.BindText(
					validationLabel,
					"Text.F694AAA8DA2C0516E83B");
				confirmTextBox.Focus();
				return;
			}

			DialogResult = DialogResult.OK;
			Close();
		}
	}
}

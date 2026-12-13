// ============================================================================
// PROJECT: Synix Game Server Control Panel
// AUTHOR: Jason Turner (ubidzz)
// COPYRIGHT: © 2026 All Rights Reserved.
//
// LEGAL NOTICE:
// This source code is proprietary and confidential.
// 1. Permission is granted for PERSONAL, NON-COMMERCIAL use only.
// 2. You may modify this code for your own use, but you may NOT redistribute,
//    rebrand, or sell this code or derivative works without written consent.
// 3. The "Synix" brand and logic remain the property of Jason Turner.
// ============================================================================
using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Microsoft.Win32;
using System.ComponentModel;
using System.Globalization;

namespace Synix_Control_Panel.SynixApp.UI.ServerSetup
{
	internal sealed partial class SteamAccountLoginDialog : Form
	{
		private bool _selectWorldOwner;
		public string SteamAccountName => accountNameTextBox.Text.Trim();

		public SteamAccountLoginDialog()
		{
			InitializeComponent();
		}

		// This is a public account ID for the new world, independent of SteamCMD login.
		internal static string? ChooseCreativerseOwner(IWin32Window? parent, string serverName)
		{
			using SteamAccountLoginDialog dialog = new();
			dialog.ConfigureCreativerseOwner(serverName);
			try
			{
				// The desktop account is a suggestion only. A dedicated host can
				// run without Steam installed or belong to a different player.
				using RegistryKey? steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
				if (steam?.GetValue("ActiveUser") is int value && value != 0)
					dialog.accountNameTextBox.Text = (CreativerseConfiguration.SteamIdBase + unchecked((uint)value))
						.ToString(CultureInfo.InvariantCulture);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
			{
				SynixEngine.ApplicationLogService.WriteSuppressedException(ex);
			}
			ThemeManager.Apply(dialog);
			return dialog.ShowDialog(parent) == DialogResult.OK ? dialog.SteamAccountName : null;
		}

		internal void ConfigureCreativerseOwner(string serverName)
		{
			_selectWorldOwner = true;
			var game = new CreativerseConfiguration();
			// Keep the game name, player-supplied name, schema keys and map name verbatim.
			LocalizationManager.SetDataText(this, game.GameName);
			LocalizationManager.BindText(titleLabel, "ServerSetup.SteamAccount.Required.Title");
			LocalizationManager.SetDataText(descriptionLabel, $"{serverName}\r\n{Path.GetFileName(game.RelativePath)} → WorldOwnerSteamId");
			LocalizationManager.SetDataText(accountNameLabel, $"SteamID64 ({CreativerseConfiguration.OwnerIdLength})");
			LocalizationManager.SetDataText(privacyMessageLabel, "PrivateServer = true\r\nUsePlayerAccessFile = true\r\nContinent 1K");
			accountNameTextBox.MaxLength = CreativerseConfiguration.OwnerIdLength;
			accountNameTextBox.PlaceholderText = string.Empty;
			validationLabel.Width = accountNameLabel.Width;
		}

		public SteamAccountLoginDialog(
			string gameName,
			string existingAccountName = "",
			bool restoringImportedServer = false)
			: this()
		{
			LocalizationManager.BindText(
				this,
				restoringImportedServer
					? "ServerSetup.SteamAccount.Restore.WindowTitle"
					: "ServerSetup.SteamAccount.Required.WindowTitle");
			LocalizationManager.BindText(
				titleLabel,
				restoringImportedServer
					? "ServerSetup.SteamAccount.Restore.Title"
					: "ServerSetup.SteamAccount.Required.Title");
			LocalizationManager.BindText(
				descriptionLabel,
				restoringImportedServer
					? "ServerSetup.SteamAccount.Restore.Description"
					: "ServerSetup.SteamAccount.Required.Description",
				gameName);
			accountNameTextBox.Text = existingAccountName?.Trim() ?? string.Empty;

			if (LicenseManager.UsageMode != LicenseUsageMode.Designtime)
				ThemeManager.Apply(this);
		}

		protected override void OnShown(EventArgs eventArgs)
		{
			base.OnShown(eventArgs);
			accountNameTextBox.Focus();
			accountNameTextBox.SelectAll();
		}

		private void ContinueButton_Click(object? sender, EventArgs eventArgs) =>
			ValidateAndClose();

		private void ValidateAndClose()
		{
			string accountName = SteamAccountName;
			bool valid = _selectWorldOwner
				? CreativerseConfiguration.IsOwnerId(accountName)
				: accountName.Length is >= 3 and <= 64 &&
					accountName.All(character => char.IsLetterOrDigit(character) || character == '_');

			if (!valid)
			{
				if (_selectWorldOwner)
					LocalizationManager.BindText(validationLabel, "GameDefinition.Error.InvalidFieldValue", Text, accountNameLabel.Text);
				else
					LocalizationManager.BindText(validationLabel, "ServerSetup.SteamAccount.Validation.InvalidName");
				accountNameTextBox.Focus();
				return;
			}

			DialogResult = DialogResult.OK;
			Close();
		}
	}
}

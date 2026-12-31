// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Database.GameConfigurations;
using Synix_Control_Panel.SynixApp.Design.Controls;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;

namespace Synix_Control_Panel.SynixApp.UI.ServerSetup
{
	public partial class ServerSettingsGeneralPage : UserControl
	{
		private GameServer? _existingServer;
		private bool _isEditMode;
		private bool _isLoading;

		public event EventHandler? SettingsChanged;
		public event EventHandler? GameSelectionChanged;

		public ServerSettingsGeneralPage()
		{
			InitializeComponent();
			btnNameCharacters.Click += (_, _) =>
			{
				if (!HasSelectedGame) return;
				using var dialog = new UI.ServerManagement.GameTextSupportDialog(SelectedGame);
				dialog.ShowDialog(FindForm());
			};
			txtName.TextChanged += SettingsControlChanged;
			cmbGame.SelectedIndexChanged += SelectedGameChanged;
			cmbGameVersion.SelectedIndexChanged += SettingsControlChanged;
			cmbFramework.SelectedIndexChanged += SettingsControlChanged;
			chkCrossplay.CheckedChanged += SettingsControlChanged;
			cmbWorldName.SelectedIndexChanged += SettingsControlChanged;
			cmbCompetitive.SelectedIndexChanged += SettingsControlChanged;
			numMaxPlayers.ValueChanged += SettingsControlChanged;
			numRam.ValueChanged += SettingsControlChanged;
		}

		public string ServerName => txtName.Text.Trim();
		public bool HasSelectedGame => cmbGame.SelectedIndex > 0;
		public string SelectedGame => HasSelectedGame ? cmbGame.Text : string.Empty;
		public string GameVersion => cmbGameVersion.Text.Trim();
		public string WorldName => cmbWorldName.Text;
		public string GameMode => cmbCompetitive.Text;
		public int MaximumPlayers => (int)numMaxPlayers.Value;
		public int MaximumRam => (int)numRam.Value;
		public bool CrossplayEnabled => chkCrossplay.Checked;
		public string SelectedRuntime => cmbFramework.Text.Trim();

		public void Initialize(GameServer? existingServer)
		{
			_existingServer = existingServer;
			_isEditMode = existingServer != null;
			cmbGame.Items.Clear();
			cmbGame.Items.Add(LocalizationManager.Get("ServerSetup.GamePicker.Placeholder"));
			foreach (GameInfo game in GameDatabase.GeneralSetupGames.OrderBy(game => game.Game))
				cmbGame.Items.Add(game.Game);
		}

		public void LoadServer(GameServer server, GameInfo? gameData)
		{
			ArgumentNullException.ThrowIfNull(server);
			_isLoading = true;
			try
			{
				txtName.Text = server.ServerName ?? string.Empty;
				int gameIndex = cmbGame.FindStringExact(server.Game);
				if (gameIndex >= 0)
					cmbGame.SelectedIndex = gameIndex;
				chkCrossplay.Checked = server.CrossplayEnabled;
				numMaxPlayers.Value = Math.Clamp(
					server.MaxPlayers,
					numMaxPlayers.Minimum,
					numMaxPlayers.Maximum);
				cmbGameVersion.Text = server.GameVersion ?? "latest";
				numRam.Value = Math.Clamp(
					server.MaxRam,
					numRam.Minimum,
					numRam.Maximum);
				if (gameData != null)
				{
					string worldName = ServerSettingsWorldPage.IsSevenDaysToDie(gameData)
						? SevenDaysToDieConfiguration.NormalizeWorldName(server.WorldName)
						: server.WorldName ?? string.Empty;
					PopulateMaps(gameData, worldName);
					PopulateGameModes(gameData, server.GameMode ?? "PVE");
					ConfigureForGame(gameData);
				}
				cmbGame.Enabled = false;
			}
			finally
			{
				_isLoading = false;
			}
		}

		public void SelectNoGame()
		{
			_isLoading = true;
			try
			{
				cmbGame.SelectedIndex = 0;
			}
			finally
			{
				_isLoading = false;
			}
		}

		public void RefreshLocalizedPresentation()
		{
			btnNameCharacters.Text = GameTextSupportCatalog.TitleSummary(SelectedGame);
			if (cmbGame.Items.Count > 0)
			{
				bool noGameSelected = cmbGame.SelectedIndex == 0;
				cmbGame.Items[0] = LocalizationManager.Get(
					"ServerSetup.GamePicker.Placeholder");
				if (noGameSelected)
					cmbGame.SelectedIndex = 0;
			}
			RefreshCompatibilityVerification(
				HasSelectedGame ? SelectedGame : null);
		}

		public void ConfigureForGame(GameInfo? gameData)
		{
			btnNameCharacters.Enabled = gameData != null;
			btnNameCharacters.Text = GameTextSupportCatalog.TitleSummary(gameData?.Game);
			ConfigureMaximumPlayersInput(gameData);
			ConfigureRuntimeCard(gameData);
			GameManagementCapability capabilities = gameData == null
				? GameManagementCapability.None
				: GameFix.GetManagementCapabilities(gameData);
			bool Supports(GameManagementCapability capability) =>
				(capabilities & capability) != 0;
			cmbCompetitive.Tag = Supports(GameManagementCapability.GameMode);
			numMaxPlayers.Tag = Supports(GameManagementCapability.MaxPlayers);
			cmbWorldName.Tag = Supports(GameManagementCapability.WorldName);
			cmbGameVersion.Tag = Supports(GameManagementCapability.GameVersion);
			numRam.Tag = Supports(GameManagementCapability.Ram);
			bool supportsCrossplay = Supports(GameManagementCapability.Crossplay);
			chkCrossplay.Tag = supportsCrossplay;
			lblCrossplay.Visible = supportsCrossplay;
			chkCrossplay.Visible = supportsCrossplay;
		}

		public void ApplyAvailability(bool hasGame)
		{
			cmbCompetitive.Enabled = hasGame && cmbCompetitive.Tag is true;
			numMaxPlayers.Enabled = hasGame && numMaxPlayers.Tag is true;
			cmbWorldName.Enabled = hasGame && cmbWorldName.Tag is true;
			cmbGame.Enabled = !_isEditMode && !_isLoading;
			cmbGameVersion.Enabled = hasGame && cmbGameVersion.Tag is true && !_isLoading;
			numRam.Enabled = hasGame && numRam.Tag is true;
			chkCrossplay.Enabled = hasGame && chkCrossplay.Tag is true;
			bool supportsFramework = GameDatabase.GetGame(SelectedGame)?
				.SupportedServerFrameworks.Count > 0;
			cmbFramework.Enabled = supportsFramework && !_isLoading;
		}

		public void PopulateMaps(GameInfo gameData, string selectedMap)
		{
			cmbWorldName.Items.Clear();
			if (gameData.Maps != null)
			{
				foreach (string map in gameData.Maps)
					cmbWorldName.Items.Add(map);
			}
			if (!string.IsNullOrWhiteSpace(selectedMap) &&
				!cmbWorldName.Items.Contains(selectedMap))
			{
				cmbWorldName.Items.Add(selectedMap);
			}
			if (!string.IsNullOrWhiteSpace(selectedMap))
				cmbWorldName.SelectedItem = selectedMap;
			else if (cmbWorldName.Items.Count > 0)
				cmbWorldName.SelectedIndex = 0;
		}

		public void PopulateGameModes(GameInfo gameData, string selectedMode)
		{
			cmbCompetitive.Items.Clear();
			if (gameData.GameModes != null)
			{
				foreach (string mode in gameData.GameModes)
					cmbCompetitive.Items.Add(mode);
			}
			if (!string.IsNullOrWhiteSpace(selectedMode) &&
				!cmbCompetitive.Items.Contains(selectedMode))
			{
				cmbCompetitive.Items.Add(selectedMode);
			}
			if (!string.IsNullOrWhiteSpace(selectedMode))
				cmbCompetitive.SelectedItem = selectedMode;
			else if (cmbCompetitive.Items.Count > 0)
				cmbCompetitive.SelectedIndex = 0;
		}

		public void RefreshCompatibilityVerification(string? game)
		{
			GameCompatibilityVerification verification = Core.GetGameCompatibility(game);
			UpdateCompatibilityLabel(
				lblInstallVerification,
				"VerificationStep.Install",
				verification.Install);
			UpdateCompatibilityLabel(
				lblStartVerification,
				"VerificationStep.Start",
				verification.Start);
			UpdateCompatibilityLabel(
				lblStopVerification,
				"VerificationStep.Stop",
				verification.Stop);
			UpdateCompatibilityLabel(
				lblMonitoringVerification,
				"VerificationStep.Monitoring",
				verification.Monitoring);
			GameVerificationEvidence? lastTested = verification.LastTested;
			if (lastTested == null)
			{
				LocalizationManager.BindText(
					lblLastTestedVersion,
					"ServerSetup.Verification.LastTested.Unverified");
				lblLastTestedVersion.ForeColor = Color.FromArgb(158, 172, 194);
				return;
			}

			LocalizationManager.BindText(
				lblLastTestedVersion,
				"ServerSetup.Verification.LastTested.Verified",
				lastTested.SynixVersion,
				lastTested.VerifiedAtUtc.ToLocalTime());
			lblLastTestedVersion.ForeColor = Color.FromArgb(32, 214, 199);
		}

		public void PopulateVersions(string selectedVersion)
		{
			cmbGameVersion.Items.Clear();
			cmbGameVersion.Items.Add("latest");
			if (!string.IsNullOrWhiteSpace(selectedVersion) && !selectedVersion.Equals("latest", StringComparison.OrdinalIgnoreCase))
				cmbGameVersion.Items.Add(selectedVersion);
			cmbGameVersion.SelectedIndex = cmbGameVersion.Items.Count - 1;
		}

		private void ConfigureRuntimeCard(GameInfo? gameData)
		{
			bool visible = gameData?.SupportedServerFrameworks.Count > 0;
			cardFramework.Visible = visible;
			cardCompatibility.Location = visible ? new Point(0, cardFramework.Bottom + 16) : new Point(0, 242);
			if (!visible || gameData == null) return;

			LocalizationManager.BindText(lblFrameworkTitle, "ServerSetup.Runtime.Framework.Title");
			LocalizationManager.BindText(lblFramework, "ServerSetup.Runtime.Framework");
			cmbFramework.Items.Clear();
			cmbFramework.Items.Add("Vanilla");
			foreach (string framework in gameData.SupportedServerFrameworks) cmbFramework.Items.Add(framework);
			SelectComboBoxValue(cmbFramework, _existingServer?.ServerFramework ?? "Vanilla", "Vanilla");
			LocalizationManager.BindText(lblFrameworkHelper, "ServerSetup.Runtime.Framework.Helper");
		}

		private void ConfigureMaximumPlayersInput(GameInfo? gameData)
		{
			int maximum = gameData?.MaximumPlayers ?? GameDefinition.DefaultMaximumPlayers;
			if (maximum > numMaxPlayers.Maximum)
				numMaxPlayers.Maximum = maximum;
			if (numMaxPlayers.Value > maximum)
				numMaxPlayers.Value = maximum;
			numMaxPlayers.Maximum = maximum;
			LocalizationManager.BindText(
				MaxPlayerLabel,
				maximum < GameDefinition.DefaultMaximumPlayers
					? "ServerSetup.MaxPlayers.Limited"
					: "ServerSetup.MaxPlayers.Label",
				maximum);
		}

		private static void UpdateCompatibilityLabel(
			Label label,
			string actionResourceKey,
			GameVerificationEvidence? evidence)
		{
			bool verified = evidence != null;
			LocalizationManager.BindText(
				label,
				verified
					? "ServerSetup.Verification.Verified"
					: "ServerSetup.Verification.Unverified",
				LocalizationManager.Get(actionResourceKey));
			label.ForeColor = verified
				? Color.FromArgb(32, 214, 199)
				: Color.FromArgb(158, 172, 194);
		}

		private void SelectedGameChanged(object? sender, EventArgs eventArgs)
		{
			if (!_isLoading)
				GameSelectionChanged?.Invoke(this, EventArgs.Empty);
			SettingsControlChanged(sender, eventArgs);
		}

		private void SettingsControlChanged(object? sender, EventArgs eventArgs)
		{
			if (!_isLoading)
				SettingsChanged?.Invoke(this, EventArgs.Empty);
		}

		private static void SelectComboBoxValue(
			ComboBox comboBox,
			string value,
			string fallback)
		{
			if (comboBox.Items.Contains(value))
				comboBox.SelectedItem = value;
			else if (comboBox.Items.Contains(fallback))
				comboBox.SelectedItem = fallback;
			else if (comboBox.Items.Count > 0)
				comboBox.SelectedIndex = 0;
		}
	}
}

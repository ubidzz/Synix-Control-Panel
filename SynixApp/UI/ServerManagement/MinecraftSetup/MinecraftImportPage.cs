// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixEngine.Minecraft;
using System.ComponentModel;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftSetupLayout;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed class MinecraftImportPage : Form
{
	private readonly TextBox _folder = Entry("importServerFolder"), _name = Entry("importName");
	private readonly ModernSettingsComboBox _edition = Choices("importDetectedGame");
	private readonly ModernSettingsNumericUpDown _port = Number("importGamePort", 1), _other = Number("importOtherPort", 1);
	private readonly Label _primary = Caption(""), _secondary = Caption(""), _status = Caption("");
	private readonly ModernSettingsButton _submit;
	private IReadOnlyList<ExistingServerDetection> _matches = [];
	internal GameServer? ImportedServer { get; private set; }
	internal bool IsImporting { get; private set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<GameServer, Task> Register { get; init; } = ExistingServerImport.RegisterAsync;

	internal MinecraftImportPage()
	{
		Name = nameof(MinecraftImportPage);
		FormBorderStyle = FormBorderStyle.None;
		Font = new Font("Segoe UI", 10);
		BackColor = SettingsPalette.Window;
		Padding = new Padding(18, 16, 18, 12);
		var main = Grid([0], 112, 0, 62);
		var banner = new MinecraftLandscape { Margin = new(6, 0, 6, 8) };
		banner.Describe(Get("ImportTitle"), Get("ImportKeepFiles"));
		main.Add(banner, 0);
		var cards = Grid([0, 0], 0);
		var location = Grid([0], 72, 52, 78, 0);
		_folder.MaxLength = 32767;
		_folder.AccessibleName = Get("ImportLocation");
		location.Add(Caption(Get("ImportHelp")), 0);
		var path = Grid([0, 116], 0);
		path.Add(_folder, 0);
		_folder.Margin = new Padding(4, 10, 6, 3);
		path.Add(Command("importBrowse", "BrowseFolder", Browse), 0, 1);
		location.Add(path, 1);
		location.Add(Field(Get("SoftwareLabel"), _edition), 2);
		cards.Add(Card(Get("ImportLocation"), location), 0);
		var details = Grid([0, 0], 78, 34, 46, 82, 0);
		details.Add(Field(Get("NameLabel"), _name), 0, 0, 2);
		details.Add(_primary, 1);
		details.Add(_secondary, 1, 1);
		details.Add(_port, 2);
		details.Add(_other, 2, 1);
		details.Add(Caption(Get("ImportPorts")), 3, 0, 2);
		cards.Add(Card(Get("IdentityCard"), details), 0, 1);
		main.Add(cards, 1);
		var footer = Grid([130, 0, 188], 0);
		CancelButton = Command("btnCancel", "Cancel", Close);
		footer.Add((Control)CancelButton, 0);
		_status.Margin = new Padding(14, 1, 10, 1);
		footer.Add(_status, 0, 1);
		_submit = Command("minecraftConfirmImport", "ImportServer", Import);
		_submit.UseAccentStyle = true;
		footer.Add(_submit, 0, 2);
		main.Add(footer, 2);
		Controls.Add(main);
		_folder.TextChanged += (_, _) => Detect();
		_edition.SelectedIndexChanged += (_, _) => SelectEdition();
		ThemeManager.Apply(this);
		Detect();
	}

	private void Browse()
	{
		using var dialog = new FolderBrowserDialog
			{ Description = Get("ImportLocation"), ShowNewFolderButton = false, UseDescriptionForTitle = true };
		if (dialog.ShowDialog(TopLevelControl) != DialogResult.OK) return;
		if (_folder.Text == dialog.SelectedPath) Detect();
		else _folder.Text = dialog.SelectedPath;
	}

	private void Detect()
	{
		_matches = ExistingServerImport.DetectMinecraft(_folder.Text.Trim());
		_edition.Items.Clear();
		foreach (var match in _matches) _edition.Items.Add(match.DisplayName);
		_edition.Enabled = _matches.Count > 1;
		_name.Enabled = _submit.Enabled = _port.Enabled = _other.Enabled = false;
		_name.Clear();
		_primary.Text = _secondary.Text = "";
		_status.Text = Get("ImportMinecraftOnly");
		_status.ForeColor = SettingsPalette.SecondaryText;
		if (_matches.Count != 0) _edition.SelectedIndex = 0;
	}

	private void SelectEdition()
	{
		if (_edition.SelectedIndex < 0) return;
		_submit.Enabled = false;
		var match = _matches[_edition.SelectedIndex];
		bool bedrock = match.MinecraftEdition == MinecraftControlProfile.BedrockEdition;
		_port.AccessibleName = _primary.Text = Get(bedrock ? "IPv4Port" : "PlayPort");
		_other.AccessibleName = _secondary.Text = Get(bedrock ? "IPv6Port" : "QueryPort");
		_name.Text = ExistingServerImport.MakeUniqueName(match.DisplayName);
		try
		{
			var preview = new GameServer { Game = match.Game.Game, InstallPath = _folder.Text.Trim(),
				MinecraftEdition = match.MinecraftEdition, WorldName = bedrock ? "Bedrock level" : "world" };
			var found = MinecraftConfigurationSync.LoadForImport(preview);
			_port.Value = found.GamePort ? preview.Port : ExistingServerImport.FindAvailablePort(
				bedrock ? MinecraftControlProfile.BedrockDefaultPort : match.Game.Port, ServerRegistry.Servers);
			_other.Value = found.SecondaryPort ? preview.QueryPort : ExistingServerImport.FindAvailablePort(
				bedrock ? MinecraftControlProfile.BedrockDefaultIpv6Port : match.Game.QueryPort,
				ServerRegistry.Servers.Append(new GameServer { Port = _port.Value }));
			_port.Enabled = !found.GamePort;
			_other.Enabled = !found.SecondaryPort;
			_submit.Enabled = _name.Enabled = true;
			_status.Text = LocalizationManager.Get("Onboarding.Import.FoundOne", match.DisplayName);
			_status.ForeColor = SettingsPalette.Accent;
		}
		catch (Exception ex) { Error(ex); }
	}

	private async void Import()
	{
		if (IsImporting || _edition.SelectedIndex < 0) return;
		try
		{
			IsImporting = true;
			Enabled = false;
			var match = _matches[_edition.SelectedIndex];
			var server = ExistingServerImport.Create(_folder.Text, match.Game, _name.Text,
				_port.Value, _other.Value, ServerRegistry.Servers, match.MinecraftEdition);
			server.WorldName = MinecraftControlProfile.IsBedrock(server) ? "Bedrock level" : "world";
			MinecraftConfigurationSync.LoadForImport(server);
			if (server.Port != _port.Value || server.QueryPort != _other.Value)
				throw new InvalidDataException(Get("ImportChanged"));
			await Register(server);
			ImportedServer = server;
			Close();
		}
		catch (Exception ex) { Error(ex); }
		finally
		{
			IsImporting = false;
			if (!IsDisposed) Enabled = true;
		}
	}

	private void Error(Exception ex)
	{
		_status.Text = Core.SanitizeProblemReportText(ex.Message);
		_status.ForeColor = SettingsPalette.Warning;
	}
}

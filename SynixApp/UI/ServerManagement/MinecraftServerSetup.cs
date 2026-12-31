// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.Discord;
using Synix_Control_Panel.SynixEngine;
using System.ComponentModel;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftSetupLayout;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed partial class MinecraftServerSetup : Form
{
	private enum Step { Server, World, Automation, Discord, Review }
	private readonly GameServer? _existing;
	private readonly MinecraftVersionPicker _version;
	private bool Bedrock => _version.IsMinecraftBedrockSelected;
	private readonly MinecraftLandscape _banner = new() { Margin = new(6, 0, 6, 8) };
	private readonly Label _status = Caption("");
	private readonly Panel _content = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, AutoScroll = true };
	private readonly ModernSettingsButton[] _steps = new ModernSettingsButton[5];
	private readonly Control[] _pages;
	private readonly ModernSettingsButton _next, _back;
	private Step _step;

	private readonly TextBox _name = Entry("txtName"), _folder = Entry("txtInstallPath"), _world = Entry("minecraftWorld"),
		_seed = Entry("minecraftSeed"), _motd = Entry("minecraftMotd"), _rconSecret = Entry("txtRconPassword"),
		_arguments = Entry("txtExtraArgs");
	private readonly ModernSettingsComboBox _mode = Choices("minecraftMode");
	private readonly ModernSettingsNumericUpDown _players = Number("numMaxPlayers", 1, 100000),
		_memory = Number("numRam", 1, 128), _port = Number("numPort"), _secondary = Number("numQueryPort"),
		_rconPort = Number("numRconPort");
	private readonly CheckBox _defaultPath = Option("chkDefaultPath", "DefaultLocation"),
		_query = Option("minecraftQuery", "QueryEnabled"), _rcon = Option("chkEnableRcon", "EnableRcon"),
		_schedule = Option("chkEnableSchedule", "ScheduleRestarts"), _backup = Option("chkBackupOnStart", "BackupOnStart"),
		_update = Option("chkUpdateOnStart", "UpdateOnStart");
	private readonly Label _scheduleInfo = Caption("");
	private readonly Dictionary<string, Label> _review = new();
	private readonly DiscordSettingsPage _discord = new() { Name = "minecraftDiscord" };
	private readonly GameServer _automation = new();
	private readonly ModernSettingsButton _browse, _scheduleButton;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal GameServer? NewServer { get; private set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<MinecraftVersionPicker, Task> LoadVersions { get; init; } = static picker => picker.LoadVersionsAsync();

	internal MinecraftServerSetup(string runtime) : this(null, runtime == MinecraftControlProfile.BedrockEdition
		? runtime : MinecraftMetadataService.RequireLoader(runtime), false) { }

	internal MinecraftServerSetup(GameServer server, bool automation) : this(server,
		MinecraftControlProfile.IsBedrock(server) ? MinecraftControlProfile.BedrockEdition : server.MinecraftLoader, automation) { }

	private MinecraftServerSetup(GameServer? existing, string runtime, bool automation)
	{
		if (existing != null && !GameDatabase.IsMinecraft(existing.Game)) throw new ArgumentException(nameof(existing));
		_existing = existing;
		Name = nameof(MinecraftServerSetup);
		FormBorderStyle = FormBorderStyle.None;
		Font = new Font("Segoe UI", 10);
		BackColor = SettingsPalette.Window;
		ForeColor = SettingsPalette.PrimaryText;
		ClientSize = new(1180, 720);
		Padding = new Padding(18, 16, 18, 12);
		_version = new MinecraftVersionPicker(runtime, existing);
		_browse = Command("minecraftBrowse", "BrowseFolder", Browse);
		_scheduleButton = Command("minecraftEditRestart", "RestartSettings", EditSchedule);
		_back = Command("minecraftBack", "BackStep", () => ShowStep(_step - 1));
		_next = Command("btnSave", "InstallServer", Advance);
		_next.UseAccentStyle = true;
		_status.Name = "lblFooterStatus";
		var cancel = Command("btnCancel", "Cancel", () => { DialogResult = DialogResult.Cancel; Close(); });
		CancelButton = cancel;
		var main = Grid([0], 105, 54, 0, 60);
		var navigation = Grid([0, 0, 0, 0, 0], 0);
		foreach (Step step in Enum.GetValues<Step>())
		{
			int index = (int)step;
			var button = Command("minecraftStep" + step, "Step" + step, () => ShowStep(step));
			button.Text = $"{index + 1}   {button.Text}";
			_steps[index] = button;
			navigation.Add(button, 0, index);
		}
		var footer = Grid([128, 0, 124, 218], 0);
		footer.Add(cancel, 0);
		_status.Margin = new Padding(14, 1, 10, 1);
		footer.Add(_status, 0, 1);
		footer.Add(_back, 0, 2);
		footer.Add(_next, 0, 3);
		main.Add(_banner, 0);
		main.Add(navigation, 1);
		main.Add(_content, 2);
		main.Add(footer, 3);
		Controls.Add(main);

		_pages = [ServerPage(), WorldPage(), AutomationPage(), _discord, ReviewPage()];
		foreach (Control page in _pages)
		{
			page.Visible = false;
			page.Dock = DockStyle.Top;
			_content.Controls.Add(page);
		}
		_content.SizeChanged += (_, _) => SizePage();
		RestoreProfile();
		_name.TextChanged += (_, _) => { _discord.SetServerName(_name.Text.Trim()); if (_defaultPath.Checked) RefreshPath(); };
		_defaultPath.CheckedChanged += (_, _) => RefreshPath();
		_rcon.CheckedChanged += (_, _) => RefreshOptions();
		_query.CheckedChanged += (_, _) => RefreshOptions();
		_schedule.CheckedChanged += (_, _) => RefreshOptions();
		_version.SettingsChanged += (_, _) => UpdateStatus();
		foreach (TextBox input in new[] { _name, _world, _seed, _arguments, _rconSecret, _folder })
			input.TextChanged += (_, _) => UpdateStatus();
		foreach (var port in new[] { _port, _secondary, _rconPort })
			port.ValueChanged += (_, _) => UpdateStatus();
		ThemeManager.Apply(this);
		RefreshPath();
		RefreshOptions();
		ShowStep(automation ? Step.Automation : Step.Server);
		Shown += async (_, _) =>
		{
			if (IsDisposed) return;
			await LoadVersions(_version);
			if (!IsDisposed) UpdateStatus();
		};
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !IsDisposed && _version?.IsMinecraftBedrockSelected == true)
		{
			// Java-only controls are outside the Bedrock page tree.
			_memory.Dispose();
			_query.Dispose();
			_rcon.Dispose();
			_rconPort.Dispose();
			_rconSecret.Dispose();
		}
		base.Dispose(disposing);
	}

	private static CheckBox Option(string name, string key) => new()
	{
		Name = name, Text = Get(key), AutoSize = false, UseMnemonic = false, Cursor = Cursors.Hand,
		ForeColor = SettingsPalette.PrimaryText
	};

	private static Control Pair(string name, Control left, Control right, int height)
	{
		var pair = Grid([0, 0], 0);
		pair.Name = name;
		pair.MinimumSize = new Size(0, height);
		pair.Add(left, 0);
		pair.Add(right, 0, 1);
		return pair;
	}

	private Control ServerPage()
	{
		_folder.ReadOnly = true;
		_folder.MaxLength = 32767;
		var identity = Grid([0], 72, 72, 42, 52, 0);
		identity.Add(Field(Get("NameLabel"), _name), 0);
		identity.Add(Field(Get("AdvertisedName"), _motd), 1);
		identity.Add(_defaultPath, 2);
		var path = Grid([0, 110], 0);
		path.Add(_folder, 0);
		_folder.Margin = new(4, 11, 8, 4);
		path.Add(_browse, 0, 1);
		identity.Add(path, 3);
		identity.Add(Caption(Get(_existing == null ? "FolderHint" : "ExistingFolderHint")), 4);
		return Pair("minecraftServerPage", Card(Get("IdentityCard"), identity),
			Card(Get(Bedrock ? "BedrockSoftware" : "JavaSoftware"), _version), 378);
	}

	private Control WorldPage()
	{
		var world = Grid([0, 0], 74, 74, 74, 0);
		world.Add(Field(Get("LevelName"), _world), 0, 0, 2);
		world.Add(Field(Get("ModeLabel"), _mode), 1);
		world.Add(Field(Get("PlayerLimit"), _players), 1, 1);
		var seed = Grid([0, 94], 0);
		seed.Add(_seed, 0);
		seed.Add(Command("minecraftGenerateSeed", "GenerateSeed", () =>
			_seed.Text = GameServerInputValidator.GenerateWorldSeed()), 0, 1);
		world.Add(Field(Get("WorldSeed"), seed), 2, 0, Bedrock ? 2 : 1);
		_seed.AccessibleName = Get("WorldSeed");
		if (!Bedrock) world.Add(Field(Get("MemoryLimit"), _memory), 2, 1);
		world.Add(Caption(Get(_existing == null ? "NewWorldHint" : "WorldHelp")), 3, 0, 2);
		var network = Grid([0, 0], 74, 50, 74, 0);
		network.Add(Field(Get(Bedrock ? "IPv4Port" : "PlayPort"), _port), 0);
		network.Add(Field(Get(Bedrock ? "IPv6Port" : "QueryPort"), _secondary), 0, 1);
		if (!Bedrock)
		{
			network.Add(_query, 1);
			network.Add(_rcon, 1, 1);
			network.Add(Field(Get("RemotePort"), _rconPort), 2);
			_rconSecret.UseSystemPasswordChar = true;
			network.Add(Field(Get("RemoteSecret"), _rconSecret), 2, 1);
		}
		network.Add(Caption(Get(Bedrock ? "BedrockPortHint" : "JavaPortHint")), Bedrock ? 1 : 3, 0, 2);
		return Pair("minecraftWorldPage", Card(Get("WorldCard"), world), Card(Get("NetworkCard"), network), 366);
	}

	private Control AutomationPage()
	{
		var startup = Grid([0], 48, 48, 84, 0);
		startup.Add(_backup, 0);
		startup.Add(_update, 1);
		startup.Add(Field(Get("Arguments"), _arguments), 2);
		startup.Add(Caption(Get("StartupHint")), 3);
		var restart = Grid([0], 48, 70, 54, 0);
		restart.Add(_schedule, 0);
		restart.Add(_scheduleInfo, 1);
		restart.Add(_scheduleButton, 2);
		restart.Add(Caption(Get("ScheduleHint")), 3);
		return Pair("minecraftAutomationPage", Card(Get("StartupCard"), startup), Card(Get("ScheduleCard"), restart), 346);
	}

	private Control ReviewPage()
	{
		string[] profile = Bedrock
			? ["NameLabel", "SoftwareLabel", "ReleaseLabel", "LevelName", "ModeLabel", "PlayerLimit", "WorldSeed"]
			: ["NameLabel", "SoftwareLabel", "ReleaseLabel", "BuildLabel", "JavaLabel", "LevelName", "ModeLabel",
				"PlayerLimit", "MemoryLimit", "WorldSeed"];
		string[] network = Bedrock
			? ["IPv4Port", "IPv6Port", "StartupBackup", "StartupUpdate", "ScheduleCard", "StepDiscord", "Folder"]
			: ["PlayPort", "QueryPort", "RemotePort", "StartupBackup", "StartupUpdate", "ScheduleCard", "StepDiscord", "Folder"];
		return Pair("minecraftReviewPage", Card(Get("ReviewProfile"), ReviewRows(profile, false)),
			Card(Get("ReviewInstall"), ReviewRows(network, true)), Bedrock ? 412 : 462);
	}

	private Control ReviewRows(string[] keys, bool includeNotice)
	{
		var grid = Grid([166, 0], [.. keys.Select(key => key == "Folder" ? 58 : 34), 0]);
		for (int i = 0; i < keys.Length; i++)
		{
			string key = keys[i];
			var value = Caption("");
			value.Name = "review" + key;
			value.AccessibleName = Get(key);
			value.ForeColor = SettingsPalette.PrimaryText;
			grid.Add(Caption(Get(key)), i);
			grid.Add(value, i, 1);
			_review.Add(key, value);
		}
		if (includeNotice)
			grid.Add(Caption(Get(_existing == null ? "InstallNotice" : "EditNotice")), keys.Length, 0, 2);
		return grid;
	}

	private void SizePage()
	{
		var page = _pages[(int)_step];
		page.Height = Math.Max(page == _discord ? 510 : page.MinimumSize.Height, _content.ClientSize.Height);
	}

	private void ShowStep(Step step)
	{
		if (step == Step.Review && !TryReview()) return;
		_content.SuspendLayout();
		_pages[(int)_step].Visible = false;
		_content.AutoScrollPosition = Point.Empty;
		_step = step;
		SizePage();
		_pages[(int)step].Visible = true;
		_content.ResumeLayout(true);
		for (int i = 0; i < _steps.Length; i++) _steps[i].UseAccentStyle = i == (int)step;
		_banner.Describe(Get("Header" + step, _version.MinecraftEdition), Get("Hint" + step));
		_back.Visible = step != Step.Server;
		_next.Text = step == Step.Review ? Get(_existing == null ? "InstallServer" : "SaveProfile") :
			Get("NextStep", Get("Step" + (step + 1)));
		UpdateStatus();
	}

	private void Advance()
	{
		if (_step == Step.Review) SaveProfile();
		else ShowStep(_step + 1);
	}

	private void Browse()
	{
		using var dialog = new FolderBrowserDialog { Description = Get("ChooseFolder"), UseDescriptionForTitle = true };
		if (dialog.ShowDialog(TopLevelControl) != DialogResult.OK) return;
		_defaultPath.Checked = false;
		_folder.Text = dialog.SelectedPath;
	}

	private void RefreshPath()
	{
		_defaultPath.Enabled = _existing == null;
		_browse.Enabled = _existing == null;
		if (_existing != null) _folder.Text = _existing.InstallPath;
		else if (_defaultPath.Checked)
		{
			string safe = Core.Instance.GetSafeName(_name.Text.Trim());
			_folder.Text = _name.Text.Trim().Length == 0 || safe is "" or "." or ".." ? "" : Path.Combine(Core.GamesPath, "Minecraft", safe);
		}
		else if (_defaultPath.Enabled && _folder.Text.Length > 0) _folder.Clear();
	}

	private void RefreshOptions()
	{
		_secondary.Enabled = Bedrock || _query.Checked;
		_rconSecret.Enabled = _rconPort.Enabled = !Bedrock && _rcon.Checked;
		_scheduleButton.Enabled = _schedule.Checked;
		_scheduleInfo.Text = _schedule.Checked
			? Get("RestartDetails", _automation.RestartDays.Count(x => x), _automation.RestartTime)
			: Get("ScheduleOff");
		UpdateStatus();
	}

	private void EditSchedule()
	{
		using var dialog = new ScheduleSettingsGUI(_automation.RestartDays, _automation.RestartTime,
			_automation.SmartMaintenanceEnabled, _automation.MaintenanceWaitForPlayers, _automation.MaintenanceMaximumDelayMinutes,
			_automation.MaintenanceBackupBeforeRestart, _automation.MaintenanceUpdateBeforeRestart);
		if (dialog.ShowDialog(TopLevelControl) != DialogResult.OK) return;
		_automation.RestartDays = dialog.SelectedDays;
		_automation.RestartTime = dialog.SelectedTime;
		_automation.SmartMaintenanceEnabled = dialog.SmartMaintenanceEnabled;
		_automation.MaintenanceWaitForPlayers = dialog.WaitForPlayers;
		_automation.MaintenanceMaximumDelayMinutes = dialog.MaximumDelayMinutes;
		_automation.MaintenanceBackupBeforeRestart = dialog.BackupBeforeRestart;
		_automation.MaintenanceUpdateBeforeRestart = dialog.UpdateBeforeRestart;
		RefreshOptions();
	}
}

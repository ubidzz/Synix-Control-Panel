// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.Design;
using Synix_Control_Panel.SynixApp.FileFolderHandler;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixApp.UI.Discord;
using Synix_Control_Panel.SynixEngine;
using Synix_Control_Panel.SynixEngine.Minecraft;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.ComponentModel;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

internal sealed partial class MinecraftServerSetup
{
	private SynixServerPasswords _passwords = new("", "", "");
	private bool _locked;
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<bool> SaveRegistry { get; set; } = FileHandler.SaveServers;

	private void RestoreProfile()
	{
		var current = _existing;
		_seed.MaxLength = 128;
		_motd.MaxLength = 2048;
		_rconSecret.MaxLength = 4096;
		_name.Text = current?.ServerName ?? "";
		_motd.PlaceholderText = Get("UseName");
		_motd.Text = current?.MinecraftAdvertisedName ?? "";
		_world.Text = string.IsNullOrWhiteSpace(current?.WorldName) ? Bedrock ? "Bedrock level" : "world" : current.WorldName;
		_world.ReadOnly = current != null;
		_seed.Text = current?.WorldSeed ?? GameServerInputValidator.GenerateWorldSeed();
		_defaultPath.Checked = current?.IsDefaultPath ?? true;
		_players.Value = current?.MaxPlayers ?? 10;
		_memory.Value = current?.MaxRam ?? 4;
		_mode.Items.AddRange(MinecraftControlProfile.GameModes.Where(mode => !Bedrock || mode != "Spectator").ToArray());
		_mode.SelectedItem = MinecraftControlProfile.NormalizeGameMode(current?.GameMode);
		if (_mode.SelectedIndex < 0) _mode.SelectedIndex = 0;
		_port.Value = current?.Port ?? ExistingServerImport.FindAvailablePort(
			Bedrock ? MinecraftControlProfile.BedrockDefaultPort : 25565, ServerRegistry.Servers);
		var reserved = new GameServer { Port = _port.Value };
		_secondary.Value = current?.QueryPort ?? ExistingServerImport.FindAvailablePort(
			Bedrock ? MinecraftControlProfile.BedrockDefaultIpv6Port : 25565, ServerRegistry.Servers.Append(reserved));
		reserved.QueryPort = _secondary.Value;
		_query.Checked = !Bedrock && (current?.MinecraftQueryEnabled ?? true);
		_rcon.Checked = !Bedrock && current?.EnableRcon == true;
		if (!Bedrock)
			_rconPort.Value = current?.RconPort is >= 1024 and <= 65535 ? current.RconPort :
				ExistingServerImport.FindAvailablePort(25575, ServerRegistry.Servers.Append(reserved));
		_arguments.Text = current?.ExtraArgs ?? "";
		_discord.SetPrivacyMode(Properties.Settings.Default.PrivacyMode);
		_discord.SetServerName(_name.Text);
		if (current == null)
		{
			_discord.LoadSettings(false, "", DiscordNotificationEvent.All, []);
			return;
		}
		_backup.Checked = current.BackupOnStart;
		_update.Checked = current.UpdateOnStart;
		_schedule.Checked = current.IsScheduledRestartEnabled;
		_automation.RestartDays = (bool[])current.RestartDays.Clone();
		_automation.RestartTime = current.RestartTime;
		_automation.SmartMaintenanceEnabled = current.SmartMaintenanceEnabled;
		_automation.MaintenanceWaitForPlayers = current.MaintenanceWaitForPlayers;
		_automation.MaintenanceMaximumDelayMinutes = current.MaintenanceMaximumDelayMinutes;
		_automation.MaintenanceBackupBeforeRestart = current.MaintenanceBackupBeforeRestart;
		_automation.MaintenanceUpdateBeforeRestart = current.MaintenanceUpdateBeforeRestart;
		if (Core.TryRevealServerSecrets(current, out var secrets) && Core.TryRevealDiscordWebhookRoutes(current, out var routes))
		{
			_passwords = secrets.Passwords;
			_rconSecret.Text = _passwords.RconPassword;
			_discord.LoadSettings(current.IsDiscordAlertEnabled, secrets.DiscordWebhook, current.DiscordEvents, routes);
		}
		else _locked = true;
	}

	private string? CheckInputs(Step page)
	{
		if (_locked) return Get("ProtectedSettings");
		switch (page)
		{
			case Step.Server:
				if (_name.Text.Trim().Length == 0) return Get("NameRequired");
				if (ServerRegistry.Servers.Any(s => s != _existing && GameDatabase.IsMinecraft(s.Game) &&
					s.ServerName.Equals(_name.Text.Trim(), StringComparison.OrdinalIgnoreCase))) return Get("NameInUse");
				if (!Path.IsPathFullyQualified(_folder.Text)) return Get("NeedFolder");
				if (_version.IsLoadingMinecraftMetadata) return Get("LoadingReleases");
				if (_version.MinecraftMetadataError.Length > 0) return _version.MinecraftMetadataError;
				if (!Bedrock && (_version.cmbMinecraftLoader.SelectedIndex < 0 ||
					_version.cmbGameVersion.SelectedIndex < 0 || !_version.HasMinecraftLoaderSelection)) return Get("NeedBuild");
				break;
			case Step.World:
				if (_existing == null)
				{
					try { MinecraftWorlds.ValidateName(_world.Text.Trim()); }
					catch (InvalidDataException ex) { return ex.Message; }
				}
				// Query uses UDP and Bedrock uses two address families. Only RCON competes with the TCP game port.
				if (_rcon.Checked && _rconPort.Value == _port.Value) return Get("SamePorts");
				if (_rcon.Checked && string.IsNullOrWhiteSpace(_rconSecret.Text)) return Get("NeedPassword");
				break;
			case Step.Automation:
				if (_schedule.Checked && !_automation.RestartDays.Any(day => day)) return Get("NeedDay");
				if (!Core.TryValidateExtraArguments(_arguments.Text, out string error)) return error;
				break;
		}
		return null;
	}

	private void UpdateStatus(string? message = null)
	{
		if (IsDisposed || Disposing) return;
		string? problem = CheckInputs(_step);
		string? error = message ?? problem;
		_status.Text = error ?? Get(_step == Step.Review ? "ReadyReview" : "SetupReady");
		_status.ForeColor = error == null ? SettingsPalette.Accent : SettingsPalette.Warning;
		_next.Enabled = NewServer == null && problem == null;
	}

	private bool Problem(Step page, string message)
	{
		if (_step != page) ShowStep(page);
		UpdateStatus(message);
		return false;
	}

	private bool ValidateProfile(out DiscordSettingsSnapshot discord)
	{
		discord = null!;
		foreach (var page in new[] { Step.Server, Step.World, Step.Automation })
			if (CheckInputs(page) is { } problem) return Problem(page, problem);
		if (!_discord.TryGetSettings(out discord, out string discordError)) return Problem(Step.Discord, discordError);
		if (!GameServerInputValidator.TryValidate(GameDatabase.GetGame("Minecraft")!, _name.Text.Trim(),
			Passwords(), out string inputError)) return Problem(Step.Server, inputError);
		if (_existing == null)
		{
			try
			{
				string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_folder.Text));
				ModPathSafety.EnsureNoLinks(path);
				if (File.Exists(path) || Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any() ||
					ServerRegistry.Servers.Any(s => !string.IsNullOrWhiteSpace(s.InstallPath) &&
						Path.TrimEndingDirectorySeparator(Path.GetFullPath(s.InstallPath)).Equals(path, StringComparison.OrdinalIgnoreCase)))
					return Problem(Step.Server, Get("FolderOccupied"));
			}
			catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
			{
				return Problem(Step.Server, Get("BadFolder"));
			}
		}

		foreach (int port in SelectedPorts().Distinct())
		{
			if (Core.Instance.GetConfiguredPortCollisionOwner(port, _existing) != null || Core.Instance.IsPortInUseLocally(port))
				return Problem(Step.World, Get("BusyPort", port));
		}
		return true;
	}

	private List<int> SelectedPorts()
	{
		var ports = new List<int> { _port.Value };
		if (Bedrock || _query.Checked) ports.Add(_secondary.Value);
		if (_rcon.Checked) ports.Add(_rconPort.Value);
		return ports;
	}

	private bool TryReview()
	{
		if (!ValidateProfile(out var discord)) return false;
		static string State(bool enabled) => Get(enabled ? "EnabledLabel" : "DisabledLabel");
		_review["NameLabel"].Text = _name.Text.Trim();
		_review["SoftwareLabel"].Text = Bedrock ? Get("BedrockSoftware") : _version.MinecraftLoader;
		_review["ReleaseLabel"].Text = _version.GameVersionForInstall;
		_review["LevelName"].Text = _world.Text.Trim();
		_review["ModeLabel"].Text = _mode.Text;
		_review["PlayerLimit"].Text = _players.Value.ToString();
		_review["WorldSeed"].Text = _seed.Text.Trim();
		_review[Bedrock ? "IPv4Port" : "PlayPort"].Text = _port.Value.ToString();
		_review[Bedrock ? "IPv6Port" : "QueryPort"].Text = Bedrock || _query.Checked ? _secondary.Value.ToString() : State(false);
		if (!Bedrock)
		{
			_review["BuildLabel"].Text = _version.MinecraftLoaderVersion;
			_review["JavaLabel"].Text = _version.ResolvedMinecraftJavaVersion.ToString();
			_review["MemoryLimit"].Text = _memory.Value.ToString();
			_review["RemotePort"].Text = _rcon.Checked ? _rconPort.Value.ToString() : State(false);
		}
		_review["StartupBackup"].Text = State(_backup.Checked);
		_review["StartupUpdate"].Text = State(_update.Checked);
		_review["ScheduleCard"].Text = _schedule.Checked ? _scheduleInfo.Text : State(false);
		_review["StepDiscord"].Text = State(discord.MasterEnabled || discord.Routes.Any(route => route.Enabled));
		_review["Folder"].Text = _folder.Text;
		return true;
	}

	private SynixServerPasswords Passwords() => _passwords with { RconPassword = Bedrock ? "" : _rconSecret.Text };

	private GameServer BuildProfile(DiscordSettingsSnapshot discord)
	{
		var server = new GameServer
		{
			DataSchemaVersion = ServerDataMigrator.CurrentVersion, Game = "Minecraft", ServerName = _name.Text.Trim(),
			ConfigurationIdentity = _existing?.ConfigurationIdentity ?? "", DisplayIcon = _existing?.DisplayIcon!,
			PreserveImportedConfiguration = _existing?.PreserveImportedConfiguration ?? false,
			ManagedConfigurationVersion = _existing?.ManagedConfigurationVersion ?? 0, IsFirstBoot = _existing?.IsFirstBoot ?? true,
			InstallPath = _folder.Text, IsDefaultPath = _defaultPath.Checked, ExtraArgs = _arguments.Text,
			MinecraftEdition = _version.MinecraftEdition, GameVersion = _version.GameVersionForInstall,
			MinecraftLoader = _version.MinecraftLoader, MinecraftLoaderVersion = _version.MinecraftLoaderVersion,
			RequiredJavaVersion = Bedrock ? 0 : _version.ResolvedMinecraftJavaVersion,
			MinecraftAdvertisedName = string.IsNullOrWhiteSpace(_motd.Text) ? null : _motd.Text.Trim(),
			GameMode = _mode.Text, WorldName = _world.Text.Trim(), WorldSeed = _seed.Text.Trim(),
			MaxPlayers = _players.Value, MaxRam = _memory.Value,
			Port = _port.Value, QueryPort = _secondary.Value, MinecraftQueryEnabled = _query.Checked,
			EnableRcon = _rcon.Checked, RconPort = Bedrock ? 0 : _rconPort.Value,
			EnableMinecraftManagementProtocol = !Bedrock && (_existing?.EnableMinecraftManagementProtocol ?? true),
			MinecraftManagementPort = Bedrock ? 0 : _existing?.MinecraftManagementPort ?? 0,
			MinecraftManagementTlsEnabled = _existing?.MinecraftManagementTlsEnabled ?? false,
			BackupOnStart = _backup.Checked, UpdateOnStart = _update.Checked,
			IsScheduledRestartEnabled = _schedule.Checked, RestartTime = _automation.RestartTime,
			RestartDays = _automation.RestartDays, SmartMaintenanceEnabled = _automation.SmartMaintenanceEnabled,
			MaintenanceWaitForPlayers = _automation.MaintenanceWaitForPlayers,
			MaintenanceMaximumDelayMinutes = _automation.MaintenanceMaximumDelayMinutes,
			MaintenanceBackupBeforeRestart = _automation.MaintenanceBackupBeforeRestart,
			MaintenanceUpdateBeforeRestart = _automation.MaintenanceUpdateBeforeRestart,
			LastMaintenanceDate = _existing?.LastMaintenanceDate ?? "",
			IsDiscordAlertEnabled = discord.MasterEnabled, DiscordEvents = discord.MasterEvents
		};
		if (!Bedrock) MinecraftControlProfile.EnsureDefaults(server, ServerRegistry.Servers.Where(s => s != _existing));
		if (!Core.IsGameServerConfigSafe(server) || !Core.IsGameServerConfigSafe(_rconSecret.Text))
			throw new InvalidDataException(LocalizationManager.Get("ServerSetup.Dialog.IllegalInput.Body"));
		Core.SetServerSecrets(server, new SynixServerSecrets(Passwords(), discord.MasterWebhook));
		Core.SetDiscordWebhookRoutes(server, discord.Routes);
		return server;
	}

	private void SaveProfile()
	{
		if (NewServer != null || _step != Step.Review || !ValidateProfile(out var discord)) return;
		var servers = ServerRegistry.Servers;
		int index = _existing == null ? servers.Count : servers.IndexOf(_existing);
		if (index < 0 || _existing != null && !Core.Instance.CanEditServer(_existing))
		{
			UpdateStatus(Get("ReopenServer"));
			return;
		}
		try
		{
			GameServer server = BuildProfile(discord);
			if (_existing == null) servers.Add(server);
			else servers[index] = server;
			try
			{
				if (!SaveRegistry()) throw new IOException(LocalizationManager.Get("Configuration.Sync.SaveEntry"));
			}
			catch
			{
				if (_existing == null) servers.Remove(server);
				else servers[index] = _existing;
				throw;
			}
			NewServer = server;
			ServerActivityHistory.Current.Record(server, "ConfigurationSaved");
			DialogResult = DialogResult.OK;
			Close();
		}
		catch (Exception ex) { UpdateStatus(Core.SanitizeProblemReportText(ex.Message)); }
	}
}

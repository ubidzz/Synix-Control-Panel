// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.ModManagement;
using System.Globalization;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations;

internal sealed class CubicOdysseyConfiguration : ConfigurationDefinition
{
	public override string GameName => "Cubic Odyssey";
	public override string RelativePath => @"config\server_config.txt";
	public override ConfigFormat Format => ConfigFormat.Space;
	internal override bool CanSeedGeneratedConfiguration => true;
	public override ManagedConfigurationInput SupportedInputs =>
		ManagedConfigurationInput.ServerName | ManagedConfigurationInput.MaxPlayers |
		ManagedConfigurationInput.Port | ManagedConfigurationInput.ServerPassword;
	public override IReadOnlyList<ConfigurationBinding> Bindings { get; } =
	[
		new("startingPort", c => c.Server.Port.ToString(CultureInfo.InvariantCulture), serverField: ConfigurationServerField.Port, unsetValue: "0"),
		new("endingPort", c => c.Server.Port.ToString(CultureInfo.InvariantCulture)),
		new("serverName", c => c.Server.ServerName, serverField: ConfigurationServerField.ServerName),
		new("serverPassword", c => c.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
		new("maxPlayers", c => c.Server.MaxPlayers.ToString(CultureInfo.InvariantCulture), serverField: ConfigurationServerField.MaxPlayers)
	];

	public override string? CreateTemplate(ConfigurationContext context)
	{
		// Steam ships the current schema as a sample. Leave difficulty, seed and
		// visibility alone, and enable diagnostics only for newly created files.
		string sample = ResolveFullPath(context.Server) + ".sample";
		ModPathSafety.EnsureNoLinks(sample);
		if (!File.Exists(sample)) return null;
		string text = File.ReadAllText(sample);
		var values = ConfigHandler.LoadConfigText(text, Format);
		foreach (var value in values.Where(v => v.Key == "enableLogging"))
			value.Value = "TRUE";
		return ConfigHandler.BuildUpdatedText(text, values, Format);
	}

	internal static void PrepareSaveSlot(GameServer server)
	{
		// The dedicated server creates metadata but silently fails to promote
		// the world, economy and quest files if the initial slot is absent.
		string slot = Path.Combine(server.InstallPath, "save_server", "0", "0");
		ModPathSafety.EnsureNoLinks(slot);
		Directory.CreateDirectory(slot);
	}
}

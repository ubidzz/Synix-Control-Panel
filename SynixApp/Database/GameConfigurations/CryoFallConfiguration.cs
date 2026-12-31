// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;
using System.Globalization;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations;

// The game generates a public/private identity pair on first launch. Never
// seed that file from another installation or include it in a full reset.
internal sealed class CryoFallConfiguration : ConfigurationDefinition
{
	public override string GameName => "CryoFall";
	public override string RelativePath => @"Data\SettingsServer.xml";
	public override ConfigFormat Format => ConfigFormat.XML;
	public override ManagedConfigurationInput SupportedInputs =>
		ManagedConfigurationInput.ServerName | ManagedConfigurationInput.Port | ManagedConfigurationInput.MaxPlayers;
	public override IReadOnlyList<ConfigurationBinding> Bindings { get; } =
	[
		new("port", c => c.Server.Port.ToString(CultureInfo.InvariantCulture), "settings.network.port", ConfigurationServerField.Port),
		new("name", c => c.Server.ServerName, "settings.server.name", ConfigurationServerField.ServerName),
		new("players_max_count", c => c.Server.MaxPlayers.ToString(CultureInfo.InvariantCulture),
			"settings.server.players_max_count", ConfigurationServerField.MaxPlayers)
	];
}

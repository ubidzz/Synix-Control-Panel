// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class AmericanTruckSimulatorConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("lobby_name", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("password", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("max_players", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers),
			new("connection_dedicated_port", context => context.Server.Port.ToString(), serverField: ConfigurationServerField.Port),
			new("query_dedicated_port", context => context.Server.QueryPort.ToString(), serverField: ConfigurationServerField.QueryPort)
		];

		public override string GameName => "American Truck Simulator";
		public override int SchemaVersion => 2;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerName |
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.MaxPlayers |
			ManagedConfigurationInput.Port |
			ManagedConfigurationInput.QueryPort;
		public override string RelativePath => "server_config.sii";
		public override ConfigFormat Format => ConfigFormat.SII;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

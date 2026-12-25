// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class HoldfastConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("server_name", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("server_password", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("server_admin_password", context => context.Passwords.AdminPassword, serverField: ConfigurationServerField.AdminPassword),
			new("server_port", context => context.Server.Port.ToString(), serverField: ConfigurationServerField.Port),
			new("steam_query_port", context => context.Server.QueryPort.ToString(), serverField: ConfigurationServerField.QueryPort),
			new("maximum_players", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers)
		];

		public override string GameName => "Holdfast: Nations At War";
		public override int SchemaVersion => 3;
		public override bool SupportsFullReset => true;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.AdminPassword |
			ManagedConfigurationInput.MaxPlayers |
			ManagedConfigurationInput.QueryPort |
			ManagedConfigurationInput.Port;
		public override string RelativePath =>
			@"serverconfig_default.txt";
		public override ConfigFormat Format => ConfigFormat.Space;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

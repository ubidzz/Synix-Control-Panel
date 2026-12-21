// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class AskaConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("display name", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("server name", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("password", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("steam game port", context => context.Server.Port.ToString(), serverField: ConfigurationServerField.Port),
			new("steam query port", context => context.Server.QueryPort.ToString(), serverField: ConfigurationServerField.QueryPort)
		];

		public override string GameName => "ASKA";
		public override int SchemaVersion => 3;
		public override bool SupportsFullReset => true;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.QueryPort |
			ManagedConfigurationInput.Port;
		public override string RelativePath => "server properties.txt";
		public override ConfigFormat Format => ConfigFormat.StandardINI;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

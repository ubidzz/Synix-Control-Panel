// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class GroundBranchConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("ServerName", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("ServerPassword", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("MaxPlayers", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers)
		];

		public override string GameName => "Ground Branch";
		public override int SchemaVersion => 3;
		public override bool SupportsFullReset => true;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.MaxPlayers;
		public override string RelativePath => @"GroundBranch\ServerConfig\Server.ini";
		public override ConfigFormat Format => ConfigFormat.StandardINI;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

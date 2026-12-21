// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class AssettoCorsaCompetizioneConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("serverName", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("password", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("adminPassword", context => context.Passwords.AdminPassword, serverField: ConfigurationServerField.AdminPassword),
			new("maxCarSlots", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers)
		];

		public override string GameName => "Assetto Corsa Competizione";
		public override int SchemaVersion => 3;
		public override bool SupportsFullReset => true;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.AdminPassword |
			ManagedConfigurationInput.MaxPlayers;
		public override string RelativePath => @"server\cfg\settings.json";
		public override ConfigFormat Format => ConfigFormat.JSON;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class AngelsFallFirstConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("AdminPassword", context => context.Passwords.AdminPassword,
				"[Engine.AccessControl] / AdminPassword", serverField: ConfigurationServerField.AdminPassword),
			new("MaxPlayers", context => context.Server.MaxPlayers.ToString(),
				"[Engine.GameInfo] / MaxPlayers", serverField: ConfigurationServerField.MaxPlayers),
			new("MaxPlayers", context => context.Server.MaxPlayers.ToString(),
				"[AFFGame.AFFGameInfo_Incursion] / MaxPlayers", serverField: ConfigurationServerField.MaxPlayers),
			new("ServerName", context => context.Server.ServerName,
				"[Engine.GameReplicationInfo] / ServerName", serverField: ConfigurationServerField.ServerName),
			new("ServerName", context => context.Server.ServerName,
				"[AFFGame.AFFGameReplicationInfo] / ServerName", serverField: ConfigurationServerField.ServerName)
		];

		public override string GameName => "Angels Fall First";
		public override int SchemaVersion => 2;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.AdminPassword |
			ManagedConfigurationInput.MaxPlayers |
			ManagedConfigurationInput.ServerName;
		public override string RelativePath => @"AFFGame\Config\PCServer-AFFGame.ini";
		public override ConfigFormat Format => ConfigFormat.StandardINI;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

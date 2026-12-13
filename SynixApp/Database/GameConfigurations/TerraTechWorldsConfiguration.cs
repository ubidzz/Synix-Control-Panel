// ============================================================================
// PROJECT: Synix Game Server Control Panel
// AUTHOR: Jason Turner (ubidzz)
// COPYRIGHT: © 2026 All Rights Reserved.
//
// LEGAL NOTICE:
// This source code is proprietary and confidential.
// 1. Permission is granted for PERSONAL, NON-COMMERCIAL use only.
// 2. You may modify this code for your own use, but you may NOT redistribute,
//    rebrand, or sell this code or derivative works without written consent.
// 3. The "Synix" brand and logic remain the property of Jason Turner.
// ============================================================================
using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class TerraTechWorldsConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("Password", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("Port", context => context.Server.Port.ToString(), serverField: ConfigurationServerField.Port),
			new("SlotCount", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers)
		];

		public override string GameName => "TerraTech Worlds";
		public override int SchemaVersion => 1;
		public override bool SupportsFullReset => true;
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.Port |
			ManagedConfigurationInput.MaxPlayers;
		public override string RelativePath => @"dedicated_server_config.json";
		public override ConfigFormat Format => ConfigFormat.JSON;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

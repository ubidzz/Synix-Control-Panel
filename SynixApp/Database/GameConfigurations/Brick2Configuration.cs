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
	internal sealed class Brick2Configuration : ConfigurationDefinition
	{
		// The first launch generates the full world schema. Only sync the three lobby settings.
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("name", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("maxPlayers", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers),
			new("password", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password)
		];

		public override string GameName => "BRICK 2 - Rags 2 Riches";
		public override bool PreservesInstalledTemplate => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerName |
			ManagedConfigurationInput.MaxPlayers |
			ManagedConfigurationInput.ServerPassword;
		public override string RelativePath => @"BRICK_2\Saved\BrickServer.json";
		public override ConfigFormat Format => ConfigFormat.JSON;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	}
}

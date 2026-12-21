// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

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

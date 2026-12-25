// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class Ns2CombatConfiguration : TemplateConfigurationDefinition
	{
		private static readonly ConfigurationTemplate[] Files =
		[
			new("ServerConfig.json",
				"""{ "serverName": "{ServerName}", "maxPlayers": {MaxPlayers} }""")
		];

		public override string GameName => "NS2: Combat";
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;
	}
}


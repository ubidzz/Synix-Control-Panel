// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class FactorioConfiguration : TemplateConfigurationDefinition
	{
		private static readonly ConfigurationTemplate[] Files =
		[
			new(@"data\server-settings.json",
				"""{ "name": "{ServerName}", "max_players": {MaxPlayers} }""")
		];

		public override string GameName => "Factorio";
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;
	}
}


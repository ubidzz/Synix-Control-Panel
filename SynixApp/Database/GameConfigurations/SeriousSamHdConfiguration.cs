// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class SeriousSamHdConfiguration : TemplateConfigurationDefinition
	{
		private static readonly ConfigurationTemplate[] Files =
		[
			new("server.cfg",
				"""
				rconpass = "{AdminPassword}";
				sessionname = "{ServerName}"
				gam_ctMaxPlayers = {MaxPlayers}
				gamemode = "Cooperative"
				gam_bAutoCycleMaps = 1
				""")
		];

		private static readonly string[] GameAliases =
		[
			"Serious Sam HD: The First Encounter",
			"Serious Sam 3: BFE"
		];

		public override string GameName => "Serious Sam HD: The Second Encounter";
		public override IReadOnlyList<string> Aliases => GameAliases;
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;
	}
}


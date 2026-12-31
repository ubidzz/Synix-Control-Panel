// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class SeriousSam2017Configuration : TemplateConfigurationDefinition
	{
		private static readonly ConfigurationTemplate[] Files =
		[
			new("server.cfg",
				"""
				rconpass = "{AdminPassword}";
				sessionname = "{ServerName}"
				port = {Port}
				"""),
			new("gameoptions.cfg",
				"""
				gam_ctMaxPlayers = {MaxPlayers}
				gam_ctMinPlayers = 1
				gamemode = "Cooperative"
				gam_bAutoCycleMaps = 1
				""")
		];

		public override string GameName => "Serious Sam 2017";
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;
	}
}


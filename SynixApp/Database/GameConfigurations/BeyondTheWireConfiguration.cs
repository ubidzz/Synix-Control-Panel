// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class BeyondTheWireConfiguration : TemplateConfigurationDefinition
	{
		private static readonly ConfigurationTemplate[] Files =
		[
			new(@"WireGame\ServerConfig\Server.cfg",
				"""
				ServerName="{ServerName}"
				ServerPassword="{Password}"
				MaxPlayers={MaxPlayers}
				NumReservedSlots=0
				IsLANMatch=false
				ShouldAdvertise=true
				NumPlayersDiffForTeamChanges=3
				AllowTeamChanges=true
				PreserveTeam=false
				PreventTeamChangeIfUnbalanced=true
				EnforceTeamBalance=true
				RejoinSquadDelayAfterKick=180
				RecordDemos=false
				ServerMessageInterval=300
				VehicleClaimingDisabled=false
				AllowCommunityAdminAccess=false
				AllowDevProfiling=false
				PublicQueueLimit=10
				EnableProgression=true
				BotsLimit=40
				BotAccuracy_cmDispersionAt10000cm=50
				BotForwardDetectionRange_cm=15000
				BotCloseDetectionRange_cm=500
				""", 3)
		];

		public override string GameName => "Beyond the Wire";
		public override int SchemaVersion => 3;
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;
	}
}

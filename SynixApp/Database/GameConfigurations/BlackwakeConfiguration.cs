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
namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class BlackwakeConfiguration : TemplateConfigurationDefinition
	{
		// Defaults emitted by BlackwakeServer.exe on a clean first launch.
		private static readonly ConfigurationTemplate[] Files =
		[
			new("Server.cfg",
				"""
				serverName={ServerName}
				useIp=
				port={Port}
				sport={QueryPort}
				discordLink=
				hideFromList=0
				password={Password}
				restartHour=00
				useBots=1
				teamCount=6
				captureSpeedMultiplier=1
				resourceGainMultiplier=1
				useAndWinByTickets=1
				ticketAmount=300
				useTicketScaling=1
				friendlyFireCanToggle=0
				allowFortModes=1
				shipSpeedFactor=1
				gateExplosiveAmount=10
				towerHealthHits=10
				compCTB=0
				friendlyPlayerCollision=0
				friendlySpreadFires=0
				friendlyFire=0
				friendlyShipDamage=0
				forceEqualFactions=1
				playerUpdateRate=15
				allowGlobalVoice=0
				""")
		];

		public override string GameName => "Blackwake";
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;
	}
}

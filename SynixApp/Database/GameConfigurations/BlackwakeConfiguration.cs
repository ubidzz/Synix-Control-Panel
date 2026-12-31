// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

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

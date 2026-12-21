// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class AbioticFactorConfiguration : ConfigurationDefinition
	{
		public override string GameName => "Abiotic Factor";
		public override int SchemaVersion => 2;
		public override bool PreservesInstalledTemplate => true;
		public override string RelativePath =>
			@"AbioticFactor\Saved\Config\WindowsServer\GameUserSettings.ini";
		public override ConfigFormat Format => ConfigFormat.StandardINI;
	}
}

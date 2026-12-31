// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class CoreKeeperConfiguration : ConfigurationDefinition
	{
		public override string GameName => "Core Keeper";
		public override bool UsesConfigurationFile => false;

		public override ConfigurationApplyResult Apply(ConfigurationContext context) =>
			ConfigurationApplyResult.ArgumentsOnly();
	}
}

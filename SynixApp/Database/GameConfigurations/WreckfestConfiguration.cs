// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class WreckfestConfiguration : ConfigurationDefinition
	{
		public override string GameName => "Wreckfest";
		public override bool SupportsFullReset => true;
		public override string RelativePath => "server_config.cfg";

		public override bool NeedsStructuralRepair(ConfigurationContext context)
		{
			string sourcePath = ResolveFullPath(
				context.Server,
				"initial_server_config.cfg");
			if (!File.Exists(sourcePath))
			{
				return false;
			}

			string targetPath = ResolveFullPath(context.Server);
			return !ConfigHandler.HasRequiredStructure(
				targetPath,
				File.ReadAllText(sourcePath),
				Format);
		}

		public override ConfigurationApplyResult ResetToTemplate(
			ConfigurationContext context)
		{
			try
			{
				string sourcePath = ResolveFullPath(
					context.Server,
					"initial_server_config.cfg");
				if (!File.Exists(sourcePath))
				{
					return ConfigurationApplyResult.Failure(
						LocalizationManager.Get(
							"Configuration.Apply.InitialNotGenerated",
							GameName));
				}

				return ReplaceWithTemplates(
					context,
					[new ResetTemplate(
						RelativePath,
						File.ReadAllText(sourcePath),
						Format)]);
			}
			catch (Exception exception)
			{
				return ConfigurationApplyResult.Failure(
					LocalizationManager.Get(
						"Configuration.Apply.ResetGameFailed",
						GameName,
						exception.Message));
			}
		}

		public override ConfigurationApplyResult Apply(ConfigurationContext context)
		{
			try
			{
				string targetPath = ResolveFullPath(context.Server);
				if (File.Exists(targetPath))
				{
					return new ConfigurationApplyResult(
						true,
						true,
						false,
						false,
						LocalizationManager.Get(
							"Configuration.Apply.AlreadyPresent",
							GameName));
				}

				string sourcePath = ResolveFullPath(
					context.Server,
					"initial_server_config.cfg");
				if (!File.Exists(sourcePath))
				{
					return new ConfigurationApplyResult(
						true,
						false,
						false,
						false,
						LocalizationManager.Get(
							"Configuration.Apply.InitialNotGenerated",
							GameName));
				}

				File.Copy(sourcePath, targetPath, false);
				return new ConfigurationApplyResult(
					true,
					true,
					true,
					true,
					LocalizationManager.Get(
						"Configuration.Apply.ServerConfigurationCreated",
						GameName));
			}
			catch (Exception ex)
			{
				return ConfigurationApplyResult.Failure(
					LocalizationManager.Get(
						"Configuration.Apply.CreateFailed",
						GameName,
						ex.Message));
			}
		}
	}
}

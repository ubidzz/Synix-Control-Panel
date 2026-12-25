// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class SurviveTheNightsConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("ServerName", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("ServerPassword", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("ServerPort", context => context.Server.Port.ToString(), serverField: ConfigurationServerField.Port)
		];

		public override string GameName => "Survive the Nights";
		public override int SchemaVersion => 2;
		public override bool SupportsFullReset => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.Port;
		public override string RelativePath => @"Config\ServerConfig.txt";
		public override ConfigFormat Format => ConfigFormat.StandardINI;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;

		public override string? CreateTemplate(ConfigurationContext context)
		{
			string sourcePath = ResolveFullPath(
				context.Server,
				@"STN_Dedicated_Server_Data\StreamingAssets\Config_Template\ServerConfig.txt");
			return File.Exists(sourcePath)
				? File.ReadAllText(sourcePath)
				: null;
		}
	}
}

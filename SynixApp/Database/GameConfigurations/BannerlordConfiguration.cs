// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class BannerlordConfiguration : ConfigurationDefinition
	{
		private static readonly ConfigurationBinding[] ManagedBindings =
		[
			new("ServerName", context => context.Server.ServerName, serverField: ConfigurationServerField.ServerName),
			new("GamePassword", context => context.Passwords.ServerPassword, serverField: ConfigurationServerField.Password),
			new("AdminPassword", context => context.Passwords.AdminPassword, serverField: ConfigurationServerField.AdminPassword),
			new("MaxNumberOfPlayers", context => context.Server.MaxPlayers.ToString(), serverField: ConfigurationServerField.MaxPlayers)
		];

		public override string GameName => "Mount & Blade II: Bannerlord";
		public override int SchemaVersion => 2;
		public override bool SupportsFullReset => true;
		public override ManagedConfigurationInput SupportedInputs =>
			ManagedConfigurationInput.ServerPassword |
			ManagedConfigurationInput.AdminPassword |
			ManagedConfigurationInput.MaxPlayers;
		public override string RelativePath =>
			@"Modules\Native\CustomServerconfig.txt";
		public override ConfigFormat Format => ConfigFormat.Space;
		public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;

		public override string? CreateTemplate(ConfigurationContext context)
		{
			string nativeDirectory = ResolveFullPath(
				context.Server,
				@"Modules\Native\placeholder.txt");
			nativeDirectory = Path.GetDirectoryName(nativeDirectory)!;
			string preferred = Path.Combine(nativeDirectory, "ds_config_tdm.txt");
			if (File.Exists(preferred))
			{
				return File.ReadAllText(preferred);
			}

			string? available = Directory.Exists(nativeDirectory)
				? Directory.EnumerateFiles(nativeDirectory, "ds_config_*.txt")
					.OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
					.FirstOrDefault()
				: null;
			return available == null ? null : File.ReadAllText(available);
		}
	}
}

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
using Synix_Control_Panel.SynixApp.ServerHandler;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations
{
	internal sealed class AstroneerConfiguration : TemplateConfigurationDefinition
	{
		private const string SettingsSection = "/Script/Astro.AstroServerSettings";
		private const int Revision = 2;
		private static readonly ConfigurationTemplate[] Files =
		[
			new(@"Astro\Saved\Config\WindowsServer\AstroServerSettings.ini",
				$"[{SettingsSection}]\r\nPublicIP={{PublicIP}}\r\n", Revision),
			new(@"Astro\Saved\Config\WindowsServer\Engine.ini",
				"[URL]\r\nPort={Port}\r\n", Revision)
		];

		public override string GameName => "ASTRONEER";
		public override int SchemaVersion => Revision;
		public override bool SupportsFullReset => false;
		public override bool RequiresNetworkAddresses => true;
		internal override bool CanSeedGeneratedConfiguration => true;
		protected override IReadOnlyList<ConfigurationTemplate> Templates => Files;

		public override ConfigurationApplyResult Apply(ConfigurationContext context)
		{
			try
			{
				context = WithConfiguredAddress(context);
				if (!IsUsableAddress(context.PublicIp))
					return ConfigurationApplyResult.Failure(LocalizationManager.Get(
						"Configuration.Apply.NetworkFailed", "AstroServerSettings.ini / PublicIP"));
				if (context.Server.Port is < 1 or > 65535)
					return ConfigurationApplyResult.Failure(LocalizationManager.Get(
						"Configuration.Apply.ManagedSettingsMissing", "Engine.ini / [URL] / Port"));
				return base.Apply(context);
			}
			catch (Exception ex)
			{
				return ConfigurationApplyResult.Failure(LocalizationManager.Get(
					"Configuration.Apply.CreateFailed", GameName, ex.Message));
			}
		}

		private static bool IsUsableAddress(string value) =>
			IPAddress.TryParse(value, out IPAddress? address) &&
			address.AddressFamily == AddressFamily.InterNetwork &&
			!address.Equals(IPAddress.Any) && !address.Equals(IPAddress.Broadcast);

		// Respect a manually configured address, including when IP discovery is offline.
		private ConfigurationContext WithConfiguredAddress(ConfigurationContext context)
		{
			string? configured = ConfigHandler.LoadConfig(ResolveFullPath(context.Server), Format)
				.FirstOrDefault(item => item.Section == SettingsSection && item.Key == "PublicIP")?.Value;
			return configured != null && IsUsableAddress(configured)
				? new(context.Server, context.Passwords, context.Identity, context.LocalIp, configured)
				: context;
		}

		public override IReadOnlyList<ConfigurationValidationItem> Validate(ConfigurationContext context) =>
			base.Validate(WithConfiguredAddress(context));

		protected override (bool Changed, IReadOnlyList<string> Missing) UpdateManagedValues(
			string path, string template, string expandedTemplate, ConfigurationContext context)
		{
			// Each file has one managed setting. Unreal generates many unrelated entries
			// and often omits [URL] entirely. Never rebuild the file from the template.
			ConfigLine desired = ConfigHandler.LoadConfigText(expandedTemplate, Format).Single();
			ConfigurationTextSnapshot snapshot = ConfigurationTextSnapshot.Read(path);
			string text = snapshot.Text;
			List<ConfigLine> values = ConfigHandler.LoadConfigText(text, Format);
			ConfigLine? existing = values.FirstOrDefault(value => value.Path == desired.Path);
			if (existing != null)
			{
				if (existing.Value == desired.Value)
					return (false, []);
				existing.Value = desired.Value;
				ConfigHandler.SaveConfig(path, [existing], Format);
				return (true, []);
			}

			string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
			string header = $"[{desired.Section}]";
			string setting = $"{desired.Key}={desired.Value}";
			Match section = Regex.Match(text, @"(?m)^[ \t]*" + Regex.Escape(header) + @"[^\r\n]*");
			if (section.Success)
				text = text.Insert(section.Index + section.Length, newline + setting);
			else
				text += (text.Length > 0 && !text.EndsWith('\n') ? newline : "") +
					header + newline + setting + newline;

			ConfigurationFileWriter.WriteAtomically(path, snapshot.Encode(text));
			return (true, []);
		}
	}
}

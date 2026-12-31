// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.ServerHandler;

namespace Synix_Control_Panel.SynixApp.Database.GameConfigurations;

internal sealed class AvorionConfiguration : ConfigurationDefinition
{
	private static readonly ConfigurationBinding[] ManagedBindings =
	[
		new("password", context => context.Passwords.ServerPassword,
			"[Administration] / password", ConfigurationServerField.Password)
	];

	public override string GameName => "Avorion";
	public override string RelativePath => @"galaxies\{map}\server.ini";
	public override ManagedConfigurationInput SupportedInputs => ManagedConfigurationInput.ServerPassword;
	public override IReadOnlyList<ConfigurationBinding> Bindings => ManagedBindings;
	internal override bool CanSeedGeneratedConfiguration => true;

	// Avorion reads the join password before generating the remaining settings.
	// It has no --password switch. RCON uses a different credential.
	public override string CreateTemplate(ConfigurationContext context) => "[Administration]\r\npassword=\r\n";

	internal static bool IsValidGalaxyName(string? name) =>
		!string.IsNullOrWhiteSpace(name) && name == name.Trim() && !name.EndsWith('.') &&
		name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
		!name.Contains("{port}", StringComparison.Ordinal) && !name.Contains("{query}", StringComparison.Ordinal);

	internal static string InvalidGalaxyMessage =>
		LocalizationManager.Get("GameDefinition.Error.UnsafePath", "Avorion", "galaxy-name");

	public override ConfigurationApplyResult Apply(ConfigurationContext context)
	{
		if (!IsValidGalaxyName(context.Server.WorldName))
			return ConfigurationApplyResult.Failure(InvalidGalaxyMessage);

		// Do not clear an existing galaxy's manually set password on adoption.
		if (context.Server.ManagedConfigurationVersion == 0 &&
			string.IsNullOrEmpty(context.Passwords.ServerPassword) && ConfigurationFileExists(context.Server))
			return new(true, true, false, false, LocalizationManager.Get("Configuration.Apply.AlreadyPresent", GameName));

		ConfigurationApplyResult result = base.Apply(context);
		// An ambiguous or missing password key must not start a protected server without its password.
		return result.Succeeded && !result.Complete && !string.IsNullOrEmpty(context.Passwords.ServerPassword)
			? ConfigurationApplyResult.Failure(result.Message)
			: result;
	}
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Localization;

/// <summary>
/// Keeps the value used by Synix separate from the translated text shown to
/// the user. This prevents a language change from altering saved settings,
/// launch arguments, or game configuration values.
/// </summary>
internal sealed class LocalizedOption
{
	private readonly string? _displayText;

	public LocalizedOption(string value, string resourceKey)
		: this(value, resourceKey, null)
	{
	}

	private LocalizedOption(
		string value,
		string? resourceKey,
		string? displayText)
	{
		Value = value;
		_displayText = displayText;
		ResourceKey = resourceKey ?? string.Empty;
	}

	public static LocalizedOption FromDisplayText(
		string value,
		string displayText) =>
		new(value, null, displayText);

	public string Value { get; }

	public string ResourceKey { get; }

	public override string ToString()
	{
		return _displayText ?? LocalizationManager.Get(ResourceKey);
	}
}

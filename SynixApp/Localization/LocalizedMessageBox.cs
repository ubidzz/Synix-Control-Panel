// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.Localization;

/// <summary>
/// Keeps confirmation and error dialogs on the selected interface language.
/// Variable server data and technical exception details remain unchanged.
/// </summary>
internal static class LocalizedMessageBox
{
	internal static MessageBoxOptions WithReadingDirection(MessageBoxOptions options) =>
		LocalizationManager.IsRightToLeft
			? options | MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign
			: options;

	public static DialogResult Show(
		string text,
		string caption = "",
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
		MessageBoxOptions options = 0) =>
		MessageBox.Show(
			ApplicationUiService.DialogOwner,
			LocalizationManager.TranslateMessageText(text),
			LocalizationManager.TranslateMessageText(caption),
			buttons, icon, defaultButton, WithReadingDirection(options));

	public static DialogResult Show(
		IWin32Window? owner,
		string text,
		string caption = "",
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
		MessageBoxOptions options = 0) =>
		MessageBox.Show(
			owner,
			LocalizationManager.TranslateMessageText(text),
			LocalizationManager.TranslateMessageText(caption),
			buttons, icon, defaultButton, WithReadingDirection(options));
}

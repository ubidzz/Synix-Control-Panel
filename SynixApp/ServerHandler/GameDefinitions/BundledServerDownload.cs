// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Security.Cryptography;

namespace Synix_Control_Panel.SynixApp.ServerHandler;

// These Steam downloads contain a playable client. Only the reviewed server
// entry point may be used, even if the client also exists in the same folder.
internal sealed record BundledServerDownload(string Profile, string AppId, string Executable, string? Mode = null)
{
	private static readonly BundledServerDownload[] Packages =
	[
		new("stormworks-build-and-rescue", "573090", "server64.exe"),
		new("counter-strike-2", "730", @"game\bin\win64\cs2.exe", "-dedicated")
	];

	internal static BundledServerDownload? For(GameDefinition game) =>
		Array.Find(Packages, entry => entry.Profile == game.DefinitionId || entry.AppId == game.AppID);

	internal string DownloadContents =>
		$"⚠ {LocalizationManager.Get("ServerSetup.Review.Game")} + {LocalizationManager.Get("Diagnostics.Health.Area.ServerFiles")}";

	internal string ServerCommand => Mode == null ? Executable : $"{Executable} {Mode}";

	internal bool Matches(GameDefinition game, string arguments) =>
		game.DefinitionId == Profile && game.AppID == AppId &&
		Executable.Equals(game.ExeName, StringComparison.OrdinalIgnoreCase) &&
		(Mode == null || WindowsLaunchArguments.Parse(arguments).FirstOrDefault() == Mode);

	// Steam tool 1247090 still installs a file named server64.exe. This exact
	// binary only shows a relocation notice. Do not accept it in old installs.
	internal static bool IsRetiredLauncher(GameDefinition game, FileInfo file)
	{
		if (game.AppID != "573090" || !file.Exists || file.Length != 13312)
			return false;
		using var stream = file.OpenRead();
		return Convert.ToHexString(SHA256.HashData(stream)) ==
			"3351835B0134E4D89CB192123DDC91D44131B45A60122E8889E4C0BB084BC1B9";
	}

	internal string InvalidLaunchMessage(GameDefinition game) =>
		LocalizationManager.Get("GameDefinition.Error.InvalidFieldValue", game.Game,
			LocalizationManager.Get("Catalog.Column.ServerProgram")) + " " + ServerCommand;
}

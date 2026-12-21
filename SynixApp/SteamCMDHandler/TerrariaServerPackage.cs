// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Synix_Control_Panel.SynixEngine.ModManagement;

namespace Synix_Control_Panel.SynixApp.SteamCMDHandler;

internal static class TerrariaServerPackage
{
	internal const string IndexUrl = "https://terraria.org/api/get/dedicated-servers-names";
	internal const long MaxArchiveSize = 256L * 1024 * 1024;
	internal static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
	{
		// Only the small version index is buffered. The ZIP is streamed to disk.
		MaxResponseContentBufferSize = 16384
	};

	// The first name is for PC. Never accept links, paths or the mobile fallback.
	internal static string ResolveArchive(string index)
	{
		string? name = JsonSerializer.Deserialize<string[]>(index)?.FirstOrDefault();
		if (name == null || !Regex.IsMatch(name, @"\Aterraria-server-[0-9]{3,12}\.zip\z"))
			throw InvalidPackage();
		return "https://terraria.org/api/download/pc-dedicated-server/" + name;
	}

	// The official archive also contains other platforms, scripts and a sample
	// serverconfig.txt. Keep the user's configuration and worlds across updates.
	private static readonly string[] WindowsFiles =
	[
		"GNS_Wrapper.dll", "OpenNAT.dll", "ReLogic.Native.dll", "steamnetworkingsockets.dll", "TerrariaServer.exe"
	];

	internal static void ExtractWindows(Stream archive, string fileName, string root)
	{
		string version = fileName["terraria-server-".Length..^".zip".Length];
		using ZipArchive zip = new(archive, ZipArchiveMode.Read, leaveOpen: true);
		List<(ZipArchiveEntry Entry, string Destination, string Temporary)> files = [];
		long remaining = MaxArchiveSize;
		foreach (string file in WindowsFiles)
		{
			string path = $"{version}/Windows/{file}";
			var matches = zip.Entries.Where(e => e.FullName == path).Take(2).ToArray();
			if (matches.Length != 1 || matches[0].Length <= 0 || matches[0].Length > remaining)
				throw InvalidPackage();
			remaining -= matches[0].Length;
			string destination = ModPathSafety.Resolve(root, file);
			files.Add((matches[0], destination, destination + $".{Guid.NewGuid():N}.tmp"));
		}

		// Check and decompress the entire set before replacing any runtime files.
		try
		{
			foreach (var file in files)
				file.Entry.ExtractToFile(file.Temporary);
			foreach (var file in files)
				File.Move(file.Temporary, file.Destination, overwrite: true);
		}
		finally
		{
			foreach (var file in files)
				File.Delete(file.Temporary);
		}
	}

	private static InvalidDataException InvalidPackage() =>
		new(LocalizationManager.Get("Validator.GameFilesMissing"));
}

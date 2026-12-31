// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.ServerHandler;

internal static class ServerPackageDownload
{
	internal static async Task CopyAsync(HttpClient client, string url, Stream destination, string fileName,
		Action<string> log, long maximumSize = long.MaxValue, int progressStep = 1)
	{
		using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
		response.EnsureSuccessStatusCode();
		long? length = response.Content.Headers.ContentLength;
		if (length > maximumSize) throw new InvalidDataException(LocalizationManager.Get("Validator.GameFilesMissing"));
		await using Stream input = await response.Content.ReadAsStreamAsync();
		byte[] buffer = new byte[81920];
		long total = 0;
		int last = -1;
		int count;
		while ((count = await input.ReadAsync(buffer)) > 0)
		{
			total += count;
			if (total > maximumSize) throw new InvalidDataException(LocalizationManager.Get("Validator.GameFilesMissing"));
			await destination.WriteAsync(buffer.AsMemory(0, count));
			if (length is not > 0) continue;
			int percent = (int)(100d * total / length.Value);
			if (last == -1 || percent >= last + progressStep || (percent == 100 && last != 100))
			{
				log(LocalizationManager.Get("Installer.Activity.Downloading", fileName, percent));
				last = percent;
			}
		}
	}
}

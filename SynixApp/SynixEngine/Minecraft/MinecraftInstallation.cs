// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.FileFolderHandler;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine.Minecraft;

namespace Synix_Control_Panel.SynixEngine;

public partial class Core
{
	internal async Task<bool> InstallMinecraftServerAsync(GameServer server, Action<string?> display)
	{
		if (!GameCapabilityResolver.UsesMinecraftLifecycle(server)) throw new ArgumentException(nameof(server));
		using var progress = new MinecraftInstallProgress(server, display);
		return await RunInstallationAsync(server, GameDatabase.GetGame("Minecraft")!, async () =>
		{
			int result = await MinecraftServerInstaller.InstallAsync(server, message =>
			{
				progress.Report(message);
				Log(message);
			});
			return result == 0 ? null : MinecraftAddOnText.Get("InstallFailed");
		}, progress: progress);
	}

	private async Task<bool> UpdateMinecraftServerAsync(GameServer server)
	{
		string action = LocalizationManager.Get("ServerActions.Operation.Update");
		try
		{
			isDownloadActive = true;
			LogLocalized("ServerActions.Activity.UpdateStarted", Color.White, true, server.Game);
			_ = SendDiscordNotification(server, DiscordNotificationEvent.UpdateStarted,
				LocalizationManager.Get("ServerActions.Notification.OperationStarted.Title", action),
				LocalizationManager.Get("ServerActions.Notification.OperationStarted.Body", server.ServerName), Color.Cyan);
			await MinecraftRuntimeUpdater.ApplyAsync(server, FileHandler.SaveServers, new Progress<string>(message => Log(message)));
			LogLocalized("ServerActions.Activity.UpdateFinished", Color.Green, true, server.Game);
			_ = SendDiscordNotification(server, DiscordNotificationEvent.UpdateCompleted,
				LocalizationManager.Get("ServerActions.Notification.OperationCompleted.Title", action),
				LocalizationManager.Get("ServerActions.Notification.OperationCompleted.Body", server.ServerName), Color.LimeGreen);
			return true;
		}
		catch (Exception ex)
		{
			string error = SanitizeProblemReportText(ex.Message);
			LogLocalized("ServerActions.Activity.OperationError", Color.Red, true, action, error);
			_ = SendDiscordNotification(server, DiscordNotificationEvent.UpdateFailed,
				LocalizationManager.Get("ServerActions.Notification.OperationFailed.Title", action), error, Color.Red);
			return false;
		}
		finally
		{
			isDownloadActive = false;
			UpdateGridStatus();
		}
	}
}

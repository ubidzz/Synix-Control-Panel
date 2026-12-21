// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.Database;
using Synix_Control_Panel.SynixApp.ServerHandler;
using static Synix_Control_Panel.SynixEngine.Core;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal enum ServerPanelAction { Start, Stop, Restart, Update, Backup, Status }
internal sealed record ServerActionAvailability(bool Enabled, string Reason = "");
internal sealed record ServerPanelResult(bool Succeeded, string Message, bool Cancelled = false);
internal sealed record HologramServer(string Id, string Name, string Game, string State,
    string Players, string Uptime, bool Online, bool Busy,
    IReadOnlyDictionary<ServerPanelAction, ServerActionAvailability> Actions, string Progress = "");

internal interface IServerPanelCommands
{
    IReadOnlyList<HologramServer> Snapshot();
    Task<ServerPanelResult> ExecuteAsync(string serverId, ServerPanelAction action);
}

/// <summary>Shared by the full dashboard and compact view; all work remains in Core.</summary>
internal sealed class ServerPanelCommands(Func<IReadOnlyList<GameServer>> servers,
    Func<IWin32Window?> owner, Func<bool> ready) : IServerPanelCommands
{
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);

    public IReadOnlyList<HologramServer> Snapshot() => servers().Select(server =>
    {
        string id = ServerActivityHistory.ServerKey(server);
        bool online = server.Status == StatusManager.GetStatus(ServerState.Running) && server.HasAnnouncedOnline;
        bool busy = _pending.Contains(id) || Design.BusyStatusPresentation.TryGetBusyState(server.Status, out _);
        string players = online && GameDatabase.SupportsPlayerCountMonitoring(server) && server.PlayerCount != "N/A"
            ? server.PlayerCount : HologramText.Get("Unavailable");
        string state = online ? HologramText.Get("Online") : LocalizationManager.TranslateRuntimeText(server.Status);
        if (!online && server.Status == StatusManager.GetStatus(ServerState.Running))
            state = StartupLimitReached(server.StartTime, DateTime.Now)
                ? $"{state} · {LocalizationManager.Get("Catalog.NotVerified")}"
                : HologramText.Get("Checking");
        return new HologramServer(id, server.ServerName, server.DisplayGameName, state, players,
            server.StartTime.HasValue && server.Status == StatusManager.GetStatus(ServerState.Running)
                ? server.Uptime : HologramText.Get("Unavailable"), online, busy,
            Enum.GetValues<ServerPanelAction>().ToDictionary(action => action, action => Availability(server, action)),
            busy ? ServerActivityHistory.Current.Read(server).Entries.LastOrDefault()?.Description ?? "" : "");
    }).ToArray();

    private ServerActionAvailability Availability(GameServer server, ServerPanelAction action)
    {
        if (!ready()) return new(false, HologramText.Get("Initializing"));
        if (_pending.Contains(ServerActivityHistory.ServerKey(server))) return new(false, HologramText.Get("Busy"));
        if (action == ServerPanelAction.Status) return new(true);
        if (!Core.Instance.PassSpamLock(server, out string reason, action.ToString())) return new(false, reason);
        bool running = server.Status == StatusManager.GetStatus(ServerState.Running);
        bool stopped = server.Status == StatusManager.GetStatus(ServerState.Stopped) && !server.PID.HasValue;
        if (action is ServerPanelAction.Stop or ServerPanelAction.Restart)
            return new(running, running ? "" : HologramText.Get("RequiresRunning"));
        if (!stopped) return new(false, HologramText.Get("RequiresStopped"));
        if (action == ServerPanelAction.Update && Core.Instance.isDownloadActive) return new(false, HologramText.Get("Busy"));
        GameInfo? definition = GameDatabase.GetGame(server.Game);
        bool supported = action == ServerPanelAction.Backup ? Directory.Exists(server.InstallPath) :
            definition != null && (action != ServerPanelAction.Update || !string.IsNullOrWhiteSpace(definition.AppID));
        return new(supported, supported ? "" : HologramText.Get("Unsupported"));
    }

    public async Task<ServerPanelResult> ExecuteAsync(string serverId, ServerPanelAction action)
    {
        // Resolve at execution, never by a row number, name or the current selection.
        GameServer[] matches = servers().Where(server => ServerActivityHistory.ServerKey(server) == serverId).ToArray();
        if (matches.Length != 1) return new(false, HologramText.Get("Removed"));
        GameServer server = matches[0];
        ServerActionAvailability availability = Availability(server, action);
        if (!availability.Enabled) return new(false, availability.Reason);
        if (!_pending.Add(serverId)) return new(false, HologramText.Get("Busy"));
        try
        {
            // Core retains its operation leases, validation, authentication and confirmation dialogs.
            bool succeeded;
            switch (action)
            {
                case ServerPanelAction.Start: succeeded = await Core.Instance.ExecuteStartSequence(server); break;
                case ServerPanelAction.Stop: succeeded = await Core.Instance.StopServerAndReport(server); break;
                case ServerPanelAction.Restart: succeeded = await Core.Instance.ExecuteStartSequence(server, "RESTART"); break;
                case ServerPanelAction.Update: succeeded = await Core.Instance.UpdateServerAndReport(server, "UPDATE"); break;
                case ServerPanelAction.Backup: return await BackupAsync(server);
                case ServerPanelAction.Status:
                    await Core.Instance.UpdatePlayerCount(server);
                    Core.Instance.UpdateGridStatus();
                    succeeded = true;
                    break;
                default: return new(false, HologramText.Get("Unsupported"));
            }
            return new(succeeded, succeeded ? HologramText.Format("Completed", HologramText.Get(action.ToString())) : HologramText.Get("Incomplete"));
        }
        catch (Exception exception)
        {
            ApplicationLogService.WriteSuppressedException(exception);
            return new(false, SecretRedactor.Redact(exception.Message));
        }
        finally { _pending.Remove(serverId); }
    }

    private async Task<ServerPanelResult> BackupAsync(GameServer server)
    {
        ServerBackupPreflight preflight = await Core.Instance.CreateServerBackupPreflightAsync(server);
        if (!preflight.Succeeded) return new(false, preflight.Message);
        if (!preflight.HasEnoughSpace) return new(false, LocalizationManager.Get("Dashboard.Backup.NotEnoughSpace.Body",
            Core.FormatBytes(preflight.SourceBytes), Core.FormatBytes(preflight.RequiredBytes),
            Core.FormatBytes(preflight.AvailableBytes), preflight.BackupFolder));
        DialogResult confirmation = LocalizedMessageBox.Show(owner(),
            LocalizationManager.Get("Dashboard.Backup.Confirm.Body", server.ServerName, preflight.FileCount,
                Core.FormatBytes(preflight.SourceBytes), Core.FormatBytes(preflight.RequiredBytes), Core.FormatBytes(preflight.AvailableBytes)),
            LocalizationManager.Get("Dashboard.Backup.Confirm.Title"), MessageBoxButtons.YesNo, MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button2);
        if (confirmation != DialogResult.Yes) return new(false, HologramText.Get("Cancelled"), true);
        bool succeeded = await Core.Instance.ExecuteBackup(server, StartContext.Manual);
        return new(succeeded, succeeded ? HologramText.Format("Completed", HologramText.Get("Backup")) :
            LocalizationManager.Get("Backup.Creation.Failed"));
    }
}

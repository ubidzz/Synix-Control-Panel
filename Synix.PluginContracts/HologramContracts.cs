// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.ComponentModel;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal enum ServerPanelAction { Start, Stop, Restart, Update, Backup, Status }
internal enum HologramVisualStyle { Folders, MiniServers }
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

internal interface IHologramPreferences : INotifyPropertyChanged
{
    event EventHandler? LanguageChanged;
    bool AlwaysOnTop { get; }
    bool ReducedMotion { get; }
    bool DarkBackground { get; }
    HologramVisualStyle ObjectStyle { get; }
    string Position { get; }
    void SavePosition(string position);
}

// Keep desktop rendering types out of the dashboard and its published runtime.
internal interface IHologramPlugin
{
    IHologramWindow Create(IServerPanelCommands commands, IHologramPreferences preferences);
    void VerifyLayout();
}

internal interface IHologramWindow
{
    event EventHandler? ContentRendered;
    event EventHandler? Closed;
    event EventHandler? RestoreRequested;
    event EventHandler? SettingsRequested;
    IntPtr Handle { get; }
    void ShowModeless();
    bool Activate();
    void Close();
}

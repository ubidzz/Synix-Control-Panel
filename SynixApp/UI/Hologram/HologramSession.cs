// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

/// <summary>Selection and in-flight work survive refreshes without leaking results to another server.</summary>
internal sealed class HologramSession(IServerPanelCommands commands)
{
    private readonly Dictionary<string, ServerPanelResult> _results = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    internal string? SelectedId { get; private set; }
    internal IReadOnlyList<HologramServer> Servers { get; private set; } = [];
    internal HologramServer? Selected => Servers.FirstOrDefault(server => server.Id == SelectedId);
    internal bool Locked { get; set; }
    internal ServerPanelResult? Result => SelectedId is { } id ? _results.GetValueOrDefault(id) : null;
    internal bool IsPending(string id) => _pending.Contains(id);
    internal void Refresh()
    {
        // A damaged/imported server list can repeat a path. Keep the view usable but
        // never offer an action on an identity that resolves to more than one server.
        Servers = commands.Snapshot().GroupBy(server => server.Id, StringComparer.Ordinal)
            .Select(group => group.Count() == 1 ? group.First() : group.First() with
            {
                Actions = Enum.GetValues<ServerPanelAction>().ToDictionary(action => action,
                    _ => new ServerActionAvailability(false, HologramText.Get("Removed")))
            }).ToArray();
        if (SelectedId != null && Servers.All(server => server.Id != SelectedId)) SelectedId = null;
        foreach (string id in _results.Keys.Except(Servers.Select(server => server.Id)).ToArray()) _results.Remove(id);
    }
    internal void Select(string? id) => SelectedId = Servers.Any(server => server.Id == id) ? id : null;
    internal async Task RunAsync(ServerPanelAction action)
    {
        string? id = SelectedId;
        if (Locked || id == null || Selected?.Actions.GetValueOrDefault(action)?.Enabled != true || !_pending.Add(id)) return;
        _results.Remove(id);
        try { _results[id] = await commands.ExecuteAsync(id, action); }
        catch (Exception exception) { _results[id] = new(false, SecretRedactor.Redact(exception.Message)); }
        finally { _pending.Remove(id); Refresh(); }
    }
}

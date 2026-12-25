// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.UI.Firewall;

/// <summary>One live monitor per dashboard, including while the user manages servers.</summary>
internal sealed class FirewallSession(Func<IFirewallWindow> create, Action<IntPtr> hidePanel, Action restorePanel,
    Action<FirewallMonitorState, int>? report = null) : IDisposable
{
    private IFirewallWindow? _window;
    private bool _rendered;
    private bool _panelHidden;
    // Active means the user switched views. Monitoring alone must never hide the dashboard.
    internal bool Active { get; private set; }

    internal void StartBackground()
    {
        if (_window != null) return;
        _window = create();
        try
        {
            _window.ContentRendered += Rendered;
            _window.RestoreRequested += ReturnToPanel;
            _window.Closed += Closed;
            _window.MonitoringChanged += report;
            _window.StartMonitoring();
        }
        catch
        {
            Detach()?.Close();
            throw;
        }
    }

    internal void Open()
    {
        if (Active) return;
        StartBackground();
        Active = true;
        try
        {
            _window!.ShowModeless();
            // WPF only guarantees ContentRendered for the initial show.
            if (_rendered) SwitchToFirewall();
        }
        catch
        {
            try { Dispose(); }
            finally { Restore(); }
            throw;
        }
    }

    private void Rendered(object? sender, EventArgs e)
    {
        _rendered = true;
        SwitchToFirewall();
    }

    private void SwitchToFirewall()
    {
        if (!Active || _panelHidden || _window is not { IsVisible: true } view || view.Handle == IntPtr.Zero) return;
        _panelHidden = true;
        hidePanel(view.Handle);
    }

    private void ReturnToPanel(object? sender, EventArgs e)
    {
        if (!Active) return;
        try { _window?.Hide(); }
        finally { Restore(); }
    }

    private void Restore()
    {
        Active = false;
        if (!_panelHidden) return;
        _panelHidden = false;
        restorePanel();
    }

    private void Closed(object? sender, EventArgs e)
    {
        Detach();
        Restore();
    }

    private IFirewallWindow? Detach()
    {
        var window = _window;
        if (window == null) return null;
        window.ContentRendered -= Rendered;
        window.RestoreRequested -= ReturnToPanel;
        window.Closed -= Closed;
        window.MonitoringChanged -= report;
        _window = null;
        _rendered = false;
        return window;
    }

    public void Dispose()
    {
        Active = false;
        Detach()?.Close();
    }
}

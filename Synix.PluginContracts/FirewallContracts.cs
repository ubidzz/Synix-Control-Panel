// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.UI.Firewall;

// The network monitor never receives a server list, game credentials or server commands.
internal interface IFirewallPlugin
{
    IFirewallWindow Create();
    int RunUdpObserver(string[] args);
    void VerifyLayout();
}

internal interface IFirewallWindow
{
    event EventHandler? ContentRendered;
    event EventHandler? Closed;
    event EventHandler? RestoreRequested;
    IntPtr Handle { get; }
    bool IsVisible { get; }
    void ShowModeless();
    void Hide();
    void Close();
}

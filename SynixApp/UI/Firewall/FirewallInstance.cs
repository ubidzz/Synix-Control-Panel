// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.UI.Firewall;

/// <summary>Shares the standalone EXE's single-instance event within this Windows session.</summary>
internal sealed class FirewallInstance(string name = @"Local\SynixFirewall.Standalone.Show.v1") : IDisposable
{
    private EventWaitHandle? _owned;

    // The dashboard calls this on the UI thread before loading any plug-in code.
    // Creation and ownership must be atomic, including during simultaneous sign-in.
    internal bool TryAcquire(bool showStandalone)
    {
        if (_owned != null) return true;

        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool first);
        if (first)
        {
            _owned = signal;
            return true;
        }

        // Only an explicit click/shortcut should restore a standalone window.
        // Keeping a second handle here would hide the exit of the original owner.
        using (signal)
        {
            if (showStandalone) signal.Set();
        }
        return false;
    }

    public void Dispose()
    {
        _owned?.Dispose();
        _owned = null;
    }
}

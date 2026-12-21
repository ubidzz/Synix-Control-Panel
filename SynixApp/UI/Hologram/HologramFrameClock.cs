// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

/// <summary>Runs on Synix's existing WinForms UI message loop, including when its main form is hidden.</summary>
internal sealed class HologramFrameClock : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly Action<double> _advance;
    private double _last;
    internal bool IsEnabled => _timer.Enabled;

    internal HologramFrameClock(Action<double> advance)
    {
        _advance = advance;
        _timer.Tick += Tick;
    }

    internal void Start() { _last = _time.Elapsed.TotalSeconds; _timer.Start(); }
    internal void Stop() => _timer.Stop();
    private void Tick(object? sender, EventArgs e)
    {
        double now = _time.Elapsed.TotalSeconds;
        double elapsed = Math.Clamp(now - _last, 0, .05);
        _last = now;
        _advance(elapsed);
    }
    public void Dispose() { _timer.Stop(); _timer.Tick -= Tick; _timer.Dispose(); }
}

// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;
using static Synix_Control_Panel.SynixApp.UI.ServerManagement.MinecraftAddOnText;

namespace Synix_Control_Panel.SynixApp.UI.ServerManagement;

// The installer writes the latest status only. A slow window never has to catch up
// on thousands of callbacks before it can process a click or paint the next stage.
internal sealed class MinecraftInstallProgress : IProgress<string>, IDisposable
{
	private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
	private readonly Stopwatch _watch = Stopwatch.StartNew();
	private readonly Action<string?> _display;
	private readonly string _runtime;
	private string? _pending;
	private string _detail;
	private long _seconds = -1;

	internal MinecraftInstallProgress(GameServer server, Action<string?> display, string? initial = null)
	{
		_detail = initial ?? Get("PreparingServer");
		_display = display;
		_runtime = MinecraftControlProfile.IsBedrock(server) ? MinecraftControlProfile.BedrockEdition : server.MinecraftLoader;
		_timer.Tick += (_, _) => Refresh();
		Refresh();
		_timer.Start();
	}

	public void Report(string value) => Interlocked.Exchange(ref _pending, value);

	private void Refresh()
	{
		string? latest = Interlocked.Exchange(ref _pending, null);
		long seconds = _watch.ElapsedMilliseconds / 1000;
		if (latest == null && _seconds == seconds) return;
		_seconds = seconds;
		if (!string.IsNullOrWhiteSpace(latest))
		{
			string line = SecretRedactor.Redact(latest).ReplaceLineEndings(" ").Trim();
			_detail = line.Length <= 180 ? line : line[..179] + "…";
		}
		_display($"{_runtime}  ·  {seconds / 60:00}:{seconds % 60:00}   {_detail}");
	}

	public void Dispose()
	{
		_timer.Dispose();
		_display(null);
	}
}

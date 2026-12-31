// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using Synix_Control_Panel.SynixApp.UI.ServerManagement;
using Synix_Control_Panel.SynixEngine;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Synix_Control_Panel.SynixApp.ServerHandler;

// Only the pipes from this launch can establish readiness. A previous run's log
// may still contain a valid-looking code, and the current log can be buffered.
internal sealed class CubicOdysseySession(Process process)
{
	private static readonly ConditionalWeakTable<Process, CubicOdysseySession> Sessions = new();
	private volatile string? _key;
	internal string? LobbyKey => _key;
	internal event Action<string>? Output;

	internal static CubicOdysseySession? Current(GameServer server)
	{
		Process? process = server.RunningProcess;
		if (process == null || !Sessions.TryGetValue(process, out var session)) return null;
		try { return !process.HasExited && server.PID == process.Id ? session : null; }
		catch (InvalidOperationException) { return null; }
	}

	internal static void Attach(GameServer server, Process process, bool showWindow)
	{
		var session = new CubicOdysseySession(process);
		Sessions.Add(process, session);
		if (showWindow)
			ApplicationUiService.TryPost(() =>
			{
				if (Current(server) == session) new CubicOdysseyConsoleDialog(server, session).Show();
			});
		process.OutputDataReceived += (_, e) =>
		{
			if (e.Data == null) return;
			if (ParseLobbyKey(e.Data) is string key) session._key = key;
			session.Output?.Invoke(e.Data);
		};
		process.ErrorDataReceived += (_, e) =>
		{
			if (e.Data != null) session.Output?.Invoke(e.Data);
		};
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
	}

	internal static string? ParseLobbyKey(string line)
	{
		var match = Regex.Match(line, @"^\s*Lobby Key:\s*(DS-[a-zA-Z0-9]{6})\s*$", RegexOptions.CultureInvariant);
		return match.Success ? match.Groups[1].Value : null;
	}

	internal bool Probe()
	{
		// The game's interactive prompt flushes buffered output on the next
		// command. Ask for the key only while the startup check is pending.
		if (_key == null) Send("key");
		return _key != null;
	}

	internal bool Send(string command)
	{
		try
		{
			lock (process.StandardInput)
			{
				if (process.HasExited) return false;
				process.StandardInput.WriteLine(command);
				process.StandardInput.Flush();
				return true;
			}
		}
		catch (Exception e) when (e is IOException or InvalidOperationException) { return false; }
	}
}

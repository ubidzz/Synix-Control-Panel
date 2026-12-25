// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Synix_Control_Panel.SynixApp.ServerHandler
{
	public static partial class Servers
	{
		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool SetStdHandle(int standardHandle, IntPtr handle);

		// AttachConsole replaces the process-wide standard handles. FreeConsole
		// closes its console handles without clearing those slots; .NET 11 then
		// throws ERROR_INVALID_HANDLE while duplicating them for Process.Start.
		// All attachments and server launches must hold _consoleLock.
		private sealed class ConsoleAttachment : IDisposable
		{
			private readonly IntPtr _input = GetStdHandle(STD_INPUT_HANDLE);
			private readonly IntPtr _output = GetStdHandle(-11);
			private readonly IntPtr _error = GetStdHandle(-12);
			private bool _attached;

			internal static ConsoleAttachment? TryAttach(int processId)
			{
				ConsoleAttachment attachment = new();
				if (!AttachConsole((uint)processId)) return null;
				attachment._attached = true;
				// Keep Synix's own streams available while attached, including across
				// the asynchronous shutdown delay. Never close caller-owned handles.
				attachment.RestoreStandardHandles();
				return attachment;
			}

			public void Dispose()
			{
				if (!_attached) return;
				try
				{
					RestoreStandardHandles();
					FreeConsole();
				}
				finally
				{
					RestoreStandardHandles();
					_attached = false;
				}
			}

			private void RestoreStandardHandles()
			{
				SetStdHandle(STD_INPUT_HANDLE, _input);
				SetStdHandle(-11, _output);
				SetStdHandle(-12, _error);
			}
		}

		private static async Task<Process?> StartServerProcessAsync(ProcessStartInfo startInfo)
		{
			// A concurrent start must not inherit another server's attached console
			// or receive the Ctrl+C signal intended for that server.
			await _consoleLock.WaitAsync().ConfigureAwait(false);
			try { return Process.Start(startInfo); }
			finally { _consoleLock.Release(); }
		}
	}
}

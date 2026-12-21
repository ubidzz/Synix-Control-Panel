// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Runtime;
using System.Runtime.CompilerServices;

namespace Synix_Control_Panel.SynixApp.Design
{
	internal static class WindowMemoryReclaimer
	{
		private sealed class WindowRegistration
		{
		}

		private static readonly ConditionalWeakTable<Form, WindowRegistration>
			Registrations = new();
		private static int _cleanupScheduled;

		public static void Track(Form form)
		{
			if (ApplicationUiService.IsMainWindow(form) || form.IsDisposed)
				return;

			Registrations.GetValue(form, RegisterWindow);
		}

		private static WindowRegistration RegisterWindow(Form form)
		{
			form.FormClosed += Form_FormClosed;
			return new WindowRegistration();
		}

		private static void Form_FormClosed(object? sender, FormClosedEventArgs eventArgs)
		{
			if (sender is Form form)
				form.FormClosed -= Form_FormClosed;

			ScheduleCleanup();
		}

		private static void ScheduleCleanup()
		{
			if (Interlocked.Exchange(ref _cleanupScheduled, 1) != 0)
				return;

			if (ApplicationUiService.TryPost(ReleaseClosedWindowMemory))
				return;

			ThreadPool.QueueUserWorkItem(_ => ReleaseClosedWindowMemory());
		}

		private static void ReleaseClosedWindowMemory()
		{
			try
			{
				GCSettings.LargeObjectHeapCompactionMode =
					GCLargeObjectHeapCompactionMode.CompactOnce;
				GC.Collect(
					GC.MaxGeneration,
					GCCollectionMode.Aggressive,
					blocking: true,
					compacting: true);
				GC.WaitForPendingFinalizers();
				GC.Collect(
					GC.MaxGeneration,
					GCCollectionMode.Aggressive,
					blocking: true,
					compacting: true);
			}
			finally
			{
				Interlocked.Exchange(ref _cleanupScheduled, 0);
			}
		}
	}
}

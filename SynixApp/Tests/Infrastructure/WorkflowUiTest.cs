// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using Xunit;

namespace Synix_Control_Panel.Tests;

internal static class WorkflowUiTest
{
	internal static void Run(Action action)
	{
		Exception? failure = null;
		Thread thread = new(() =>
		{
			// DoEvents restores the previous context. Keep a UI context installed for
			// the whole fixture so awaited work never resumes on a pool thread.
			using WindowsFormsSynchronizationContext context = new();
			SynchronizationContext.SetSynchronizationContext(context);
			try { action(); }
			catch (Exception exception) { failure = exception; }
			finally { SynchronizationContext.SetSynchronizationContext(null); }
		}) { IsBackground = true };
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The workflow UI test did not finish.");
		Assert.Null(failure);
	}

	internal static object? Invoke(object target, string method, params object[] arguments) =>
		target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, arguments);

	internal static void Pump(Task task)
	{
		WaitUntil(() => task.IsCompleted);
		task.GetAwaiter().GetResult();
	}

	internal static void WaitUntil(Func<bool> completed)
	{
		Stopwatch timeout = Stopwatch.StartNew();
		while (!completed() && timeout.Elapsed < TimeSpan.FromSeconds(15))
		{
			Application.DoEvents();
			Thread.Sleep(1);
		}
		Assert.True(completed(), "The asynchronous UI action did not finish.");
	}
}

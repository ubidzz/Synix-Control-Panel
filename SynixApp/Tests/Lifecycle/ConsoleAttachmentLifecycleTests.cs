// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using Xunit;

namespace Synix_Control_Panel.Tests;

public sealed class ConsoleAttachmentLifecycleTests
{
    [Theory]
    [InlineData("stop", "missing")]
    [InlineData("stop", "existing")]
    [InlineData("restart", "missing")]
    [InlineData("restart", "existing")]
    [InlineData("command", "missing")]
    [InlineData("command", "existing")]
    [InlineData("hide", "missing")]
    [InlineData("hide", "existing")]
    [InlineData("failed-attach", "missing")]
    [InlineData("failed-attach", "existing")]
    public async Task ConsoleOperationsPreserveHandlesAndAllowRepeatedLaunches(string operation, string handles)
    {
        string root = Path.Combine(Path.GetTempPath(), "SynixConsoleLifecycleTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        ProcessStartInfo info = new(Path.Combine(AppContext.BaseDirectory, "Synix.ConsoleLifecycleFixture.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (string argument in new[] { "--scenario", root, operation, handles }) info.ArgumentList.Add(argument);
        using Process process = Process.Start(info)!;
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(50));
            string report = File.ReadAllText(Path.Combine(root, "result"));
            Assert.True(process.ExitCode == 0, report);
            Assert.StartsWith("PASS", report);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(5000); }
            Directory.Delete(root, recursive: true);
        }
    }
}

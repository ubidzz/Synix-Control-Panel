// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Synix_Control_Panel.SynixApp.ServerHandler;
using Synix_Control_Panel.SynixEngine;

// Console attachment changes process-wide state. Exercise it in a disposable GUI
// process, never in testhost (whose output pipes belong to the test runner).
internal static class Program
{
    private static readonly int[] StandardHandles = [-10, -11, -12];

    private static async Task<int> Main(string[] args)
    {
        if (args[0] == "--exit") return 0;
        string root = args[1];
        if (args[0] == "--server")
        {
            // SW_HIDE is supplied by the launcher, including to AllocConsole.
            if (!AllocConsole()) return 2;
            using SafeFileHandle input = CreateFile("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            using SafeFileHandle output = CreateFile("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            Check(!input.IsInvalid && !output.IsInvalid, "Open fixture console streams");
            SetStdHandle(-10, input.DangerousGetHandle());
            SetStdHandle(-11, output.DangerousGetHandle());
            SetStdHandle(-12, output.DangerousGetHandle());
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                File.WriteAllText(Path.Combine(root, "stopped"), "saved");
                Environment.Exit(0);
            };
            File.WriteAllText(Path.Combine(root, "ready"), "ready");
            while (Console.ReadLine() is { } line)
                File.AppendAllText(Path.Combine(root, "commands"), line + "\n");
            return 0;
        }

        string result = Path.Combine(root, "result");
        List<string> report = [];
        using SafeFileHandle nul = CreateFile("NUL", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        try
        {
            Check(!nul.IsInvalid, "Open NUL");
            // Normal GUI starts can have absent handles; redirected/background
            // hosts can have valid file/pipe handles that must be retained.
            IntPtr original = args[3] == "existing" ? nul.DangerousGetHandle() : IntPtr.Zero;
            foreach (int kind in StandardHandles) Check(SetStdHandle(kind, original), "Set initial handle");
            await LaunchProbe();
            report.Add("Initial launch passed.");
            for (int cycle = 0; cycle < 3; cycle++)
            {
                string ready = Path.Combine(root, "ready");
                File.Delete(ready);
                File.Delete(Path.Combine(root, "commands"));
                File.Delete(Path.Combine(root, "stopped"));
                using Process server = Process.Start(StartInfo("--server", root))!;
                try
                {
                    await WaitUntil(() => File.Exists(ready) || server.HasExited);
                    Check(!server.HasExited, "Fixture console started");
                    GameServer model = new() { Game = "Enshrouded", RunningProcess = server, PID = server.Id };
                    bool succeeded = args[2] switch
                    {
                        "stop" => await Invoke("TrySendConsoleShutdownSignal", server.Id, model),
                        "restart" => await StopAndLaunchTogether(server, model),
                        "command" => await Invoke("TryWriteConsoleCommand", server.Id, "save\r"),
                        "hide" => await Invoke("TryHideServerWindow", server),
                        "failed-attach" => await Invoke("TryWriteConsoleCommand", int.MaxValue, "save\r"),
                        _ => throw new ArgumentException("Unknown scenario")
                    };
                    Check(succeeded == (args[2] != "failed-attach"), "Console operation result");
                    if (args[2] is "stop" or "restart")
                    {
                        await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                        Check(File.ReadAllText(Path.Combine(root, "stopped")) == "saved", "Graceful signal delivered");
                    }
                    if (args[2] == "command")
                    {
                        await WaitUntil(() =>
                        {
                            try { return File.ReadAllText(Path.Combine(root, "commands")).Trim() == "save"; }
                            catch (IOException) { return false; }
                        });
                    }

                    report.Add($"Cycle {cycle}: handles {string.Join(", ", StandardHandles.Select(GetStdHandle))}");
                    // Same non-shell, unredirected shape used by Enshrouded.
                    await LaunchProbe();
                    foreach (int kind in StandardHandles)
                        Check(GetStdHandle(kind) == original, $"Standard handle {kind} restored");
                    report.Add($"Cycle {cycle}: relaunch passed.");
                }
                finally
                {
                    if (!server.HasExited) { server.Kill(entireProcessTree: true); server.WaitForExit(5000); }
                }
            }
            File.WriteAllText(result, "PASS\n" + string.Join("\n", report));
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(result, string.Join("\n", report) + "\n" + ex);
            return 1;
        }
    }

    private static ProcessStartInfo StartInfo(params string[] args)
    {
        ProcessStartInfo info = new(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    private static async Task<bool> StopAndLaunchTogether(Process server, GameServer model)
    {
        Task<bool> stopping = Invoke("TrySendConsoleShutdownSignal", server.Id, model);
        // Inspect the actual start task, not a wrapper that also awaits exit.
        // Otherwise a process that started too early could falsely pass.
        Task<Process?> launching = (Task<Process?>)typeof(Servers)
            .GetMethod("StartServerProcessAsync", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [ProbeStartInfo()])!;
        bool waitedForSignal = !launching.IsCompleted;
        bool stopped = await stopping;
        using Process child = (await launching)!;
        await VerifyProbeExit(child);
        Check(waitedForSignal, "Launch waited for the shutdown signal to finish");
        return stopped;
    }

    private static ProcessStartInfo ProbeStartInfo()
    {
        MethodInfo builder = typeof(Servers).Assembly.GetType("Synix_Control_Panel.SynixApp.ServerHandler.GameLaunchCommandBuilder")!
            .GetMethod("CreateProcessStartInfo", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (ProcessStartInfo)builder.Invoke(null,
            [Environment.ProcessPath!, "--exit", AppContext.BaseDirectory, false, true, false, false])!;
    }

    private static async Task LaunchProbe()
    {
        using Process child = Process.Start(ProbeStartInfo())!;
        await VerifyProbeExit(child);
    }

    private static async Task VerifyProbeExit(Process child)
    {
        try
        {
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Check(child.ExitCode == 0, "Relaunched process exited normally");
        }
        finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(5000); } }
    }

    private static Task<bool> Invoke(string name, params object[] args) =>
        (Task<bool>)typeof(Servers).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, args)!;

    private static async Task WaitUntil(Func<bool> condition)
    {
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(20, deadline.Token);
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AllocConsole();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GetStdHandle(int kind);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetStdHandle(int kind, IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr attributes, uint disposition, uint flags, IntPtr template);
}

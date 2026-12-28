// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Synix_Control_Panel.SynixApp.UI.Firewall;

// The dashboard starts preparation once on its UI thread. Only the worker
// reads the installed receipt and verifies a pending update. Helpers only
// resolve the active release and must never promote or remove a package.
internal sealed class FirewallStartup(Func<FirewallUpdates> resolve)
{
    private readonly Lazy<FirewallUpdates> _updates = new(resolve);
    private Task? _preparation;

    internal FirewallUpdates Updates => _updates.Value;
    internal bool Preparing => _preparation is { IsCompleted: false };
    internal PluginInstallState State => Preparing ? PluginInstallState.Preparing
        : Updates.Package.GetInstallState(FirewallPluginLoader.FileName);

    internal Task PrepareAsync(CancellationToken token) =>
        _preparation ??= Task.Run(() => Updates.PrepareForStartup(token), token);
}

internal static class FirewallPluginLoader
{
    internal const string FileName = "Synix.Firewall.dll";
    private const string EntryPoint = "SynixFirewall.FirewallPlugin";
    private static readonly SynixPluginPackage Embedded = new("firewall", "Synix.Firewall.files");
    private static readonly FirewallStartup Startup = new(() => new(Embedded));
    private static FirewallUpdates Updates => Startup.Updates;
    private static readonly HttpClient Website = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    internal static SynixPluginPackage Package => Updates.Package;
    private static Lazy<IFirewallPlugin> _plugin = new(() => Load(Package, Package.DirectoryPath));
    internal static event Action? InstallationChanged;
    internal static event Action? UpdateChanged;
    private static bool _checking;
    internal static bool Checking => Startup.Preparing || _checking;
    internal static FirewallUpdateResult Result { get; private set; }
    internal static Version Version => Updates.InstalledVersion;
    internal static Version? PendingVersion => Updates.PendingVersion;
    internal static void NotifyInstallationChanged() => InstallationChanged?.Invoke();
    internal static PluginInstallState State => Startup.State;
    internal static bool IsInstalled => State == PluginInstallState.Installed;
    internal static IFirewallPlugin Instance => IsInstalled
        ? _plugin.Value : throw new InvalidOperationException(PluginErrors.Get("Unavailable"));

    // All callers enter on the dashboard thread. Network access, verification and
    // extraction run off that thread. Never race an install with a removal.
    internal static async Task CheckAsync(bool install, CancellationToken token)
    {
        if (Checking) return;
        var state = State;
        if (state is PluginInstallState.RemovalPending or PluginInstallState.Unavailable ||
            (!install && state == PluginInstallState.NotInstalled)) return;
        _checking = true;
        try
        {
            UpdateChanged?.Invoke();
            Result = await Task.Run(() => Updates.CheckAsync(Website, install, token), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Result = FirewallUpdateResult.None; }
        catch (Exception ex)
        {
            ApplicationLogService.WriteSuppressedException(ex);
            Result = FirewallUpdateResult.Failed;
        }
        finally
        {
            _checking = false;
            UpdateChanged?.Invoke();
        }
        if (Result == FirewallUpdateResult.Installed) NotifyInstallationChanged();
    }

    internal static int RunMonitor(string[] args)
    {
        if (args is not ["--synix-firewall-monitor", var process, var nonce] ||
            !int.TryParse(process, out int pid) || pid <= 0 || pid == Environment.ProcessId ||
            !Guid.TryParseExact(nonce, "N", out _)) return 1;
        return Instance.RunMonitor(args);
    }

    internal static int RunAdminSession(string[] args)
    {
        if (args is not ["--synix-firewall-session", var process, var nonce] ||
            !int.TryParse(process, out int pid) || pid <= 0 || !Guid.TryParseExact(nonce, "N", out _)) return 1;
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 1;
        using var owner = Process.GetProcessById(pid);
        using var self = Process.GetCurrentProcess();
        if (owner.SessionId != self.SessionId || Environment.ProcessPath is not string path ||
            !path.Equals(owner.MainModule?.FileName, StringComparison.OrdinalIgnoreCase)) return 1;
#if SYNIX_STABLE_RELEASE
        // If UAC used a different administrator account, resolve the installation
        // from the owner. No paths come from the caller. Load verifies every file.
        var ownerPackage = new FirewallUpdates(new SynixPluginPackage("firewall", "Synix.Firewall.files",
            OwnerPluginsRoot(owner))).Package;
        return Load(ownerPackage, ownerPackage.DirectoryPath).RunAdminSession(args);
#else
        return Instance.RunAdminSession(args);
#endif
    }

#if SYNIX_STABLE_RELEASE
    private static string OwnerPluginsRoot(Process owner)
    {
        const uint queryAndImpersonate = 0x0008 | 0x0004 | 0x0002;
        const uint queryLimitedInformation = 0x1000;
        using var handle = OpenProcess(queryLimitedInformation, false, owner.Id);
        if (handle.IsInvalid || !OpenProcessToken(handle, queryAndImpersonate, out var token))
            throw new UnauthorizedAccessException();
        using (token)
        {
            Guid localAppData = new("F1B32785-6FBA-4FCF-9D55-7B8E7F157091");
            int result = SHGetKnownFolderPath(ref localAppData, 0, token, out var folder);
            try
            {
                Marshal.ThrowExceptionForHR(result);
                string root = Marshal.PtrToStringUni(folder) ?? throw new InvalidDataException();
                return Path.Combine(root, "Synix", "Plugins");
            }
            finally { Marshal.FreeCoTaskMem(folder); }
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint rights, out SafeAccessTokenHandle token);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, SafeAccessTokenHandle token, out IntPtr folder);
#endif

    internal static void Remove()
    {
        if (Checking) throw new IOException(PluginErrors.Get("Unavailable"));
        Package.Remove(_plugin.IsValueCreated);
        Updates.Reset();
        Result = FirewallUpdateResult.None;
        // Discard a failed activation so a repaired install can be used immediately.
        if (!_plugin.IsValueCreated) _plugin = new(() => Load(Package, Package.DirectoryPath));
    }

    internal static async Task PrepareAsync(CancellationToken token)
    {
        var preparation = Startup.PrepareAsync(token);
        try
        {
            UpdateChanged?.Invoke();
            await preparation;
        }
        finally { UpdateChanged?.Invoke(); }
    }

    internal static void VerifyPublishedPlugin()
    {
        string? probe = Environment.GetEnvironmentVariable("SYNIX_FIREWALL_PROBE");
        if (string.IsNullOrEmpty(probe))
        {
            Instance.VerifyLayout();
            return;
        }
        string archive = Path.Combine(AppContext.BaseDirectory, "Website", "plugins", Embedded.Id, Embedded.Build + ".zip");
        using var stream = File.OpenRead(archive);
        if (!Guid.TryParseExact(probe, "D", out Guid id)) throw new InvalidDataException(PluginErrors.Get("InvalidProbe"));
        string destination = Path.Combine(Path.GetTempPath(), $"Synix-Firewall-{id}", "installed");
        Embedded.InstallAsync(stream, destination, CancellationToken.None).GetAwaiter().GetResult();
        Load(Embedded, destination).VerifyLayout();
    }

    private static IFirewallPlugin Load(SynixPluginPackage package, string directory) =>
        SynixPluginLoader.Load<IFirewallPlugin>(package, directory, FileName, EntryPoint,
            "vcruntime140_cor3.dll", "ijwhost.dll", "D3DCompiler_47_cor3.dll",
            "wpfgfx_cor3.dll", "PresentationNative_cor3.dll", "PenImc_cor3.dll");
}

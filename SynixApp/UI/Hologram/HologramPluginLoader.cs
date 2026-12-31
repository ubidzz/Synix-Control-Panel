// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

namespace Synix_Control_Panel.SynixApp.UI.Hologram;

internal static class HologramPluginLoader
{
    internal const string FileName = "Synix.Hologram.dll";
    private const string EntryPoint = "Synix_Control_Panel.SynixApp.UI.Hologram.HologramPlugin";
    internal static readonly SynixPluginPackage Package = new("hologram", "Synix.Hologram.files");
    private static Lazy<IHologramPlugin> _plugin = new(() => Load(Package.DirectoryPath));
    internal static PluginInstallState State => Package.GetInstallState(FileName);
    internal static bool IsInstalled => State == PluginInstallState.Installed;
    internal static IHologramPlugin Instance => IsInstalled
        ? _plugin.Value : throw new InvalidOperationException(PluginErrors.Get("Unavailable"));

    internal static void Remove()
    {
        Package.Remove(_plugin.IsValueCreated);
        // Discard a failed activation so a repaired install can be used immediately.
        if (!_plugin.IsValueCreated) _plugin = new(() => Load(Package.DirectoryPath));
    }

    internal static void FinishPendingRemoval()
    {
        try { Package.FinishPendingRemoval(); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            ApplicationLogService.WriteSuppressedException(exception);
        }
    }

    internal static void VerifyPublishedPlugin()
    {
        string? probe = Environment.GetEnvironmentVariable("SYNIX_HOLOGRAM_PROBE");
        if (string.IsNullOrEmpty(probe))
        {
            Instance.VerifyLayout();
            return;
        }
        string archive = Path.Combine(AppContext.BaseDirectory, "Website", "plugins", Package.Id, Package.Build + ".zip");
        using var stream = File.OpenRead(archive);
        if (!Guid.TryParseExact(probe, "D", out Guid id)) throw new InvalidDataException(PluginErrors.Get("InvalidProbe"));
        string destination = Path.Combine(Path.GetTempPath(), $"Synix-Hologram-{id}", "installed");
        Package.InstallAsync(stream, destination, CancellationToken.None).GetAwaiter().GetResult();
        Load(destination).VerifyLayout();
    }

    private static IHologramPlugin Load(string directory) =>
        SynixPluginLoader.Load<IHologramPlugin>(Package, directory, FileName, EntryPoint,
            "vcruntime140_cor3.dll", "ijwhost.dll", "D3DCompiler_47_cor3.dll",
            "wpfgfx_cor3.dll", "PresentationNative_cor3.dll", "PenImc_cor3.dll");
}

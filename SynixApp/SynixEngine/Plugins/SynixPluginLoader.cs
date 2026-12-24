// Synix Control Panel
// Copyright © 2026 Jason Turner (ubidzz). All Rights Reserved.
// For personal, non-commercial use only. See LICENSE.md for the full terms.

using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Synix_Control_Panel.SynixEngine;

/// <summary>Load only entry points and dependencies chosen by the application.</summary>
internal static class SynixPluginLoader
{
    internal static T Load<T>(SynixPluginPackage package, string directory, string fileName,
        string entryPoint, params string[] nativeDependencies) where T : class
    {
        var verified = package.OpenVerified(directory);
        var context = AssemblyLoadContext.Default;

        // The resolver keeps the read handles alive for lazy loads until process exit.
        Assembly? Resolve(AssemblyLoadContext loader, AssemblyName name)
        {
            string key = Path.Combine(name.CultureName ?? "", name.Name + ".dll");
            if (nativeDependencies.Contains(key, StringComparer.OrdinalIgnoreCase)) return null;
            return verified.Paths.TryGetValue(key, out string? path) ? loader.LoadFromAssemblyPath(path) : null;
        }

        try
        {
            foreach (string name in nativeDependencies)
            {
                if (verified.Paths.TryGetValue(name, out string? native))
                    NativeLibrary.Load(native, typeof(SynixPluginLoader).Assembly, DllImportSearchPath.System32);
            }
            context.Resolving += Resolve;
            Assembly assembly = context.LoadFromAssemblyPath(verified.Paths[fileName]);
            Type type = assembly.GetType(entryPoint, throwOnError: true)!;
            if (type.Assembly != assembly || !typeof(T).IsAssignableFrom(type))
                throw new InvalidDataException(PluginErrors.Get("WrongInterface"));
            return (T)Activator.CreateInstance(type)!;
        }
        catch
        {
            context.Resolving -= Resolve;
            verified.Dispose();
            throw;
        }
    }
}

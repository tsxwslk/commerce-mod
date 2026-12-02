using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

internal static class StartupHook
{
    private static string appData = null!;

    public static void Initialize()
    {
        string? path = Environment.GetEnvironmentVariable("COMMERCE_PLAYTEST_APPDATA");
        if (!OperatingSystem.IsWindows() || path is null || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("A Windows playtest data folder is required.");

        appData = Path.GetFullPath(path);
        Directory.CreateDirectory(appData);
        string smapiDirectory = Path.Combine(AppContext.BaseDirectory, "smapi-internal");
        Assembly? ResolveSmapiDependency(AssemblyLoadContext context, AssemblyName name)
        {
            string candidate = Path.Combine(smapiDirectory, name.Name + ".dll");
            return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
        }

        AssemblyLoadContext.Default.Resolving += ResolveSmapiDependency;
        try
        {
            RedirectAppData();
        }
        finally
        {
            AssemblyLoadContext.Default.Resolving -= ResolveSmapiDependency;
        }

        if (!string.Equals(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), appData, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Playtest data isolation failed. Stardew Valley was not started.");

        Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", null);
    }

    // The game and SMAPI both resolve Windows Roaming AppData through this method.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RedirectAppData()
    {
        MethodInfo original = AccessTools.Method(typeof(Environment), "GetFolderPathCore", new[] { typeof(Environment.SpecialFolder), typeof(Environment.SpecialFolderOption) })
            ?? throw new MissingMethodException(typeof(Environment).FullName, "GetFolderPathCore");
        var prefix = new HarmonyMethod(typeof(StartupHook), nameof(UsePlaytestAppData));
        new Harmony("tsxwslk.CommerceMod.WindowsPlaytest").Patch(original, prefix: prefix);
    }

    private static bool UsePlaytestAppData(Environment.SpecialFolder __0, ref string __result)
    {
        if (__0 != Environment.SpecialFolder.ApplicationData)
            return true;

        __result = appData;
        return false;
    }
}

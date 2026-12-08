using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace HandThirty;

internal static class RitsuSettings
{
    private const string RitsuModId = "STS2-RitsuLib";
    private const string SettingsAssembly = "STS2-RitsuLib.Settings";
    private const string SettingsNamespace = "STS2RitsuLib.Settings.";
    private const string SettingId = "max_cards";
    private const string ModId = "HandThirty";
    private const string DisplayName = "Card Hand Limit";
    private static Func<int>? _readCap;
    private static Action<int>? _saveCap;

    internal static void Register(Func<int> readCap, Action<int> saveCap)
    {
        if (!ModManager.Mods.Any(mod => mod.manifest?.id == RitsuModId))
            return;

        if (RegisterIfAvailable(readCap, saveCap))
            return;

        // The user can load HandThirty before RitsuLib. Retry once after all mods initialize.
        if (ModManager.Mods.Any(mod => mod.manifest?.id == RitsuModId && mod.state == ModLoadState.Disabled))
            return;

        _readCap = readCap;
        _saveCap = saveCap;
        try
        {
            new Harmony("local.sts2.handthirty.settings").Patch(
                AccessTools.DeclaredMethod(typeof(NMainMenu), nameof(NMainMenu._Ready)),
                prefix: new HarmonyMethod(typeof(RitsuSettings), nameof(RegisterAtMainMenu))
                {
                    priority = Priority.First
                });
        }
        catch (Exception exception)
        {
            Log.Warn($"[HandThirty] Could not defer RitsuLib settings registration: {exception.GetBaseException().Message}");
        }
    }

    private static void RegisterAtMainMenu()
    {
        var readCap = _readCap;
        var saveCap = _saveCap;
        _readCap = null;
        _saveCap = null;
        if (readCap != null && saveCap != null)
            RegisterIfAvailable(readCap, saveCap);
    }

    private static bool RegisterIfAvailable(Func<int> readCap, Action<int> saveCap)
    {
        var active = ModManager.GetLoadedMods().FirstOrDefault(mod => mod.manifest?.id == RitsuModId);
        if (active == null)
            return false;

        var settings = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly =>
            assembly.GetName().Name == SettingsAssembly);
        if (settings == null)
            return false;

        try
        {
            InstallPage(settings, readCap, saveCap);
            Log.Info($"[HandThirty] Registered settings page in RitsuLib {active.version}.");
        }
        catch (Exception exception)
        {
            Log.Warn($"[HandThirty] RitsuLib settings are unavailable: {exception.GetBaseException().Message}");
        }

        return true;
    }

    private static void InstallPage(Assembly settings, Func<int> readCap, Action<int> saveCap)
    {
        Type GetType(string name) => settings.GetType(SettingsNamespace + name, throwOnError: true)!;

        var textType = GetType("ModSettingsText");
        var literal = textType.GetMethod("Literal", new[] { typeof(string) })!;
        object Text(string content) => literal.Invoke(null, new object[] { content })!;

        var makeBinding = GetType("ModSettingsBindings").GetMethod("Callback")!.MakeGenericMethod(typeof(int));
        var globalScope = makeBinding.GetParameters()[5].DefaultValue;
        int pendingCap = readCap();
        Func<int> readPending = () => pendingCap;
        Action<int> writePending = value => pendingCap = value;
        Action savePending = () => saveCap(pendingCap);
        var binding = makeBinding.Invoke(null, new object?[]
        {
            ModId, SettingId, readPending, writePending, savePending, globalScope
        })!;

        var pageType = GetType("ModSettingsPageBuilder");
        var sectionType = GetType("ModSettingsSectionBuilder");
        var slider = sectionType.GetMethod("AddIntSlider", new[]
        {
            typeof(string), textType, GetType("IModSettingsValueBinding`1").MakeGenericType(typeof(int)),
            typeof(int), typeof(int), typeof(int), typeof(Func<int, string>), textType
        })!;
        Action<object> configureSection = section => slider.Invoke(section, new[]
        {
            SettingId, Text("Maximum cards in hand"), binding, 10, 60, 1, null,
            Text("Solo changes apply immediately. During co-op, the host changes the shared limit at the next safe point in the game action queue.")
        });

        Action<object> configurePage = page =>
        {
            pageType.GetMethod("WithTitle")!.Invoke(page, new[] { Text(DisplayName) });
            pageType.GetMethod("WithModDisplayName")!.Invoke(page, new[] { Text(DisplayName) });
            pageType.GetMethod("AddSection")!.Invoke(page, new object[] { "combat", configureSection });
        };
        var register = GetType("ModSettingsRegistry").GetMethod(
            "Register", new[] { typeof(string), typeof(Action<>).MakeGenericType(pageType), typeof(string) })!;
        register.Invoke(null, new object[] { ModId, configurePage, "combat" });
    }
}

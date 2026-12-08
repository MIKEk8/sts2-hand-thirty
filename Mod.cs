using System;
using System.Linq;
using BaseLib.Patches.Hooks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Runs;

namespace HandThirty;

[ModInitializer(nameof(Initialize))]
public static class Mod
{
    internal const string Id = "HandThirty";
    internal const string Version = "1.2.1";
    private const string PatchOwner = "local.sts2.handthirty";

    private static WeakReference<ICombatState>? _lastLoggedCombat;
    internal static int LocalLimit { get; private set; } = HandSettings.DefaultLimit;

    private static int SessionLimit => CoopHandLimit.ForRun(
        RunManager.Instance.IsInProgress ? RunManager.Instance.NetService : null,
        LocalLimit);

    public static void Initialize()
    {
        LocalLimit = HandSettings.Read();
        var harmony = new Harmony(PatchOwner);
        try
        {
            harmony.PatchAll(typeof(Mod).Assembly);
        }
        catch
        {
            harmony.UnpatchAll(PatchOwner);
            throw;
        }

        string gameVersion = ReleaseInfoManager.Instance.ReleaseInfo?.Version ?? "unknown";
        string baseLibVersion = ModManager.GetLoadedMods()
            .FirstOrDefault(mod => mod.manifest?.id == "BaseLib")?.manifest?.version ?? "unknown";
        Log.Info($"[HandThirty] {Version}; game {gameVersion}; BaseLib {baseLibVersion}; local base hand limit {LocalLimit}.");
        if (gameVersion != "v0.114.0")
            Log.Warn("[HandThirty] This release was tested on game v0.114.0.");
        RitsuSettings.Register(() => LocalLimit, SaveLocalLimit);
    }

    internal static void SaveLocalLimit(int limit)
    {
        HandSettings.Save(limit);
        LocalLimit = limit;
        Log.Info($"[HandThirty] Saved local hand limit {limit}.");
        CoopHandLimit.TryQueueLocalLimit();
    }

    [HarmonyPatch(typeof(MaxHandSizePatch), nameof(MaxHandSizePatch.GetMaxHandSize),
        typeof(Player), typeof(int))]
    private static class MaxHandSize
    {
        private static void Prefix(ref int __1)
        {
            __1 = Math.Max(__1, SessionLimit);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Player __0, int __result)
        {
            ICombatState? combat = __0.Creature.CombatState;
            if (combat is null ||
                (_lastLoggedCombat?.TryGetTarget(out var previous) == true && ReferenceEquals(previous, combat)))
                return;

            _lastLoggedCombat = new WeakReference<ICombatState>(combat);
            Log.Info($"[HandThirty] Combat hand limit: {__result} (session base: {SessionLimit}).");
        }
    }
}

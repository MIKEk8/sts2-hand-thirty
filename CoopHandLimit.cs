using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Runs;

namespace HandThirty;

[HarmonyPatch]
internal static class CoopHandLimit
{
    // Use the existing version-info exchange, leaving transport and packet layout
    // intact. The game still compares the normal HandThirty mod version.
    private const string LimitMetadata = "HandThirty:host-cap/v1=";
    private static readonly ConditionalWeakTable<NetClientGameService, SessionLimit> ClientLimits = new();
    private static readonly ConditionalWeakTable<NetHostGameService, HostSession> HostLimits = new();

    private sealed record SessionLimit(int Value);

    private sealed class HostSession(int limit)
    {
        internal int Limit { get; set; } = limit;
        internal ChangeHandLimitAction? Pending { get; set; }
    }

    internal static int ForRun(INetGameService? service, int localLimit)
    {
        if (service is NetHostGameService host)
            return GetHostLimit(host, localLimit);

        if (service is not NetClientGameService client)
            return localLimit;

        // A temporary disconnect does not change the rules of the client run.
        // A different network service cannot inherit the old session value.
        return ClientLimits.TryGetValue(client, out SessionLimit? session)
            ? session.Value
            : throw new InvalidOperationException("[HandThirty] The current client has no synchronized hand limit.");
    }

    internal static int GetHostLimit(NetHostGameService host, int localLimit) =>
        HostLimits.GetValue(host, _ => new HostSession(localLimit)).Limit;

    [HarmonyPatch]
    private static class CaptureHostLimit
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(NetHostGameService), nameof(NetHostGameService.StartSteamHost));
            yield return AccessTools.Method(typeof(NetHostGameService), nameof(NetHostGameService.StartENetHost));
            yield return AccessTools.Method(typeof(NetHostGameService), nameof(NetHostGameService.StartTestHost));
        }

        private static void Prefix(NetHostGameService __instance)
        {
            HostLimits.AddOrUpdate(__instance, new HostSession(Mod.LocalLimit));
        }
    }

    internal static void TryQueueLocalLimit()
    {
        RunManager run = RunManager.Instance;
        if (!run.IsInProgress || run.NetService is not NetHostGameService host || !host.IsConnected || LocalContext.NetId != host.NetId)
            return;

        var session = HostLimits.GetValue(host, _ => new HostSession(Mod.LocalLimit));
        int requested = Mod.LocalLimit;
        if (session.Limit == requested || session.Pending is not null)
            return;

        var queue = run.ActionQueueSynchronizer;
        ActionSynchronizerCombatState phase = queue.CombatState;
        if (phase is not (ActionSynchronizerCombatState.NotInCombat or ActionSynchronizerCombatState.PlayPhase) ||
            LocalContext.GetMe(run.DebugOnlyGetState()) is not { } player)
            return;

        var action = new ChangeHandLimitAction(player.NetId, requested, phase == ActionSynchronizerCombatState.PlayPhase);
        session.Pending = action;
        action.BeforeCancelled += _ => session.Pending = null;
        action.AfterFinished += _ =>
        {
            session.Pending = null;
            TryQueueLocalLimit();
        };

        try
        {
            queue.RequestEnqueue(action);
        }
        catch
        {
            session.Pending = null;
            throw;
        }
    }

    internal static void ApplyHostChange(ulong senderId, int limit)
    {
        if (limit < HandSettings.MinLimit || limit > HandSettings.MaxLimit)
            return;

        INetGameService service = RunManager.Instance.NetService;
        switch (service)
        {
            case NetHostGameService host when host.NetId == senderId:
                HostLimits.GetValue(host, _ => new HostSession(Mod.LocalLimit)).Limit = limit;
                break;
            case NetClientGameService client when client.HostNetId == senderId:
                ClientLimits.AddOrUpdate(client, new SessionLimit(limit));
                break;
            default:
                return;
        }

        Log.Info($"[HandThirty] Applied synchronized host hand limit: {limit}.");
    }

    [HarmonyPatch(typeof(ActionQueueSynchronizer), nameof(ActionQueueSynchronizer.SetCombatState))]
    [HarmonyPostfix]
    private static void TryApplyAfterPhaseChange(ActionQueueSynchronizer __instance)
    {
        if (ReferenceEquals(RunManager.Instance.ActionQueueSynchronizer, __instance))
            TryQueueLocalLimit();
    }

    [HarmonyPatch(typeof(RunManager), nameof(RunManager.Launch))]
    [HarmonyPostfix]
    private static void TryApplyAfterLaunchingRun() => TryQueueLocalLimit();

    [HarmonyPatch(typeof(ActionQueueSynchronizer), "HandleRequestEnqueueActionMessage")]
    [HarmonyPrefix]
    private static bool RejectGuestLimitChanges(RequestEnqueueActionMessage message) =>
        message.action is not NetHandLimitChange;

    [HarmonyPatch(typeof(HandshakeManager), nameof(HandshakeManager.WriteHandshakeMessage), typeof(ulong))]
    [HarmonyPrefix]
    private static void AdvertiseHostLimit(IHandshakeHandler ____handler, ref PeerVersionInfo ____localVersionInfo)
    {
        if (____handler is NetHostGameService host)
            SetAdvertisedLimit(ref ____localVersionInfo, GetHostLimit(host, Mod.LocalLimit));
    }

    [HarmonyPatch(typeof(HandshakeManager), "TryReadHandshakeMessage")]
    [HarmonyPostfix]
    private static void SyncLimit(
        IHandshakeHandler ____handler, ref PeerVersionInfo ____localVersionInfo, ref HandshakeResult __result)
    {
        // Vanilla sends the client handshake response immediately after this
        // method returns. Add the acknowledgment before that response goes out.
        if (____handler.Type == NetGameType.Client)
            SetAdvertisedLimit(ref ____localVersionInfo, null);

        if (__result.status != HandshakeStatus.Success)
            return;

        int? received = __result.remoteVersionInfo is PeerVersionInfo remote ? ReadAdvertisedLimit(remote) : null;
        if (____handler is NetClientGameService client && received is int cap)
        {
            ClientLimits.AddOrUpdate(client, new SessionLimit(cap));
            SetAdvertisedLimit(ref ____localVersionInfo, cap);
            Log.Info($"[HandThirty] Accepted host hand limit: {cap}.");
            return;
        }

        if (____handler.Type == NetGameType.Host && received is int acknowledgment &&
            acknowledgment == ReadAdvertisedLimit(____localVersionInfo))
        {
            Log.Info($"[HandThirty] Client acknowledged host hand limit: {acknowledgment}.");
            return;
        }

        Log.Warn("[HandThirty] Handshake failed because the host hand limit could not be synchronized.");
        __result.status = HandshakeStatus.ModMismatch;
    }

    internal static void SetAdvertisedLimit(ref PeerVersionInfo info, int? limit)
    {
        var entries = info.otherMods is null ? new List<string>() : new List<string>(info.otherMods);
        entries.RemoveAll(IsLimitMetadata);
        if (limit is int cap)
            entries.Add(LimitMetadata + cap.ToString(CultureInfo.InvariantCulture));

        info.otherMods = entries.Count == 0 ? null : entries;
    }

    internal static int? ReadAdvertisedLimit(PeerVersionInfo info)
    {
        if (info.otherMods is null)
            return null;

        int? limit = null;
        foreach (string entry in info.otherMods)
        {
            if (!IsLimitMetadata(entry))
                continue;

            if (limit.HasValue ||
                !int.TryParse(entry.AsSpan(LimitMetadata.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int cap) ||
                cap < HandSettings.MinLimit || cap > HandSettings.MaxLimit)
                return null;

            limit = cap;
        }
        return limit;
    }

    private static bool IsLimitMetadata(string entry) =>
        entry.StartsWith(LimitMetadata, StringComparison.Ordinal);

    [HarmonyPatch]
    private static class IgnoreMetadataInCosmeticComparison
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ConnectionFailureExtraInfo), nameof(ConnectionFailureExtraInfo.GetMissingModsOnLocal));
            yield return AccessTools.Method(typeof(ConnectionFailureExtraInfo), nameof(ConnectionFailureExtraInfo.GetMissingModsOnRemote));
        }

        private static void Postfix(bool __0, List<string> __result)
        {
            if (__0)
                __result.RemoveAll(IsLimitMetadata);
        }
    }
}

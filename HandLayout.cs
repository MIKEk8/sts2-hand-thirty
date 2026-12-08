using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace HandThirty;

[HarmonyPatch]
internal static class HandLayout
{
    private const int StandardHandSize = 10;
    private const float BottomRowY = -120f;
    private static readonly ConditionalWeakTable<NHandCardHolder, NodePath> OriginalTopNeighbors = new();

    internal static int Columns(int handSize) => Math.Max(StandardHandSize, (handSize + 3) / 4);

    internal static Vector2 CardPosition(int handSize, int index)
    {
        int columns = Columns(handSize);
        int row = index / columns;
        int cardsInRow = Math.Min(columns, handSize - row * columns);
        float spacingX = Math.Min(124f, 1150f / (columns - 1));
        float spacingY = handSize <= 30 ? 115f : 95f;
        int rowsBelow = (handSize - 1) / columns - row;
        // Put later holders below earlier ones so the native draw order keeps
        // every row's title band visible.
        return new Vector2((index % columns - (cardsInRow - 1) / 2f) * spacingX, BottomRowY - rowsBelow * spacingY);
    }

    [HarmonyPatch(typeof(HandPosHelper), nameof(HandPosHelper.GetPosition))]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static bool Position(int handSize, int cardIndex, ref Vector2 __result)
    {
        if (handSize <= StandardHandSize || cardIndex < 0 || cardIndex >= handSize)
            return true;

        __result = CardPosition(handSize, cardIndex);
        return false;
    }

    [HarmonyPatch(typeof(HandPosHelper), nameof(HandPosHelper.GetAngle))]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static bool Angle(int handSize, ref float __result)
    {
        if (handSize <= StandardHandSize)
            return true;

        __result = 0f;
        return false;
    }

    [HarmonyPatch(typeof(HandPosHelper), nameof(HandPosHelper.GetScale))]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static bool Scale(int handSize, ref Vector2 __result)
    {
        if (handSize <= StandardHandSize)
            return true;

        float scale = handSize <= 30 ? 0.47f : 0.40f;
        __result = new Vector2(scale, scale);
        return false;
    }

    [HarmonyPatch(typeof(NPlayerHand), "RefreshLayout")]
    [HarmonyPostfix]
    private static void RefreshNavigation(NPlayerHand __instance)
    {
        IReadOnlyList<NHandCardHolder> holders = __instance.ActiveHolders;
        int count = holders.Count;
        if (count <= StandardHandSize)
        {
            foreach (NHandCardHolder holder in holders)
            {
                RestoreTopNeighbor(holder);
            }
            return;
        }

        int columns = Columns(count);
        for (int i = 0; i < count; i++)
        {
            NHandCardHolder holder = holders[i];
            int row = i / columns;
            int up = Neighbor(count, i, row - 1);
            int down = Neighbor(count, i, row + 1);
            if (up >= 0)
            {
                OriginalTopNeighbors.GetValue(holder, card => card.FocusNeighborTop);
                holder.FocusNeighborTop = holders[up].GetPath();
            }
            else
            {
                RestoreTopNeighbor(holder);
            }
            holder.FocusNeighborBottom = down >= 0 ? holders[down].GetPath() : holder.GetPath();
        }
    }

    private static void RestoreTopNeighbor(NHandCardHolder holder)
    {
        if (OriginalTopNeighbors.TryGetValue(holder, out NodePath? top))
        {
            holder.FocusNeighborTop = top;
            OriginalTopNeighbors.Remove(holder);
        }
    }

    internal static int Neighbor(int handSize, int index, int targetRow)
    {
        int columns = Columns(handSize);
        int start = targetRow * columns;
        if (targetRow < 0 || start >= handSize)
            return -1;

        int length = Math.Min(columns, handSize - start);
        int ownLength = Math.Min(columns, handSize - index / columns * columns);
        float centered = index % columns - (ownLength - length) / 2f;
        return start + Math.Clamp((int)MathF.Round(centered), 0, length - 1);
    }

    [HarmonyPatch(typeof(NHandCardHolder), nameof(NHandCardHolder.SetIndexLabel))]
    [HarmonyPrefix]
    private static void LimitShortcutLabels(ref int __0)
    {
        if (__0 > StandardHandSize)
            __0 = 0;
    }
}

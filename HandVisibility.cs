using System;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace HandThirty;

[HarmonyPatch]
internal sealed class HandVisibility
{
    private static readonly ConditionalWeakTable<NPlayerHand, HandVisibility> Instances = new();
    private static readonly Action<NPlayerHand> RefreshLayout =
        AccessTools.MethodDelegate<Action<NPlayerHand>>(AccessTools.DeclaredMethod(typeof(NPlayerHand), "RefreshLayout"));
    private const int LabelPadding = 12;

    private readonly NPlayerHand _hand;
    private readonly Button _button;
    private readonly bool _russian;
    private readonly int _labelFontSize;
    private bool _combatActive;

    private HandVisibility(NCombatUi ui)
    {
        _hand = ui.Hand;
        _russian = LocManager.Instance.Language == "rus";
        _button = new Button
        {
            Name = "HandThirtyVisibility",
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = _russian ? "Скрыть или показать карты (H)" : "Hide or show the cards (H)",
            Visible = false
        };
        var ping = ui.GetNode<NPingButton>("%PingButton");
        var pingImage = ping.GetNode<TextureRect>("Visuals/Image");
        var pingLabel = ping.GetNode<Label>("Visuals/Label");
        _labelFontSize = pingLabel.GetThemeFontSize("font_size");
        ApplyPingStyle(_button, pingImage, pingLabel);
        ui.AddChild(_button);
        // The multiplayer ping sits immediately to the left of this slot.
        _button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        _button.OffsetLeft = -222;
        _button.OffsetRight = _button.OffsetLeft + pingImage.Size.X;
        _button.OffsetTop = -148;
        _button.OffsetBottom = _button.OffsetTop + pingImage.Size.Y;
        _button.Pressed += () => TryToggle();
        _hand.ModeChanged += UpdateMode;
        UpdateLabel();
    }

    private static void ApplyPingStyle(Button button, TextureRect pingImage, Label label)
    {
        var background = new TextureRect
        {
            Texture = pingImage.Texture,
            ExpandMode = pingImage.ExpandMode,
            StretchMode = pingImage.StretchMode,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ShowBehindParent = true
        };
        button.AddChild(background);
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        void UpdateBackground()
        {
            float brightness = button.ButtonPressed ? 0.8f : button.IsHovered() ? 1.25f : 1f;
            background.Modulate = new Color(brightness, brightness, brightness);
        }
        button.MouseEntered += UpdateBackground;
        button.MouseExited += UpdateBackground;
        button.ButtonDown += UpdateBackground;
        button.ButtonUp += UpdateBackground;

        var padding = new StyleBoxEmpty
        {
            ContentMarginLeft = LabelPadding,
            ContentMarginRight = LabelPadding
        };
        button.AddThemeStyleboxOverride("normal", padding);
        button.AddThemeStyleboxOverride("hover", padding);
        button.AddThemeStyleboxOverride("pressed", padding);
        button.AddThemeFontOverride("font", label.GetThemeFont("font"));
        button.AddThemeColorOverride("font_outline_color", label.GetThemeColor("font_outline_color"));
        button.AddThemeConstantOverride("outline_size", label.GetThemeConstant("outline_size"));
        button.AddThemeColorOverride("font_color", StsColors.cream);
        button.AddThemeColorOverride("font_hover_color", StsColors.cream);
        button.AddThemeColorOverride("font_pressed_color", StsColors.cream);
    }

    [HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi._Ready))]
    [HarmonyPostfix]
    private static void AddButton(NCombatUi __instance)
    {
        Instances.GetValue(__instance.Hand, _ => new HandVisibility(__instance));
    }

    [HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Activate))]
    [HarmonyPostfix]
    private static void StartCombat(NCombatUi __instance)
    {
        if (Instances.TryGetValue(__instance.Hand, out var visibility))
        {
            visibility._combatActive = true;
            visibility.ShowCards();
            visibility.UpdateMode();
        }
    }

    [HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.AnimOut))]
    [HarmonyPrefix]
    private static void EndCombat(NCombatUi __instance)
    {
        if (Instances.TryGetValue(__instance.Hand, out var visibility))
        {
            visibility._combatActive = false;
            visibility._button.Hide();
        }
    }

    [HarmonyPatch(typeof(NPlayerHand), nameof(NPlayerHand._UnhandledInput))]
    [HarmonyPrefix]
    private static bool HandleShortcut(NPlayerHand __instance, InputEvent input)
    {
        if (input is not InputEventKey
            { Pressed: true, Echo: false, PhysicalKeycode: Key.H, CtrlPressed: false, AltPressed: false, MetaPressed: false, ShiftPressed: false }
            || !Instances.TryGetValue(__instance, out var visibility) || !visibility.TryToggle())
            return true;

        __instance.GetViewport().SetInputAsHandled();
        return false;
    }

    private bool TryToggle()
    {
        var room = NCombatRoom.Instance;
        if (!_button.IsVisibleInTree() || room is null || room.Ui.Hand != _hand
            || !ActiveScreenContext.Instance.IsCurrent(room) || CombatManager.Instance.IsOverOrEnding
            || _hand.InCardPlay || NTargetManager.Instance.IsInSelection)
            return false;

        if (_hand.CardHolderContainer.Visible)
            _hand.CardHolderContainer.Hide();
        else
            ShowCards();
        UpdateLabel();
        return true;
    }

    private void UpdateMode()
    {
        if (_hand.IsInCardSelection)
            ShowCards();
        _button.Visible = _combatActive && _hand.CurrentMode == NPlayerHand.Mode.Play;
    }

    private void ShowCards()
    {
        if (_hand.CardHolderContainer.Visible)
            return;

        _hand.CardHolderContainer.Show();
        RefreshLayout(_hand);
        UpdateLabel();
    }

    private void UpdateLabel()
    {
        string text = _hand.CardHolderContainer.Visible
            ? (_russian ? "Скрыть руку" : "Hide Hand")
            : (_russian ? "Показать руку" : "Show Hand");
        var font = _button.GetThemeFont("font");
        float maxWidth = _button.OffsetRight - _button.OffsetLeft - 2 * LabelPadding;
        int size = _labelFontSize;
        while (size > 1 && font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X > maxWidth)
            size--;
        _button.AddThemeFontSizeOverride("font_size", size);
        _button.Text = text;
    }
}

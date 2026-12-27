using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The native drawing of the action key's caption (<see cref="Native.ActionTooltipCanvas"/>) in place of its whole movie, and
/// when the movie is shown instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt actionTooltipArt;
    Task<Native.NativeWindowArt> actionTooltipArtStarted;
    bool actionTooltipArtBroken;

    void PrepareActionTooltipArt()
    {
        if (Settings.OriginalInventory || assets == null) return;
        if (!actionTooltipArtBroken && actionTooltipArt == null)
            actionTooltipArtStarted ??= Native.NativeWindowArt.StartPart(assets, Native.ActionTooltipCanvas.Movie, Native.ActionTooltipCanvas.Ask);
    }

    Native.NativeWindowArt ActionTooltipArt() =>
        PartArt(ref actionTooltipArt, ref actionTooltipArtStarted, ref actionTooltipArtBroken, Native.ActionTooltipCanvas.Movie, Native.ActionTooltipCanvas.Ask, "action key's caption");

    /// <summary>The dialog of the caption: without a movie, or the movie.</summary>
    MovieDialog NewActionTooltip()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (ActionTooltipArt() == null) return new MovieDialog(assets, ActionTooltip, NewModel(), window);
        var dialog = new MovieDialog(assets, ActionTooltip, NewModel(), window, native: NativeActionTooltip.NewHost(ActionTooltip)) { PlacedByOwner = true };
        if (ActionTooltip.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.ActionTooltipCanvas(part, assets, actionTooltipArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref actionTooltipArt, ref actionTooltipArtBroken, "action key's caption", what);
            if (IsInsideTree()) ShowActionTooltip();
        }));
        return dialog;
    }

    /// <summary>The option was switched: the caption is in the other form from now on. What it shows is shown again with the next frame.</summary>
    void ShowActionTooltip()
    {
        if (actionTooltip == null || !IsInstanceValid(actionTooltip)) return;
        if (ActionTooltipArt() != null == (ActionTooltip.PartHost != null)) return;
        actionTooltip = actionTooltip.ReplacedBy(NewActionTooltip);
    }

    /// <summary>The caption's motion, and on a phone its size and a place off the controls.</summary>
    void TickNativeActionTooltip()
    {
        if (ActionTooltip?.Native is not { } part) return;
        part.Step();
        if (actionTooltip is not { Released: false } m) return;
        if (PhoneWindows.Form != WindowForm.Phone) { m.FitTo(null); return; }
        if (part.Frame == NativeActionTooltip.Gone || m.Host?.Entity is not AsDisplayObject at) return;
        var pc = m.PcPlace;
        ReadOnlySpan<RectD> others = [TickerBeside(TouchHudPart.Stick), TickerBeside(TouchHudPart.Buttons), TickerBeside(TouchHudPart.ChatLine), TickerBeside(TouchHudPart.QuestStrip),
            TickerBeside(TouchHudPart.Minimap), TickerBeside(TouchHudPart.Navigator), TickerBeside(TouchHudPart.SidePopup), TickerBeside(TouchHudPart.EventEntrance), smartPushBox, WhisperNotesBox];
        var place = ActionCaptionPlace.Of(PhoneUi.ScreenOf(GetWindow()), pc.Scale, pc.X + (float)at.x * pc.Scale, pc.Y + (float)at.y * pc.Scale, part.PanelW, NativeActionTooltip.PanelH, others);
        m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y - (float)at.y * place.Scale));
    }
}

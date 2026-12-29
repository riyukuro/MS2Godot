using System.Collections.Generic;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;
using Ms2.Ui.Touch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The windows of what players play beside the fights, as the engine draws them: the instrument, and
/// the small window beside someone who fishes or plays.</summary>
public partial class HudScene
{
    ProgressLook instrumentLook;

    ProgressLook InstrumentLook() => instrumentLook ??= new(PlayInstrumentCanvas.Movie, PlayInstrumentCanvas.Ask)
    {
        Shown = () => InstrumentOpen ? instrumentMovie : null, IsNative = () => instrumentDialog?.Native != null,
        Again = () => { ReleaseInstrumentKeys(); instrumentMovie = OtherForm(instrumentMovie, NewInstrumentView); },
    };

    MovieDialog NewInstrumentView()
    {
        var c = instrumentDialog;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(InstrumentLook(), c, PhoneInstrumentWindow.LayoutWidth,
            () =>
            {
                var h = new PlayInstrumentWindowHost(c);
                return (h, (art, image, missing) => new PlayInstrumentCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneInstrumentWindow(kit);
                c.Native = page.View;
                return (new PhoneInstrumentHost(c, page), page);
            });
    }

    // ---- the small window beside someone who fishes or plays

    ProgressLook systemShopLook;

    ProgressLook SystemShopLook() => systemShopLook ??= new(SystemShopCanvas.Movie, SystemShopCanvas.Ask)
    {
        Shown = () => SystemShopDialogOpen ? systemShopMovie : null, IsNative = () => systemShop?.Native != null,
        Again = () => systemShopMovie = OtherForm(systemShopMovie, NewSystemShopView),
    };

    MovieDialog NewSystemShopView()
    {
        var c = systemShop;
        var view = new SystemShopView();
        c.BagBaits = BagItems;
        return NewViewOf(SystemShopLook(), c, view, v => c.Native = v, () => c.Native, PhoneSystemShopWindow.LayoutWidth,
            released =>
            {
                var h = new SystemShopWindowHost(c, view, released);
                return (h, (art, image, missing) => new SystemShopCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneSystemShopWindow(kit, view));
    }

    /// <summary>What the player carries.</summary>
    IEnumerable<Item> BagItems()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) yield break;
        foreach (var e in live.Items.All) if (InventoryController.ToItem(e, hudModel.Tables.Items) is { } item) yield return item;
    }

    PartView<FishingFloatDialogController, NativeFloatGame> floatView;
    /// <summary>The float game: only shown, the key and the fingers go to its controller.</summary>
    PartView<FishingFloatDialogController, NativeFloatGame> FloatView => floatView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(FloatGameCanvas.Movie, FloatGameCanvas.Ask),
        Host = NativeFloatGame.NewHost, Part = static c => c.Float, Ticked = TickFloatGame,
        Draws = (part, art, image, missing) => new FloatGameCanvas(part, assets, art, image, missing),
        Open = () => (fishingFloat, fishingFloatMovie), Keep = m => fishingFloatMovie = m, PlaysOut = true,
    };

    /// <summary>Per frame, before the float game is drawn: it goes on by the clock, and a phone has it larger and without the key's name.</summary>
    void TickFloatGame()
    {
        if (fishingFloat is not { Float: { } game } c) return;
        c.Update();
        if (fishingFloatMovie is not { Released: false } m || c.PartHost?.Entity is not { } at) return;
        bool phone = PhoneWindows.Form == WindowForm.Phone;
        game.ShowKey(!phone || Ms2.Ui.KeyTable.GamepadInUse);
        if (!phone) { m.FitTo(null); return; }
        var screen = ScreenMode.PixelSize(GetWindow());
        m.FitTo(NativeFloatGame.OnPhone(screen.X, screen.Y, m.PcPlace.Scale, at.x, at.y - (((c.PartHost as NativePartHost)?.Drop) ?? 0)));
    }
}

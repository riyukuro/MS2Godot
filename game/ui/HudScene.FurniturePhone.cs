using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the build mode's palette on a phone (<see cref="PhoneFurnitureWindow"/>), in place of the palette's
/// movie. A PC and a tablet have the original's look (<see cref="CubePaletteWindow"/>), "Original windows" the movie.
/// </summary>
public partial class HudScene
{
    bool furniturePhoneBroken;           // the player's UI packs lack a picture that it draws: the movie shows instead
    int furnitureText;
    PhoneRect furnitureRoom;
    readonly List<PhoneRect> furnitureTaken = new(), furnitureTakenNow = new();

    /// <summary>The palette for fingers while the build mode is on.</summary>
    PhoneFurnitureWindow PhoneFurniture => CubePaletteOpen && cubePaletteMovie?.View?.Native is PhoneFurnitureCanvas c ? c.Window : null;

    ProgressLook paletteLook;
    ProgressLook PaletteLook() => paletteLook ??= new(CubePaletteCanvas.Movie, CubePaletteCanvas.Ask)
    {
        Covered = () => !paletteOnDesk && !furniturePhoneBroken && PhoneUi.Chosen(GetWindow()),
        Shown = () => CubePaletteOpen && PhoneFurniture == null ? cubePaletteMovie : null,
        IsNative = () => cubePalette?.Native != null,
        Again = ReplaceCubePalette,
    };
    bool paletteOnDesk;      // the window for a mouse is being made, on a phone too when its own cannot be

    MovieDialog NewCubePaletteDesk(UgcCubePaletteDialogController c)
    {
        _ = ProgressLooks;
        paletteOnDesk = true;
        try
        {
            return NewProgressView(PaletteLook(), c, 0, () =>
            {
                var h = new CubePaletteWindowHost(c);
                return (h, (art, image, missing) => new CubePaletteCanvas(h, assets, art, image, missing));
            }, null);
        }
        finally { paletteOnDesk = false; }
    }

    /// <summary>The palette's view: the phone's window where it is the one to open now, else the one for a mouse.</summary>
    MovieDialog NewCubePaletteView(UgcCubePaletteDialogController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (furniturePhoneBroken || !PhoneUi.Chosen(GetWindow()) || PhoneUi.For(assets, GetWindow(), PhoneFurnitureWindow.LayoutWidth) is not { } set)
            return NewCubePaletteDesk(c);
        furnitureText = Settings.TextSize;
        furnitureRoom = default;
        var stage = UiScale.MovieStage(window);
        var win = new PhoneFurnitureWindow(set.Kit(), c);
        var host = new PhoneFurnitureHost(c, win, stage.X, stage.Y);
        var m = new MovieDialog(assets, c, hudModel, window, native: host);
        m.View.ShowNative(new PhoneFurnitureCanvas(c.Movie, host, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"furnishings: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
            furniturePhoneBroken = true;
            if (cubePaletteMovie == m && IsInsideTree()) ReplaceCubePalette();
        }));
        win.OpenChanged = () =>
        {
            // open it is a page over the controls; closed the strip lies under everything that opens
            m.Raise(win.Open ? CommonDepth.Dialog : -1);
            if (!win.Open) return;
            // one thing of the controls is open at a time
            SetTouchOpen(TouchOpen.None);
            phoneChat?.Close();
            if (compactOn) compactPanel.OpenList(false);
            ClosePhoneHousePage();
            RaiseWindow(c);
        };
        return m;
    }

    void ClosePhoneFurniture() => PhoneFurniture?.OpenList(false);

    /// <summary>Per frame, after the palette's own tick. Nothing is made while nothing changed.</summary>
    void TickPhoneFurniture(double delta)
    {
        if (PhoneFurniture is not { } furniture) return;
        furniture.Mirrored = touchPlaced && touchLayout.Mirrored;
        furniture.Away = !furniture.Open && (touchOpen is TouchOpen.Menu or TouchOpen.Map || phoneChatOpen || phoneHouse is { Open: true } || PhoneWindows.HasScreen);
        PlacePhoneFurniture(furniture);
        furniture.Tick(delta);
    }

    void PlacePhoneFurniture(PhoneFurnitureWindow furniture)
    {
        var m = furniture.M;
        var now = furnitureTakenNow;
        now.Clear();
        if (touchPlaced)
        {
            foreach (var part in BesideNotices) Take(TouchPlaceBox(part));
            Take(TouchPlaceBox(TouchHudPart.BossBar));
            Take(TouchPlaceBox(TouchHudPart.StatBar));
            Take(TouchPlaceBox(TouchHudPart.CastBar));
            Take(TouchPlaceBox(TouchHudPart.Buttons));
            Take(touchMenuBox);
            float r = touchLayout.StickRadius;
            Take(new Rect2(touchLayout.StickX - r, touchLayout.StickY - r, 2 * r, 2 * r));
            for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
                if (touchLayout.Radius(b) is > 0f and var at) Take(new Rect2(touchLayout.X(b) - at, touchLayout.Y(b) - at, 2 * at, 2 * at));
        }
        Take(LabConsoleBox);
        // the page for fingers has the house's own windows, which show without the compact controls; its row keeps clear of the strip
        if (!housePage) { TakeMovie(homeMenuMovie); TakeMovie(homeInfoMovie); TakeMovie(housingPointMovie); }
        var room = PhoneHouseRoom.Whole(touchLayout, m, m.SafeTop + m.Gap);
        if (room == furnitureRoom && Same(now, furnitureTaken)) return;
        furnitureRoom = room;
        furnitureTaken.Clear();
        furnitureTaken.AddRange(now);
        furniture.Place(room, furnitureTaken);

        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) now.Add(Whole(box)); }
        void TakeMovie(MovieDialog d)
        {
            if (d == null || !IsInstanceValid(d) || !MovieDialog.IsViewShown(d) || d is not { Fitted: { } fit, Phone: { Shown: true } shown } || shown.Box.W <= 0f) return;
            var box = fit.Of(shown.Box);
            Take(new Rect2(box.X, box.Y, box.W, box.H));
        }
    }

    /// <summary>What of it stands on the screen while its list is closed; empty for nothing.</summary>
    Rect2 PhoneFurnitureBox => PhoneFurniture is { Open: false, Strip: { Hidden: false } strip } ? Of(strip.Box) : default;

    bool PhoneFurnitureAt(Vector2 at) => PhoneFurnitureBox is { Size.X: > 0f } box && box.HasPoint(at);

    /// <summary>The window, its edges or the text size changed: the palette is made anew with what was chosen in it.</summary>
    void RelayoutPhoneFurniture()
    {
        if (PhoneFurniture is not { } was || PhoneUi.ScreenOf(GetWindow()).Layout == was.M.Screen.Layout && Settings.TextSize == furnitureText) return;
        ReplaceCubePalette();
    }

    void ReplaceCubePalette()
    {
        if (cubePaletteLive is not { } live) return;
        bool list = PhoneFurniture is { Open: true };
        PhoneFurniture?.OpenList(false);      // what is still being written in the search field counts
        var chosen = cubePalette.Chosen;
        OpenCubePalette(live);
        cubePalette.Choose(chosen);
        PhoneFurniture?.OpenList(list);
    }
}

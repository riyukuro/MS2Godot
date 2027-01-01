using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: the house's tools, the owner's words and the house's points on a phone
/// (<see cref="PhoneHouseWindow"/>). It is there with the compact controls while one of the house's windows is open; they run on and are
/// not drawn (<see cref="FoldTouchMovies"/>). Without it (full controls, a tablet, "Original windows") they show as ever.
/// The build mode has only keys: with touch controls of any size its row of buttons is there while it is on, also where no such page is. A
/// Design Lab room has nothing that begins it either: its builder has a button for that.
/// </summary>
public partial class HudScene
{
    MovieDialog phoneHouseMovie;
    PhoneHouseWindow phoneHouse;                // null while the movies show
    bool buildPointsAway;                       // the points have folded for the row of the build mode
    bool phoneHouseBroken;                      // it lacked a picture: the movies show instead
    (int, int, int, int, int) phoneHouseScreen;
    int phoneHouseText;
    PhoneRect phoneHouseCardRoom, phoneHousePageRoom;
    readonly List<PhoneRect> phoneHouseTaken = new(), phoneHouseTakenNow = new();

    bool HouseWindowsOpen => HomeInfoOpen || HomeMenuOpen || HousingPointOpen || HomeResizeOpen;

    /// <summary>The field is a Design Lab room and the player its builder: the server names them with the field (a guest's asks are refused).</summary>
    bool InBuildRoom => !HouseWindowsOpen && hudModel.HasLocalPlayer && Net.LiveSession.Instance is { GameProfile.IsGms2: false, CurrentEntry: { } entry } live
        && Ms2.Formats.World.DesignLabField.IsDesignLab(entry.MapId, entry.InstanceType) && live.BuildsAnywhereHere;

    /// <summary>The build mode is on, and not the one that only carries a lifted thing: as the palette asks.</summary>
    bool BuildModeOn => hudModel.HasLocalPlayer && Net.LiveSession.Instance?.CubeCraft is { InCubeMode: true, CarriesLift: false };
    static bool CarriesLift => Net.LiveSession.Instance?.CubeCraft is { CarriesLift: true };

    /// <summary>The page stands for the house's windows, which are not drawn then.</summary>
    bool HousePageWanted => touchPlaced && !phoneHouseBroken && touchLayout.IsCompact && HouseWindowsOpen && PhoneUi.Chosen(GetWindow());
    bool housePage;         // as the movies were folded for it

    bool PhoneHouseWanted => touchPlaced && !phoneHouseBroken && (BuildModeOn || InBuildRoom || HousePageWanted);

    /// <summary>Per frame. Nothing is made while nothing changed.</summary>
    void TickPhoneHouse(double delta)
    {
        UncoverHouse();
        if (phoneHouse == null && !HouseWindowsOpen && !BuildModeOn && !InBuildRoom) return;
        if (!PhoneHouseWanted) { DropPhoneHouse(); buildPointsAway = false; return; }
        if (phoneHouse == null && !MakePhoneHouse()) return;
        var house = phoneHouse;
        house.Follow(HomeMenuOpen ? homeMenu : null, HomeInfoOpen ? homeInfo : null, HousingPointOpen ? housingPoint : HomeResizeOpen ? homeResize : null);
        if (housePage != HousePageWanted) { housePage = !housePage; FoldTouchMovies(); }
        house.BuildRoom = housePage ? null : BuildModeOn;
        if (!BuildModeOn) buildPointsAway = false;
        house.Away = !housePage && CarriesLift || touchOpen is TouchOpen.Menu or TouchOpen.Map || phoneChatOpen || PhoneWindows.HasScreen;
        PlacePhoneHouse(house);
        house.Tick(delta);
    }

    bool MakePhoneHouse()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (PhoneUi.For(assets, GetWindow(), PhoneHouseWindow.LayoutWidth) is not { } set)
        {
            phoneHouseBroken = true;
            return false;
        }
        (phoneHouseScreen, phoneHouseText) = (set.Metrics.Screen.Layout, Settings.TextSize);
        var stage = UiScale.MovieStage(window);
        var c = new PhoneHouseController();
        var house = new PhoneHouseWindow(set.Kit());
        var host = new PhoneHouseHost(c, house, stage.X, stage.Y);
        var m = new MovieDialog(assets, c, hudModel, window, native: host);
        m.View?.ShowNative(new PhoneHouseCanvas(host, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"house: the original windows show, the phone's page lacks a picture ({what})");
            phoneHouseBroken = true;
        }));
        house.BuildTapped = dik => Net.LiveSession.Instance?.CubeTool(dik);
        // the key of the build mode (install, B), which a finger has not
        house.CraftTapped = () =>
        {
            // the key's own conditions (HudScene.FieldShortcuts)
            if (Net.LiveSession.Instance is not { } live || Ms2.Ui.Guide.GuideManager.Current?.IsRestricted(Ms2.Ui.Guide.GuideLimit.CubeKeyAll) == true) return;
            if (live.CubeCraft.InCubeMode) live.SendCraftModeOff(); else live.SendCraftModeEnter();
        };
        house.OpenChanged = () =>
        {
            if (!house.Open) return;
            // one thing of the controls is open at a time
            SetTouchOpen(TouchOpen.None);
            phoneChat?.Close();
            ClosePhoneFurniture();
            if (compactOn) compactPanel.OpenList(false);
            RaiseWindow(c);
        };
        c.Unloaded += () => { if (phoneHouse == house) DropPhoneHouse(); };
        (phoneHouse, phoneHouseMovie, phoneHouseCardRoom, housePage) = (house, m, default, HousePageWanted);
        uiRoot.AddChild(m);
        FoldTouchMovies();
        return true;
    }

    void DropPhoneHouse()
    {
        if (phoneHouse == null) return;
        var m = phoneHouseMovie;
        (phoneHouse, phoneHouseMovie, housePage) = (null, null, false);
        if (IsInstanceValid(m) && !m.Released)
        {
            m.Host.Unload();
            m.QueueFree();
        }
        FoldTouchMovies();
    }

    void ClosePhoneHousePage() => phoneHouse?.OpenPage(false);

    /// <summary>The window, its edges or the text size changed: it is made anew in the next frame, with the page open as it was.</summary>
    void RelayoutPhoneHouse()
    {
        if (phoneHouse is not { } was || PhoneUi.ScreenOf(GetWindow()).Layout == phoneHouseScreen && Settings.TextSize == phoneHouseText) return;
        var (open, tab) = (was.Open, was.Shown);
        DropPhoneHouse();
        if (!PhoneHouseWanted || !MakePhoneHouse()) return;
        phoneHouse.Choose(tab);
        phoneHouse.OpenPage(open);
    }

    static PhoneRect Whole(Rect2 r)
    {
        int x = Mathf.FloorToInt(r.Position.X), y = Mathf.FloorToInt(r.Position.Y);
        return new PhoneRect(x, y, Mathf.CeilToInt(r.End.X) - x, Mathf.CeilToInt(r.End.Y) - y);
    }

    void PlacePhoneHouse(PhoneHouseWindow house)
    {
        var m = house.M;
        var now = phoneHouseTakenNow;
        now.Clear();
        foreach (var part in BesideNotices) if (!GivesWay(part)) Take(TouchPlaceBox(part));
        Take(TouchPlaceBox(TouchHudPart.BossBar));
        Take(TouchPlaceBox(TouchHudPart.StatBar));
        Take(TouchPlaceBox(TouchHudPart.CastBar));
        Take(touchMenuBox);
        float r = touchLayout.StickRadius;
        Take(new Rect2(touchLayout.StickX - r, touchLayout.StickY - r, 2 * r, 2 * r));
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touchLayout.Radius(b) is > 0f and var at) Take(new Rect2(touchLayout.X(b) - at, touchLayout.Y(b) - at, 2 * at, 2 * at));
        if (CubePaletteOpen && cubePaletteMovie is { Fitted: { } fit, Phone: { Shown: true } palette } && palette.Box.W > 0f)
        {
            var box = fit.Of(palette.Box);
            Take(new Rect2(box.X, box.Y, box.W, box.H));
        }
        else if (CubePaletteOpen && PhoneFurniture == null) Take(palettePc.On(cubePaletteMovie));
        if (!housePage && HouseWindowsOpen)
        {
            // the house's own windows, which show then
            if (HomeInfoOpen) Take(homeInfoPc.On(homeInfoMovie));
            if (HomeMenuOpen) Take(homeMenuPc.On(homeMenuMovie));
            if (HousingPointOpen) Take(housePointPc.On(housingPointMovie));
            if (HomeResizeOpen) Take(homeResizePc.On(homeResizeMovie));
        }
        Take(PhoneFurnitureBox);
        Take(LabConsoleBox);
        Take(BuildKeysHelpBox);
        int needed = now.Count;         // the quests come last: where nothing else is free the build mode's row lies over them
        foreach (var part in BesideNotices) if (GivesWay(part)) Take(TouchPlaceBox(part));
        float foot = touchLayout.Height;
        foreach (var under in LargeMapOver) if (touchPlaces.Width(under) > 0f) foot = Mathf.Min(foot, touchPlaces.Y(under));
        int top = Math.Max(m.SafeTop, Mathf.CeilToInt(Mathf.Max(FirstRunScaleBanner.Bottom, UpdateNoticeBanner.Bottom))) + m.Gap;
        var cardRoom = PhoneHouseRoom.Whole(touchLayout, m, top);
        var pageRoom = PhoneHouseRoom.Page(touchLayout, m, Mathf.FloorToInt(foot));
        if (cardRoom == phoneHouseCardRoom && pageRoom == phoneHousePageRoom && Same(now, phoneHouseTaken)) return;
        (phoneHouseCardRoom, phoneHousePageRoom) = (cardRoom, pageRoom);
        phoneHouseTaken.Clear();
        phoneHouseTaken.AddRange(now);
        house.Place(cardRoom, phoneHouseTaken, pageRoom, needed);
        house.Arrange();
        // the full controls on a small screen: the list of a keyboard's keys gives way to the buttons, until the build mode ends or the palette's "?" asks for it
        if (RowHasNoPlace() && !buildKeysAway && BuildKeysHelpBox is { Size.X: > 0f } keys)
        {
            List<PhoneRect> without = [.. phoneHouseTaken];
            without.Remove(Whole(keys));
            house.Place(cardRoom, without, pageRoom, needed - 1);
            house.Arrange();
            if (!RowHasNoPlace()) { buildKeysAway = true; return; }
            house.Place(cardRoom, phoneHouseTaken, pageRoom, needed);
            house.Arrange();
        }
        // and the points, which open with the build mode, fold once: the player may open them again. Not before they have the size that
        // fits the screen: folded at once they would keep the one of a small window, which is too wide for the row beside them
        if (RowHasNoPlace() && !buildPointsAway && HousingPointOpen && housingPoint is { Folded: false } points && housePointPc.On(housingPointMovie).End.Y <= touchLayout.Height)
        {
            buildPointsAway = true;
            points.Fold(true);
        }

        bool RowHasNoPlace() => house.BuildRoom == true && !house.Away && house.BuildRow.Hidden;
        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) now.Add(Whole(box)); }
        static bool GivesWay(TouchHudPart part) => part is TouchHudPart.QuestStrip or TouchHudPart.Quests;
    }

    static bool Same(List<PhoneRect> a, List<PhoneRect> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>What of it stands on the screen beside the page: the card or the row; empty for neither.</summary>
    Rect2 PhoneHouseBox => phoneHouse is not { Open: false } house ? default
        : !house.Card.Hidden ? Of(house.Card.Box) : !house.BuildRow.Hidden ? Of(house.BuildRow.Box) : default;

    static Rect2 Of(PhoneRect r) => new(r.X, r.Y, r.W, r.H);

    /// <summary>What a movie shows on the screen; read again only after something in the movies changed.</summary>
    sealed class SeenBox
    {
        MovieDialog of;
        long seen;
        FitBox own;       // in its stage's units

        public Rect2 On(MovieDialog m)
        {
            if (m == null || !IsInstanceValid(m) || !MovieDialog.IsViewShown(m)) return default;
            if (of != m || seen != Ms2.Avm2.Flash.AsDisplayObject.Changes)
            {
                (of, seen) = (m, Ms2.Avm2.Flash.AsDisplayObject.Changes);
                var b = m.Host.Controller.ShownBounds();
                own = new FitBox(b.X, b.Y, b.Width, b.Height);
            }
            if (!(own.W > 0f && own.H > 0f)) return default;
            var box = (m.Fitted ?? m.PcPlace).Of(own);
            return new Rect2(box.X, box.Y, box.W, box.H);
        }
    }
    readonly SeenBox labConsole = new(), buildKeysHelp = new(), palettePc = new(), homeInfoPc = new(), homeMenuPc = new(), housePointPc = new(), homeResizePc = new();

    /// <summary>The Design Lab's project window on the screen; empty without it.</summary>
    Rect2 LabConsoleBox => GameMakerOpen ? labConsole.On(gameMakerMovie) : default;

    /// <summary>The part of the screen's width it takes, from the right.</summary>
    float LabConsoleTaken => LabConsoleBox is { Size.X: > 0f } box && GetViewport().GetVisibleRect().Size.X is > 0f and var width ? Mathf.Clamp(1f - box.Position.X / width, 0f, 1f) : 0f;

    /// <summary>The client's own list of the build mode's keys, which the full controls keep.</summary>
    Rect2 BuildKeysHelpBox => ConstructHelpOpen ? buildKeysHelp.On(constructHelpMovie) : default;

    /// <summary>The cards that stand over the field, several at once in a battle: of the revival, of the house, of an offer and of what is played. What
    /// else is shown there keeps beside them. Empty for one that does not show.</summary>
    Rect2 PhoneCardBox(int card) => card switch
    {
        0 => PhoneRevivalBox,
        1 => PhoneHouseBox,
        OfferCard => offerBox,
        _ => progressLooks[card - OfferCard - 1].Page is PhoneCardWindow { Stands: { Empty: false } box } ? Of(box) : default,
    };
    int PhoneCardBoxes => OfferCard + 1 + progressLooks.Count;
    /// <summary>The offer, which comes by itself: it finds its place beside the others.</summary>
    const int OfferCard = 2;

    bool PhoneCardAt(Vector2 at)
    {
        for (int i = 0; i < PhoneCardBoxes; i++) if (i != OfferCard && PhoneCardBox(i) is { Size.X: > 0f } box && box.HasPoint(at)) return true;
        return false;
    }

    bool PhoneCardMeets(Rect2 r)
    {
        for (int i = 0; i < PhoneCardBoxes; i++) if (PhoneCardBox(i) is { Size.X: > 0f } box && box.Intersects(r)) return true;
        return false;
    }

    /// <summary>The lowest pixel of them; 0 without one.</summary>
    float PhoneCardsFoot
    {
        get
        {
            float foot = 0f;
            for (int i = 0; i < PhoneCardBoxes; i++) if (PhoneCardBox(i) is { Size.X: > 0f } box) foot = Mathf.Max(foot, box.End.Y);
            return foot;
        }
    }
}

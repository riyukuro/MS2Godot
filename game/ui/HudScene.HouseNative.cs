using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the house's windows. A phone has one page for the first three (<see cref="PhoneHouseWindow"/>): they run behind it,
/// so nothing of them is made or drawn there until the page goes.</summary>
public partial class HudScene
{
    bool houseBare;         // one of them runs without a drawing of its own

    /// <summary>The phone's page for the house stands or comes with the touch controls.</summary>
    bool HousePageComes => touchPlaced ? HousePageWanted : touchOn && !touchHidden && HouseUsesPage;

    /// <summary>As <see cref="HousePageWanted"/> says for a window that is about to open.</summary>
    bool HouseUsesPage
    {
        get
        {
            if (phoneHouseBroken || !PhoneUi.Chosen(GetWindow())) return false;
            if (touchPlaced) return touchLayout.IsCompact;
            var vp = GetViewport();
            var (_, dpi, _) = TouchDisplay.Read(vp);
            return TouchCompactWanted(vp.GetVisibleRect().Size, dpi);
        }
    }

    MovieDialog NewHouseView(ProgressLook look, UiController c, Func<(NativeWindowHost Host, Func<NativeWindowArt, Func<string, Texture2D>, Action<string>, INativeContent> Canvas)> window)
    {
        _ = ProgressLooks;
        if (!PagesFor(look)) return NewProgressView(look, c, 0, window, null);
        houseBare = true;
        return new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: window().Host);
    }

    /// <summary>Per frame: the page went (larger controls, a key was pressed, a picture is missing) and the windows show themselves.</summary>
    void UncoverHouse()
    {
        if (!houseBare || HouseWindowsOpen && HousePageComes) return;
        houseBare = false;
        foreach (var look in progressLooks)
            if (look.Covered != null && look.Shown() is { View.Native: null } && look.IsNative()) look.Again();
    }

    /// <summary>One of the windows that the phone's page stands for, anew in the form that is chosen now.</summary>
    void HouseAgain(ref MovieDialog movie, Func<MovieDialog> make)
    {
        movie = OtherForm(movie, make);
        FoldTouchMovies();
    }

    // ---- the home's words

    ProgressLook homeInfoLook;
    ProgressLook HomeInfoLook() => homeInfoLook ??= new(HomeInfoCanvas.Movie, HomeInfoCanvas.Ask)
    {
        Covered = () => touchOn && !touchHidden && HouseUsesPage,
        Shown = () => HomeInfoOpen ? homeInfoMovie : null,
        IsNative = () => homeInfo?.Native != null,
        Again = () => homeInfo.InOtherForm(() => HouseAgain(ref homeInfoMovie, NewHomeInfoView)),
    };

    MovieDialog NewHomeInfoView()
    {
        homeInfo.Native = null;
        return NewHouseView(HomeInfoLook(), homeInfo, () =>
        {
            var h = new HomeInfoWindowHost(homeInfo);
            return (h, (art, image, missing) => new HomeInfoCanvas(h, assets, art, image, missing));
        });
    }

    // ---- the tools

    ProgressLook homeMenuLook;
    ProgressLook HomeMenuLook() => homeMenuLook ??= new(HomeMenuCanvas.Movie, HomeMenuCanvas.Ask)
    {
        Covered = () => touchOn && !touchHidden && HouseUsesPage,
        Shown = () => HomeMenuOpen ? homeMenuMovie : null,
        IsNative = () => homeMenu?.Native != null,
        Again = () => homeMenu.InOtherForm(() => HouseAgain(ref homeMenuMovie, NewHomeMenuView)),
    };

    MovieDialog NewHomeMenuView()
    {
        homeMenu.Native = null;
        return NewHouseView(HomeMenuLook(), homeMenu, () =>
        {
            var h = new HomeMenuWindowHost(homeMenu);
            return (h, (art, image, missing) => new HomeMenuCanvas(h, assets, art, image, missing));
        });
    }

    // ---- the points

    ProgressLook housingPointLook;
    ProgressLook HousingPointLook() => housingPointLook ??= new(HousingPointCanvas.Movie, HousingPointCanvas.Ask)
    {
        Covered = () => touchOn && !touchHidden && HouseUsesPage,
        Shown = () => HousingPointOpen ? housingPointMovie : null,
        IsNative = () => housingPoint?.Native != null,
        Again = () => housingPoint.InOtherForm(() => HouseAgain(ref housingPointMovie, NewHousingPointView)),
    };

    MovieDialog NewHousingPointView()
    {
        housingPoint.Native = null;
        return NewHouseView(HousingPointLook(), housingPoint, () =>
        {
            var h = new HousingPointWindowHost(housingPoint);
            return (h, (art, image, missing) => new HousingPointCanvas(h, assets, art, image, missing));
        });
    }

    // ---- the build mode's keys: with the compact controls the same list stands larger, in the room that is free (TickPhoneHelps)

    ProgressLook buildKeysLook;
    ProgressLook BuildKeysLook() => buildKeysLook ??= new(ConstructHelpCanvas.Movie, ConstructHelpCanvas.Ask)
    {
        Covered = () => false,
        Shown = () => ConstructHelpOpen ? constructHelpMovie : null,
        IsNative = () => constructHelp?.Native != null,
        Again = () => constructHelpMovie = OtherForm(constructHelpMovie, NewConstructHelpView),
    };

    MovieDialog NewConstructHelpView()
    {
        constructHelp.Native = null;
        _ = ProgressLooks;
        return NewProgressView(BuildKeysLook(), constructHelp, 0, () =>
        {
            var h = new ConstructHelpWindowHost(constructHelp);
            return (h, (art, image, missing) => new ConstructHelpCanvas(h, assets, art, image, missing));
        }, null);
    }

    // ---- the bill of a piece

    ProgressLook cubeBillLook;
    ProgressLook CubeBillLook() => cubeBillLook ??= new(CubeBillCanvas.Movie, CubeBillCanvas.Ask)
    {
        Shown = () => CubeBillOpen ? cubeBillMovie : null,
        IsNative = () => cubeBillDialog?.Native != null,
        Again = () => { if (cubeBillDialog is { CanShowAgain: true } c) cubeBillMovie = OtherForm(cubeBillMovie, () => NewCubeBillView(c)); },
    };

    MovieDialog NewCubeBillView(CubeBillDialogController c)
    {
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(CubeBillLook(), c, PhoneCubeBillWindow.LayoutWidth,
            () => { var h = new CubeBillWindowHost(c); return (h, (art, image, missing) => new CubeBillCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneCubeBillWindow(kit, new CubeBillView());
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }
}

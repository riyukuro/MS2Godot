using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the windows of the player's progress (trophies, missions, levels, masteries, books) and of the dungeons, and when their movies open
/// instead: with the option "Original windows", or when the player's UI packs lack a part. One row for each window.</summary>
public partial class HudScene
{
    /// <summary>One of these windows: its pictures, its dialog and how it opens in each of its forms.</summary>
    class ProgressLook(string movie, Action<Native.NativePictures> ask) : DrawnLook(movie, ask)
    {
        /// <summary>The window's dialog, null while it is closed.</summary>
        public Func<MovieDialog> Shown;
        /// <summary>Whether a window is one of this look's open ones, for a look with several at once; null: it has only <see cref="Shown"/>.</summary>
        public Func<MovieDialog, bool> Also;
        public bool Shows(MovieDialog m) => Also?.Invoke(m) ?? Shown() == m;
        public Func<bool> IsNative;
        /// <summary>The open window anew in the form that is chosen now, with what it showed.</summary>
        public Action Again;
        /// <summary>What the window waits for lets it take no other form now; null: it always can.</summary>
        public Func<bool> Holds;
        /// <summary>The window is to take another form as soon as it can.</summary>
        public bool Late;
        /// <summary>What the dialog reads its player and its tables from; null: the display's own.</summary>
        public Func<UiModel> Model;
        /// <summary>A window with no page of its own whose place another page may take: whether it does now.</summary>
        public Func<bool> Covered;
        /// <summary>A phone shows a page of its own for it; false: what is drawn here, only larger.</summary>
        public bool Paged = true;
        /// <summary>Its page plays clips of the window's movie: it needs the pictures that are made for the desktop.</summary>
        public bool Films;
        public PhoneWindow Page => Shown()?.View?.Native is Native.PhonePageCanvas c ? c.Page : null;
    }

    readonly List<ProgressLook> progressLooks = new();

    /// <summary>A dialog of the window in the form that is chosen: the page for fingers, the window drawn here, or the movie.</summary>
    MovieDialog NewProgressView(ProgressLook look, UiController c, int phoneWidth, Func<(NativeWindowHost Host, Func<Native.NativeWindowArt, Func<string, Texture2D>, Action<string>, INativeContent> Canvas)> desktop,
        Func<PhoneKit, (PhoneWindowHost Host, PhoneWindow Page)> phone)
    {
        MovieDialog m = null;
        var model = look.Model?.Invoke() ?? hudModel;
        var clips = look.Films && PagesFor(look) ? BoardArt(look) : null;
        if (PagesFor(look) && PhoneUi.For(assets, GetWindow(), phoneWidth) is { } set)
        {
            var (host, page) = phone(set.Kit());
            m = new MovieDialog(assets, c, model, ScreenMode.PixelSize(GetWindow()), native: host);
            m.View?.ShowNative(new Native.PhonePageCanvas(look.Movie, host, page, assets, set, m.View.ResolveImage, what =>
            {
                GD.PushWarning($"{look.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
                look.PhoneBroken = true;
                if (look.Shows(m) && IsInsideTree()) ShowAnew(look);
            }) { Clips = clips?.Pictures });
            return m;
        }
        var art = BoardArt(look);
        if (art == null) return new MovieDialog(assets, c, model, ScreenMode.PixelSize(GetWindow()));
        var (window, canvas) = desktop();
        m = new MovieDialog(assets, c, model, ScreenMode.PixelSize(GetWindow()), native: window);
        if (m.View != null)
            m.View.ShowNative(canvas(art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(look, what);
                if (look.Shows(m) && IsInsideTree()) ShowAnew(look);
            }));
        return m;
    }

    /// <summary>The window opens as a page for fingers.</summary>
    bool PagesFor(ProgressLook look) => look.Paged && !(look.Films && look.Broken) && (look.Covered?.Invoke() ?? (!look.PhoneBroken && PhoneUi.Chosen(GetWindow())));

    /// <summary>A page draws nothing of the desktop's pictures, but for one with clips of the movie: they are not made for it.</summary>
    void PrepareProgressArts(Action<DrawnLook> prepare) { foreach (var look in ProgressLooks) if (look.Films || !PagesFor(look)) prepare(look); }

    /// <summary>Every window of this kind, made at the first ask.</summary>
    List<ProgressLook> ProgressLooks
    {
        get
        {
            if (progressLooks.Count == 0) progressLooks.AddRange([AchieveLook(), DailyLook(), AdventureLook(), AbilityLook(), MasteryLook(), PackageLook(), GuideLook(), LearningLook(), DictionaryLook(), FishingLook(), PetSystemLook(), OtherPetLook(), LockLook(), InstrumentLook(), SystemShopLook(), WatchLook(), SurvivalWatchLook(), SurvivalLobbyLook(), SurvivalResultLook(), ArenaLook(), RankDuelLook(), DuelResultLook(),
                VipLook(), VipGoodsLook(), OfferLook(), SmartBillLook(), LimitedOfferLook(), SalonsLook(), BeautyLook(), ClosetLook(), ServiceBillLook(), SceneExitLook(),
                EmoteLook(), CoupleEmoteLook(), EmoticonLook(), SymbolLook(), SuperChatLook(), ChatTabLook(), LootLook(), PresetLook(), PetUseLook(), SkillPreviewLook(), SkillSetLook(),
                MeratMarketLook(), MarketBillLook(), CashShopLook(), PopupRewardLook(), RoomLook(), FinderLook(), BossRewardLook(), SearchLook(), SelectPickLook(), SettingPickLook(), AttendLook(), ClubLook(), WeddingLook(), WeddingHistoryLook(), WeddingHallListLook(), WeddingInvitationLook(), WeddingGuestLook(), WeddingBookingLook(), AllianceLook(), HomeInfoLook(), HomeMenuLook(), BuildKeysLook(), HousingPointLook(), CubeBillLook(), PaletteLook(), TreasureMapLook(), JobChangeLook(), GambleLook(), ChangeJobLook(), CartoonLook(), PvpRankingLook(), PvpResultLook(), TeamScoreLook(), TeamResultLook(), GuildResultLook(), GuildTeamLook(), WorldChampionLook(), .. ExtendedLooks()]);
            return progressLooks;
        }
    }

    /// <summary>The screen changed (or, with <paramref name="now"/>, may have): an open page is laid out for it.</summary>
    void RelayoutPhoneProgress(PhoneScreen? now = null)
    {
        foreach (var look in progressLooks)
            if (look.Page is { } page ? now?.Layout != page.M.Screen.Layout : !look.Paged && look.Shown() != null) ShowAnew(look);
    }

    /// <summary>The open window in the form that is chosen now, at once or, while it waits for something, afterwards.</summary>
    static void ShowAnew(ProgressLook look)
    {
        if (look.Late = look.Holds?.Invoke() == true) return;
        look.Again();
    }

    /// <summary>The windows that could not take the chosen form when it was chosen.</summary>
    void ShowLateWindows()
    {
        foreach (var look in progressLooks)
        {
            if (!look.Late) continue;
            if (look.Shown() == null) look.Late = false; else ShowAnew(look);
        }
    }

    bool PhoneProgressOpen { get { foreach (var look in progressLooks) if (look.Page != null) return true; return false; } }

    bool SayInPhoneProgress(string text)
    {
        foreach (var look in progressLooks) if (look.Page is { } page && SayInPhone(look.Shown(), page, text)) return true;
        return false;
    }

    /// <summary>"Original windows" was switched: an open window changes at once.</summary>
    void ShowProgressWindows()
    {
        foreach (var look in progressLooks) if (look.Shown() != null && look.IsNative() != (PagesFor(look) || BoardArt(look) != null)) ShowAnew(look);
    }

    // ---- the trophies

    ProgressLook achieveLook;
    ProgressLook AchieveLook() => achieveLook ??= new(Native.AchieveCanvas.Movie, Native.AchieveCanvas.Ask)
    {
        Shown = () => AchieveOpen ? achieveMovie : null,
        IsNative = () => achieve?.Native != null,
        Again = () => { achieve.ShowAgain(); achieveMovie = achieveMovie.ReplacedBy(NewAchieveView); },
    };

    MovieDialog NewAchieveView()
    {
        achieve.Native = null;
        _ = ProgressLooks;
        return NewProgressView(achieveLook, achieve, PhoneAchieveWindow.LayoutWidth,
            () => { var h = new AchieveWindowHost(achieve); return (h, (art, image, missing) => new Native.AchieveCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneAchieveWindow(kit); return (new PhoneAchieveHost(achieve, page), page); });
    }

    // ---- the daily missions

    ProgressLook dailyLook;
    ProgressLook DailyLook() => dailyLook ??= new(Native.DailyMissionCanvas.Movie, Native.DailyMissionCanvas.Ask)
    {
        Shown = () => DailyMissionOpen ? dailyMissionMovie : null,
        IsNative = () => dailyMission?.Native != null,
        Again = () => dailyMissionMovie = dailyMissionMovie.ReplacedBy(NewDailyView),
    };

    MovieDialog NewDailyView()
    {
        dailyMission.Native = null;
        _ = ProgressLooks;
        return NewProgressView(dailyLook, dailyMission, PhoneDailyMissionWindow.LayoutWidth,
            () => { var h = new DailyMissionWindowHost(dailyMission); return (h, (art, image, missing) => new Native.DailyMissionCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneDailyMissionWindow(kit);
                dailyMission.Native = page.View;
                return (new PhoneProgressHost(dailyMission, page, () => { if (dailyMission.Native == page.View) dailyMission.Native = null; }), page);
            });
    }

    // ---- the adventure level

    ProgressLook adventureLook;
    ProgressLook AdventureLook() => adventureLook ??= new(Native.AdventureLevelCanvas.Movie, Native.AdventureLevelCanvas.Ask)
    {
        Shown = () => AdventureLevelUp ? adventureLevelMovie : null,
        // the older window, of data without the weekly missions, is always the movie
        IsNative = () => adventureLevel is AdventureLevelOldController ? !Settings.OriginalInventory : adventureLevel?.Native != null,
        Again = () => adventureLevelMovie = adventureLevelMovie.ReplacedBy(NewAdventureView),
    };

    MovieDialog NewAdventureView()
    {
        adventureLevel.Native = null;
        _ = ProgressLooks;
        if (adventureLevel is AdventureLevelOldController) return new MovieDialog(assets, adventureLevel, hudModel, ScreenMode.PixelSize(GetWindow()));
        return NewProgressView(adventureLook, adventureLevel, PhoneAdventureLevelWindow.LayoutWidth,
            () => { var h = new AdventureLevelWindowHost(adventureLevel); return (h, (art, image, missing) => new Native.AdventureLevelCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneAdventureLevelWindow(kit);
                adventureLevel.Native = page.View;
                return (new PhoneProgressHost(adventureLevel, page, () => { if (adventureLevel.Native == page.View) adventureLevel.Native = null; }), page);
            });
    }

    // ---- the abilities

    ProgressLook abilityLook;
    ProgressLook AbilityLook() => abilityLook ??= new(Native.CharacterAbilityCanvas.Movie, Native.CharacterAbilityCanvas.Ask)
    {
        Shown = () => CharacterAbilityOpen ? characterAbilityMovie : null,
        IsNative = () => characterAbility?.Native != null,
        Again = () => characterAbilityMovie = characterAbilityMovie.ReplacedBy(NewAbilityView),
    };

    MovieDialog NewAbilityView()
    {
        characterAbility.Native = null;
        _ = ProgressLooks;
        return NewProgressView(abilityLook, characterAbility, PhoneCharacterAbilityWindow.LayoutWidth,
            () => { var h = new CharacterAbilityWindowHost(characterAbility); return (h, (art, image, missing) => new Native.CharacterAbilityCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneCharacterAbilityWindow(kit);
                characterAbility.Native = page.View;
                return (new PhoneProgressHost(characterAbility, page, () => { if (characterAbility.Native == page.View) characterAbility.Native = null; }), page);
            });
    }

    // ---- the masteries

    ProgressLook masteryLook;
    ProgressLook MasteryLook() => masteryLook ??= new(Native.MasteryCanvas.Movie, Native.MasteryCanvas.Ask)
    {
        Shown = () => MasteryOpen ? masteryMovie : null,
        IsNative = () => mastery?.Native != null,
        Again = () => { mastery.Keep(); masteryMovie = masteryMovie.ReplacedBy(NewMasteryView); },
    };

    MovieDialog NewMasteryView()
    {
        mastery.Native = null;
        _ = ProgressLooks;
        return NewProgressView(masteryLook, mastery, PhoneMasteryWindow.LayoutWidth,
            () => { var h = new MasteryWindowHost(mastery); return (h, (art, image, missing) => new Native.MasteryCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneMasteryWindow(kit);
                mastery.Native = page.View;
                return (new PhoneProgressHost(mastery, page, () => { if (mastery.Native == page.View) mastery.Native = null; }), page);
            });
    }
}

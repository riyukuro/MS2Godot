using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2.Ui.Touch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>What a phone window is made of: the sizes for this screen, the frames and icons in those sizes, and the texts.</summary>
sealed record PhoneSet(PhoneMetrics Metrics, PhoneArt Art, PhoneInk Ink)
{
    public PhoneKit Kit() => new(Metrics, Ink);
}

/// <summary>
/// The one place that says whether a window opens in its layout for a phone, and gives what every such window needs. The frames and
/// icons are made once for a size of the parts, on workers some frames after the first field is in (<see cref="Prepare"/>), so that
/// the field load stays small and no open waits; then they stay: no window makes its own.
/// Main thread.
/// </summary>
static class PhoneUi
{
    /// <summary>The windows with a phone layout, a row for each: the width it needs at the reference height and the client's pictures
    /// it shows.</summary>
    static readonly (int Width, string[] Pictures)[] Windows =
    {
        (PhoneBagWindow.LayoutWidth, PhoneBagWindow.Pictures), (PhoneQuestWindow.LayoutWidth, PhoneQuestWindow.Pictures),
        (PhoneMapWindow.LayoutWidth, PhoneMapWindow.Pictures), (PhoneSkillWindow.LayoutWidth, PhoneSkillWindow.Pictures),
        (PhoneShopWindow.LayoutWidth, PhoneShopWindow.Pictures), (PhoneMarketWindow.LayoutWidth, PhoneMarketWindow.Pictures),
        (TalkPhoneWindow.ReferenceWidth, TalkPhoneWindow.Icons.ToArray()),
        (PhoneUpgradeWindow.LayoutWidth, PhoneUpgradeWindow.Pictures), (PhonePreviewWindow.LayoutWidth, PhonePreviewWindow.PosePictures),
        (PhoneOpenBoxWindow.LayoutWidth, PhoneOpenBoxWindow.Pictures),
        (PhoneCommunityWindow.LayoutWidth, PhoneCommunityWindow.Pictures), (PhoneGuildPages.LayoutWidth, [.. PhoneGuildWindow.Pictures, .. PhoneGuildHouseWindow.Pictures]),
        (PhoneMenuWindow.LayoutWidth, Array.Empty<string>()), (PhoneSystemMenuWindow.LayoutWidth, Array.Empty<string>()), (PhoneTokenPocketWindow.LayoutWidth, PhoneTokenPocketWindow.Pictures), (PhoneOptionWindow.LayoutWidth, PhoneOptionWindow.Pictures),
        (PhoneMailWindow.LayoutWidth, PhoneMailWindow.Pictures), (PhoneMailSendWindow.LayoutWidth, PhoneMailSendWindow.Pictures),
        (PhonePlayerTradeWindow.LayoutWidth, PhonePlayerTradeWindow.Pictures), (PhoneWorkWindow.LayoutWidth, PhoneWorkWindow.Pictures),
        (PhonePartySearchWindow.LayoutWidth, PhonePartySearchWindow.Pictures), (PhonePartyRegisterWindow.LayoutWidth, PhonePartyRegisterWindow.Pictures),
        (PhonePlainWindow.LayoutWidth, Array.Empty<string>()),
        (PhoneHouseWindow.LayoutWidth, PhoneHouseWindow.Pictures), (PhoneRevivalWindow.LayoutWidth, PhoneRevivalWindow.Pictures), (PhoneFurnitureWindow.LayoutWidth, PhoneFurnitureWindow.Pictures),
        (PhoneAchieveWindow.LayoutWidth, PhoneAchieveWindow.Pictures), (PhoneAttendGiftWindow.LayoutWidth, PhoneAttendGiftWindow.Pictures), (PhoneClubWindow.LayoutWidth, PhoneClubWindow.Pictures), (PhoneWeddingWindow.LayoutWidth, PhoneWeddingWindow.Pictures), (PhoneWeddingHistoryWindow.LayoutWidth, PhoneWeddingHistoryWindow.Pictures), (PhoneWeddingHallListWindow.LayoutWidth, PhoneWeddingHallListWindow.Pictures), (PhoneWeddingInvitationWindow.LayoutWidth, PhoneWeddingInvitationWindow.Pictures), (PhoneWeddingGuestWindow.LayoutWidth, PhoneWeddingGuestWindow.Pictures), (PhoneWeddingBookingWindow.LayoutWidth, PhoneWeddingBookingWindow.Pictures), (PhoneAllianceQuestWindow.LayoutWidth, PhoneAllianceQuestWindow.Pictures),
        (PhoneMeratMarketWindow.LayoutWidth, PhoneMeratMarketWindow.Pictures), (PhoneMarketBillWindow.LayoutWidth, PhoneMarketBillWindow.Pictures), (PhoneCashShopWindow.LayoutWidth, PhoneCashShopWindow.Pictures),
        (PhoneDailyMissionWindow.LayoutWidth, PhoneDailyMissionWindow.Pictures), (PhoneAdventureLevelWindow.LayoutWidth, PhoneAdventureLevelWindow.Pictures),
        (PhoneLoginWindow.LayoutWidth, PhoneLoginWindow.Pictures), (Ms2.Ui.Launch.RegisterPhoneWindow.LayoutWidth, Ms2.Ui.Launch.RegisterPhoneWindow.Pictures), (PhoneCharacterAbilityWindow.LayoutWidth, PhoneCharacterAbilityWindow.Pictures), (PhoneMasteryWindow.LayoutWidth, PhoneMasteryWindow.Pictures),
        (PhoneCharacterListWindow.LayoutWidth, PhoneCharacterListWindow.Pictures), (PhoneLoginNoticeWindow.LayoutWidth, PhoneLoginNoticeWindow.Pictures),
        (PhoneGuideMovieWindow.LayoutWidth, PhoneGuideMovieWindow.Pictures), (PhoneJobChoiceWindow.LayoutWidth, PhoneJobChoiceWindow.Pictures), (PhoneCreateWindow.LayoutWidth, PhoneCreateWindow.Pictures),
        (PhoneVipWindow.LayoutWidth, PhoneVipWindow.Pictures),
        (Ms2.Ui.ServerWindows.PhoneServerWindow.LayoutWidth, Ms2.Ui.ServerWindows.PhoneServerWindow.Pictures),
        (PhoneSalonsWindow.LayoutWidth, PhoneSalonsWindow.Pictures),
        (PhoneBeautyWindow.LayoutWidth, PhoneBeautyWindow.Pictures),
        (PhoneClosetWindow.LayoutWidth, PhoneClosetWindow.Pictures),
        (PhoneServiceBillWindow.LayoutWidth, PhoneServiceBillWindow.Pictures),
        (PhoneLevelUpPackageWindow.LayoutWidth, PhoneLevelUpPackageWindow.Pictures),
        (PhoneLevelUpGuideWindow.LayoutWidth, PhoneLevelUpGuideWindow.Pictures),
        (PhoneLearningQuestWindow.LayoutWidth, PhoneLearningQuestWindow.Pictures), (PhoneGameDictionaryWindow.LayoutWidth, PhoneGameDictionaryWindow.Pictures), (PhoneFishingBookWindow.LayoutWidth, PhoneFishingBookWindow.Pictures),
        (PhoneNametagSymbolWindow.LayoutWidth, PhoneNametagSymbolWindow.Pictures), (PhoneSkillPreviewWindow.LayoutWidth, Array.Empty<string>()),
        (PhoneInstrumentWindow.LayoutWidth, PhoneInstrumentWindow.Pictures), (PhoneSystemShopWindow.LayoutWidth, PhoneSystemShopWindow.Pictures), (PhoneSurvivalResultWindow.LayoutWidth, PhoneSurvivalResultWindow.Pictures), (PhoneArenaWindow.LayoutWidth, PhoneArenaWindow.Pictures), (PhoneRankDuelWindow.LayoutWidth, PhoneRankDuelWindow.Pictures), (PhoneDuelResultWindow.LayoutWidth, PhoneDuelResultWindow.Pictures), (PhoneSurvivalLobbyWindow.LayoutWidth, PhoneSurvivalLobbyWindow.Pictures),
        (PhoneEmoteWindow.LayoutWidth, PhoneEmoteWindow.Pictures), (PhoneChatTabWindow.LayoutWidth, Array.Empty<string>()), (PhoneSuperChatWindow.LayoutWidth, Array.Empty<string>()), (PhoneLootOptionWindow.LayoutWidth, Array.Empty<string>()),
        (PhonePvpTeamScoreCard.LayoutWidth, Array.Empty<string>()), (PhonePvpRankingCard.LayoutWidth, PhonePvpRankingCard.Pictures), (PhonePvpResultWindow.LayoutWidth, PhonePvpResultWindow.Pictures), (PhonePvpTeamResultWindow.LayoutWidth, PhonePvpTeamResultWindow.Pictures), (PhonePvpGuildResultWindow.LayoutWidth, PhonePvpGuildResultWindow.Pictures), (PhonePvpGuildTeamCard.LayoutWidth, PvpGuildJobs.Pictures), (PhoneWorldChampionWindow.LayoutWidth, PhoneWorldChampionWindow.Pictures),
        (PhonePetUseWindow.LayoutWidth, Array.Empty<string>()), (PhoneSkillPresetWindow.LayoutWidth, Array.Empty<string>()), (PhoneSkillSetWindow.LayoutWidth, Array.Empty<string>()),
        (PhoneTreasureMapWindow.LayoutWidth, Array.Empty<string>()), (PhoneJobChangeWindow.LayoutWidth, PhoneJobChangeWindow.Pictures),
        (PhoneGambleWindow.LayoutWidth, Array.Empty<string>()), (PhoneChangeJobWindow.LayoutWidth, PhoneChangeJobWindow.Pictures), (PhoneCartoonWindow.LayoutWidth, Array.Empty<string>()),
    };

    /// <summary>The signs only a window described by a server shows, as <see cref="PhoneArt.Missing"/> names them.</summary>
    static readonly HashSet<string> ServerOnly = [.. Ms2.Ui.ServerWindows.PhoneServerWindow.Pictures.Select(n => n.Split(':')[0])
        .Except(Windows.Where(w => w.Pictures != Ms2.Ui.ServerWindows.PhoneServerWindow.Pictures).SelectMany(w => w.Pictures).Select(n => n.Split(':')[0]))];

    static readonly Dictionary<double, Task<PhoneArt>> started = new();
    static readonly Dictionary<double, (PhoneArt Art, PhoneInk Ink)> ready = new();
    /// <summary>Whether the pictures of any size are made or being made, and whether a worker is still at it. For the check.</summary>
    internal static bool Made => started.Count > 0 || ready.Count > 0;
    internal static bool Working => started.Values.Any(t => !t.IsCompleted) || code is { IsCompleted: false };
    static PhoneScreen screen;
    static UiAssets source;

    /// <summary>Whether a window that opens now takes its phone layout ([touch] touch_windows), which none does with
    /// "Original windows" on. One that is open keeps its own. The screen is measured only where that decides: on a PC the display
    /// server gives the density after its picture is out, a whole frame of waiting at each window and message box.</summary>
    public static bool Chosen(Window window)
    {
        var (mode, device) = (Settings.TouchWindows, TouchDisplay.Device);
        return WindowFit.OwnLayout(mode, device, WindowFit.BySize(mode, device) ? TouchDisplay.Read(window).ShortSideMm : 0, Settings.OriginalInventory);
    }

    /// <summary>The screen as the phone windows see it. A monitor counts as a tablet at least (<see cref="TouchLayout.ShortSideMm"/>).</summary>
    public static PhoneScreen ScreenOf(Window window)
    {
        var size = ScreenMode.PixelSize(window);
        var (_, density, insets) = TouchDisplay.Read(window);
        double dpi = Math.Max(density, Math.Min(size.X, size.Y) * 25.4 / TouchLayout.ShortSideMm);
        return new PhoneScreen(size.X, size.Y, dpi, (int)MathF.Ceiling(insets.X), (int)MathF.Ceiling(insets.Y),
            (int)MathF.Ceiling(insets.Z), (int)MathF.Ceiling(insets.W));
    }

    /// <summary>The sizes of a window that needs <paramref name="width"/> at the reference height, on the screen as it is now.</summary>
    public static PhoneMetrics MetricsFor(Window window, int width) => new(ScreenOf(window), width, Settings.TextSize / 100.0);

    /// <summary>Starts the pictures of every phone window on workers, when these windows are the chosen ones. What is chosen or
    /// changes later is followed by <see cref="Follow"/>.</summary>
    public static void Prepare(UiAssets assets, Window window)
    {
        if (assets == null || !Chosen(window)) return;
        foreach (var (width, _) in Windows) Begin(assets, MetricsFor(window, width));
        code ??= Task.Run(CompileShop);
    }

    static (Vector2I Size, Vector4 Edges, TouchOptions.Mode Windows, bool Original) made, asked;

    /// <summary>Whether every window's pictures for the screen as it is now are made or being made. For the check.</summary>
    internal static bool Ahead(Window window) => ScreenOf(window).Layout == screen.Layout
        && Windows.All(w => MetricsFor(window, w.Width).K is var k && (ready.ContainsKey(k) || started.ContainsKey(k)));

    /// <summary>Twice a second, once the first pictures were due: the screen, its safe edges or the windows' options are others than
    /// those the pictures were made for, and stay so until the next look. Without it the next window opened waits for all of them,
    /// a second and more on a busy processor. The text size changes none of the pictures.</summary>
    public static void Follow(UiAssets assets, Window window)
    {
        var now = (ScreenMode.PixelSize(window), TouchDisplay.SafeEdges(), Settings.TouchWindows, Settings.OriginalInventory);
        bool stays = now == asked;
        asked = now;
        if (!stays || now == made) return;
        made = now;
        Prepare(assets, window);
    }

    // the shop is the largest of these windows; its code and that of the shared parts was a third of its first open
    static Task code;
    static void CompileShop() => CodeAhead.Compile(typeof(PhoneTradeWindow), typeof(PhoneMarketWindow), typeof(PhoneMarketState), typeof(BlackMarketWindowState), typeof(PhoneMarketHost), typeof(PhoneMarketCanvas),
        typeof(PhoneShopWindow), typeof(PhoneShopHost), typeof(PhoneShopBag), typeof(PhoneShopBagHost), typeof(PhoneShopCanvas), typeof(PhoneFurnitureWindow), typeof(PhoneFurnitureHost), typeof(PhoneFurnitureCanvas), typeof(UgcCubePaletteDialogController), typeof(CubePalette), typeof(CubeHolder),
        typeof(ShopController),
        typeof(ShopWindow), typeof(PhoneWindow), typeof(PhoneWindowHost), typeof(PhoneKit), typeof(PhoneSheet), typeof(PhoneArea), typeof(PhonePart), typeof(PhoneList), typeof(PhoneScroll), typeof(PhoneMarkup),
        typeof(PhoneMetrics), typeof(PhoneArt), typeof(PhoneInk), typeof(PhonePainter), typeof(PhoneCanvas), typeof(NativeWindowCanvas), typeof(NativePictures), typeof(NativePicture),
        typeof(DrawLayer), typeof(TextPainter), typeof(TextNode), typeof(ShapedGlyphs), typeof(GlyphShadow), typeof(PaintStyle),
        typeof(PhoneSet), typeof(StyleBoxFlat), typeof(List<ShopPurse>), typeof(List<ShopPurse>.Enumerator), typeof(List<PhoneMoney>), typeof(List<ShopCategoryLine>), typeof(Dictionary<(int, int), int>),
        // what every page's first drawing fills: the runtime has no compiled code for lists and tables of our own values
        typeof(List<PhoneRun>), typeof(List<PhoneRun>.Enumerator), typeof(List<PhoneText>), typeof(List<PhoneText>.Enumerator), typeof(List<PhoneIcon>), typeof(List<PhoneIcon>.Enumerator), typeof(List<PhoneKit.Cell>),
        typeof(Dictionary<int, LetterLine>), typeof(Dictionary<(Rid, long), Rect2>), typeof((Rid, long)),
        typeof(EqualityComparer<(Rid, long)>), EqualityComparer<(Rid, long)>.Default.GetType(), typeof(EqualityComparer<(string, int, int)>), EqualityComparer<(string, int, int)>.Default.GetType(), typeof((string, int, int)),
        typeof(EqualityComparer<PhoneLook>), EqualityComparer<PhoneLook>.Default.GetType(), typeof(Dictionary<PhoneLook, object>), typeof(Dictionary<(string, int, int), object>), typeof(Dictionary<(string, int), object>),
        typeof(Dictionary<(string, int), double>), typeof(Dictionary<double, object>), typeof(Dictionary<double, (object, object)>), typeof(Dictionary<string, (float, float)>),
        typeof(PhoneScreen?), typeof((object, PhoneRect)?), typeof((object, PhoneRect, object)?), typeof((int, int, int, int, int)?), typeof(BagSlotLayer?), typeof(int?), typeof(StyleBox), typeof(MovieDialog),
        PhoneMarkup.ReadType, PhoneMarkup.ReadWalkType, typeof(PhoneWindows), typeof(UiAudio), typeof(MusicVoice));

    static void Begin(UiAssets assets, PhoneMetrics m)
    {
        if (assets != source || m.Screen.Layout != screen.Layout)
        {
            // an open window holds its own set; the next one gets the new screen's
            started.Clear();
            ready.Clear();
            (source, screen) = (assets, m.Screen);
        }
        if (!ready.ContainsKey(m.K) && !started.ContainsKey(m.K))
            started[m.K] = PhoneArt.Start(assets, m, Windows.SelectMany(w => w.Pictures).Concat(LobbyArt.Has(assets) ? PhoneJobChoiceWindow.Portraits : []).Concat(ExtendedHost.PhonePictures(assets)).Distinct());
    }

    /// <summary>Starts making what a window that opens soon is made of, on a worker.</summary>
    public static void Start(UiAssets assets, Window window, int width) => Begin(assets, MetricsFor(window, width));

    /// <summary>What a window that opens now is made of; null when the player's UI packs lack a part, then the desktop's window opens.</summary>
    /// <param name="width">The width it needs between the safe edges at the reference height (<see cref="PhoneMetrics"/>).</param>
    public static PhoneSet For(UiAssets assets, Window window, int width)
    {
        var m = MetricsFor(window, width);
        Begin(assets, m);
        if (!ready.TryGetValue(m.K, out var made))
        {
            PhoneArt art = null;
            try { art = PhoneArt.Finish(started[m.K]); }
            catch (Exception e) { GD.PushWarning($"phone windows: the desktop's open, their pictures cannot be made ({e.Message})"); }
            // not in every data set, nor is the home's tab
            art?.Missing.Remove(PhoneCommunityWindow.HomePicture);
            art?.Missing.Remove(PhoneGuildWindow.BonusSign);
            // a sign only a server's window can show stays an empty place there; the other windows need none of it
            art?.Missing.RemoveAll(static n => ServerOnly.Contains(n));
            if (art?.Missing.Count > 0)
            {
                GD.PushWarning($"phone windows: the desktop's open, the UI packs lack {string.Join(", ", art.Missing)}");
                art = null;
            }
            made = (art, art == null ? null : new PhoneInk(assets, art.Shape));
            ready[m.K] = made;
            started.Remove(m.K);
        }
        return made.Art == null ? null : new PhoneSet(m, made.Art, made.Ink);
    }
}

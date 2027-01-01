using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless guard (res://tests/native_art_cost.tscn) of what the pictures of the native windows and HUD parts cost to flatten. Every
/// session makes them, so their managed bytes are garbage of each start: flattening through the layouts' JSON form took 30 MB
/// for the first six, 20 of them for the skill book. For each art it prints the pieces and the time (not judged) and fails when
/// <list type="bullet">
/// <item>the pictures take more managed bytes than the art's cap, about 1.4 times what they need;</item>
/// <item>a picture is made again when the same ones are asked for again: they are made once.</item>
/// </list>
/// Each art is made twice and the second one counts: the first also reads what the process keeps (the movies' exported images).
/// Between them the shared layouts, which are held weakly, are collected: a session starts without them, and with them read already
/// the costly form hides behind what the first one parsed.
/// A new native window gets a row here. MS2_DATA is the data set. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NativeArtCostCheck : Node
{
    static readonly (string Name, string Movie, Action<NativePictures> Ask, double CapKb)[] Arts =
    [
        ("buffs", BuffStripCanvas.Movie, BuffStripCanvas.Ask, 60),
        ("target bar", TargetBarCanvas.Movie, TargetBarCanvas.Ask, 380),
        ("main bar", MainInfoCanvas.Movie, MainBarCanvas.AskBar, 2250),
        ("exp bar", ExpBarCanvas.MovieOf(false), ExpBarCanvas.AskExp, 185),
        ("prestige bar", ExpBarCanvas.MovieOf(true), ExpBarCanvas.AskPrestige, 255),
        ("kill counter", KillCountCanvas.Movie, KillCountCanvas.Ask, 760),
        ("stance gauge", StanceBarCanvas.Movie, StanceBarCanvas.Ask, 300),
        ("random coupon", RandomCouponCanvas.Movie, RandomCouponCanvas.Ask, 3000),
        ("cast bar", CastBarCanvas.Movie, CastBarCanvas.Ask, 260),
        ("system lines", SystemTextCanvas.Movie, SystemTextCanvas.Ask, 2200),
        ("announcement", TopLayerNotifyCanvas.Movie, TopLayerNotifyCanvas.Ask, 30),
        ("ticker", CommunityPopupCanvas.Movie, CommunityPopupCanvas.Ask, 150),
        ("action caption", ActionTooltipCanvas.Movie, ActionTooltipCanvas.Ask, 75),
        ("offer buttons", SmartPushCanvas.Movie, SmartPushCanvas.Ask, 370),
        ("top bar", UpperHudCanvas.Movie, UpperHudCanvas.Ask, 560),
        ("whisper notes", WhisperNotifyCanvas.Movie, WhisperNotifyCanvas.Ask, 100),
        ("reward toasts", RewardNotifyCanvas.Movie, RewardNotifyCanvas.Ask, 6300),
        ("notice tab", NoticeDialogCanvas.Movie, NoticeDialogCanvas.Ask, 60),
        ("bag", "uiinventorydialog", BagCanvas.Ask, 1050),
        ("character", CharacterCanvas.Movie, CharacterCanvas.Ask, 2650),
        ("skill", SkillCanvas.Movie, SkillCanvas.Ask, 4400),
        ("item tooltip", "CommonTooltip", ItemTooltipCanvas.Ask, 660),
        ("npc talk", TalkCanvas.Movie, TalkCanvas.Ask, 1800),
        ("small npc talk", PopupTalkCanvas.Movie, PopupTalkCanvas.Ask, 330),
        ("npc talk at the side", SidePopupCanvas.Movie, SidePopupCanvas.Ask, 1000),
        ("chapter page", ChapterBookCanvas.Movie, ChapterBookCanvas.Ask, 1150),
        ("quest post box", QuestPostCanvas.Movie, QuestPostCanvas.Ask, 200),
        ("guide", GuideCanvas.Movie, GuideCanvas.Ask, 800),
        ("event widget", EventWidgetCanvas.Movie, EventWidgetCanvas.Ask, 250),
        ("limited offers", AdPushCanvas.Movie, AdPushCanvas.Ask, 250),
        ("event entrance", GlobalPortalCanvas.Movie, GlobalPortalCanvas.Ask, 1900),
        ("alliance banner", FameNotifyCanvas.Movie, FameNotifyCanvas.Ask, 9000),
        ("job rank effect", ChangeJobEffectCanvas.Movie, ChangeJobEffectCanvas.Ask, 740),
        ("event introduction", EventIntroduceCanvas.Movie, EventIntroduceCanvas.Ask, 300),
        ("event banner", MassiveEventCanvas.Movie, MassiveEventCanvas.Ask, 2200),
        ("pad menu", GamePadMenuCanvas.Movie, GamePadMenuCanvas.Ask, 2200),
        ("bank", StoreCanvas.BankMovie, StoreCanvas.AskBank, 750),
        ("storage cube", StoreCanvas.CubeMovie, StoreCanvas.AskCube, 560),
        ("shop", ShopCanvas.Movie, ShopCanvas.Ask, 4900),
        ("enchant", EnchantCanvas.Movie, EnchantCanvas.Ask, 4300),
        ("enchant film", EnchantCanvas.Movie, EnchantFilm.Ask, 3700),
        ("change attributes", EnchantCanvas.Movie, RemakeCanvas.Ask, 3950),
        ("change attributes film", EnchantCanvas.Movie, RemakeFilm.Ask, 3600),
        ("limit break", BoardCanvas.MovieOf(BoardKind.LimitBreak), BoardCanvas.AskLimitBreak, 1800),
        ("enchant transfer", BoardCanvas.MovieOf(BoardKind.Transfer), BoardCanvas.AskTransfer, 1800),
        ("gems and sockets", SocketCanvas.MovieName, SocketCanvas.Ask, 2100),
        ("lapenshards", LapenshardCanvas.MovieName, LapenshardCanvas.Ask, 2100),
        ("dismantle", BreakCanvas.DismantleMovie, BreakCanvas.AskDismantle, 1800),
        ("donation", BreakCanvas.DonationMovie, BreakCanvas.AskDonation, 800),
        ("item merge", MergeCanvas.Movie, MergeCanvas.Ask, 2100),
        ("select box", SelectBoxCanvas.Movie, SelectBoxCanvas.Ask, 500), ("box stack", MultiOpenCanvas.Movie, MultiOpenCanvas.Ask, 300), ("item preview", PreviewCanvas.Movie, PreviewCanvas.Ask, 580),
        .. Enumerable.Range(1, 4).Select(static look => ("capsule machine " + look, CapsuleCanvas.Movie, (Action<NativePictures>)(p => CapsuleCanvas.Ask(p, look)), 4700)),
        ("lullu box", OpenBoxArt.LulluMovie, static p => LulluCanvas.AskLullu(p, "default"), 2700), ("pet box", OpenBoxArt.PetMovie, LulluCanvas.AskPet, 3800),
        .. ScrollPlan.All.Select(static plan => ("scroll " + plan.Kind + (plan == ScrollPlan.Alone ? " alone" : ""), plan.Movie, (Action<NativePictures>)(p => ScrollCanvas.Ask(p, plan)), plan.Kind == ScrollKind.PetTraining ? 2000 : 700)),
        ("score gauge", ScoreGaugeCanvas.Movie, ScoreGaugeCanvas.Ask, 30), ("duel bar", DuelBarCanvas.Movie, DuelBarCanvas.Ask, 185), ("shield bar", ShieldBarCanvas.Movie, ShieldBarCanvas.Ask, 310),
        .. new[] { DamageMeterCanvas.PartyMovie, DamageMeterCanvas.OwnMovie, DamageMeterCanvas.ChaosMovie }.Select(static movie => ("meter " + movie, movie, (Action<NativePictures>)(p => DamageMeterCanvas.Ask(movie, p, true)), 335)),
        ("black market", BlackMarketCanvas.Movie, BlackMarketCanvas.Ask, 4900),
        ("quest journal", QuestCanvas.Movie, QuestCanvas.Ask, 1350),
        ("trophies", AchieveCanvas.Movie, AchieveCanvas.Ask, 1480),
        ("daily missions", DailyMissionCanvas.Movie, DailyMissionCanvas.Ask, 820),
        ("adventure level", AdventureLevelCanvas.Movie, AdventureLevelCanvas.Ask, 900),
        ("abilities", CharacterAbilityCanvas.Movie, CharacterAbilityCanvas.Ask, 590),
        ("masteries", MasteryCanvas.Movie, MasteryCanvas.Ask, 1420),
        ("meret market", MeratMarketCanvas.Movie, MeratMarketCanvas.Ask, 4000),
        ("meret bill", MarketBillCanvas.Movie, MarketBillCanvas.Ask, 1850),
        ("cash shop", CashShopCanvas.Movie, CashShopCanvas.Ask, 1750),
        ("level-up guide", LevelUpGuideCanvas.Movie, LevelUpGuideCanvas.Ask, 1500),
        ("story quests", LearningQuestCanvas.Movie, LearningQuestCanvas.Ask, 1500),
        ("level-up rewards", LevelUpPackageCanvas.Movie, LevelUpPackageCanvas.Ask, 1500),
        ("dictionary", GameDictionaryCanvas.Movie, GameDictionaryCanvas.Ask, 1500),
        ("fishing book", FishingBookCanvas.Movie, FishingBookCanvas.Ask, 1500),
        ("pets", PetSystemCanvas.Movie, PetSystemCanvas.Ask, 2500),
        ("item lock", ItemLockCanvas.Movie, ItemLockCanvas.Ask, 740),
        ("treasure map", ItemTreasureMapCanvas.Movie, ItemTreasureMapCanvas.Ask, 740), ("job preview", JobChangeCanvas.Movie, JobChangeCanvas.Ask, 740), ("gamble", GambleArt.Movie, GambleCanvas.Ask, 740), ("job advancement", ChangeJobCanvas.Movie, ChangeJobCanvas.Ask, 740), ("story book", CartoonCanvas.Movie, CartoonCanvas.Ask, 740),
        ("instrument", PlayInstrumentCanvas.Movie, PlayInstrumentCanvas.Ask, 700),
        ("play helper", SystemShopCanvas.Movie, SystemShopCanvas.Ask, 300), ("float game", FloatGameCanvas.Movie, FloatGameCanvas.Ask, 600),
        ("arena", ArenaCanvas.Movie, ArenaCanvas.Ask, 300), ("ranked fight", RankDuelCanvas.Movie, RankDuelCanvas.Ask, 500), ("ranked fight's end", DuelResultCanvas.Movie, DuelResultCanvas.Ask, 70),
        ("free fight's ranking", PvpRankingCanvas.Movie, PvpRankingCanvas.Ask, 85), ("free fight's result", PvpResultCanvas.Movie, PvpResultCanvas.Ask, 105), ("team fight's scores", PvpTeamScoreCanvas.Movie, PvpTeamScoreCanvas.Ask, 40), ("team fight's result", PvpTeamResultCanvas.Movie, PvpTeamResultCanvas.Ask, 240),
        ("guild fight's result", PvpGuildResultCanvas.Movie, PvpGuildResultCanvas.Ask, 50), ("guild fight", PvpGuildTeamCanvas.Movie, PvpGuildTeamCanvas.Ask, 125), ("world champion", WorldChampionCanvas.Movie, WorldChampionCanvas.Ask, 275),
        ("flag gauge", PvpFlagGaugeCanvas.Movie, PvpFlagGaugeCanvas.Ask, 230), ("prize money", PrizeMoneyCanvas.Movie, PrizeMoneyCanvas.Ask, 30),
        ("watched player", WatchCanvas.Party.Movie, static p => WatchCanvas.Ask(p, WatchCanvas.Party), 30), ("watched player, survival", WatchCanvas.Survival.Movie, static p => WatchCanvas.Ask(p, WatchCanvas.Survival), 30),
        ("survival lobby", SurvivalLobbyCanvas.Movie, SurvivalLobbyCanvas.Ask, 2300), ("survival result", SurvivalResultCanvas.Movie, SurvivalResultCanvas.Ask, 700),
        ("storm bar", StormBarCanvas.Movie, StormBarCanvas.Ask, 30), ("kill log", KillLogCanvas.Movie, KillLogCanvas.Ask, 30),
        ("attendance", AttendGiftCanvas.Movie, AttendGiftCanvas.Ask, 900),
        ("clubs", ClubCanvas.Movie, ClubCanvas.Ask, 900),
        ("couple", WeddingCanvas.Movie, WeddingCanvas.Ask, 900),
        ("couple-history", WeddingHistoryCanvas.Movie, WeddingHistoryCanvas.Ask, 900),
        ("couple-halls", WeddingHallListCanvas.Movie, WeddingHallListCanvas.Ask, 900),
        ("couple-booking", WeddingBookingCanvas.Movie, WeddingBookingCanvas.Ask, 8000),
        ("couple-card", WeddingInvitationCanvas.Movie, WeddingInvitationCanvas.Ask, 900),
        ("couple-guests", WeddingGuestCanvas.Movie, WeddingGuestCanvas.Ask, 900),
        ("alliance quests", AllianceQuestCanvas.Movie, AllianceQuestCanvas.Ask, 2200),
        ("home", HomeInfoCanvas.Movie, HomeInfoCanvas.Ask, 400),
        ("home tools", HomeMenuCanvas.Movie, HomeMenuCanvas.Ask, 250),
        ("house points", HousingPointCanvas.Movie, HousingPointCanvas.Ask, 290),
        ("building keys", ConstructHelpCanvas.Movie, ConstructHelpCanvas.Ask, 300),
        ("furnishing list", CubePaletteCanvas.Movie, CubePaletteCanvas.Ask, 600),
        ("furnishing bill", CubeBillCanvas.Movie, CubeBillCanvas.Ask, 190),
        ("premium club", VipCanvas.Movie, VipCanvas.Ask, 1000),
        ("offer", OfferCanvas.Movie, OfferCanvas.Ask, 1000),
        ("club shop", VipGoodsShopCanvas.Movie, VipGoodsShopCanvas.Ask, 2300),
        ("limited offer", AdPushLimitedCanvas.Movie, AdPushLimitedCanvas.Ask, 300),
        ("offer's bill", SmartBillCanvas.Movie, SmartBillCanvas.Ask, 300),
        ("scene exit", SceneExitCanvas.Movie, SceneExitCanvas.Ask, 1000),
        ("salon", BeautyCanvas.Movie, BeautyCanvas.Ask, 1500),
        ("wardrobe", ClosetCanvas.Movie, ClosetCanvas.Ask, 400),
        ("salons", SalonsCanvas.Movie, SalonsCanvas.Ask, 1000),
        ("the salons' bill", ServiceBillCanvas.Movie, ServiceBillCanvas.Ask, 1000),
        ("options", OptionCanvas.Movie, OptionCanvas.Ask, 1120),
        ("friends", CommunityCanvas.Movie, CommunityCanvas.Ask, 1250),
        ("friends question", CommunityQueryCanvas.Movie, CommunityQueryCanvas.Ask, 200),
        ("guild", GuildCanvas.Movie, GuildCanvas.Ask, 4300), ("guild house", GuildHouseCanvas.Movie, GuildHouseCanvas.Ask, 2000), ("token pocket", TokenPocketCanvas.Movie, TokenPocketCanvas.Ask, 110),
        ("control presets", KeySettingSelectCanvas.Movie, KeySettingSelectCanvas.Ask, 300),
        ("key guide", KeyboardGuideCanvas.Movie, KeyboardGuideCanvas.AskOf(KeySheet.Keyboard), 420),
        ("key guide, pad", KeyboardGuideCanvas.Movie, KeyboardGuideCanvas.AskOf(KeySheet.DualShock), 180),
        ("key guide, all sheets", KeyboardGuideCanvas.Movie, KeyboardGuideCanvas.Ask, 1100),
        ("lobby title", DungeonLobbyCanvas.Movie, DungeonLobbyCanvas.Ask, 100),
        ("room clock", TimerCanvas.Room.Movie, static p => TimerCanvas.Ask(p, TimerCanvas.Room), 100),
        ("trigger clock", TimerCanvas.Trigger.Movie, static p => TimerCanvas.Ask(p, TimerCanvas.Trigger), 100),
        ("time gauge", TimerGaugeCanvas.Movie, TimerGaugeCanvas.Ask, 100),
        ("boss rewards", BossRewardCanvas.Movie, BossRewardCanvas.Ask, 800),
        ("room bookmarks", RoomPickCanvas.Setting.Name, RoomPickCanvas.Setting.Ask, 800),
        ("rooms to search", RoomPickCanvas.Select.Name, RoomPickCanvas.Select.Ask, 800),
        ("dungeon search", DungeonSearchCanvas.Movie, DungeonSearchCanvas.Ask, 2000),
        ("weekly reward", PopupRewardCanvas.Movie, PopupRewardCanvas.Ask, 800),
        ("closing photo", ClosingPhotoCanvas.Movie, ClosingPhotoCanvas.Ask, 800),
        ("dungeon result", DungeonResultCanvas.Movie, DungeonResultCanvas.Ask, 1800),
        ("field rewards", FieldRewardsCanvas.Movie, FieldRewardsCanvas.Ask, 800),
        ("wanted board", WantedBoardCanvas.Movie, WantedBoardCanvas.Ask, 800),
        ("damage breakdown", DamageCountCanvas.Movie, DamageCountCanvas.Ask, 800),
        ("server window", ServerWindowCanvas.Movie, ServerWindowCanvas.Ask, 800),
        ("server notice", ServerNoticeCanvas.Movie, ServerNoticeCanvas.Ask, 150),
        ("dungeon finder", FinderCanvas.Movie, FinderCanvas.Ask, 2200),
        ("dungeon room", RoomCanvas.Movie, RoomCanvas.Ask, 1500),
        ("mailbox", MailCanvas.Movie, MailCanvas.Ask, 1600),
        ("mail writing", MailSendCanvas.Movie, MailSendCanvas.Ask, 1350),
        ("trade", TradeCanvas.Movie, TradeCanvas.Ask, 3000),
        ("party search", PartySearchCanvas.Movie, PartySearchCanvas.Ask, 3000),
        ("party register", PartyRegisterCanvas.Movie, PartyRegisterCanvas.Ask, 3000),
        ("system menu", SystemMenuCanvas.Movie, SystemMenuCanvas.Ask, 3000),
        ("player menu", PlayerMenuCanvas.Movie, PlayerMenuCanvas.Ask, 3000),
        ("revival", RevivalCanvas.Movie, RevivalCanvas.Ask, 3000),
        ("revival countdown", AutoReviveCanvas.Movie, AutoReviveCanvas.Ask, 3000),
        ("world map", WorldMapCanvas.Movie, WorldMapCanvas.Ask, 3900),
        ("phone world map", WorldMapCanvas.Movie, PhoneMapCanvas.Ask, 1950),
        ("quest tracker", QuestGuideCanvas.Movie, QuestGuideCanvas.Ask, 600),
        ("party", PartyCanvas.Movie, PartyCanvas.Ask, 500),
        ("minimap", MinimapCanvas.Movie, MinimapCanvas.Ask, 3800),
        ("chat", ChatCanvas.Movie, ChatCanvas.Ask, 1200),
        ("emotes", EmoteCanvas.Movie, EmoteCanvas.AskAlone, 800),
        ("emotes for two", EmoteCanvas.CoupleMovie, EmoteCanvas.AskTwo, 800),
        ("emoticons for the chat", EmoticonCanvas.Movie, EmoticonCanvas.Ask, 600),
        ("symbols for the name", NametagSymbolCanvas.Movie, NametagSymbolCanvas.Ask, 600),
        ("items for the world chat", SuperChatCanvas.Movie, SuperChatCanvas.Ask, 800),
        ("chat tab", ChatTabCanvas.Movie, ChatTabCanvas.Ask, 900),
        ("what is picked up", LootOptionCanvas.Movie, LootOptionCanvas.Ask, 600),
        ("ways for the skill points", SkillPresetCanvas.Movie, SkillPresetCanvas.Ask, 600),
        ("what the pet uses", PetUseCanvas.Movie, PetUseCanvas.Ask, 700),
        ("look at a skill", SkillPreviewCanvas.Movie, SkillPreviewCanvas.Ask, 600),
        ("sets of skills", SkillSetCanvas.Movie, SkillSetCanvas.Ask, 600),
        ("group chat", GroupChatCanvas.Movie, GroupChatCanvas.Ask, 600),
        ("group chat bar", GroupChatBarCanvas.Movie, GroupChatBarCanvas.Ask, 100),
        ("notice buttons", HighlightCanvas.Movie, HighlightCanvas.Ask, 150),
        ("game menu", GameMenuCanvas.Movie, GameMenuCanvas.Ask, 3000),
        ("phone chat", ChatCanvas.Movie, PhoneChatCanvas.Ask, 800),
        ("message box", MessageBoxCanvas.Movie, MessageBoxCanvas.Ask, 5000),
        ("phone chat button", PhoneChatCanvas.ButtonMovie, PhoneChatCanvas.AskButton, 20),
        ("login", LoginCanvas.Movie, LoginCanvas.Ask, 180),
        ("new account", RegisterCanvas.Movie, RegisterCanvas.Ask, 150),
        ("server data", ServerDataCanvas.Movie, ServerDataCanvas.Ask, 150),
        ("new account button", RegisterButtonCanvas.Movie, RegisterButtonCanvas.Ask, 110),
        ("login title", SceneTitleCanvas.Movie, SceneTitleCanvas.Ask, 2500),
        ("banner", BannerCanvas.Movie, BannerCanvas.Ask, 15),
        ("mail note", MailNoteCanvas.Movie, MailNoteCanvas.Ask, 470),
        ("server list", ServerCanvas.Movie, ServerCanvas.Ask, 920),
        ("character list", CharacterListCanvas.Movie, CharacterListCanvas.Ask, 1500),
        ("notice at the character list", LoginNoticeCanvas.Movie, LoginNoticeCanvas.Ask, 2000),
        ("film of the creation", GuideMovieCanvas.Movie, GuideMovieCanvas.Ask, 1100),
        ("job page of the creation", JobChoiceCanvas.Movie, JobChoiceCanvas.Ask, 9000),
        ("look page of the creation", CreateCanvas.Movie, CreateCanvas.Ask, 9000),
        ("server list boxes", ServerCanvas.BoxMovie, ServerCanvas.AskBoxes, 30),
        ("name signs", NameSignArt.Movie, NameSignArt.Ask, 100),
        ("health bars", HpBarArt.Movie, HpBarArt.Ask, 100),
        ("chat balloons", BalloonSignArt.Movie, BalloonSignArt.Ask, 100),
        ("texts over places", LabelSignArt.Movie, LabelSignArt.Ask, 100),
        ("boxes over furniture", BootySignArt.Movie, BootySignArt.Ask, 100),
        ("marks of gathering nodes", MarkSignArt.Movie, MarkSignArt.Ask, 100),
        ("marks of the quest guide", QuestArrowSignArt.Movie, QuestArrowSignArt.Ask, 1300),
        ("animations of the damage numbers", DamageSignArt.Movie, DamageSignArt.Ask, 600),
        ("words of the damage numbers", DamageWordArt.Movie, DamageWordArt.Ask, 60),
        ("a damage font", "uidamagefont_70400001", DamageFontArt.Ask, 80),
        ("profile pictures", ProfileSignArt.Movie, ProfileSignArt.Ask, 100),
        ("emoticons and a quest's mark", EmoticonSignArt.Movie, static p => { EmoticonSignArt.Ask(p); EmoticonSignArt.Of(p, "emoticon_movie_quest_start"); }, 1300),
        ("a card of the finger game", "Emo_rpsgame_rock", EmoticonCardArt.Ask, 2600),
        ("effect balloons", EffectBalloonArt.Movie, EffectBalloonArt.Ask, 100),
        ("shield gauges", ShieldSignArt.Movie, ShieldSignArt.Ask, 100),
        ("stamina hexagon", EpSignArt.Movie, EpSignArt.Ask, 100),
        ("taming gauges", TamingSignArt.Movie, TamingSignArt.Ask, 100),
        ("sale signs", HouseSignArt.Movie, HouseSignArt.Ask, 130),
        ("a guide's name", BirdSignArt.Movie, BirdSignArt.Ask, 40),
        ("pointer", PointerCanvas.Movie, PointerCanvas.Ask, 600),
        ("cut scene", CutSceneCanvas.Movie, CutSceneCanvas.Ask, 600),
        ("a film's pane", CutSceneFilmCanvas.Movie, CutSceneFilmCanvas.Ask, 40),
        ("a film", "ProphecyofFall", CutSceneFilmCanvas.AskFilm, 120),
        ("a field's mask", "BG_mask_shadow", ScreenMaskCanvas.Ask, 1100),
        ("a feeling over an npc", "Emo_angry", EmoteFilmArt.Ask, 600),
        ("tomb gauges", TombSignArt.Movie, TombSignArt.Ask, 380),
    ];

    /// <summary>(The announcement is one line of text: it alone has no pictures.)</summary>
    public override void _Ready()
    {
        var fails = new List<string>();
        try
        {
            var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
            var all = new List<NativePictures>();
            foreach (var art in Arts)
            {
                // the stance gauge is only in the Korean version
                if (assets.Movies.Movie(art.Movie) == null && art.Movie == StanceBarCanvas.Movie) { GD.Print($"native art cost: {art.Name}: not in this version"); continue; }
                if (art.Movie == FieldRewardsCanvas.Movie && !FieldRewardsCanvas.In(assets)) continue;
                if (art.Movie == WantedBoardCanvas.Movie && !WantedBoardCanvas.In(assets)) continue;
                if (art.Movie == RandomCouponCanvas.Movie && assets.Packs.FindByFileName("Resource/Gfx", RandomCouponCanvas.Movie + ".gfx") == null) continue;
                Make(assets, art.Movie, art.Ask);
                Collect();
                var (line, first, again, anything, made) = Make(assets, art.Movie, art.Ask);
                all.Add(made);
                GD.Print($"native art cost: {art.Name}: {line}");
                if (!anything && art.Movie != TopLayerNotifyCanvas.Movie) fails.Add($"{art.Name}: no pictures");
                if (first > art.CapKb) fails.Add($"{art.Name}: {first:0} KB for its pictures, cap {art.CapKb:0}");
                if (again > 0) fails.Add($"{art.Name}: {again} pictures made again for the same ones asked for");
            }
            // what the pictures of every window hold together, their layouts included
            long held = GC.GetTotalMemory(true);
            int count = all.Count;
            all.Clear();
            Collect();
            GD.Print($"native art cost: the pictures of all {count} hold {(held - GC.GetTotalMemory(true)) / 1048576.0:0.0} MB");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"native art cost: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static (string Line, double First, int Again, bool Anything, NativePictures Pics) Make(UiAssets assets, string movie, Action<NativePictures> ask)
    {
        var layouts = new NativeArt(assets);
        var pics = new NativePictures(layouts, movie);
        var read = Time(() => layouts.Find(movie, "no_such_class"));    // the movie's layout and the shared ones
        var first = Time(() => pics.Prepare(ask));
        int flattened = pics.Flattened;
        var again = Time(() => pics.Prepare(ask));
        int remade = pics.Flattened - flattened;
        var made = pics.Made.ToArray();
        if (remade > 0) { ask(pics); GD.Print($"native art cost: {movie}: not laid out ahead: {string.Join(", ", pics.Late.Distinct())}"); }
        return ($"layouts {read.Kb:0} KB {read.Ms:0.0} ms, pictures {first.Kb:0} KB {first.Ms:0.0} ms, again {again.Kb:0} KB and {remade} made again; "
            + $"{made.Length} pictures, {made.Sum(p => p.Picture.Quads.Count)} pieces, {pics.AtlasFiles().Count} atlases", first.Kb, remade, made.Length > 0 || pics.AtlasFiles().Count > 0, pics);
    }

    static void Collect()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
    }

    static (double Kb, double Ms) Time(Action a)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread(), from = Stopwatch.GetTimestamp();
        a();
        return ((GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024.0, Stopwatch.GetElapsedTime(from).TotalMilliseconds);
    }
}

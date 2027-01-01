using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless census (res://tests/native_picture_census.tscn) of everything the native windows (bag, skill book, character, bank, storage cube,
/// shop, black market, world map, quest journal, friends and their question, quest tracker, party frames, target bar, own buffs, item tooltip, npc talk, minimap, main bar, experience bars,
/// chat, group chats and their bar, phone chat, message boxes, options, system lines, announcement, ticker, whisper notes, reward toasts, notice tab, wallet, control presets, key guide)
/// draw from the player's UI packs. A picture that lacks a part closes the native window for the session and the original one opens
/// (<see cref="NativePictures.Broken"/>), so nothing the shipped packs hold may be missing:
/// <list type="bullet">
/// <item>the pictures each window asks for when its art is made have every part, and their atlases are in the packs; every
/// part asked of a symbol is one it has;</item>
/// <item>every frame of every symbol the window names, and of every clip inside those symbols, has every part. A
/// picture cannot hold the turned mask of a slot's cooldown clock (the windows draw its disc themselves) nor a polygon; the only
/// polygons are areas nobody sees, masks (m_mask), whose cutting the windows do themselves, and the chat's strike line (m_strike), drawn by the canvas.
/// The npc talk's rewards have masks too: the window draws parts of those symbols only, and the parts it asks for are whole (above).
/// The main bar has more of both, all in <see cref="BarAreas"/>, and a second clock, the gauge of a slot's charges. The guild window has
/// the clock of a skill that runs and the bar of its donation box (<see cref="GuildAreas"/>).
/// Two boxes of the quest tracker's rows that never show are left out.</item>
/// </list>
/// Data sets: MS2_DATA, or the folders of MS2_CENSUS_DATA (separated by ':'). Quits with 0 when all hold, else 1.
/// </summary>
public partial class NativePictureCensusCheck : Node
{
    readonly List<string> fails = new();

    public override void _Ready()
    {
        try
        {
            string sets = System.Environment.GetEnvironmentVariable("MS2_CENSUS_DATA");
            int set = 0;
            foreach (string dir in string.IsNullOrEmpty(sets) ? new[] { Settings.DataDir } : sets.Split(':'))
                Walk($"set {++set}", new UiAssets(PackSet.Shared(dir)));
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"native picture census: {(fails.Count == 0 ? "ok" : $"FAIL ({fails.Count})\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Walk(string set, UiAssets assets)
    {
        Walk(set, assets, "uiinventorydialog", BagCanvas.Ask, typeof(BagCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SkillCanvas.Movie, SkillCanvas.Ask, typeof(SkillCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CharacterCanvas.Movie, CharacterCanvas.Ask, typeof(CharacterCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, StoreCanvas.BankMovie, StoreCanvas.AskBank, typeof(StoreCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, StoreCanvas.CubeMovie, StoreCanvas.AskCube, typeof(StoreCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ShopCanvas.Movie, ShopCanvas.Ask, typeof(ShopCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, EnchantCanvas.Movie, EnchantCanvas.Ask, typeof(EnchantCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, EnchantCanvas.Movie, EnchantFilm.Ask, typeof(EnchantFilm), typeof(PanelFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, EnchantCanvas.Movie, RemakeCanvas.Ask, typeof(RemakeCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, EnchantCanvas.Movie, RemakeFilm.Ask, typeof(RemakeFilm), typeof(PanelFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, BoardCanvas.MovieOf(BoardKind.LimitBreak), BoardCanvas.AskLimitBreak, typeof(BoardCanvas), typeof(BoardFilm), typeof(PanelFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, BoardCanvas.MovieOf(BoardKind.Transfer), BoardCanvas.AskTransfer, typeof(BoardCanvas), typeof(BoardFilm), typeof(PanelFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, SocketCanvas.MovieName, SocketCanvas.Ask, typeof(SocketCanvas), typeof(SocketFilm), typeof(PanelFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, LapenshardCanvas.MovieName, LapenshardCanvas.Ask, typeof(LapenshardCanvas), typeof(LapenshardFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, BreakCanvas.DismantleMovie, BreakCanvas.AskDismantle, typeof(BreakCanvas), typeof(BreakFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, BreakCanvas.DonationMovie, BreakCanvas.AskDonation, typeof(BreakCanvas), typeof(BreakFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, MergeCanvas.Movie, MergeCanvas.Ask, typeof(MergeCanvas), typeof(MergeFilm), typeof(NativeWindowCanvas));
        Walk(set, assets, SelectBoxCanvas.Movie, SelectBoxCanvas.Ask, typeof(SelectBoxCanvas), typeof(RewardCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, MultiOpenCanvas.Movie, MultiOpenCanvas.Ask, typeof(MultiOpenCanvas), typeof(RewardCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PreviewCanvas.Movie, PreviewCanvas.Ask, typeof(PreviewCanvas), typeof(RewardCanvas), typeof(NativeWindowCanvas));
        for (int machine = 1; machine <= 4; machine++)
            Walk(set, assets, CapsuleCanvas.Movie, p => CapsuleCanvas.Ask(p, machine), typeof(CapsuleCanvas), typeof(OpenBoxCanvas), typeof(OpenBoxArt), typeof(RewardCanvas), typeof(NativeWindowCanvas));
        foreach (string theme in new[] { "default", "luxury01", "jewel01", "stylebox" })
            Walk(set, assets, OpenBoxArt.LulluMovie, p => LulluCanvas.AskLullu(p, theme), typeof(LulluCanvas), typeof(OpenBoxCanvas), typeof(OpenBoxArt), typeof(RewardCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, OpenBoxArt.PetMovie, LulluCanvas.AskPet, typeof(LulluCanvas), typeof(PetCards), typeof(OpenBoxCanvas), typeof(OpenBoxArt), typeof(RewardCanvas), typeof(NativeWindowCanvas));
        foreach (var plan in ScrollPlan.All) Walk(set, assets, plan.Movie, p => ScrollCanvas.Ask(p, plan), typeof(ScrollCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, BlackMarketCanvas.Movie, BlackMarketCanvas.Ask, typeof(BlackMarketCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, QuestCanvas.Movie, QuestCanvas.Ask, typeof(QuestCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, AchieveCanvas.Movie, AchieveCanvas.Ask, typeof(AchieveCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, DailyMissionCanvas.Movie, DailyMissionCanvas.Ask, typeof(DailyMissionCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, AdventureLevelCanvas.Movie, AdventureLevelCanvas.Ask, typeof(AdventureLevelCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CharacterAbilityCanvas.Movie, CharacterAbilityCanvas.Ask, typeof(CharacterAbilityCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, MasteryCanvas.Movie, MasteryCanvas.Ask, typeof(MasteryCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, EmoteCanvas.Movie, EmoteCanvas.AskAlone, typeof(EmoteCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, EmoteCanvas.CoupleMovie, EmoteCanvas.AskTwo, typeof(EmoteCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, EmoticonCanvas.Movie, EmoticonCanvas.Ask, typeof(EmoticonCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, NametagSymbolCanvas.Movie, NametagSymbolCanvas.Ask, typeof(NametagSymbolCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SuperChatCanvas.Movie, SuperChatCanvas.Ask, typeof(SuperChatCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ChatTabCanvas.Movie, ChatTabCanvas.Ask, typeof(ChatTabCanvas), typeof(SliderBubble), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, LootOptionCanvas.Movie, LootOptionCanvas.Ask, typeof(LootOptionCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SkillPresetCanvas.Movie, SkillPresetCanvas.Ask, typeof(SkillPresetCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PetUseCanvas.Movie, PetUseCanvas.Ask, typeof(PetUseCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SkillPreviewCanvas.Movie, SkillPreviewCanvas.Ask, typeof(SkillPreviewCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SkillSetCanvas.Movie, SkillSetCanvas.Ask, typeof(SkillSetCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, MeratMarketCanvas.Movie, MeratMarketCanvas.Ask, typeof(MeratMarketCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, MarketBillCanvas.Movie, MarketBillCanvas.Ask, typeof(MarketBillCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CashShopCanvas.Movie, CashShopCanvas.Ask, typeof(CashShopCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, LevelUpGuideCanvas.Movie, LevelUpGuideCanvas.Ask, typeof(LevelUpGuideCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, LearningQuestCanvas.Movie, LearningQuestCanvas.Ask, typeof(LearningQuestCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, LevelUpPackageCanvas.Movie, LevelUpPackageCanvas.Ask, typeof(LevelUpPackageCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, GameDictionaryCanvas.Movie, GameDictionaryCanvas.Ask, typeof(GameDictionaryCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, FishingBookCanvas.Movie, FishingBookCanvas.Ask, typeof(FishingBookCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PetSystemCanvas.Movie, PetSystemCanvas.Ask, typeof(PetSystemCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ItemLockCanvas.Movie, ItemLockCanvas.Ask, typeof(ItemLockCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ItemTreasureMapCanvas.Movie, ItemTreasureMapCanvas.Ask, typeof(ItemTreasureMapCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, JobChangeCanvas.Movie, JobChangeCanvas.Ask, typeof(JobChangeCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, GambleArt.Movie, GambleCanvas.Ask, typeof(GambleArt), typeof(GambleCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ChangeJobCanvas.Movie, static p => { ChangeJobCanvas.Ask(p); ChangeJobCanvas.EveryJob(p); }, typeof(ChangeJobCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CartoonCanvas.Movie, CartoonCanvas.Ask, typeof(CartoonCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PlayInstrumentCanvas.Movie, PlayInstrumentCanvas.Ask, typeof(PlayInstrumentCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SystemShopCanvas.Movie, SystemShopCanvas.Ask, typeof(SystemShopCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, FloatGameCanvas.Movie, FloatGameCanvas.Ask, typeof(FloatGameCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, ArenaCanvas.Movie, ArenaCanvas.Ask, typeof(ArenaCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, RankDuelCanvas.Movie, RankDuelCanvas.Ask, typeof(RankDuelCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, DuelResultCanvas.Movie, DuelResultCanvas.Ask, typeof(DuelResultCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpRankingCanvas.Movie, PvpRankingCanvas.Ask, typeof(PvpRankingCanvas), typeof(PvpListCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpResultCanvas.Movie, PvpResultCanvas.Ask, typeof(PvpResultCanvas), typeof(PvpListCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpTeamScoreCanvas.Movie, PvpTeamScoreCanvas.Ask, typeof(PvpTeamScoreCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpTeamResultCanvas.Movie, PvpTeamResultCanvas.Ask, typeof(PvpTeamResultCanvas), typeof(PvpListCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpGuildResultCanvas.Movie, PvpGuildResultCanvas.Ask, typeof(PvpGuildResultCanvas), typeof(PvpListCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpGuildTeamCanvas.Movie, PvpGuildTeamCanvas.Ask, typeof(PvpGuildTeamCanvas), typeof(PvpListCanvas), typeof(FlipDigits), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, WorldChampionCanvas.Movie, WorldChampionCanvas.Ask, typeof(WorldChampionCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PvpFlagGaugeCanvas.Movie, PvpFlagGaugeCanvas.Ask, typeof(PvpFlagGaugeCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PrizeMoneyCanvas.Movie, PrizeMoneyCanvas.Ask, typeof(PrizeMoneyCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, SurvivalLobbyCanvas.Movie, SurvivalLobbyCanvas.Ask, typeof(SurvivalLobbyCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, SurvivalResultCanvas.Movie, SurvivalResultCanvas.Ask, typeof(SurvivalResultCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, StormBarCanvas.Movie, StormBarCanvas.Ask, typeof(StormBarCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, KillLogCanvas.Movie, KillLogCanvas.Ask, typeof(KillLogCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        foreach (var look in new[] { WatchCanvas.Party, WatchCanvas.Survival })
            Walk(set, assets, look.Movie, p => WatchCanvas.Ask(p, look), typeof(WatchCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, AttendGiftCanvas.Movie, AttendGiftCanvas.Ask, typeof(AttendGiftCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ClubCanvas.Movie, ClubCanvas.Ask, typeof(ClubCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WeddingCanvas.Movie, WeddingCanvas.Ask, typeof(WeddingCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WeddingHistoryCanvas.Movie, WeddingHistoryCanvas.Ask, typeof(WeddingHistoryCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WeddingHallListCanvas.Movie, WeddingHallListCanvas.Ask, typeof(WeddingHallListCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WeddingBookingCanvas.Movie, WeddingBookingCanvas.Ask, typeof(WeddingBookingCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WeddingInvitationCanvas.Movie, WeddingInvitationCanvas.Ask, typeof(WeddingInvitationCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WeddingGuestCanvas.Movie, WeddingGuestCanvas.Ask, typeof(WeddingGuestCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, AllianceQuestCanvas.Movie, AllianceQuestCanvas.Ask, typeof(AllianceQuestCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, HomeInfoCanvas.Movie, HomeInfoCanvas.Ask, typeof(HomeInfoCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, HomeMenuCanvas.Movie, HomeMenuCanvas.Ask, typeof(HomeMenuCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, HousingPointCanvas.Movie, HousingPointCanvas.Ask, typeof(HousingPointCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ConstructHelpCanvas.Movie, ConstructHelpCanvas.Ask, typeof(ConstructHelpCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CubePaletteCanvas.Movie, CubePaletteCanvas.Ask, typeof(CubePaletteCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CubeBillCanvas.Movie, CubeBillCanvas.Ask, typeof(CubeBillCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, VipCanvas.Movie, VipCanvas.Ask, typeof(VipCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, OfferCanvas.Movie, OfferCanvas.Ask, typeof(OfferCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, VipGoodsShopCanvas.Movie, VipGoodsShopCanvas.Ask, typeof(VipGoodsShopCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, AdPushLimitedCanvas.Movie, AdPushLimitedCanvas.Ask, typeof(AdPushLimitedCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SmartBillCanvas.Movie, SmartBillCanvas.Ask, typeof(SmartBillCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SalonsCanvas.Movie, SalonsCanvas.Ask, typeof(SalonsCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ServiceBillCanvas.Movie, ServiceBillCanvas.Ask, typeof(ServiceBillCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SceneExitCanvas.Movie, SceneExitCanvas.Ask, typeof(SceneExitCanvas), typeof(SceneTitleCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ClosetCanvas.Movie, ClosetCanvas.Ask, typeof(ClosetCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, BeautyCanvas.Movie, BeautyCanvas.Ask, typeof(BeautyCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CommunityCanvas.Movie, CommunityCanvas.Ask, typeof(CommunityCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CommunityQueryCanvas.Movie, CommunityQueryCanvas.Ask, typeof(CommunityQueryCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, GuildCanvas.Movie, GuildCanvas.Ask, typeof(GuildCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, GuildHouseCanvas.Movie, GuildHouseCanvas.Ask, typeof(GuildHouseCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, TokenPocketCanvas.Movie, TokenPocketCanvas.Ask, typeof(TokenPocketCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, KeySettingSelectCanvas.Movie, KeySettingSelectCanvas.Ask, typeof(KeySettingSelectCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, KeyboardGuideCanvas.Movie, KeyboardGuideCanvas.Ask, typeof(KeyboardGuideCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, DungeonLobbyCanvas.Movie, DungeonLobbyCanvas.Ask, typeof(DungeonLobbyCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        foreach (var look in new[] { TimerCanvas.Room, TimerCanvas.Trigger })
            Walk(set, assets, look.Movie, p => TimerCanvas.Ask(p, look), typeof(TimerCanvas), typeof(FlipDigits), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, TimerGaugeCanvas.Movie, TimerGaugeCanvas.Ask, typeof(TimerGaugeCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, ClosingPhotoCanvas.Movie, ClosingPhotoCanvas.Ask, typeof(ClosingPhotoCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, DungeonResultCanvas.Movie, DungeonResultCanvas.Ask, typeof(DungeonResultCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        if (FieldRewardsCanvas.In(assets))
            Walk(set, assets, FieldRewardsCanvas.Movie, FieldRewardsCanvas.Ask, typeof(FieldRewardsCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        if (WantedBoardCanvas.In(assets))
            Walk(set, assets, WantedBoardCanvas.Movie, WantedBoardCanvas.Ask, typeof(WantedBoardCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, DamageCountCanvas.Movie, DamageCountCanvas.Ask, typeof(DamageCountCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, ServerWindowCanvas.Movie, ServerWindowCanvas.Ask, typeof(ServerWindowCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, ServerNoticeCanvas.Movie, ServerNoticeCanvas.Ask, typeof(ServerNoticeCanvas));
        Walk(set, assets, RoomPickCanvas.Setting.Name, RoomPickCanvas.Setting.Ask, typeof(RoomPickCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, RoomPickCanvas.Select.Name, RoomPickCanvas.Select.Ask, typeof(RoomPickCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, BossRewardCanvas.Movie, BossRewardCanvas.Ask, typeof(BossRewardCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, DungeonSearchCanvas.Movie, DungeonSearchCanvas.Ask, typeof(DungeonSearchCanvas), typeof(RewardPanelCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, PopupRewardCanvas.Movie, PopupRewardCanvas.Ask, typeof(PopupRewardCanvas), typeof(RewardPanelCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, FinderCanvas.Movie, FinderCanvas.Ask, typeof(FinderCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, RoomCanvas.Movie, RoomCanvas.Ask, typeof(RoomCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas));
        Walk(set, assets, MailCanvas.Movie, MailCanvas.Ask, typeof(MailCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, MailSendCanvas.Movie, MailSendCanvas.Ask, typeof(MailSendCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, TradeCanvas.Movie, TradeCanvas.Ask, typeof(TradeCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PartySearchCanvas.Movie, PartySearchCanvas.Ask, typeof(PartySearchCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PartyRegisterCanvas.Movie, PartyRegisterCanvas.Ask, typeof(PartyRegisterCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SystemMenuCanvas.Movie, SystemMenuCanvas.Ask, typeof(SystemMenuCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, RevivalCanvas.Movie, RevivalCanvas.Ask, typeof(RevivalCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, PlayerMenuCanvas.Movie, PlayerMenuCanvas.Ask, typeof(PlayerMenuCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, AutoReviveCanvas.Movie, AutoReviveCanvas.Ask, typeof(AutoReviveCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, WorldMapCanvas.Movie, WorldMapCanvas.Ask, typeof(WorldMapCanvas), typeof(MapPainter), typeof(NativeWindowCanvas));
        Walk(set, assets, WorldMapCanvas.Movie, PhoneMapCanvas.Ask, typeof(PhoneMapCanvas), typeof(MapPainter));
        Walk(set, assets, TargetBarCanvas.Movie, TargetBarCanvas.Ask, typeof(TargetBarCanvas));
        Walk(set, assets, KillCountCanvas.Movie, KillCountCanvas.Ask, typeof(KillCountCanvas));
        if (assets.Packs.FindByFileName("Resource/Gfx", RandomCouponCanvas.Movie + ".gfx") != null) Walk(set, assets, RandomCouponCanvas.Movie, RandomCouponCanvas.Ask, typeof(RandomCouponCanvas));
        Walk(set, assets, CastBarCanvas.Movie, CastBarCanvas.Ask, typeof(CastBarCanvas));
        if (assets.Movies.Movie(StanceBarCanvas.Movie) != null) Walk(set, assets, StanceBarCanvas.Movie, StanceBarCanvas.Ask, typeof(StanceBarCanvas));
        Walk(set, assets, SystemTextCanvas.Movie, SystemTextCanvas.Ask, typeof(SystemTextCanvas));
        Walk(set, assets, TopLayerNotifyCanvas.Movie, TopLayerNotifyCanvas.Ask, typeof(TopLayerNotifyCanvas));
        Walk(set, assets, CommunityPopupCanvas.Movie, CommunityPopupCanvas.Ask, typeof(CommunityPopupCanvas));
        Walk(set, assets, ActionTooltipCanvas.Movie, ActionTooltipCanvas.Ask, typeof(ActionTooltipCanvas));
        Walk(set, assets, SmartPushCanvas.Movie, SmartPushCanvas.Ask, typeof(SmartPushCanvas));
        Walk(set, assets, UpperHudCanvas.Movie, UpperHudCanvas.Ask, typeof(UpperHudCanvas));
        Walk(set, assets, WhisperNotifyCanvas.Movie, WhisperNotifyCanvas.Ask, typeof(WhisperNotifyCanvas));
        Walk(set, assets, RewardNotifyCanvas.Movie, RewardNotifyCanvas.Ask, typeof(RewardNotifyCanvas));
        Walk(set, assets, NoticeDialogCanvas.Movie, NoticeDialogCanvas.Ask, typeof(NoticeDialogCanvas));
        Walk(set, assets, PartyCanvas.Movie, PartyCanvas.Ask, typeof(PartyCanvas));
        Walk(set, assets, QuestGuideCanvas.Movie, QuestGuideCanvas.Ask, typeof(QuestGuideCanvas));
        Walk(set, assets, "CommonTooltip", ItemTooltipCanvas.Ask, typeof(ItemTooltipCanvas), typeof(ItemTooltipLayout));
        Walk(set, assets, TalkCanvas.Movie, TalkCanvas.Ask, typeof(TalkCanvas));
        Walk(set, assets, PopupTalkCanvas.Movie, PopupTalkCanvas.Ask, typeof(PopupTalkCanvas));
        Walk(set, assets, SidePopupCanvas.Movie, SidePopupCanvas.Ask, typeof(SidePopupCanvas));
        Walk(set, assets, ChapterBookCanvas.Movie, ChapterBookCanvas.Ask, typeof(ChapterBookCanvas));
        Walk(set, assets, QuestPostCanvas.Movie, QuestPostCanvas.Ask, typeof(QuestPostCanvas));
        Walk(set, assets, GuideCanvas.Movie, GuideCanvas.Ask, typeof(GuideCanvas));
        Walk(set, assets, EventWidgetCanvas.Movie, EventWidgetCanvas.Ask, typeof(EventWidgetCanvas));
        Walk(set, assets, AdPushCanvas.Movie, AdPushCanvas.Ask, typeof(AdPushCanvas));
        Walk(set, assets, GlobalPortalCanvas.Movie, GlobalPortalCanvas.Ask, typeof(GlobalPortalCanvas));
        Walk(set, assets, GamePadMenuCanvas.Movie, GamePadMenuCanvas.Ask, typeof(GamePadMenuCanvas));
        Walk(set, assets, FameNotifyCanvas.Movie, FameNotifyCanvas.Ask, typeof(FameNotifyCanvas));
        Walk(set, assets, ChangeJobEffectCanvas.Movie, ChangeJobEffectCanvas.Ask, typeof(ChangeJobEffectCanvas));
        Walk(set, assets, EventIntroduceCanvas.Movie, EventIntroduceCanvas.Ask, typeof(EventIntroduceCanvas), typeof(CountDigit));
        Walk(set, assets, MassiveEventCanvas.Movie, MassiveEventCanvas.Ask, typeof(MassiveEventCanvas), typeof(CountDigit), typeof(RoundRow));
        Walk(set, assets, MinimapCanvas.Movie, MinimapCanvas.Ask, typeof(MinimapCanvas));
        Walk(set, assets, BuffStripCanvas.Movie, BuffStripCanvas.Ask, typeof(BuffStripCanvas));
        Walk(set, assets, MainInfoCanvas.Movie, MainBarCanvas.AskBar, typeof(MainInfoCanvas), typeof(SlotRow), typeof(MainBarCanvas), typeof(PadCanvas), typeof(BagSlotLook));
        Walk(set, assets, ExpBarCanvas.MovieOf(false), ExpBarCanvas.AskExp, typeof(ExpBarCanvas));
        Walk(set, assets, ExpBarCanvas.MovieOf(true), ExpBarCanvas.AskPrestige, typeof(ExpBarCanvas));
        Walk(set, assets, ChatCanvas.Movie, ChatCanvas.Ask, typeof(ChatCanvas));
        Walk(set, assets, GroupChatCanvas.Movie, GroupChatCanvas.Ask, typeof(GroupChatCanvas));
        Walk(set, assets, GroupChatBarCanvas.Movie, GroupChatBarCanvas.Ask, typeof(GroupChatBarCanvas));
        Walk(set, assets, HighlightCanvas.Movie, HighlightCanvas.Ask, typeof(HighlightCanvas));
        Walk(set, assets, GameMenuCanvas.Movie, GameMenuCanvas.Ask, typeof(GameMenuCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ChatCanvas.Movie, PhoneChatCanvas.Ask, typeof(PhoneChatCanvas));
        Walk(set, assets, MessageBoxCanvas.Movie, MessageBoxCanvas.Ask, typeof(MessageBoxCanvas), typeof(MessageBoxLayout));
        Walk(set, assets, PhoneChatCanvas.ButtonMovie, PhoneChatCanvas.AskButton, typeof(PhoneChatCanvas));
        Walk(set, assets, ScoreGaugeCanvas.Movie, ScoreGaugeCanvas.Ask, typeof(ScoreGaugeCanvas));
        Walk(set, assets, DuelBarCanvas.Movie, DuelBarCanvas.Ask, typeof(DuelBarCanvas));
        Walk(set, assets, ShieldBarCanvas.Movie, ShieldBarCanvas.Ask, typeof(ShieldBarCanvas));
        foreach (string movie in new[] { DamageMeterCanvas.PartyMovie, DamageMeterCanvas.OwnMovie, DamageMeterCanvas.ChaosMovie })
            Walk(set, assets, movie, p => DamageMeterCanvas.Ask(movie, p, true), typeof(DamageMeterCanvas));
        Walk(set, assets, OptionCanvas.Movie, OptionCanvas.Ask, typeof(OptionCanvas), typeof(SliderBubble), typeof(NativeWindowCanvas));
        Walk(set, assets, LoginCanvas.Movie, LoginCanvas.Ask, typeof(LoginCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, RegisterCanvas.Movie, RegisterCanvas.Ask, typeof(RegisterCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ServerDataCanvas.Movie, ServerDataCanvas.Ask, typeof(ServerDataCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, RegisterButtonCanvas.Movie, RegisterButtonCanvas.Ask, typeof(RegisterButtonCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, SceneTitleCanvas.Movie, SceneTitleCanvas.Ask, typeof(SceneTitleCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, BannerCanvas.Movie, BannerCanvas.Ask, typeof(BannerCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, MailNoteCanvas.Movie, MailNoteCanvas.Ask, typeof(MailNoteCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ServerCanvas.Movie, ServerCanvas.Ask, typeof(ServerCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CharacterListCanvas.Movie, CharacterListCanvas.Ask, typeof(CharacterListCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, LoginNoticeCanvas.Movie, LoginNoticeCanvas.Ask, typeof(LoginNoticeCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, GuideMovieCanvas.Movie, GuideMovieCanvas.Ask, typeof(GuideMovieCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, JobChoiceCanvas.Movie, JobChoiceCanvas.Ask, typeof(JobChoiceCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, CreateCanvas.Movie, CreateCanvas.Ask, typeof(CreateCanvas), typeof(PlacedCanvas), typeof(NativeWindowCanvas));
        Walk(set, assets, ServerCanvas.BoxMovie, ServerCanvas.AskBoxes, typeof(ServerCanvas));
        Walk(set, assets, NameSignArt.Movie, NameSignArt.Ask, typeof(NameSignArt));
        Walk(set, assets, HpBarArt.Movie, HpBarArt.Ask, typeof(HpBarArt));
        Walk(set, assets, BalloonSignArt.Movie, BalloonSignArt.Ask, typeof(BalloonSignArt));
        Walk(set, assets, LabelSignArt.Movie, LabelSignArt.Ask, typeof(LabelSignArt));
        Walk(set, assets, BootySignArt.Movie, BootySignArt.Ask, typeof(BootySignArt));
        Walk(set, assets, MarkSignArt.Movie, MarkSignArt.Ask, typeof(MarkSignArt));
        Walk(set, assets, QuestArrowSignArt.Movie, QuestArrowSignArt.Ask, typeof(QuestArrowSignArt));
        Walk(set, assets, DamageSignArt.Movie, DamageSignArt.Ask, typeof(DamageSignArt));
        Walk(set, assets, DamageWordArt.Movie, DamageWordArt.Ask, typeof(DamageWordArt));
        Walk(set, assets, "uidamagefont_70400001", DamageFontArt.Ask, typeof(DamageFontArt));
        Walk(set, assets, ProfileSignArt.Movie, ProfileSignArt.Ask, typeof(ProfileSignArt));
        Walk(set, assets, EmoticonSignArt.Movie, p =>
        {
            EmoticonSignArt.Ask(p);
            foreach (string name in EmoticonSignArt.Names(new NativeArt(assets))) EmoticonSignArt.Of(p, name);
        }, typeof(EmoticonSignArt));
        foreach (int card in new[] { 0, 1, 2 }) Walk(set, assets, MicroGameRpsState.MovieOf(card).GetBaseName(), EmoticonCardArt.Ask, typeof(EmoticonCardArt));
        Walk(set, assets, EffectBalloonArt.Movie, EffectBalloonArt.Ask, typeof(EffectBalloonArt));
        Walk(set, assets, ShieldSignArt.Movie, ShieldSignArt.Ask, typeof(ShieldSignArt));
        Walk(set, assets, EpSignArt.Movie, EpSignArt.Ask, typeof(EpSignArt));
        Walk(set, assets, TamingSignArt.Movie, TamingSignArt.Ask, typeof(TamingSignArt));
        Walk(set, assets, HouseSignArt.Movie, HouseSignArt.Ask, typeof(HouseSignArt));
        Walk(set, assets, BirdSignArt.Movie, BirdSignArt.Ask, typeof(BirdSignArt));
        Walk(set, assets, PointerCanvas.Movie, PointerCanvas.Ask, typeof(PointerCanvas));
        Walk(set, assets, CutSceneCanvas.Movie, CutSceneCanvas.Ask, typeof(CutSceneCanvas));
        Walk(set, assets, CutSceneFilmCanvas.Movie, CutSceneFilmCanvas.Ask, typeof(CutSceneFilmCanvas));
        Walk(set, assets, "ProphecyofFall", CutSceneFilmCanvas.AskFilm, typeof(CutSceneFilmCanvas));
        foreach (string mask in new[] { "BG_mask_shadow", "BG_mask_shadow02" }) Walk(set, assets, mask, ScreenMaskCanvas.Ask, typeof(ScreenMaskCanvas));
        foreach (string feeling in new[] { "angry", "breakdown", "enjoy", "exclamation", "feelbad", "lovely", "panic", "question" })
            Walk(set, assets, "Emo_" + feeling, EmoteFilmArt.Ask, typeof(EmoteFilmArt));
        Walk(set, assets, TombSignArt.Movie, TombSignArt.Ask, typeof(TombSignArt));
    }

    /// <summary>The two white boxes over a row of the quest tracker: the movie keeps them hidden through everything that happens to a row
    /// (tracker_party_look, its case "covers"), and the native tracker does not ask for them.</summary>
    static bool NeverShown(string movie, string what) => movie == QuestGuideCanvas.Movie && what is "colour offset on m_bgBlur" or "colour offset on m_chapterBlur";

    /// <summary>The box the pages of the pet window slide in behind when it opens; the window is drawn at rest, from the first frame.</summary>
    static bool SlidesIn(string movie, string symbol) => movie == PetSystemCanvas.Movie && symbol == "uipetsystemdialog_dialog/m_tabContents";

    /// <summary>The white flash of a lapenshard's success and of a drawn coupon: <see cref="SweepSteps"/> and <see cref="LayerTrack"/> draw what it
    /// adds to its colours; and those of the stance gauge, which its canvas draws with <see cref="ColorMap"/>.</summary>
    static bool Stepped(string movie, string what) => movie == LapenshardCanvas.MovieName && what == "colour offset at depth 13" || movie == RandomCouponCanvas.Movie && what == "colour offset on m_bg"
        || movie == StanceBarCanvas.Movie && what.StartsWith("colour offset ", StringComparison.Ordinal);

    /// <summary>The lights of the boxes and of the machine's emblem, the colour of its rockets, and the words that flash up at the end of a survival
    /// round: <see cref="NoticeFilm"/> and <see cref="LayerTrack"/> draw what they add to their colours. The heart on the couple's gauge too:
    /// its canvas has the material for it.</summary>
    static bool Lit(string movie, string what) => movie is OpenBoxArt.CapsuleMovie or OpenBoxArt.LulluMovie && what.StartsWith("colour offset at depth ", StringComparison.Ordinal)
        || movie == SurvivalResultCanvas.Movie && what is "colour offset on m_survival_level_up_text" or "colour offset on m_messgeText"
        || movie == WeddingCanvas.Movie && what == "colour offset at depth 1";

    /// <summary>The light over a pressed level tile of the dungeon finder: it adds 4 of 255 at an eighth of its strength, half a step
    /// of one colour, so nothing of it can be seen.</summary>
    static bool TooFaint(string movie, string what) => movie == FinderCanvas.Movie && what is ("colour offset at depth 3" or "colour offset at depth 14");

    /// <summary>The light behind "new record" is in the Korean picture library only: the global one has no such name, and the original
    /// shows nothing there either.</summary>
    static bool OnlyKorean(string movie, string what) => movie == DungeonResultCanvas.Movie && what == "no class newrecord_02";

    /// <summary>Parts not every version's movie has: the note about chances in the bill (the newest Korean one only) and the event mark
    /// on a job's tab (the Korean ones only). The canvases draw nothing for them there.</summary>
    static bool NotEverywhere(string movie, string part) => movie == MarketBillCanvas.Movie && part == "UIMarketBillDialog chances"
        || movie == JobChoiceCanvas.Movie && part == "UICharacterCreateSelectDialog_tab_job event";

    /// <summary>The glow of the search window's small buttons brightens for a moment after a press: only the frames its states rest at are
    /// drawn, and those must be whole.</summary>
    static bool BetweenRests(NativePictures pics, string movie, string symbol, int frame, string what) => movie == DungeonSearchCanvas.Movie
        && symbol.StartsWith("UIDungeonSearchSubButton", StringComparison.Ordinal) && what == "colour offset at depth 3"
        && pics.Timeline(symbol).Labels.Keys.All(l => pics.State(symbol, l).End != frame);

    /// <summary>The clock over a plot whose sale waits: <see cref="HouseSignArt"/> cuts its full part itself, where the movie turns a mask.</summary>
    static bool WaitingClock(string movie, string what) => movie == HouseSignArt.Movie && what == "mask";

    /// <summary>Whether the symbol is a slot's cooldown clock or the gauge of its charges, or has one somewhere inside.</summary>
    static bool HoldsClock(NativeArt layouts, string movie, string symbol)
    {
        if (symbol.EndsWith("/m_cooldown", StringComparison.Ordinal) || symbol.EndsWith("/m_recharge/m_gauge", StringComparison.Ordinal)
            || movie == GuildCanvas.Movie && symbol.EndsWith("/m_icon/m_duration", StringComparison.Ordinal)) return true;
        return layouts.Find(movie, symbol) is { } f && f.Scope.Symbol(f.Id)?["timeline"]?["children"] is JsonArray children
            && children.Select(c => (string)c["name"]).Where(n => !string.IsNullOrEmpty(n)).Distinct().Any(n => HoldsClock(layouts, movie, symbol + "/" + n));
    }

    /// <summary>Whether the polygon of the symbol is not one a picture lacks: the area it is hit by, a mask, or the line through a
    /// chat channel's old price, which the canvas draws as a plain bar.</summary>
    static bool OnlyAnArea(NativePictures pics, string movie, string symbol, int frame)
    {
        var areas = movie == MainInfoCanvas.Movie ? BarAreas : movie == GuildCanvas.Movie || movie == GuildHouseCanvas.Movie || movie == TokenPocketCanvas.Movie || movie == KeySettingSelectCanvas.Movie ? GuildAreas : Areas;
        return Array.IndexOf(areas, symbol[(symbol.LastIndexOf('/') + 1)..]) >= 0
            || !pics.Part(symbol, "seen", (name, _) => Array.IndexOf(areas, name) < 0, frame, Transform2D.Identity, nested: frame).Left.Contains("polygon");
    }

    /// <summary>A text colour ("#0000FF") among a window's names; a symbol without a class is "#" and its number.</summary>
    static bool IsColour(string name) => name.Length == 7 && name[0] == '#' && name.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    static readonly string[] Areas = { "hitarea", "m_hitarea", "m_mask", "m_strike" };

    /// <summary>The main bar's: the areas of the HP and the SP half, whose alpha is 0 (the export gives them these names), and the
    /// mount's bars, with a mask for the trailing part and a black ground that the bar itself covers.</summary>
    static readonly string[] BarAreas = { "m_mask", "__id1_", "__id2_", "m_rideeHP", "m_rideeSP", "m_gage", "m_leadmask" };

    /// <summary>The guild window's: the mask of the picture viewer, and the bar of the donation box with its ground and its full part, which
    /// the canvas draws as plain bars.</summary>
    static readonly string[] GuildAreas = { "hitarea", "m_hitarea", "m_mask", "m_imgaeMask", "m_slider", "track", "m_statusBar" };

    readonly HashSet<string> sized = new();

    void Walk(string set, UiAssets assets, string movie, Action<NativePictures> ask, params Type[] naming)
    {
        string at = $"{set} {movie}";
        var art = NativeWindowArt.Finish(NativeWindowArt.Start(assets, movie, ask), assets, movie, ask);
        art.EndReads();
        if (art.Pictures.Broken is { } broken) fails.Add($"{at}: the window does not open: {broken}");
        foreach (string left in art.Pictures.Missing) fails.Add($"{at}: asked for, not whole: {left}");
        // the parts of a balloon's skin are told apart by their depth, and the plain skins have none under the text
        foreach (string part in art.Pictures.Unknown.Where(p => !NotEverywhere(movie, p)).Where(p => movie != BalloonSignArt.Movie || !p.EndsWith(" under") && !p.EndsWith(" between"))) fails.Add($"{at}: asked for, not in the symbol: {part}");

        // a masked picture covers what its mask leaves of it, not the corners beside a turned mask
        foreach (var (symbol, part) in art.Pictures.Masked)
            if (part.Spill > NativePictures.MostSpill) fails.Add($"{at}: {symbol}, the picture at depth {part.Depth} covers {part.Spill:0.00} times what its mask shows");

        foreach (string symbol in art.Pictures.DrawnTwice()) fails.Add($"{at}: {symbol} moves under a mask, and a still picture shows it too");

        // a worker cuts turned and masked pieces by the page's size in the layout
        foreach (var (file, size) in art.Pictures.PageSizes)
            if (sized.Add(file) && assets.Atlas(file)?.GetSize() is { } real && real != size) fails.Add($"{at}: {file} is {real}, the layout says {size}");

        // the names the window's code holds beside the ones it asked for: what is drawn later only (a colour, "#0000FF", a text link, "event:full", or a picture's address, "img://", is no name)
        var symbols = new HashSet<string>(art.Pictures.Made.Select(m => m.Name.Split(' ')[0]));
        foreach (var type in naming)
            foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (f.FieldType == typeof(string) && f.GetValue(null) is string name && name.Length > 2 && !IsColour(name) && !name.StartsWith("event:", StringComparison.Ordinal) && !name.Contains("://", StringComparison.Ordinal) && art.Pictures.Has(name)) symbols.Add(name);

        if (movie is "uiinventorydialog" or CharacterCanvas.Movie or StoreCanvas.BankMovie or StoreCanvas.CubeMovie or ShopCanvas.Movie or EnchantCanvas.Movie or BlackMarketCanvas.Movie or QuestCanvas.Movie or MailCanvas.Movie or GuildCanvas.Movie or TradeCanvas.Movie or PartySearchCanvas.Movie)
            foreach (string name in BagSlotLook.Symbols) if (!art.Pictures.Has(name)) fails.Add($"{at}: no slot picture {name}");

        var layouts = new NativeArt(assets);
        var pics = new NativePictures(layouts, movie);
        var left_ = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int frames = 0, quads = 0, texts = 0;
        var seen = new HashSet<(string, int)>();
        var queue = new Queue<string>(symbols.Where(s => s.Length > 0).OrderBy(s => s, StringComparer.Ordinal));
        // a film is asked for as a whole: its parts have no names
        if (naming.Contains(typeof(CutSceneFilmCanvas))) queue.Enqueue(NativeArt.Stage);
        pics.Prepare(p =>
        {
            while (queue.TryDequeue(out string symbol))
            {
                if (layouts.Find(movie, symbol) is not { } found || !seen.Add((found.Scope.MovieKey, found.Id))) continue;
                for (int f = Math.Max(1, p.Timeline(symbol).Frames) - 1; f >= 0; f--)
                {
                    var pic = p.Get(symbol, f, Transform2D.Identity, f);
                    frames++; quads += pic.Quads.Count; texts += pic.Texts.Count;
                    foreach (string what in pic.Left)
                        if (!NeverShown(movie, what) && !Stepped(movie, what) && !Lit(movie, what) && !TooFaint(movie, what) && !OnlyKorean(movie, what) && !WaitingClock(movie, what) && !BetweenRests(p, movie, symbol, f, what) && (what == "polygon" ? !OnlyAnArea(p, movie, symbol, f) : what != "mask" || !(movie == TalkCanvas.Movie || SlidesIn(movie, symbol) || HoldsClock(layouts, movie, symbol))))
                            left_.TryAdd($"{symbol}: {what}", $"frame {f}, children {string.Join(" ", (found.Scope.Symbol(found.Id)?["timeline"]?["children"] as JsonArray)?.Select(c => (string)c["name"] ?? "-").Distinct() ?? [])}");
                }
                if (found.Scope.Symbol(found.Id)?["timeline"]?["children"] is JsonArray children)
                    foreach (var c in children)
                        if ((string)c["name"] is { Length: > 0 } child and not "m_mask") queue.Enqueue(symbol + "/" + child);
            }
        });
        foreach (var (what, where) in left_) fails.Add($"{at}: {what} ({where})");
        foreach (string file in pics.AtlasFiles().Concat(art.Pictures.AtlasFiles()).Distinct())
            if (assets.Packs.FindByFileName("Resource/Gfx", file) == null) fails.Add($"{at}: no atlas {file}");
        // a window of placed parts has the light over its title bar when the movie has it, and only then
        const string Light = "export_dialog_efc";
        // (a movie may hold a copy of it without a name: as long and as large)
        static string Shape(JsonNode symbol) => symbol == null ? null : symbol["timeline"]?["frames"] + " " + symbol["bounds"]?.ToJsonString();
        string light = layouts.Find("component_v1", Light) is { } common ? Shape(common.Scope.Symbol(common.Id)) : null;
        JsonNode LightOf(string s) => layouts.Find(movie, s) is { } f && f.Scope.Symbol(f.Id)?["timeline"]?["children"] is JsonArray c
            ? c.FirstOrDefault(one => (string)one["class"] == Light || light != null && (int?)one["id"] is { } id && Shape(f.Scope.Symbol(id)) == light) : null;
        // the window itself, not a base that it shares with others
        foreach (var type in naming.Where(t => t.IsSubclassOf(typeof(PlacedCanvas)) && !naming.Any(o => o.IsSubclassOf(t))))
        {
            // (the beauty shop's bar stands on a panel that comes and goes: its canvas draws the light there itself)
            bool has = type == typeof(BeautyCanvas) || type.GetProperty("HasLight", BindingFlags.Instance | BindingFlags.NonPublic)?.DeclaringType == typeof(PlacedCanvas);
            string lit = symbols.FirstOrDefault(s => s.Length > 0 && LightOf(s) != null);
            if (has != (lit != null))
                fails.Add($"{at}: the light of the title bar {(has ? "is not in the movie" : $"is left out of {lit}")}");
            // one that says nothing of its height has it where most have it
            else if (has && type.GetProperty("LightY", BindingFlags.Instance | BindingFlags.NonPublic)?.DeclaringType == typeof(PlacedCanvas)
                && NativeArt.Matrix(LightOf(lit)["matrix"]).Origin is var at_ && at_.DistanceTo(PlacedCanvas.LightAt) > 2)
                fails.Add($"{at}: the light of the title bar of {lit} stands at {at_}, not at {PlacedCanvas.LightAt}");
        }
        if (seen.Count == 0 || quads + texts == 0) fails.Add($"{at}: nothing walked");
        GD.Print($"native picture census: {at}: {symbols.Count} names, {seen.Count} symbols, {frames} frames, {quads} pieces, {texts} texts, {left_.Count} not whole");
    }
}

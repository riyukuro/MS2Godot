using System.Text.RegularExpressions;
using Ms2.Audio;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;
using ServerDataWindow = Ms2.Ui.Launch.ServerDataWindow;

namespace Ms2.Ui.Tests;

/// <summary>Every window drawn by the engine names the sound of its parts: a part without one has to be in the list here.</summary>
public class NativeWindowSoundTests
{
    /// <summary>The windows of the reward boxes share their parts; a slot of theirs only shows, a tile to pick clicks.</summary>
    static readonly string[] RewardBox = { "None", "Body", "Bar", "Slot", "Figure", "Track" };

    /// <summary>The parts that make no sound of their own in the movies' windows either (compared in the windows' own tests).</summary>
    static readonly Dictionary<string, string[]> Silent = new()
    {
        [nameof(BossRewardWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Slot" },
        [nameof(FieldRewardsWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Track", "Slot", "Info" },
        [nameof(WantedBoardWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Item" },
        [nameof(DamageCountWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(ServerWindow)] = new[] { "None", "Body", "Bar", "Item", "Cut", "Line" },
        [nameof(ServerDataWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(DungeonSearchWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Slot" },
        [nameof(RoomPickWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Track" },
        [nameof(PopupRewardWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Slot" },
        [nameof(FinderWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Slot" },
        [nameof(RoomWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Cooldown", "Summary", "Marks",
            "Reward1", "Reward2", "Label", "Preview", "Season" },
        [nameof(BagWindow)] = new[] { "None", "Body", "DragBar", "Slot", "Track", "CandidateTrack", "Count", "Search" },
        [nameof(ClosingPhotoBoard)] = new[] { "None", "Body", "Bar", "Close", "Up", "Down", "Thumb", "Track" },
        [nameof(DungeonResultBoard)] = new[] { "None", "Body", "Bar", "Mark", "Item" },
        [nameof(CharacterWindow)] = new[] { "None", "Body", "DragBar", "Wedding", "Slot", "Avatar", "TitleTrack", "StatTrack",
            "StatPoint", "PointsLeft", "StatLine", "ItemLevel", "Attack", "Defense", "Job", "Level", "Trophies" },
        [nameof(CommunityWindow)] = new[] { "None", "Panel", "Bar", "ScrollTrack" },
        [nameof(CommunityQueryWindow)] = new[] { "None", "Bar", "Name", "Memo" },
        [nameof(ChatWindow)] = new[] { "None", "Panel", "Bar", "Log", "ScrollThumb", "ScrollTrack", "Resize", "Input", "Preview" },
        [nameof(GroupChatWindow)] = new[] { "None", "Panel", "Bar", "Log", "ScrollThumb", "ScrollTrack", "MemberThumb", "MemberTrack",
            "Resize", "Input", "Member", "Preview" },
        [nameof(GroupChatBar)] = new[] { "None", "Ground", "Grip" },
        [nameof(HighlightBar)] = new[] { "None" },
        [nameof(PhoneChat)] = new[] { "None", "Panel", "Log", "Field", "List", "Line" },
        [nameof(StoreWindow)] = new[] { "None", "Body", "DragBar", "Slot", "Track", "CandidateTrack", "Count", "Search" },
        [nameof(ShopWindow)] = new[] { "None", "Body", "DragBar", "Track", "Search", "Truck", "Coins", "Figure" },
        [nameof(MeratMarketWindow)] = new[] { "None", "Body", "Bar", "Track", "Search", "Turn", "Needs", "Ground", "Seek" },
        [nameof(MarketBillWindow)] = new[] { "None", "Body", "Bar", "Track", "Row", "Name", "Message", "Chances" },
        [nameof(CashShopWindow)] = new[] { "None", "Body", "Bar", "Track", "Product", "Line", "Slot" },
        [nameof(BlackMarketWindow)] = new[] { "None", "Body", "Panel", "DragBar", "Row", "Slot", "SaleSlot", "Field", "MeratInfo", "ListTrack" },
        [nameof(QuestWindow)] = new[] { "None", "Panel", "Body", "DragBar", "ListTrack", "DetailTrack", "Detail", "Search", "Goal", "Reward", "Link" },
        [nameof(SkillWindow)] = new[] { "None", "Panel", "DragBar", "Point" },
        [nameof(TokenPocketWindow)] = new[] { "None", "Panel", "Bar", "Row" },
        [nameof(KeySettingSelectWindow)] = new[] { "None", "Panel", "Bar", "Column" },
        [nameof(GuildHouseWindow)] = new[] { "None", "Panel", "Bar", "Picture", "ScrollTrack" },
        [nameof(GuildWindow)] = new[] { "None", "Body", "DragBar", "Gauge", "Counts", "HousePicture", "Slot", "ScrollTrack", "Popup", "PopupBar", "Field", "PopupTrack", "MenuTrack" },
        [nameof(MailWindow)] = new[] { "None", "Body", "DragBar", "Paper", "TextTrack", "Slot", "Link" },
        [nameof(MailSendWindow)] = new[] { "None", "Body", "DragBar", "Receiver", "Title", "Content", "TextTrack" },
        [nameof(OptionWindow)] = new[] { "None", "Body", "DragBar", "Name", "Filter", "Search", "BarTrack", "Menu", "MenuTrack" },
        [nameof(TradeWindow)] = new[] { "None", "Body", "DragBar", "Slot", "Meso" },
        [nameof(PartySearchWindow)] = new[] { "None", "Body", "DragBar", "Search", "Row", "Leader" },
        [nameof(SystemMenuWindow)] = new[] { "None", "Body" },
        [nameof(RevivalWindow)] = new[] { "None", "Body" },
        [nameof(GameMenuWindow)] = new[] { "None", "List", "Portrait" },
        [nameof(PlayerMenuWindow)] = new[] { "None", "Body" },
        [nameof(AutoReviveBar)] = new[] { "None" },
        [nameof(PartyRegisterWindow)] = new[] { "None", "Body", "DragBar", "Title" },
        [nameof(TalkWindow)] = new[] { "None", "Panel", "Item", "ScrollTrack" },
        [nameof(PopupTalkWindow)] = new[] { "None", "Panel" },
        [nameof(QuestPostWindow)] = new[] { "None", "Panel", "Bar", "ScrollTrack" },
        [nameof(MessageBoxWindow)] = new[] { "None", "Panel", "Slot", "Needed", "ScrollTrack", "Input" },
        [nameof(EnchantWindow)] = new[] { "None", "Body", "Item", "Catalyst", "ItemTrack", "CatalystTrack", "BagInfo", "StackInfo", "Chosen",
            "Outcome", "Equip", "Ingredient" },
        [nameof(RemakeWindow)] = new[] { "None", "Body", "Item", "ItemTrack", "Chosen", "Outcome", "Ingredient", "Option", "Kept" },
        [nameof(BoardWindow)] = new[] { "None", "Body", "Item", "ItemTrack", "Chosen", "Result", "Line" },
        [nameof(SocketWindow)] = new[] { "None", "Body", "Bar", "Item", "Second", "ItemTrack", "SecondTrack", "Chosen", "Other", "Equip",
            "Line", "Hole" },
        [nameof(LapenshardWindow)] = new[] { "None", "Body", "Bar", "Item", "Second", "ItemTrack", "SecondTrack", "Worn", "Source", "Next", "Line", "Result" },
        [nameof(BreakWindow)] = new[] { "None", "Body", "DragBar", "Info", "Item", "Result", "Preview", "BarTrack" },
        [nameof(AchieveWindow)] = new[] { "None", "Body", "Bar", "Track", "Search", "Reward", "Color" },
        [nameof(KeyboardGuideWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(DailyMissionWindow)] = new[] { "None", "Body", "Bar", "Track", "Mission", "Item", "PathItem", "Points", "Exp", "Info" },
        [nameof(MasteryWindow)] = new[] { "None", "Body", "Bar", "Track", "Goal", "PathItem", "Need", "Result", "Thing" },
        [nameof(CharacterAbilityWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track", "Trait", "Kind", "Info" },
        [nameof(LevelUpPackageWindow)] = new[] { "None", "Body", "Bar", "Track", "PathItem", "Item" },
        [nameof(LevelUpGuideWindow)] = new[] { "None", "Body", "Bar", "Track", "PathItem", "BoxItem", "Box", "BoxBar", "BoxGoal" },
        [nameof(FishingBookWindow)] = new[] { "None", "Body", "Bar", "Track", "Gauge" },
        [nameof(GameDictionaryWindow)] = new[] { "None", "Body", "Bar", "Track", "Search" },
        [nameof(LearningQuestWindow)] = new[] { "None", "Body", "Bar", "Track", "Accept", "Complete" },
        [nameof(AdventureLevelWindow)] = new[] { "None", "Body", "Bar", "Track", "PathItem", "Item", "Ability", "Goal" },
        [nameof(CharacterListWindow)] = new[] { "None", "Body", "Bar", "Track" },
        [nameof(LoginNoticeWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track" },
        [nameof(GuideMovieWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track" },
        [nameof(JobChoiceWindow)] = new[] { "None", "Body", "Bar", "Close", "Up", "Down", "Thumb", "Track" },
        [nameof(CreateWindow)] = new[] { "None", "Body", "Bar", "Close", "Up", "Down", "Thumb", "Track" },
        [nameof(MergeWindow)] = new[] { "None", "Body", "Item", "Crystal", "Picked", "Need", "Info", "BarTrack" },
        [nameof(EmoteWindow)] = new[] { "None", "Body", "Bar", "Track", "Search" },
        [nameof(EmoticonWindow)] = new[] { "None", "Body", "Bar", "Track" },
        [nameof(NametagSymbolWindow)] = new[] { "None", "Body", "Bar", "Track", "Info" },
        [nameof(SuperChatWindow)] = new[] { "None", "Body", "Bar", "Track" },
        [nameof(ChatTabWindow)] = new[] { "None", "Body", "Bar", "Track", "Name" },
        [nameof(LootOptionWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(SkillPresetWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(PetUseWindow)] = new[] { "None", "Body", "Bar", "Slot" },
        [nameof(SkillPreviewWindow)] = new[] { "None", "Body", "Bar", "Figure" },
        [nameof(SkillSetWindow)] = new[] { "None", "Body", "Bar", "Track", "Key" },
        [nameof(ScrollWindow)] = new[] { "None", "Body", "Bar", "Slot", "Count", "Values" },
        [nameof(SelectBoxWindow)] = RewardBox,
        [nameof(MultiOpenWindow)] = RewardBox,
        [nameof(PreviewWindow)] = RewardBox,
        [nameof(OpenBoxWindow)] = RewardBox,
        [nameof(LoginWindow)] = new[] { "None", "Body", "Bar", "Id", "Password", "Help" },
        [nameof(SceneTitleWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(BannerWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(MailNoteWindow)] = new[] { "None", "Body", "Bar", "Ground", "Item" },
        [nameof(WorldMapWindow)] = new[] { "None", "Body", "Panel", "DragBar", "Map", "ListTrack", "Search", "Tickets", "Locate", "Attack", "MissionPanel", "RewardSlot" },
        [nameof(PetSystemWindow)] = new[] { "None", "Body", "Bar", "Track", "Pet", "TalentIcon", "Slot", "Cell", "Card", "Food", "Put", "Target", "Result" },
        [nameof(ItemTreasureMapWindow)] = new[] { "None", "Body", "Bar", "Track", "Shown", "Item" },
        [nameof(GambleWindow)] = new[] { "None", "Body", "Bar", "Item" },
        [nameof(ChangeJobWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(CartoonWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(JobChangeWindow)] = new[] { "None", "Body", "Bar", "Skill" },
        [nameof(ItemLockWindow)] = new[] { "None", "Body", "Bar", "Slot" },
        [nameof(SystemShopWindow)] = new[] { "None", "Body", "Bar", "Icon", "Bait" },
        [nameof(ArenaWindow)] = new[] { "None", "Body", "Bar", "Reward" },
        [nameof(RankDuelWindow)] = new[] { "None", "Body", "Bar", "ObserveInfo", "GradeInfo" },
        [nameof(DuelResultWindow)] = new[] { "None", "Body" },
        [nameof(PvpRankingWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(PvpResultWindow)] = new[] { "None", "Body", "Track" },
        [nameof(PvpTeamScoreWindow)] = new[] { "None", "Body" },
        [nameof(PvpTeamResultWindow)] = new[] { "None", "Body", "Track", "Item" },
        [nameof(PvpGuildResultWindow)] = new[] { "None", "Body" },
        [nameof(PvpGuildTeamWindow)] = new[] { "None", "Body", "Name" },
        [nameof(WorldChampionWindow)] = new[] { "None", "Body", "Bar", "Item" },
        [nameof(WatchWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(SurvivalLobbyWindow)] = new[] { "None", "Body", "Bar", "GradeInfo", "Reward" },
        [nameof(SurvivalResultWindow)] = new[] { "None", "Body", "Bar", "Bonus", "Item" },
        [nameof(PlayInstrumentWindow)] = new[] { "None", "Body", "Bar", "Slot", "White", "Black", "Help", "Lower", "Upper" },
        [nameof(AttendGiftWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(ClubWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(WeddingWindow)] = new[] { "None", "Body", "Bar", "Track", "Note", "Gift", "Exp", "Skill" },
        [nameof(WeddingHistoryWindow)] = new[] { "None", "Body", "Bar", "Track" },
        [nameof(WeddingHallListWindow)] = new[] { "None", "Body", "Bar", "Track" },
        [nameof(WeddingBookingWindow)] = new[] { "None", "Body", "Bar", "Track", "Gift", "Info" },
        [nameof(WeddingInvitationWindow)] = new[] { "None", "Body", "Bar", "Track" },
        [nameof(WeddingGuestWindow)] = new[] { "None", "Body", "Bar", "Track", "Name" },
        [nameof(AllianceQuestWindow)] = new[] { "None", "Body", "Bar", "Track", "Item", "Officer" },
        [nameof(HomeInfoWindow)] = new[] { "None", "Body", "Bar", "Track", "Close" },
        [nameof(HomeMenuWindow)] = new[] { "None", "Body" },
        [nameof(HousingPointWindow)] = new[] { "None", "Body", "Bar", "Close", "Up", "Down", "Thumb", "Track", "Help", "Gift" },
        [nameof(ConstructHelpWindow)] = new[] { "None", "Body", "Bar", "Close", "Up", "Down", "Thumb", "Track" },
        [nameof(CubeBillWindow)] = new[] { "None", "Body", "Bar", "Up", "Down", "Thumb", "Track" },
        [nameof(CubePaletteWindow)] = new[] { "None", "Body", "Bar", "Track", "Close", "Search", "Picture" },
        [nameof(VipWindow)] = new[] { "None", "Body", "Bar", "Track", "Effect" },
        [nameof(OfferWindow)] = new[] { "None", "Body", "Bar", "Item" },
        [nameof(AdPushLimitedWindow)] = new[] { "None", "Body", "Bar", "Goods" },
        [nameof(VipGoodsShopWindow)] = new[] { "None", "Body", "Bar", "Track", "Effect", "Item" },
        [nameof(SmartBillWindow)] = new[] { "None", "Body", "Bar", "Item" },
        [nameof(SalonsWindow)] = new[] { "None", "Body" },
        [nameof(ServiceBillWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(SceneExitWindow)] = new[] { "None", "Body", "Bar" },
        [nameof(ClosetWindow)] = new[] { "None", "Body", "Bar", "Item", "Help" },
        [nameof(BeautyWindow)] = new[] { "None", "Body", "Bar", "Fee", "ChoiceBar", "Table", "Red", "Green", "Blue", "Find" },
    };

    /// <summary>The windows for fingers are apart: there a press may begin a swipe, so the tap clicks (<see cref="Phone.PhoneWindow.Click"/>).
    /// So is a stand-in inside a host, which shows nothing.</summary>
    internal static IEnumerable<Type> Windows() =>
        typeof(INativeWindow).Assembly.GetTypes().Where(t => typeof(INativeWindow).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }
            && t.Namespace != typeof(Phone.PhoneWindow).Namespace && !typeof(Phone.PhoneWindow).IsAssignableFrom(t) && !t.IsNested);

    /// <summary>A window made for its data needs none of it to name its sounds.</summary>
    internal static PressSounds SoundsOf(Type type) => ((INativeWindow)(type.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(type)
        : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type))).Sounds;

    [Test]
    public void EveryPartOfANativeWindowHasASoundOrAReason([ValueSource(nameof(Windows))] Type type)
    {
        var sounds = SoundsOf(type);
        Assert.That(sounds, Is.Not.Null);
        Assert.That(sounds.Silent.Keys, Is.EquivalentTo(Silent.GetValueOrDefault(type.Name, Array.Empty<string>())),
            "a part a player can press is silent: give it its sound, or list it here when the movie's is silent too");
        Assert.That(sounds.Silent.Values, Has.All.Not.Empty);
    }

    /// <summary>The engine's own controls that take the mouse without a sound: what they do has none in the movies either.</summary>
    static readonly Dictionary<string, string> SilentControls = new()
    {
        ["NScrollBar.cs"] = "the wheel, a press on the track and the thumb's drag; its arrows and its thumb are NButtons",
        ["NScrollingList.cs"] = "the wheel and the keys; its rows are NButtons",
        ["NWindow.cs"] = "the title bar's drag; its close button is an NButton",
    };

    /// <summary>A control that takes the mouse itself asks for its sound (NButton.Sound, which check boxes and list rows inherit),
    /// and none is switched off, unless it is in the list with its reason.</summary>
    [Test]
    public void EveryNativeControlHasASoundOrAReason()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "game", "ui", "native"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "the game's source");
        var takes = new List<string>(); var silent = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(dir.FullName, "game", "ui", "native")))
        {
            string name = Path.GetFileName(f);
            if (!name.EndsWith(".cs") && !name.EndsWith(".tscn")) continue;
            string text = File.ReadAllText(f);
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(text, @"\bSound = (""""|null)"), Is.False, name + " switches a control's sound off");
            if (!text.Contains("void _GuiInput(") && !text.Contains(".GuiInput +=")) continue;
            takes.Add(name);
            if (!text.Contains("UiSound.Play(")) silent.Add(name);
        }
        Assert.That(takes, Does.Contain("NButton.cs").And.Contain("NMenuButton.cs"));
        Assert.That(silent, Is.EquivalentTo(SilentControls.Keys), "a control a player can press asks for no sound");
    }

    enum Part { None, Tab, Text, Own }

    [Test]
    public void APartClicksUnlessItIsNamedSilent()
    {
        var s = PressSounds.Of((Part.None, "no part"), (Part.Text, "a text")).With("own", Part.Own);
        Assert.That(Enum.GetValues<Part>().Select(p => s[(int)p]), Is.EqualTo(new[] { null, UiSound.ButtonClick, null, "own" }));
        Assert.That(UiSound.ButtonClick, Is.EqualTo("button_click"));
    }
}

/// <summary>
/// Our own windows and pages, which the original does not have (the setup's forms, the server select page with its questions, the
/// registration, the banners, the settings' copy): their buttons click as the original's do. A new control, page or window without its
/// sound fails here.
/// </summary>
public class OwnWindowSoundTests
{
    static DirectoryInfo Game()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "game", "ui", "native"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "the game's source");
        return new DirectoryInfo(Path.Combine(dir.FullName, "game"));
    }

    /// <summary>The source a player's build has; the checks and the debug tools are not in it.</summary>
    static IEnumerable<(string Name, string Text)> Sources(string pattern)
    {
        var game = Game();
        foreach (var top in game.GetDirectories().Where(d => d.Name is not ("tests" or "devtools" or "bin" or "obj" or "addons") && !d.Name.StartsWith('.')))
            foreach (var f in top.EnumerateFiles(pattern, SearchOption.AllDirectories))
                yield return (Path.GetRelativePath(game.FullName, f.FullName).Replace('\\', '/'), File.ReadAllText(f.FullName));
    }

    const string Pressed = "Button|OptionButton|CheckBox|CheckButton|LinkButton|TextureButton|MenuButton|ColorPickerButton|ConfirmationDialog|AcceptDialog";
    /// <summary>What ButtonClicks has no sound for yet: a page that takes one gives it one there first.</summary>
    const string Unknown = "TabContainer|TabBar|ItemList|HSlider|VSlider|SpinBox|PopupMenu|ColorPicker";

    /// <summary>The plain controls without a sound, as "type at its place".</summary>
    internal static List<string> SilentControls(string text)
    {
        var silent = new List<string>();
        bool Own(string type) => Regex.IsMatch(text, $@"\b(class|record|struct) {type}\b");
        foreach (Match m in Regex.Matches(text, $@"\bnew (?:Godot\.)?({Pressed})\b(?=\s*[({{])"))
            if (!Own(m.Groups[1].Value) && !Regex.IsMatch(text[End(text, m.Index + m.Length)..], @"^\s*\.Clicks(OnTap)?\(\)")) silent.Add($"{m.Groups[1].Value} at {m.Index}");
        foreach (Match m in Regex.Matches(text, $@"\bnew (?:Godot\.)?({Unknown})\b\s*[({{]|\b({Pressed}|{Unknown}) \w+ = new\s*[({{]"))
            if ((m.Groups[1].Success ? m.Groups[1] : m.Groups[2]).Value is var type && !Own(type)) silent.Add($"{type} at {m.Index}");
        return silent;
    }

    /// <summary>Behind the arguments and the initializer that begin at <paramref name="at"/>.</summary>
    static int End(string s, int at)
    {
        for (int depth = 0; at < s.Length; at++)
        {
            if (s[at] is '(' or '{') depth++;
            else if (s[at] is ')' or '}' && --depth == 0)
            {
                int next = at + 1;
                while (next < s.Length && char.IsWhiteSpace(s[next])) next++;
                if (s[at] == '}' || next >= s.Length || s[next] != '{') return at + 1;
            }
        }
        return s.Length;
    }

    [Test]
    public void EveryPlainControlOfOurPagesClicks()
    {
        var silent = new List<string>(); int pages = 0;
        foreach (var (name, text) in Sources("*.cs"))
        {
            silent.AddRange(SilentControls(text).Select(s => $"{name}: {s}"));
            if (text.Contains(".Clicks()") || text.Contains(".ClicksOnTap()")) pages++;
        }
        foreach (var (name, text) in Sources("*.tscn"))
            silent.AddRange(Regex.Matches(text, $"type=\"({Pressed}|{Unknown})\"").Select(m => $"{name}: {m.Groups[1].Value}"));
        Assert.That(silent, Is.Empty, "a plain control of ours makes no sound: end its construction with .Clicks() (ButtonClicks)");
        Assert.That(pages, Is.GreaterThanOrEqualTo(8));
    }

    [TestCase("var b = new Button { Text = \"a\" };", 1)]
    [TestCase("var b = new Button { Text = F(1), Size = new Vector2(1, 2) }.Clicks();", 0)]
    [TestCase("Add(new Button());", 1)]
    [TestCase("Add(new Button() { Text = \"a\" }.ClicksOnTap());", 0)]
    [TestCase("Button b = new();", 1)]
    [TestCase("var s = new HSlider { };", 1)]
    [TestCase("class Button { } var b = new Button();", 0)]
    public void AControlWithoutItsSoundIsFound(string text, int silent) => Assert.That(SilentControls(text), Has.Count.EqualTo(silent));

    /// <summary>The places of ours outside the native controls that take the mouse themselves, and what sounds there.</summary>
    static readonly Dictionary<string, string> TakesTheMouse = new()
    {
        ["ui/ButtonClicks.cs"] = "a game pad's A on a plain button: clicks",
        ["ui/QuickSetup.cs"] = "the steps of a choice: clicks",
        ["ui/launch/PhoneFilesPage.cs"] = "a row with a mark: clicks",
        ["ui/launch/ServerPlainPage.cs"] = "the double click on a row, whose button clicks",
        ["ui/launch/ServerDesktopPage.cs"] = "ServerWindow",
        ["ui/launch/ServerPhonePage.cs"] = "ServerPhoneWindow",
        ["ui/launch/ServerDataPage.cs"] = "ServerDataWindow and ServerDataPhoneWindow",
        ["ui/launch/RegisterPage.cs"] = "RegisterWindow",
        ["ui/launch/RegisterPhonePage.cs"] = "RegisterPhoneWindow",
        ["ui/launch/RegisterEntry.cs"] = "RegisterButton and RegisterPhoneButton",
        ["ui/HudScene.DungeonReviveCounter.cs"] = "the original's counter, which is only dragged: silent",
        ["ui/HudScene.CutSceneVideo.cs"] = "hands the mouse to the movie, which has its own sounds",
    };

    [Test]
    public void EveryPlaceOfOursThatTakesTheMouseIsKnown() =>
        Assert.That(Sources("*.cs").Where(f => !f.Name.StartsWith("ui/native/") && (f.Text.Contains("void _GuiInput(") || f.Text.Contains(".GuiInput +="))).Select(f => f.Name),
            Is.EquivalentTo(TakesTheMouse.Keys), "a page of ours takes the mouse: give its buttons their sound and list it here");

    /// <summary>The windows of ours that are no native windows of the original's take the mouse from their page. Each is pressed part by part in
    /// its own tests (ServerBrowserTests, RegisterWindowTests, ServerDataWindowTests).</summary>
    [Test]
    public void EveryWindowOfOursIsPressedInATest()
    {
        var own = typeof(Launch.ServerWindow).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace == typeof(Launch.ServerWindow).Namespace
            && t.GetMethods().Any(m => m.Name == "MouseDown"));
        Assert.That(own.Select(t => t.Name), Is.EquivalentTo(new[] { nameof(Launch.ServerWindow), nameof(Launch.ServerPhoneWindow), nameof(Launch.RegisterWindow),
            nameof(Launch.RegisterPhoneWindow), nameof(Launch.RegisterButton), nameof(Launch.RegisterPhoneButton),
            nameof(Launch.ServerDataWindow), nameof(Launch.ServerDataPhoneWindow) }));
    }
}

/// <summary>Every sound the parts of the engine's windows ask for is there to be heard: a systemsound.xml row whose event has a wave,
/// for each gender, on each data set.</summary>
[DataFixture]
public class NativeWindowSoundRowTests
{
    [Test, GameData]
    public void EveryPressSoundOfANativeWindowPlays()
    {
        var d = DataSets.Dir();
        var soundDir = Path.Combine(d, "Sound");
        if (!File.Exists(Path.Combine(soundDir, "MS2Sound.fev"))) Assert.Ignore("no sound bank in the data set");
        var packs = TestData.Packs(d);
        var bank = new SoundLibrary(soundDir, DataSets.VoiceLanguage(soundDir));
        var table = SystemSoundTable.Parse(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/systemsound.xml")));
        var names = new[] { Ms2.Ui.Hud.GambleFilm.Sound }.Concat(NativeWindowSoundTests.Windows().Select(NativeWindowSoundTests.SoundsOf)
            .Where(s => s != null).SelectMany(s => s.Names)).Distinct().ToList();
        Assert.That(names, Does.Contain(UiSound.ButtonClick));
        var missing = from n in names from gender in new[] { 0, 1 }
                      let path = table.Resolve(n, gender, 1)
                      where path == null || bank.ResolveEvent(path) == null
                      select $"{n} ({gender}): {path ?? "no row"}";
        Assert.That(missing, Is.Empty);
        TestContext.Out.WriteLine("heard: " + string.Join(", ", names));
    }
}

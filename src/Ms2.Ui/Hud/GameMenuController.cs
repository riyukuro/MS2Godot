using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIGameMenuDialog (client/ms2/uigamemenudialog.cpp; UI id 0x4e28), the C++ side of the game menu movie uigamemenudialog.
/// The movie builds the entries (SystemDropDownContainer.addEntity: the entry class, its icon, caption tag and drop-down),
/// the notify marks and the portrait loader; this sends it the menu table's entries and handles the movie's calls.
/// </summary>
public sealed class GameMenuController : UiController
{
    /// <summary>The ctor (@0x141935f20) and UIBuiltInDialog's (uibuiltindialog.cpp:19) have no SetTweenEnabled: m_c4 stays 0,
    /// no open / close tween.</summary>
    protected override bool TweenEnabled => false;

    public override string Movie => "uigamemenudialog";

    /// <summary>The CommonDepth layer of the movie: its base UIBuiltInDialog's ctor sets m_2c to 14 (uibuiltindialog.cpp:21).</summary>
    public override int LoadLayer => CommonDepth.BuiltinDialog;
    protected override string EntityMethod => "addMenuEntity";

    /// <summary>UIGameMenuDialog is a UIBuiltInDialog (uigamemenudialog.h:39): the ctor's flag 0 (vfunc_56).</summary>
    public override bool AlwaysOn => true;
    /// <summary>FUN_141ad9e50 reopens it after a field move (0x4e28, when not bTab2).</summary>
    public override bool ReopenedAtFieldEnter => true;
    public override bool IsReopenedAtFieldEnter(in FieldEnterReopenContext ctx) => !ctx.Tab2;

    /// <summary>GetTypeName (@0x141936630, uigamemenudialog.cpp:809): the settings file's name and what the guide's
    /// dialog lookups match (CUIService::FindObjectByName compares it).</summary>
    public override string TypeName => "GameMenuDialog";

    /// <summary>CGameMenuTable (GetGameMenuTable).</summary>
    public GameMenuTable Table;

    /// <summary>
    /// GetGameMenuPathPosition's moved-entry step (uiguideeventarrow.cpp:912-929): whether a path element is an entry
    /// the menu table moved into a group (FindByName + IsChild), and the movie's getChildObjectPos(shown, original)
    /// answer for it — the shown entry's place and half width. Null when the element is no moved entry (the plain
    /// child walk applies); <see cref="GuideMenuMoved.Fail"/> when the movie gave no object (the client's whole
    /// lookup fails then, :920-921). The guide pane's walk asks it through its
    /// <see cref="GuideEventController.GameMenuChildPos"/>; the HUD passes its menu's table.
    /// </summary>
    public static Ms2.Ui.Guide.GuideMenuMoved? MenuChildPos(GameMenuTable table, string element, Ms2.Ui.Guide.GuideNode clip)
    {
        if (table == null || clip is not Ms2.Ui.Guide.GuideObjectNode node) return null;
        var def = table.FindByName(element);
        if (def == null || !table.IsChild(def.Id)) return null;
        string shown = table.Find(table.FindTopId(def.Id))?.Name ?? element;
        var v = node.Host.Invoke(node.Target, "getChildObjectPos", shown, element);
        if (v is not AsObject o) return new Ms2.Ui.Guide.GuideMenuMoved(Fail: true, 0, 0, 0);
        double x = Rt.ToNumber(node.Host.Get(o, "x")), y = Rt.ToNumber(node.Host.Get(o, "y")), half = Rt.ToNumber(node.Host.Get(o, "width")) / 2;
        // ours: the touch controls draw the group's icon larger, not its list, and the movie counts the way from the icon to the
        // list in the icon's own units
        if (node.Child(shown) is Ms2.Ui.Guide.GuideObjectNode { Scale: > 0 and not 1, Target: AsDisplayObject icon } group
            && group.Child("m_button") is Ms2.Ui.Guide.GuideObjectNode button
            && node.Host.GetSlot(button.Target, "_dropdownRef") is AsDisplayObject { Parent: { } above } list)
        {
            var (gx, gy) = above.LocalToGlobal(list.Matrix.Tx, list.Matrix.Ty);
            var (ix, iy) = icon.GlobalToLocal(gx, gy);
            x += ix * (icon.Matrix.A - 1);
            y += iy * (icon.Matrix.D - 1);
        }
        return new Ms2.Ui.Guide.GuideMenuMoved(Fail: false, x, y, half);
    }
    /// <summary>CGameMenuItem::IsVisible for an item with a filter (@0x140cf0bf0): a running game event by id or type, the
    /// attendance dialogs' active events, the current season. The HUD sets it; without it a filtered item is hidden.</summary>
    public Func<GameMenuItem, bool> FilterPasses = _ => false;

    /// <summary>The season filter of CGameMenuItem::IsVisible (gameeventmanagercli.cpp:357-360): CSeasonDataTable::GetCurrent of the
    /// filter value's season type ("WorldChampion" for the world champion entry 52) has a season now.</summary>
    public static bool SeasonFilterPasses(GameTables tables, GameMenuItem item, long now, long zoneOffset) =>
        item.FilterType == "season" && tables?.SeasonTable(item.FilterValue).Current(now, zoneOffset) != null;
    /// <summary>The functions RegisterDefs binds to m_isEnabled (named by <see cref="GameMenuDef.EnabledBy"/>), e.g.
    /// UIMentoringDialog::IsAvailable (a mentoring event value is set). Without their state they answer no.</summary>
    public Func<GameMenuDef, bool> EnabledBy = _ => false;
    /// <summary>The function bound to m_hasNew (CMeratMarketMan::HasBuyableAdProduct): the entry's name gets "_event".</summary>
    public Func<GameMenuDef, bool> NewBy = _ => false;
    /// <summary>FUN_141938ae0's count for a dialog id (unread mail, claimable rewards, ...); 0 without the systems.</summary>
    public Func<int, int> NotifyCount = _ => 0;
    /// <summary>FUN_1419391c0's count for menu 0x16 (home daily interior bonus: 1 when not claimed today and bonus points &gt; 0, else 0).</summary>
    public Func<int> HomeNotifyCount = () => 0;
    /// <summary>CStatPointManager::GetRemaining for vfunc_oa0_29 (menu 8 up mark).</summary>
    public Func<int> StatPointsLeft = () => 0;
    /// <summary>UIGameMenuDialog::UpdateSkillUpgradeNotify (menu 10 up mark): any skill passes UISkillBookTreeDialog::CanUpgrade.</summary>
    public Func<bool> CanUpgradeAnySkill = () => false;
    /// <summary>DAT_143ab2900: the count OnAdventurerBar (scenestategame.cpp:4082) keeps; 0 until the first packet.</summary>
    public Func<int> AdventureBarCount = () => 0;
    /// <summary>CCharacterAbilityTable and CCharacterAbilityManager, for the character ability notify mark
    /// (<see cref="UpdateCharacterAbilityNotify"/>) and its tooltip.</summary>
    public CharacterAbilityTable AbilityTable = new();
    public CharacterAbilityData Abilities = new();
    /// <summary>CQuestManagerCommon::IsQuestRewarded.</summary>
    public Func<int, bool> IsQuestRewarded = _ => false;

    /// <summary>DAT_1439f8ccc / DAT_1439f8cd0: the two bottom bars' heights (as <see cref="MainPlayerInfoController"/>).</summary>
    public int BottomBarHeight = 21, AdventureBarHeight = 21;

    /// <summary>CGuideManager::AddTrigger(SelectGameMenu 0x1f, entry id, 0), set by the owner (uigamemenudialog.cpp:918).</summary>
    public Action<int> SelectTrigger;

    /// <summary>An entry's m_onClick (the UIGameMenuDialog method <see cref="GameMenuDef.Action"/> names).</summary>
    public event Action<GameMenuDef> MenuAction;
    /// <summary>CUIService::ToggleDialog(id): an entry's m_nUiId, OnPetInfo (0x4f38), OnQuest (0x4f56).</summary>
    public event Action<int> ToggleDialog;
    /// <summary>The movie's own buttons: OnUgcUpload (OpenScreenshotDirectory), OnCamera (FUN_14193e760), OnPetAttack,
    /// OnContract (FUN_14193d450).</summary>
    public event Action<string> Button;

    readonly Dictionary<int, int> enabled = new();     // m_enabled (SetMenuEnable)
    readonly List<int> order = new();                  // m_order: the ids the last build added
    /// <summary>m_order: the entry ids the last RefreshMenu listed.</summary>
    public IReadOnlyList<int> Listed => order;
    bool redCircleHome, redCircleOption;               // m_bFlag259, m_bFlag25a

    /// <summary>Ours: the marks on the entries that ask for a look, as entry * 8 + <see cref="Sign"/>.</summary>
    readonly HashSet<int> signs = new();
    enum Sign { Count, Up, Circle, New, Quest }

    /// <summary>Ours: something in the menu wants attention (unread mail, points to spend, a finished mission, a new entry, an epic
    /// quest), for whoever has the menu folded away. New items in the bag alone do not count: every fight brings some.</summary>
    public bool WantsLook => signs.Count > 0;

    /// <summary>Ours: the player has seen the menu's entries: a new one is no longer new.</summary>
    public void EntriesSeen() => signs.RemoveWhere(s => s % 8 == (int)Sign.New);

    void Mark(int id, Sign sign, bool on)
    {
        if (on) signs.Add(id * 8 + (int)sign);
        else signs.Remove(id * 8 + (int)sign);
    }

    bool Feature(int id) => Model.IsFeatureEnabled(id);

    GameMenuMovie movie;
    /// <summary>What draws the menu: the engine when the HUD gave it one, else the movie.</summary>
    IGameMenuView View => (IGameMenuView)Native ?? (movie?.Host == Host ? movie : movie = new GameMenuMovie(Host));

    /// <summary>The menu drawn by the engine; null for the movie. Set before the dialog opens.</summary>
    public INativeGameMenu Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    /// <summary>vfunc_43 @0x141936d40: bottom right, 5 to the right, above the bottom bars: FUN_1418dd0c0 (the exp bar's
    /// height - 2), with feature 0xbd that - 6 + FUN_1418dd110 (the adventure bar's height - 2).</summary>
    public override void Layout(double stageW, double stageH)
    {
        int h = BottomBarHeight - 2;
        if (Feature(MainPlayerInfoController.AdventureLevelFeature)) h = h - 6 + (AdventureBarHeight - 2);
        if (Native != null) Host.Align(Host.Entity, 8, 5, -h, Native.Size.Width, Native.Size.Height);
        else Host.Align(Host.Entity, 8, 5, -h);
    }

    /// <summary>OnLoadComplete @0x141936a20: UIDialog's, LoadRenderTarget, the listeners, RefreshMenu.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Native == null) Host.Invoke("loadRenderTarget");
        givenTo = null;
        RefreshMenu();
    }

    /// <summary>The dialog ids RefreshMenu passes to FUN_141938ae0 (uigamemenudialog.cpp:1479-1500), plus 0x4f1b (VIP,
    /// which the client refreshes via SendPremiumClubMode1 -> UIVIPDialog).</summary>
    static readonly int[] RefreshNotifyIdsBeforeAdv =
    {
        0x4e4d, 0x4e49, 0x4e73, 0x4f2d, 0x4efa, 0x4f53, 0x4f1e, 0x4f0c, 0x4f18, 0x4f2f, 0x4e4f, 0x4f1c,
        0x4f43, 0x4f1b, 0x4eb8, 0x4eb9, 0x4f4b,
    };

    /// <summary>
    /// RefreshMenu @0x141939910: clearMenu, the entries (FUN_14193a140), then each notify mark (the character ability's
    /// count with 0), the home interior bonus count (FUN_1419391c0), the red circles, the adventure bar count, the skill
    /// upgrade, character ability and stat point up marks, the home menu enable and the quest button.
    /// </summary>
    public void RefreshMenu()
    {
        if (Host?.Entity == null || Table == null) return;
        shownLevel = Model.Player.Level;
        signs.RemoveWhere(s => s % 8 != (int)Sign.New);
        ListEntries();
        if (!SameEntries()) AddEntries();
        MarkNewEntries();
        for (int i = 0; i < RefreshNotifyIdsBeforeAdv.Length; i++) UpdateNotifyCount(RefreshNotifyIdsBeforeAdv[i]);
        UpdateNotifyCount(Feature(0xfb) ? 0x4f67 : 0x4f87);
        UpdateNotifyCount(0x4f33);
        UpdateNotifyCount(0x4f59);
        UpdateHomeNotifyCount();                         // FUN_1419391c0 (uigamemenudialog.cpp:1501)
        SetNotifyRedCircle(0x16, redCircleHome);
        SetNotifyRedCircle(7, redCircleOption);
        UpdateAdventureBarCount();
        UpdateEventPopups();                             // UpdateEventPopups (uigamemenudialog.cpp:1506)
        UpdateSkillUpgradeNotify();                      // UpdateSkillUpgradeNotify (uigamemenudialog.cpp:1507)
        UpdateCharacterAbilityNotify();                  // FUN_141938850 (uigamemenudialog.cpp:1508)
        UpdateStatPointNotify();                         // vfunc_oa0_29 (uigamemenudialog.cpp:1509)
        UpdateHomeMenu();                                // UpdateContractAndHomeMenu (uigamemenudialog.cpp:1162)
        UpdateQuestMenu();                               // uigamemenudialog.cpp:1511
        UpdateSkyFortressMenu();                         // FUN_141938100 (uigamemenudialog.cpp:1512)
        if (OwnPetInfo?.Invoke() is { } pet) InitPetInfo(true, pet.AttackType, pet.Auto);   // uigamemenudialog.cpp:1513-1518
        RideVisibility();                                // FUN_141939ec0 (uigamemenudialog.cpp:1519)
    }

    /// <summary>Ours: how often the entries were made new and stand at their first places, for whoever moves them (the touch controls).</summary>
    public int Builds { get; private set; }

    /// <summary>vfunc_67 (@0x141936780, uigamemenudialog.cpp:831-832): clears the listed entry order and enable cache
    /// when leaving a field so the next field's <see cref="RefreshMenu"/> rebuilds without spurious setNotifyNew marks
    /// or stale enable state.</summary>
    public void OnFieldUnloaded()
    {
        order.Clear();
        enabled.Clear();
        signs.Clear();
    }

    /// <summary>FUN_1419391c0 (@0x1419391c0, uigamemenudialog.cpp:1404-1410): 1 when today's interior reward has not been
    /// taken (!FUN_1409301c0) and the cube stock reaches at least one bonus category (FUN_1410d4940 &gt; 0), else 0.</summary>
    public static int HomeBonusNotifyCount(bool takenToday, ulong bonusPoints) => !takenToday && bonusPoints > 0 ? 1 : 0;

    /// <summary>FUN_1419391c0 (@0x1419391c0, uigamemenudialog.cpp:1404-1414): setNotifyCount on menu 0x16 (home) with
    /// <see cref="HomeNotifyCount"/>. Run by RefreshMenu (:1501) and OnResponseCube mode 0x27 (scenestategame.cpp:10585).</summary>
    public void UpdateHomeNotifyCount()
    {
        if (Host?.Entity == null || Table == null) return;
        if (MenuItem(MenuName(Table.FindTopId(0x16))) is not { } b) return;
        int count = HomeNotifyCount();
        b.SetNotifyCount(MenuName(0x16), count);
        Mark(0x16, Sign.Count, count > 0);
    }

    /// <summary>vfunc_oa0_29 (@0x141937ca0, uigamemenudialog.cpp:1106-1116): with a local player, entry 8 (characterinfo)'s
    /// up mark when CStatPointManager::GetRemaining is above 0.</summary>
    public void UpdateStatPointNotify()
    {
        if (!Model.HasLocalPlayer || Host?.Entity == null || Table == null) return;
        SetMenuNotifyUp(8, (uint)StatPointsLeft() > 0u);
    }

    /// <summary>UpdateSkillUpgradeNotify (@0x141938700, uigamemenudialog.cpp:1256-1275): with a local player, entry 10
    /// (skillbook)'s up mark when any skill passes UISkillBookTreeDialog::CanUpgrade.</summary>
    public void UpdateSkillUpgradeNotify()
    {
        if (!Model.HasLocalPlayer || Host?.Entity == null || Table == null) return;
        SetMenuNotifyUp(10, CanUpgradeAnySkill());
    }

    /// <summary>UpdateContractAndHomeMenu's home part (uigamemenudialog.cpp:1162-1175): SetMenuEnable(0x16) from
    /// <see cref="HomeReturnShown"/>. The contract part (initContract) is the movie's default here.</summary>
    public void UpdateHomeMenu()
    {
        if (HomeReturnShown != null) SetMenuEnable(0x16, HomeReturnShown());
    }

    /// <summary>The home button's state (<see cref="HomeOptionRows.HomeReturnShown"/> of the current field); null keeps the movie's default.</summary>
    public Func<bool> HomeReturnShown;

    /// <summary>FUN_141938100 (@0x141938100, uigamemenudialog.cpp:1179-1187): whether menu 0x2e (skyFortress) is enabled
    /// in the current field; null keeps the movie's default.</summary>
    public Func<bool> SkyFortressEnabled;

    /// <summary>FUN_141938100 (@0x141938100, uigamemenudialog.cpp:1179-1187): SetMenuEnable(0x2e) from
    /// <see cref="SkyFortressEnabled"/>. Run by RefreshMenu (:1512) and OnQuestRewarded (:1003).</summary>
    public void UpdateSkyFortressMenu()
    {
        if (SkyFortressEnabled != null) SetMenuEnable(0x2e, SkyFortressEnabled());
    }

    /// <summary>RefreshMenu's pet part (uigamemenudialog.cpp:1513-1518): with the local pc's pet object (FUN_141676a10), its
    /// row's m_nType == 1 and CPetManager::GetAuto; null without a pet.</summary>
    public Func<(bool AttackType, int Auto)?> OwnPetInfo;

    /// <summary>CPetManager::SendRequestPet for OnPetAttack: flips m_nAuto, sends RequestPet 0xf and returns the new m_nAuto.</summary>
    public Func<int> TogglePetAuto;

    /// <summary>The pet attack button's feature (UIGameMenuDialog::InitPetInfo: off sends nA 0).</summary>
    public const int PetAttackFeature = 0x97;

    /// <summary>InitPetInfo @0x141938270 (uigamemenudialog.cpp:1219-1226): without feature 0x97 <paramref name="attackType"/>
    /// is 0; then the movie's initPetInfo(bUp != 0, nA, nB).</summary>
    public void InitPetInfo(bool up, bool attackType, int auto)
    {
        if (Host?.Entity == null) return;
        int a = attackType ? 1 : 0;
        if (!Feature(PetAttackFeature)) a = 0;
        View.SetPetInfo(up, a, auto);
    }

    /// <summary>FUN_141939ec0 @0x141939ec0 (uigamemenudialog.cpp:1543-1555): the menu shows (vfunc_3) unless hidden by
    /// CUIService bTab2 (PlotMode == 2, uiservice.cpp:737-738) or the own mount's hidePCInfo is set; RefreshMenu and the
    /// riding status event (vfunc_oa0_20, :1127-1130) run it.</summary>
    bool tab2Hidden;
    public bool Tab2Hidden => tab2Hidden;

    /// <summary>Hides or restores the menu for CUIService::FUN_141ad9e50 bTab2 (PlotMode == 2, uiservice.cpp:737-738).</summary>
    public void SetTab2Hidden(bool hidden)
    {
        tab2Hidden = hidden;
        RideVisibility();
    }

    void RideVisibility()
    {
        if (Host?.Entity != null)
            Host.SetVisible(Host.Entity, !tab2Hidden && RidingUi.PcInfoShown(Pc.Riding ? Pc.Ridee : null));
    }

    public override void OnStatus(StatusEvent e)
    {
        if (e == StatusEvent.Riding) RideVisibility();
    }

    /// <summary>FUN_141939620 (@0x141939620, uigamemenudialog.cpp:1447): with feature 0x5c (AdventureBar), setNotifyCount of
    /// menu 0x24 with the kept count on its top entry's button. RefreshMenu (:1504) and OnAdventurerBar call it. The
    /// feature is off on the KMS2, GMS2 and restore data (level 99 above the Live level).</summary>
    public void UpdateAdventureBarCount()
    {
        if (!Feature(0x5c)) return;
        if (Host?.Entity == null || Table == null) return;
        if (MenuItem(MenuName(Table.FindTopId(0x24))) is not { } b) return;
        int count = AdventureBarCount();
        b.SetNotifyCount(MenuName(0x24), count);
        Mark(0x24, Sign.Count, count > 0);
    }

    /// <summary>FUN_14193a140: per visible top item {row, col} and its fields (FUN_14193a7b0), then its visible children.</summary>
    void ListEntries()
    {
        entries.Clear();
        keyRows.Clear();
        keysHidden = TouchWords.On;
        foreach (var item in Table.TopItems())
        {
            if (!IsVisible(item) || Fields(item.Id) is not { } entry) continue;
            entries.Add(new(item.Id, item.Children.Count > 0 ? Kind.Group : Kind.Plain, entry with { Row = item.Row, Col = item.Col }));
            foreach (var child in item.Children)
                if (IsVisible(child) && Fields(child.Id) is { } row) entries.Add(new(child.Id, Kind.Child, row));
        }
    }

    enum Kind { Plain, Group, Child }
    readonly record struct Listing(int Id, Kind Kind, GameMenuRow Row)
    {
        /// <summary>The same entry at the same place with the same words; whether it is on can be set.</summary>
        public bool Same(in Listing o) => (Id, Kind, Row.Row, Row.Col) == (o.Id, o.Kind, o.Row.Row, o.Row.Col) && Row.Name == o.Row.Name && Row.Caption == o.Row.Caption;
    }

    /// <summary>The entries this refresh lists, each group before its rows, and the ones the view was given.</summary>
    List<Listing> entries = new(), given = new();
    IGameMenuView givenTo;

    /// <summary>Ours: most refreshes list what is there already (the menu is refreshed for each book of skills, so at each level up).
    /// Then the view keeps its entries and only takes the marks off.</summary>
    bool SameEntries()
    {
        if (givenTo != View || entries.Count != given.Count) return false;
        for (int i = 0; i < entries.Count; i++) if (!entries[i].Same(given[i])) return false;
        if (!View.Renew()) return false;
        int top = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Kind != Kind.Child) top = i;
            bool on = entries[i].Row.Enabled ?? true;
            if (on != (given[i].Row.Enabled ?? true)) View.Button(entries[top].Row.Name)?.SetMenuEnable(entries[i].Row.Name, on);
        }
        return true;
    }

    /// <summary>The rest of FUN_14193a140 after clearMenu: the children go into a CLIK DataProvider as "child" (ASDataProvider
    /// @0x1422deec0), then addMenuEntity.</summary>
    void AddEntries()
    {
        Builds++;
        givenTo = null;
        View.Clear();
        for (int i = 0; i < entries.Count;)
        {
            var entry = entries[i++];
            List<GameMenuRow> rows = entry.Kind == Kind.Group ? new() : null;
            for (; i < entries.Count && entries[i].Kind == Kind.Child; i++) rows!.Add(entries[i].Row);
            View.Add(entry.Row, rows);
        }
        View.Added();
        (given, entries, givenTo) = (entries, given, View);
    }

    /// <summary>Ids not in the previous listing get setNotifyNew (FUN_14193a140); none at the first one.</summary>
    void MarkNewEntries()
    {
        if (order.Count > 0)
            foreach (var (id, _, _) in given)
                if (!order.Contains(id) && MenuItem(MenuName(Table.FindTopId(id))) is { } b)
                {
                    b.SetNotifyNew(MenuName(id), true);
                    Mark(id, Sign.New, true);
                }
        order.Clear();
        foreach (var (id, _, _) in given) order.Add(id);
    }

    bool IsVisible(GameMenuItem item) => item.FilterType.Length == 0 || FilterPasses(item);

    /// <summary>FUN_14193a7b0: an entry's fields; null when it has no definition or its m_isEnabled says no. The tooltip
    /// name is the localized caption, a child's with " [key]" of its key command; with feature 0xc4 off a top entry's is
    /// empty.</summary>
    GameMenuRow? Fields(int id)
    {
        var def = Table.Find(id);
        if (def == null) return null;
        if (def.EnabledBy != null && !EnabledBy(def)) return null;
        string name = MenuName(id);
        string tip = Host.Player.Translate?.Invoke(def.Label) ?? def.Label;
        bool child = Table.IsChild(id);
        if (child && def.KeyBind != 0)
        {
            string key = Model.Keys.GetKeyName(Model.Keys.FindKeyByActionAndPriority(def.KeyBind, 0));
            if (key.Length > 0)
            {
                keyRows.Add((name, tip, tip + " [" + key + "]"));
                tip = RowCaption(keyRows[^1]);
            }
        }
        // FUN_14193a7b0 (uigamemenudialog.cpp:1636-1664): a top entry's caption only with feature 0xc4 on; our "Show
        // button labels" option may force it either way (UiModel.MenuLabelsShown)
        return new GameMenuRow(name, 0, 0, enabled.TryGetValue(id, out int en) ? en != 0 : null, !Model.MenuLabelsShown() && !child ? "" : tip);
    }

    /// <summary>The submenu rows with a key's name in their caption.</summary>
    readonly List<(string Row, string Name, string WithKey)> keyRows = new();
    bool keysHidden;

    static string RowCaption(in (string Row, string Name, string WithKey) r) => TouchWords.On ? r.Name : r.WithKey;

    /// <summary>Ours: a finger presses no key, so after one the rows name none. They are changed in place, for the next time a submenu
    /// opens: the press that switches may be on the menu itself.</summary>
    void FollowFinger()
    {
        if (keysHidden == TouchWords.On) return;
        keysHidden = TouchWords.On;
        if (Host?.Entity == null) return;
        foreach (var r in keyRows) View.SetCaption(r.Row, RowCaption(r));
    }

    /// <summary>FUN_14193afc0: the entry's name, with "_event" while its m_hasNew says so.</summary>
    string MenuName(int id)
    {
        var def = Table.Find(id);
        if (def == null) return "";
        return def.NewBy != null && NewBy(def) ? def.Name + "_event" : def.Name;
    }

    /// <summary>IsMenuExpanded @0x141938a00 (uigamemenudialog.cpp:1304): the entry's m_button isExpand(); false
    /// without the movie or the entry, and while the build palette has it closed (<see cref="UiController.SwappedClosed"/>:
    /// the client's closed menu has no script, so FindMenuItem finds nothing). The guide's MenuExpand asks it.</summary>
    public bool IsMenuExpanded(string name) =>
        Host?.Entity != null && !SwappedClosed && MenuItem(name) is { Expanded: true };

    /// <summary>FindMenuItem @0x14193b180: m_menus' entry of that name, its m_button (the SystemDropdown).</summary>
    IGameMenuButton MenuItem(string name) => Host?.Entity == null ? null : View.Button(name);

    /// <summary>FUN_14193daf0 (@0x14193daf0, uigamemenudialog.cpp:2314), the merat market's mark (UIMeratMarketDialog::ShowHelper):
    /// the button of menu 0xf's top entry (its name, else its name with "_event") gets the layerName of menu 0xf's own name, with
    /// "_event" when <paramref name="on"/>.</summary>
    public void SetEventMark(bool on)
    {
        if (Host?.Entity == null) return;
        const int id = 0xf;
        string name = MenuName(Table.FindTopId(id));
        var item = MenuItem(name) ?? MenuItem(name + "_event");
        if (item == null || Table.Find(id) is not { } def) return;
        item.SetFace(on ? def.Name + "_event" : def.Name);
    }

    /// <summary>The 23 dialog ids (22 menu entries; 0x4f67 and 0x4f87 share entry 51) handled by FUN_141938ae0
    /// (uigamemenudialog.cpp:1321-1396); any other id returns early without invoking setNotifyCount (e.g. 0x4f1c or
    /// closing an unrelated dialog via vfunc_dl_2).</summary>
    public static bool IsNotifyCountUiId(int uiId) => uiId is
        0x4e2d or 0x4e49 or 0x4e4d or 0x4e73 or 0x4f2d or 0x4efa or 0x4f53 or 0x4f1e or 0x4f18 or 0x4f0c or
        0x4f2f or 0x4e4f or 0x4f43 or 0x4f1b or 0x4eb8 or 0x4eb9 or 0x4f4b or 0x4f59 or 0x4f5f or 0x4f87 or
        0x4f71 or 0x4f33 or 0x4f67;

    /// <summary>FUN_141938ae0 (@0x141938ae0): nothing without a local player or for an unhandled dialog id; else
    /// setNotifyCount(the entry's name, count) on its top entry's button. The character ability's (0x4f0c) count is
    /// <paramref name="value"/> itself (it is not kept: RefreshMenu sends 0).</summary>
    public void UpdateNotifyCount(int uiId, int value = 0)
    {
        if (!Model.HasLocalPlayer) return;              // pPc == NULL (uigamemenudialog.cpp:1317-1319)
        if (!IsNotifyCountUiId(uiId)) return;           // else { return; } (uigamemenudialog.cpp:1394-1396)
        if (Host?.Entity == null || Table == null) return;
        int count = uiId == CharacterAbilityUiId ? value : NotifyCount(uiId);
        int id = Table.FindIdByUiId(uiId);
        if (MenuItem(MenuName(Table.FindTopId(id))) is not { } b) return;
        b.SetNotifyCount(MenuName(id), count);
        if (uiId != InventoryUiId) Mark(id, Sign.Count, count > 0);
    }

    /// <summary>SetMenuButtonFocused @0x14193ac40 (uigamemenudialog.cpp:1685-1698): when the menu table has an entry for
    /// <paramref name="uiId"/> and it is a top-level entry in m_menus, sets its m_button focused and selected states.</summary>
    public void SetMenuButtonFocused(bool focused, int uiId)
    {
        if (Host?.Entity == null || Table == null) return;
        int id = Table.FindIdByUiId(uiId);
        if (id == 0) return;
        if (MenuItem(MenuName(id)) is not { } b) return;
        b.SetFocused(focused);
    }

    /// <summary>vfunc_dl_1 (@0x141937430, uigamemenudialog.cpp:943-946): dialog opened — focus its top-level menu button.</summary>
    public void OnDialogOpened(int uiId) => SetMenuButtonFocused(true, uiId);

    /// <summary>vfunc_dl_2 (@0x141937470, uigamemenudialog.cpp:949-953): dialog closed — clear button focus and refresh
    /// its notify count.</summary>
    public void OnDialogClosed(int uiId)
    {
        SetMenuButtonFocused(false, uiId);
        UpdateNotifyCount(uiId);
    }

    /// <summary>FUN_14193b320 (@0x14193b320, uigamemenudialog.cpp:1753-1757): GameEventUserValueManager listener for
    /// type 0x69; refreshes attendance (0x4eb8) and cash attendance (0x4eb9) notify counts.</summary>
    public void OnAttendUserValueChanged()
    {
        UpdateNotifyCount(0x4eb8);
        UpdateNotifyCount(0x4eb9);
    }

    /// <summary>vfunc_o178_8 (@0x1419375a0, uigamemenudialog.cpp:979-987): type-3 quest updated; when IsComplete or
    /// IsRewarded holds, refresh level guide (0x4efa) and daily mission (0x4f53) counts.</summary>
    public void OnType3QuestChanged(bool complete, bool rewarded)
    {
        if (!complete && !rewarded) return;
        UpdateNotifyCount(0x4efa);
        UpdateNotifyCount(0x4f53);
    }

    /// <summary>vfunc_o178_10 (@0x141937770, uigamemenudialog.cpp:1013-1021): type-5 event quest updated.</summary>
    public void OnType5QuestChanged()
    {
        UpdateNotifyCount(0x4f2f);
        UpdateNotifyCount(0x4f43);
        UpdateNotifyCount(0x4f59);
        UpdateNotifyCount(0x4f5f);
        UpdateNotifyCount(0x4f71);
        UpdateNotifyCount(0x4f33);
    }

    /// <summary>vfunc_o178_11 (@0x141937830, uigamemenudialog.cpp:1024-1027): type-7 mentoring quest updated.</summary>
    public void OnType7QuestChanged() => UpdateNotifyCount(0x4f4b);

    const int InventoryUiId = 0x4e2d;

    /// <summary>The character ability dialog's UI id.</summary>
    public const int CharacterAbilityUiId = 0x4f0c;

    /// <summary>SetMenuNotifyUp @0x141938350: setNotifyUp(the entry's name, up) on its top entry's button.</summary>
    void SetMenuNotifyUp(int id, bool up)
    {
        if (MenuItem(MenuName(Table.FindTopId(id))) is not { } b) return;
        b.SetNotifyUp(MenuName(id), up);
        Mark(id, Sign.Up, up);
    }

    /// <summary>
    /// FUN_141938850 (@0x141938850): with a local player and the constant's quest (CharacterAbilityOpenQuestID) rewarded,
    /// entry 0x14's up mark: points left (FUN_140f29e00 above 0, as an unsigned) and an ability of the table (GetAbilities'
    /// order) at or under the level that is not learned. Run by RefreshMenu and after the CharacterAbility load and learn.
    /// </summary>
    public void UpdateCharacterAbilityNotify()
    {
        if (Host?.Entity == null || Table == null || !Model.HasLocalPlayer) return;
        if (!IsQuestRewarded((int)Model.Tables.CharacterAbilityOpenQuestID)) return;
        bool found = false;
        ushort level = (ushort)Host.Model.Player.Level;
        if ((uint)Abilities.Remain(level, Model.Tables.CharacterAbilityDefaultPoint) > 0u)
            foreach (var a in AbilityTable.Abilities)
                if (a.RequireLevel <= level && !Abilities.IsLearned(a.Id)) { found = true; break; }
        SetMenuNotifyUp(0x14, found);
    }

    /// <summary>FUN_141939320 (uigamemenudialog.cpp:1417): m_bFlag259 (RefreshMenu sends it again) and the home entry's red circle
    /// (SetNotifyRedCircle16, id 0x16; the house visit question's, CPersonalInfoAgreement::FUN_141262180). Before the movie is built only the flag is kept.</summary>
    public void SetNotifyRedCircle16Flag(bool on)
    {
        redCircleHome = on;
        if (Host?.Entity != null) SetNotifyRedCircle(0x16, on);
    }

    /// <summary>SetNotifyRedCircle7Flag @0x1419394a0: m_bFlag25a (RefreshMenu sends it again) and the option entry's red circle
    /// (the agreement reminder, CPersonalInfoAgreement::FUN_141262090). Before the movie is built only the flag is kept.</summary>
    public void SetNotifyRedCircle7Flag(bool on)
    {
        redCircleOption = on;
        if (Host?.Entity != null) SetNotifyRedCircle(7, on);
    }

    /// <summary>SetNotifyRedCircle16 @0x141939360 / SetNotifyRedCircle7 @0x1419394e0.</summary>
    void SetNotifyRedCircle(int id, bool on)
    {
        if (MenuItem(MenuName(Table.FindTopId(id))) is not { } b) return;
        b.SetNotifyRedCircle(MenuName(id), on);
        Mark(id, Sign.Circle, on);
    }

    bool dirty;
    /// <summary>MarkDirty (m_nDirty = 1, scenestategame.cpp:900): the next <see cref="Update"/> refreshes the menu.</summary>
    public void MarkDirty() => dirty = true;

    /// <summary>CChangeJobTable::GetStartQuestId of the local player's sub job (0 without a player or a row).</summary>
    public Func<int> ChangeJobStartQuest = () => 0;

    /// <summary>vfunc_o178_1 @0x141937650 (uigamemenudialog.cpp:990), a started quest (UIQuestEventListener slot 1): its
    /// FUN_14193b4a0 (:1779) marks the menu dirty when the quest is the sub job's job change start quest, so the next
    /// RefreshMenu asks CanChangeJob again; before that, UpdateQuestMenu (the quest button).</summary>
    public void OnQuestStarted(int questId)
    {
        UpdateQuestMenu();
        if (questId != 0 && questId == ChangeJobStartQuest()) MarkDirty();
    }

    /// <summary>
    /// vfunc_15 @0x141937980 (uigamemenudialog.cpp:1066), each frame: a dirty menu runs RefreshMenu once. Returns whether it ran.
    /// The vfunc_55 test (a closing dialog) never holds for this always-on dialog without a tween.
    /// </summary>
    public bool Update()
    {
        FollowFinger();
        if (!dirty) return false;
        dirty = false;
        RefreshMenu();
        return true;
    }

    /// <summary>The own level the menu was last made at.</summary>
    int shownLevel;

    /// <summary>vfunc_oa0_9 @0x141937d70 (the level change): the character ability mark, the learning quest count, the quest
    /// button (UpdateQuestMenu). The global client also makes the menu again at the constant's level of the daily missions
    /// (DailyMissionRequireLevel, m_nDirty = 1), whose entry is only there from that level on; here for a level passed in a
    /// bigger step too.</summary>
    public void OnChangeMyLevel()
    {
        int level = Model.Player.Level, daily = Model.Tables.DailyMissionRequireLevel;
        if (shownLevel < daily != level < daily) MarkDirty();
        shownLevel = level;
        UpdateCharacterAbilityNotify();
        UpdateNotifyCount(0x4f18);
        UpdateQuestMenu();
    }

    /// <summary>vfunc_o178_2 @0x1419376a0 (uigamemenudialog.cpp:996-1004), a rewarded quest (the quest event dispatcher's
    /// vfunc_2, OnQuest mode 4, for a quest whose type has no slot of its own): the learning quest count and, for the
    /// constant's quest (CharacterAbilityOpenQuestID), the character ability mark.
    /// Then the quest button (UpdateQuestMenu) and the sky fortress menu enable (FUN_141938100).</summary>
    public void OnQuestRewarded(int questId)
    {
        UpdateNotifyCount(0x4f18);
        if (questId == (int)Model.Tables.CharacterAbilityOpenQuestID) UpdateCharacterAbilityNotify();
        UpdateQuestMenu();
        UpdateSkyFortressMenu();
    }

    /// <summary>vfunc_o178_5 @0x141937740, a removed quest (the quest event dispatcher's vfunc_5, OnQuest modes 6 and 7):
    /// the quest button (UpdateQuestMenu).</summary>
    public void OnQuestRemoved(int questId) => UpdateQuestMenu();

    /// <summary>vfunc_21 @0x141937870 (uigamemenudialog.cpp:1030), UIItemEventListener slot 21: the own pc took an item off
    /// (CSceneStateGame::OnItemPutOff, scenestategame.cpp:3157-3163); the quest button (UpdateQuestMenu), whose postbox quests
    /// read the worn items. The put-on (slot 20) does not run it.</summary>
    public void OnItemPutOff() => UpdateQuestMenu();

    /// <summary>vfunc_22 @0x1419378a0 (uigamemenudialog.cpp:1036), UIItemEventListener slot 22: an own worn item moved
    /// (CSceneStateGame::OnItemPutOnOrOff mode 5, scenestategame.cpp:2603); the quest button (UpdateQuestMenu).</summary>
    public void OnWornItemMoved() => UpdateQuestMenu();

    /// <summary>FUN_14193b2f0 @0x14193b2f0 (uigamemenudialog.cpp:1747), the dialog's handler of packet 0x10b (the daily
    /// reset): the quest button (UpdateQuestMenu).</summary>
    public void OnDailyReset() => UpdateQuestMenu();

    /// <summary>OnNotifyGameEventChanged @0x14193a020 (uigamemenudialog.cpp:1566): an event that shows or hides an entry of the
    /// game set (<see cref="GameMenuTable.IsAffectedBy"/>) marks the menu dirty; its "QuestTag" branch: the quest button
    /// (UpdateQuestMenu), whose postbox quests read the running quest tags, and its "SurvivalKillExp" / "SurvivalTimeExp" branch
    /// (FUN_14193a120 @0x14193a120: <see cref="UpdateEventPopups"/>). Returns whether one of the two branches ran.</summary>
    public bool OnGameEventChanged(int id, string name)
    {
        if (Table?.IsAffectedBy(id, name) == true) MarkDirty();
        if (name == "QuestTag")
        {
            UpdateQuestMenu();
            return true;
        }
        if (name is "SurvivalKillExp" or "SurvivalTimeExp")
        {
            UpdateEventPopups();
            return true;
        }
        return false;
    }

    /// <summary>FUN_1419381f0 @0x1419381f0 (uigamemenudialog.cpp:1201-1214), the dialog's handler of packet 0x53 (party, registered
    /// in the ctor :797): modes 2, 3, 4, 7, 8 and 9 run FUN_14193a120 (<see cref="UpdateEventPopups"/>). Returns whether it ran.</summary>
    public bool OnPartyPacket(int mode)
    {
        if (mode is not (2 or 3 or 4 or 7 or 8 or 9)) return false;
        UpdateEventPopups();
        return true;
    }

    /// <summary>OnNotifySurvivalState @0x14193a0f0 (uigamemenudialog.cpp:1578-1581, the "NotifySurvivalState" notify of the
    /// survival manager, registered at :857): FUN_14193a120, <see cref="UpdateEventPopups"/>.</summary>
    public void OnSurvivalState() => UpdateEventPopups();

    /// <summary>UIGameMenuDialog::m_menuText (menu id to event popup text, written by the GameMenuPopup events) in its walk order
    /// (<see cref="Ms2.Ui.GameMenuPopups.MenuTexts"/>).</summary>
    public Func<IReadOnlyList<KeyValuePair<int, string>>> MenuTexts = () => Array.Empty<KeyValuePair<int, string>>();

    /// <summary>UpdateEventPopups @0x1419384d0 (uigamemenudialog.cpp:1243-1251): for each (id, text) of the text map, the m_button
    /// of the id's top entry (FindMenuItem(FUN_14193afc0(FindTopMenuId(id)))) gets setEventPopup(the id's entry name, text); the
    /// movie shows the popup above the button for a text and hides it for "".</summary>
    public void UpdateEventPopups()
    {
        if (Host?.Entity == null || Table == null) return;
        foreach (var (id, text) in MenuTexts())
            if (MenuItem(MenuName(Table.FindTopId(id))) is { } b) b.SetEventPopup(MenuName(id), text ?? "");
    }

    /// <summary>CQuestManager::FUN_1416d0920 (<see cref="Ms2.Quest.QuestRules.PostboxQuests"/>): the postbox quests the
    /// character may take now.</summary>
    public Func<IReadOnlyList<int>> PostboxQuests = Array.Empty<int>;
    /// <summary>Whether the player is on a Mushking Royale field of a global server: the quest button keeps its state there.</summary>
    public Func<bool> OnGlobalSurvivalField = () => false;

    /// <summary>FUN_14074bc90: the quest's type (11 without data).</summary>
    public Func<int, int> QuestType = _ => 11;

    /// <summary>
    /// UpdateQuestMenu @0x14193b360 (uigamemenudialog.cpp:1760): with feature 0xa8 (QuestPostbox) and the movie, setQuest
    /// with whether any postbox quest may be taken (the m_quest button shown, which the movie hides at its start) and whether
    /// one of them is an epic quest (type 0: the button's effect). RefreshMenu, the quest events (started, rewarded,
    /// removed), the level change, the own put-off (<see cref="OnItemPutOff"/>), a moved worn item
    /// (<see cref="OnWornItemMoved"/>), the daily reset (<see cref="OnDailyReset"/>) and the "QuestTag" game event
    /// (<see cref="OnGameEventChanged"/>) run it.
    /// STILL-OPEN: vfunc_21 from the inventory's remove (scenestategame.cpp:2884-2891) runs only for an item whose stream's
    /// second int32 (CItem m_60) is 0 or more; the server writes -1 there and ours does not keep it. vfunc_33 (n 0x6200004,
    /// raised by UIItemEventDispatcher::vfunc_32 @0x1419cc2e0) has no recovered caller.
    /// </summary>
    public void UpdateQuestMenu()
    {
        if (Host?.Entity == null) return;                // m_30 (tested first here: the feature reads the model)
        if (!Feature(0xa8)) return;
        if (OnGlobalSurvivalField()) return;             // GMS2 @0x140d4b850
        var quests = PostboxQuests();
        bool epic = false;
        foreach (int q in quests)
            if (QuestType(q) == 0) { epic = true; break; }
        View.SetQuest(quests.Count != 0, epic);
        Mark(0, Sign.Quest, epic);
    }

    /// <summary>The character ability state the mark reads, set after the menu was built (the HUD makes the game menu
    /// first): RefreshMenu ran FUN_141938850 without it, so the mark is redone with it.</summary>
    public void SetCharacterAbility(CharacterAbilityTable table, CharacterAbilityData abilities, Func<int, bool> isQuestRewarded)
    {
        AbilityTable = table;
        Abilities = abilities;
        IsQuestRewarded = isQuestRewarded;
        UpdateCharacterAbilityNotify();
    }

    /// <summary>The kept m_enabled state of an entry (SetMenuEnable's SetAt): enabled when none is kept.</summary>
    public bool IsMenuEnabled(int id) => !enabled.TryGetValue(id, out int v) || v != 0;

    /// <summary>SetMenuEnable @0x141939770: setMenuEnable on the top entry's drop-down when the movie has it, and the state
    /// kept for the next build. Without the movie only the state is kept.</summary>
    public void SetMenuEnable(int id, bool on)
    {
        if (MenuItem(MenuName(Table.FindTopId(id))) is { } b) b.SetMenuEnable(MenuName(id), on);
        enabled[id] = on ? 1 : 0;
    }

    /// <summary>
    /// vfunc_49 @0x141937a30 (uigamemenudialog.cpp:1082): the entry's name (its "_event" cut off): "characterability" gets
    /// GetCharacterAbilityTooltip, a name with "mushking" FUN_14193e0e0; any other the definition's m_strTip, or
    /// m_strTipOff while its top entry's button is disabled, through FUN_14193dd90.
    /// </summary>
    public override IDictionary<string, object> GetTooltip(object[] args)
    {
        string name = Rt.ToString(args.ElementAtOrDefault(0));
        int cut = name.IndexOf("_event", StringComparison.Ordinal);
        if (cut >= 0) name = name[..cut];
        if (name == "characterability") return CharacterAbilityTooltip();
        if (name.Contains("mushking", StringComparison.Ordinal)) return MushkingTooltip();
        var def = Table?.FindByName(name);
        if (def == null) return null;
        string tip = def.Tooltip;
        if (MenuItem(name) is { Enabled: false }) tip = def.DisabledTooltip;   // ASDisplayObject::IsEnabled
        return KeyTooltip(def.Id, tip, def.KeyBind);
    }

    /// <summary>FUN_14193dd90 @0x14193dd90: the common string <paramref name="key"/> formatted with "[key]" of the key
    /// command (CKeyTable::GetActionKeyName(action, 0); nothing without a key), as a text tooltip, aligned 3 for a child
    /// entry (IsChildMenu).</summary>
    AsTooltip KeyTooltip(int id, string key, int action)
    {
        string keyName = TouchWords.On ? "" : Model.Keys.GetKeyName(Model.Keys.FindKeyByActionAndPriority(action, 0));
        string bracket = keyName.Length > 0 ? "[" + keyName + "]" : "";
        var tip = AsTooltip.Text(Common(key, bracket));
        if (tip != null && Table.IsChild(id)) tip.SetTooltipAlign(3);
        return tip;
    }

    /// <summary>FUN_14028dfa0: the common string by key formatted with the arguments ("" when there is none).</summary>
    string Common(string key, params object[] args) => string.IsNullOrEmpty(key) ? "" : Ms2.Quest.ClientFormat.Format(Model.Tables.Common(key), args);

    /// <summary>GetCharacterAbilityTooltip @0x14193df10: none without a local player; s_tooltip_gamemenu_enable_characterability
    /// when the level opens the abilities (FUN_1401e0800) and the constant's quest (m_6dd0) is rewarded, else the disable
    /// text.</summary>
    AsTooltip CharacterAbilityTooltip()
    {
        if (!Model.HasLocalPlayer) return null;
        bool done = IsQuestRewarded((int)Model.Tables.CharacterAbilityOpenQuestID);
        bool open = CharacterAbilityData.IsOpen(Feature(Ms2.Ui.Feature.CharacterAbility), (ushort)Host.Model.Player.Level);
        return AsTooltip.Text(Common(open && done ? "s_tooltip_gamemenu_enable_characterability" : "s_tooltip_gamemenu_disable_characterability"));
    }

    /// <summary>FUN_14193e0e0 @0x14193e0e0: s_tooltip_gamemenu_mushking_royal, plus a kill and a time exp line while the
    /// game rule's event buffs are not 0 (none here).</summary>
    AsTooltip MushkingTooltip() => AsTooltip.Text(Common("s_tooltip_gamemenu_mushking_royal"));

    /// <summary>OnPetAttack @0x14193e8b0 (uigamemenudialog.cpp:2441-2447): nState = CPetManager::SendRequestPet(), then the
    /// movie's setPetAttackState(nState). Without the pet manager (no live session) the button names itself as before.</summary>
    void OnPetAttack()
    {
        if (TogglePetAuto == null) { Button?.Invoke("OnPetAttack"); return; }
        int state = TogglePetAuto();
        if (Host?.Entity != null) View.SetPetAttack(state);
    }

    /// <summary>
    /// vfunc_28 @0x141936e30: the movie's buttons, else an entry's name (its "_event" cut off): the definition's m_onClick
    /// or, without one, ToggleDialog(m_nUiId). An entry below 0x41 then raises the guide's
    /// SelectGameMenu trigger with its id, also when it has neither (uigamemenudialog.cpp:905-920).
    /// </summary>
    public override bool OnCallback(string name, object[] args)
    {
        switch (name.ToLowerInvariant())
        {
            case "onugcupload": Button?.Invoke("OnUgcUpload"); return true;
            case "oncamera": Button?.Invoke("OnCamera"); return true;
            case "onpetinfo": ToggleDialog?.Invoke(0x4f38); return true;
            case "onpetattack": OnPetAttack(); return true;
            case "onquest": ToggleDialog?.Invoke(0x4f56); return true;
            case "oncontract": Button?.Invoke("OnContract"); return true;
        }
        int cut = name.IndexOf("_event", StringComparison.Ordinal);
        var def = Table?.FindByName(cut >= 0 ? name[..cut] : name);
        if (def == null) return false;
        if (def.Action != null) MenuAction?.Invoke(def);
        else if (def.UiId != 0) ToggleDialog?.Invoke(def.UiId);
        if (def.Id < 0x41) SelectTrigger?.Invoke(def.Id);
        return true;
    }
}

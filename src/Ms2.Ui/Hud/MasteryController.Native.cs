using Ms2.Avm2;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The masteries in the window drawn by the engine: the same lists, pages, boxes and packets as the movie gets.</summary>
public sealed partial class MasteryController
{
    /// <summary>The window drawn by the engine; null while the movie shows the masteries.</summary>
    public MasteryView Native
    {
        get => native;
        set
        {
            native = value;
            claims.Gone = GiveUp;
            if (value == null) return;
            value.Claiming = id => claims.Out(ClaimKey(id));
            value.Follow = address => MailWindowHost.Follow(this, address);
            value.Tip = (kind, id) => GetTooltip([kind, (uint)id]);
        }
    }
    MasteryView native;

    /// <summary>The levels whose reward was asked for; those of housing count down from -1.</summary>
    internal readonly OnceEach claims = new();
    int ClaimKey(int id) => CurrentSlot() == HousingSlot ? -id : id;
    void GiveUp(int key) => Native?.Again(MasteryChange.Path);
    const int HousingSlot = 8, PetSlot = 9;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    bool Shows => Native != null && Host?.Entity != null;

    void OpenNative()
    {
        Native.Model = Model;
        Native.HasRunes = Model.IsFeatureEnabled(0x5a);
        var (slot, grade) = keptFilter ?? (DefaultWeaponSlot() - 1, 0);
        keptFilter = null;
        Native.SetFilter(Math.Max(0, slot), grade);
        ShowTab(Native.HasTab(mainTab) ? mainTab : 0);
        UpdateMainTabRewards();
    }

    void ShowTab(int tab)
    {
        Native.SetTab(tab, lastSelected[tab]);
        UpdateSubTabs();
        if (Native.Sub >= Native.Subs.Count) Native.SetTab(tab, 0);
        ShowSub();
    }

    /// <summary>The list of the sub-tab that is chosen (onSelectMastery).</summary>
    void ShowSub()
    {
        lastSelected[Native.Tab] = Native.Sub;
        OnCallback("onSelectMastery", [Native.Sub]);
    }

    /// <summary>What the window reports that the movie does by itself: the tabs and the place of the list.</summary>
    bool OnNative(string name, object[] args)
    {
        switch (name)
        {
            case "onSelectCategory": KeepList(); mainTab = Rt.ToInt32(args[0]); ShowTab(mainTab); return true;
            case "onSelectMastery" when Rt.ToInt32(args[0]) is var sub && sub != Native.Sub: KeepList(); Native.SetTab(Native.Tab, sub); ShowSub(); return true;
            case "onReceiveItem" when !claims.Begin(ClaimKey(Rt.ToInt32(args[0]))): return true;
        }
        return false;
    }

    void KeepList()
    {
        mainTab = Native.Tab;
        if (Native.Rows.Count > 0) scroll[CurrentSlot()] = Native.First();
    }

    /// <summary>The dialog's own tab and mastery, for a test in the running game.</summary>
    public void Show(int tab, int sub)
    {
        if (Native != null) { KeepList(); lastSelected[tab] = sub; ShowTab(tab); return; }
        Host.Invoke(Host.Child("m_mainTab"), "setSelectedButtonByIndex", tab);
        OnCallback("onSelectCategory", [tab]);
        Host.Set(Host.Child("m_subTab"), "selectedIndex", sub);
        OnCallback("onSelectMastery", [sub]);
    }

    /// <summary>The server refused a craft or a reward: it does not say which.</summary>
    void Refused() { if (!claims.Any) return; claims.Clear(); Native?.Again(MasteryChange.Path); }

    // ---- the levels

    ItemInfoSlot Bound(ItemSlotBinder binder, int item, int rank, int count) => Model.ItemSlots.TryGetValue(binder.BindNewItem(item, rank, count), out var slot) ? slot : null;
    string NameOf(ItemInfoSlot slot) => slot?.Item == null ? "" : Model.Tables.ItemName(slot.Item.Data.Id);

    /// <summary>The level control of a mastery (FUN_140eb0610, FUN_140eb6920). A first level without a reward is where the way begins.</summary>
    void FillNativePath(int type, bool keep)
    {
        if (!Model.HasLocalPlayer) return;
        uint now = Data.Get(type);
        typeValue[type] = now;
        int grade = Table.Grade(type, now), most = Table.MaxGrade(type);
        uint from = Table.Value(type, grade), to = Table.Value(type, grade + 1);
        Mastery.Clear();
        var list = new List<PathReward>();
        string begin = "";
        for (int i = 1; i <= most; i++)
        {
            int id = MasteryRecipeTable.MakeID(type, i);
            uint need = Table.Value(type, i);
            var items = Table.Rewards(id, Pc.JobGroup, ItemData);
            string name = MasteryRecipeTable.GradeName(i, Common);
            if (i == 1) { begin = name; if (items.Count == 0) continue; }
            bool got = items.Count == 0 || Data.Received.TryGetValue((uint)id, out var flag) && flag != 0;
            var slot = items.Count > 0 ? Bound(Mastery, items[0].ItemId, items[0].Rank, items[0].Count) : null;
            list.Add(new(id, got ? PathState.Taken : now >= need ? PathState.Ready : PathState.Locked, (int)need, name, slot, NameOf(slot)));
        }
        string level = ClientFormat.Format("{0} {1}", MasteryRecipeTable.TypeName(type, Common), MasteryRecipeTable.GradeName(grade, Common));
        SetNativePath(list, (int)now, begin, level, now - from, to - from, grade == most, !keep);
    }

    void SetNativePath(List<PathReward> list, int reached, string begin, string level, long now, long next, bool full, bool other) =>
        Native.SetPath(list, reached, begin, level, full ? GaugeFull : ClientFormat.Format("{0}/{1}", now, next), full ? 1 : next > 0 ? Math.Clamp((double)now / next, 0, 1) : 0, other);
    const string GaugeFull = "$s_mastery_dialog_gauge_max";

    /// <summary>The level control of housing (FUN_140eb24a0).</summary>
    void FillNativeHousing()
    {
        if (!Model.HasLocalPlayer || MasteryInterior() is not { } interior || Housing() is not { } h) return;
        Mastery.Clear();
        var list = new List<PathReward>();
        string begin = "";
        int sum = 0;
        long reached = Math.Max(0L, h.Exp);
        string NameOfGrade(int g) => ClientFormat.Format(Common("s_mastery_housing_grade"), g);
        for (int g = 1; g <= interior.MaxGrade; g++)
        {
            MasteryInteriorTable.GradeItem? first = null;
            foreach (var it in interior.Items(g))
                if (it.ItemId != 0 && ItemData((int)it.ItemId) is { } d && d.IsJobRecommended(Pc.JobGroup)) { first = it; break; }
            if (g != 1 && first == null) continue;
            int add = (int)(interior.Value(g) ?? 0);
            sum += add;
            if (g <= h.Grade) reached += add;
            if (g == 1) { begin = NameOfGrade(g); if (first == null) continue; }
            var slot = first is { } gift ? Bound(Mastery, (int)gift.ItemId, gift.Rank, gift.Count) : null;
            list.Add(new(g, h.RewardedGrades.Contains(g) ? PathState.Taken : h.Grade >= g ? PathState.Ready : PathState.Locked, sum, NameOfGrade(g), slot, NameOf(slot)));
        }
        string level = ClientFormat.Format("{0} {1}", Common("s_mastery_housing"), NameOfGrade(h.Grade));
        SetNativePath(list, (int)Math.Min(reached, int.MaxValue), begin, level, Math.Max(0L, h.Exp), interior.Value(h.Grade + 1) is { } next ? (long)next : 0, h.Grade >= interior.MaxGrade && interior.MaxGrade > 0, housingShown != h);
        housingShown = h;
    }
    HousingState housingShown;

    // ---- the list

    void FillNativeRows(int type, bool keep)
    {
        uint mastery = Data.Get(type);
        var rows = new List<MasteryRow>();
        foreach (var r in Table.Recipes(type))
            if (RecipeVisible(r))
                rows.Add(new(r.Id, Model.Tables.StringTableText(0x2f, r.Id), RecipeStateText(r), mastery >= r.RequireMastery && HasRequiredLevel(r), r.IconPath,
                    type == 0xb && r.Rewards.Count > 0 ? r.Rewards[0].Rank : 0, 0));
        SetNativeRows(rows, keep);
    }

    void SetNativeRows(List<MasteryRow> rows, bool keep = false)
    {
        if (!keep) { ClearPage(); Native.SetRow(-1); }
        Native.SetRows(rows);
        if (!keep) RestoreNativeList();
    }

    /// <summary>The mastery's chosen row and its place in the list again (RestoreListSelection).</summary>
    void RestoreNativeList()
    {
        int slot = CurrentSlot(), top = scroll[slot];
        Native.SetRow(selectedIndex[slot]);
        if (Native.Row >= 0) OnSelectList(Native.Rows[Native.Row].Id);
        Native.ScrollTo(top);
    }

    void FillNativeKinds()
    {
        ushort grade = Housing()?.Grade ?? 0;
        var rows = new List<MasteryRow>();
        if (Model.IsFeatureEnabled(0xdb) && Model.Tables.CubeInteriors is { } interiors)
            foreach (int kind in interiors.BonusCategories)
            {
                ushort need = interiors.RequireLevel(kind) ?? 1;
                rows.Add(new(kind, Model.Tables.UgcCubeCategoryName(kind) ?? "", "", grade >= need, "", 0, need));
            }
        SetNativeRows(rows);
    }

    /// <summary>The recipes of the runes (UpdateMagicScrollList); none shows a box whose OK brings the last choice back.</summary>
    void FillNativeRunes()
    {
        int type = ScrollRecipeType();
        var scrolls = Model.Tables.EnchantScrolls;
        Native.SetGrades(Model.IsFeatureEnabled(0xd1), [scrolls.HasRecipe(type, 4), scrolls.HasRecipe(type, 5), scrolls.HasRecipe(type, 6)]);
        if (Native.Grade > 0 && !Native.HasGrade(Native.Grade)) Native.SetFilter(Native.Slot, 0);
        int slot = SelectedScrollSlot();
        var found = scrolls.FindRecipes(type, slot, SelectedScrollGrade());
        found.Sort(CompareScrollRecipes);
        if (found.Count == 0)
        {
            SetNativeRows([]);
            ShowBox(MessageBoxQueue.CreateWithCallback(Common("s_mastery_magicscroll_no_recipe"), 0, OnRestoreScrollSelection));
            return;
        }
        (scrollGradeSel, scrollSlotSel) = (Native.Grade, Native.Slot);
        var rows = new List<MasteryRow>();
        foreach (var r in found)
            if (r.Slot == slot)
                rows.Add(new(r.Id, ScrollName(r.Id, r.Scroll.Rank), ClientFormat.Format(Common("s_mastery_magicscroll_list_state"), (uint)r.MaxLv), true, ScrollIcon(r), r.Scroll.Rank, 0));
        SetNativeRows(rows);
    }

    // ---- the page

    /// <summary>The page of a recipe (UpdateRecipePage).</summary>
    void FillNativeRecipe(int id)
    {
        Reward.Clear(); Require.Clear();
        if (Table.Find(id) is not { } r) { Native.SetPage(null); return; }
        var results = new List<ItemInfoSlot>();
        foreach (var w in r.Rewards) results.Add(Bound(Reward, w.ItemId, w.Rank, AdjustedCount(r, w)));
        var needs = new List<MasteryNeed>();
        bool enough = true;
        foreach (var ing in r.Ingredients)
        {
            uint need = IngredientNeed(r, ing);
            int have = Have(ing);
            enough &= have >= need;
            needs.Add(new(Bound(Require, ing.ItemId, Model.Tables.Items.Get(ing.ItemId)?.Rank ?? 0, ing.Count), IngredientCountText(Common, have, need), have >= need));
        }
        Native.SetPage(new()
        {
            Kind = r.Type switch { 3 or 4 => MasteryPageKind.Find, 5 or 6 => MasteryPageKind.Breed, _ => MasteryPageKind.Craft },
            Id = id, Name = Model.Tables.StringTableText(0x2f, id), Gain = ClientFormat.Format(Common("s_mastery_reward_mastery"), (uint)RewardMasteryPoints(r)),
            About = Model.Tables.StringTableText(0x30, id), Places = r.HabitatText(WorldMapLink), Icon = r.IconPath, Rank = r.Type == 0xb && r.Rewards.Count > 0 ? r.Rewards[0].Rank : 0,
            Meso = r.RequireMeso, CanCraft = MyMastery(r.Type) >= r.RequireMastery && !craft.HasTotal && enough && HasRequiredLevel(r), Results = results, Needs = needs,
        });
    }

    void FillNativeFurniture(int kind)
    {
        if (Model.Tables.CubeInteriors?.RequireLevel(kind) == null || HousingPageRows(kind) is not { } furniture) { Native.SetPage(null); return; }
        Native.SetPage(new() { Kind = MasteryPageKind.Furniture, Id = kind, Things = [.. furniture.Select(f => new MasteryThing(f.ItemId, Model.Tables.Items.Get(f.ItemId).IconPath, !IsHousingItemUnlocked(f)))] });
    }

    /// <summary>The page of a rune's recipe (UpdateMagicScrollPage).</summary>
    void FillNativeRune(int id)
    {
        Reward.Clear(); Require.Clear();
        if (Model.Tables.EnchantScrolls.FindRecipe(id) is not { } r) { Native.SetPage(null); return; }
        var results = new List<ItemInfoSlot> { Bound(Reward, r.Scroll.ItemId, r.Scroll.Rank, r.Scroll.Count) };
        foreach (var w in r.Rewards) results.Add(Bound(Reward, w.ItemId, w.Rank, w.Count));
        var needs = new List<MasteryNeed>();
        bool enough = true;
        foreach (var ing in r.Ingredients)
        {
            int have = ScrollHaveByIdOrTag(ing);
            enough &= have >= ing.Count;
            needs.Add(new(Bound(Require, ing.ItemId, ItemTooltip.ItemRank(Model.Tables.Items, ing.ItemId), ing.Count), IngredientCountText(Common, have, (uint)ing.Count), have >= ing.Count));
        }
        int slot = SelectedScrollSlot();
        Native.SetPage(new()
        {
            Kind = MasteryPageKind.Rune, Id = id, Name = ScrollName(id, r.Scroll.Rank), Gain = ClientFormat.Format(Common("s_mastery_magicscroll_list_state"), (uint)r.MaxLv),
            Icon = ScrollIcon(r), Rank = r.Scroll.Rank, Meso = r.Meso, CanCraft = enough && !craft.HasTotal, OtherJob = slot is 1 or 2 or 3 && slot != DefaultWeaponSlot(), Results = results, Needs = needs,
        });
    }
}

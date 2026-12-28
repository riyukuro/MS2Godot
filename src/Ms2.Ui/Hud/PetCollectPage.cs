using System.Globalization;
using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// TabContentsPetCollect (tabcontentspetcollect.cpp), the pet window's "petCollect" frame (label 0xcd0): the collection
/// groups of petCollectGroup.xml with the pets of each and the collected grade (CPetManager GetCountByKey) of every pet.
/// vfunc_3 (@0x140cac5c0) builds the group bar (FUN_140cac8a0), every group's list (FUN_140cacc30), the total and goes to the
/// pending group; vfunc_4 drops the preview and calls OnLeaveTap; vfunc_5 answers the pet tooltip; vfunc_6 the avatar click.
/// The preview avatar is the clicked pet's <see cref="PetPreviewAvatar"/> in the page's render target.
/// The tooltip's taming places are the pet's fields (CFieldMetaTable::GetPetFields) and active battle pet spawn event fields
/// (CGameEventValueBattlePetSpawn::GetFields) that the world map shows (the map's mapSearch flag and a world map tile).
/// </summary>
public sealed class PetCollectPage : PetSystemTab
{
    public const string Frame = "petCollect";
    public const int Label = 0xcd0;

    int group;                                              // m_nGroup

    public PetCollectPage(PetSystemDialogController owner) : base(owner) { }

    public override string Name => Frame;
    /// <summary>TabContentsPetCollect::vfunc_8 (tabcontentspetcollect.cpp:555).</summary>
    public override int TabSubIndex => 2;
    public override int LabelId => Label;
    /// <summary>m_nGroup: the group the next Show goes to.</summary>
    public int Group => group;

    GameTables Tables => c.Model?.Tables;
    string T(string key) => Tables?.Common(key) ?? "";
    string F(string key, object v) => ClientFormat.Format(T(key), v);
    string GroupName(int id) => Tables?.StringTableText(0x41, id) ?? "";

    /// <summary>GroupPets in the client's std::map order (ascending group).</summary>
    IEnumerable<KeyValuePair<int, List<uint>>> Groups()
    {
        var gp = Tables?.Pets.Collect.GroupPets;
        return gp == null ? Enumerable.Empty<KeyValuePair<int, List<uint>>>() : gp.OrderBy(k => k.Key);
    }

    /// <summary>The pets of a group as the client copies them: std::stable_sort ascending.</summary>
    static List<uint> Sorted(List<uint> pets)
    {
        var v = new List<uint>(pets);
        v.Sort();
        return v;
    }

    public override void Show(object ui)
    {
        root = ui;
        if (root == null || c.Native != null) return;
        SetupGroup();
        SetAllGroups();
        SetTotalCount();
        Host.Invoke(root, "gotoIndexFromGroupId", group);
    }

    /// <summary>vfunc_4: UnloadRenderTarget, the avatar dropped, OnLeaveTap, m_ui = 0.</summary>
    public override void Leave()
    {
        bool movie = root != null && c.Native == null;
        if (movie) Host.Invoke(root, "unloadRenderTarget");
        var a = Avatar;
        Avatar = null;
        c.DropPreview(a);
        if (movie) Host.Invoke(root, "OnLeaveTap");
        c.Native?.ClearAlbum();
        root = null;
    }

    /// <summary>The drawn window: every group with its pets, the total first, and the pet that was clicked.</summary>
    public override void FillNative(PetSystemView v)
    {
        if (root == null) return;
        var groups = new List<PetAlbumGroup>();
        if (Groups().Any()) groups.Add(new(0, T("s_pet_collect_total_category"), Pictured(0)));
        foreach (var (id, _) in Groups()) if (Tables.Pets.Collect.Find(id)) groups.Add(new(id, GroupName(id), Pictured(id)));
        v.AlbumTip = Tooltip;
        bool first = v.Album.Count == 0;
        v.SetAlbum(groups, F("s_pet_collect_collect_total_cout", TotalCount()));
        if (first) v.GoToGroup(group);
        v.SetAvatar(Avatar, v.AlbumPet == 0 ? 1 : Math.Max(1, c.CollectCount((int)v.AlbumPet)));
    }

    List<PetAlbumRow> Pictured(int id) =>
        [.. Rows(id).Select(r => new PetAlbumRow(r.Pet, Tables.Items.Get((int)Tables.Pets.Find(r.Pet).GetItemId())?.IconPath ?? "", r.Grade))];

    /// <summary>vfunc_1 (@0x140cac660): m_ui = 0, m_nGroup = 0.</summary>
    public override void Destroy()
    {
        root = null;
        group = 0;
    }

    /// <summary>GotoGroup (@0x140cad8a0): with the page shown its bar goes to the group, else it waits in m_nGroup.</summary>
    public void GotoGroup(int g)
    {
        if (root == null) group = g;
        else if (c.Native != null) c.Native.GoToGroup(g);
        else Host.Invoke(root, "gotoIndexFromGroupId", g);
    }

    /// <summary>FUN_140cac8a0: setupGroup with the total row {s_pet_collect_total_category, 0} then each GroupPets group that
    /// petCollectGroup.xml has ({table 0x41 name, id}).</summary>
    void SetupGroup()
    {
        var rows = new List<object> { Host.Obj(("tabName", T("s_pet_collect_total_category")), ("groupId", 0)) };
        var collect = Tables.Pets.Collect;
        foreach (var (id, _) in Groups())
        {
            if (!collect.Find(id)) continue;
            rows.Add(Host.Obj(("tabName", GroupName(id)), ("groupId", id)));
        }
        Host.Invoke(root, "setupGroup", rows);
    }

    /// <summary>FUN_140cacc30: the total list (FUN_140cacce0) then SetGroupData for each group.</summary>
    void SetAllGroups()
    {
        var all = Groups().ToList();
        if (all.Count != 0)
        {
            var pets = new List<object>();
            foreach (var (_, l) in all)
                foreach (var p in Sorted(l)) Row(p, pets);
            Host.Invoke(root, "setGroupData", 0, Host.Obj(("groupId", 0), ("name", T("s_pet_collect_total_category")),
                ("petArray", pets)));
        }
        foreach (var (id, _) in all) SetGroupData(id);
    }

    /// <summary>SetGroupData (@0x140cad2b0): {groupId, table 0x41 name, petArray} of one group; group 0 and unknown groups none.</summary>
    void SetGroupData(int id)
    {
        if (root == null || id == 0) return;
        if (Tables.Pets.Collect.GroupPets.TryGetValue(id, out var l) is false) return;
        var pets = new List<object>();
        foreach (var p in Sorted(l)) Row(p, pets);
        Host.Invoke(root, "setGroupData", id, Host.Obj(("groupId", id), ("name", GroupName(id)), ("petArray", pets)));
    }

    /// <summary>PC_PET_ROW: {iconPath, petID, grade} of a pet; a pet without a row or npc, or neither collected nor
    /// previewable (isCollectPreview), is left out; the icon is empty without item data.</summary>
    void Row(uint pet, List<object> into)
    {
        if (Tables.Pets.Find(pet) is not { } row) return;
        if (!c.NpcKnown(row.Id)) return;
        int grade = c.CollectCount((int)pet);
        if (grade <= 0 && !row.CollectPreview) return;
        string icon = Tables.Items.Get((int)row.GetItemId())?.IconPath ?? "";
        into.Add(Host.Obj(("iconPath", icon), ("petID", pet), ("grade", grade)));
    }

    /// <summary>The petArray rows a group would get (group 0 = every group), for the tests.</summary>
    public IReadOnlyList<(uint Pet, int Grade)> Rows(int id)
    {
        var r = new List<(uint, int)>();
        foreach (var (g, l) in Groups())
        {
            if (id != 0 && g != id) continue;
            foreach (var p in Sorted(l))
            {
                if (Tables.Pets.Find(p) is not { } row || !c.NpcKnown(row.Id)) continue;
                int grade = c.CollectCount((int)p);
                if (grade <= 0 && !row.CollectPreview) continue;
                r.Add((p, grade));
            }
        }
        return r;
    }

    /// <summary>SetTotalCount (@0x140cac6a0): the PetGroups pets with a count, as s_pet_collect_collect_total_cout.</summary>
    public int TotalCount() => Tables?.Pets.Collect.PetGroups.Keys.Count(p => c.CollectCount((int)p) != 0) ?? 0;

    void SetTotalCount()
    {
        if (root == null) return;
        Host.Invoke(root, "setTotalCount", Host.Obj(("total", F("s_pet_collect_collect_total_cout", TotalCount()))));
    }

    /// <summary>vfunc_5 (@0x140cad9a0, tabcontentspetcollect.cpp:366) "getTooltip" "collect_pet" pet: FUN_14183e9c0(
    /// s_pet_collect_pet_tooltip_pet_name(table 0x3b name), the grade or 1), the kind (type 1 battle, 0 default), the own grade's
    /// rank name, the item's levelLimit, the taming places (s_pet_collect_pet_tooltip_capture_place) and active event taming
    /// places (s_pet_collect_pet_tooltip_event_capture_place), and the bag size when slotNum is above 0; ASTooltip(1, 2) aligned 5.</summary>
    public override IDictionary<string, object> GetUserData(string name, object[] args)
    {
        if (name != "getTooltip" || args.Length < 2 || Rt.ToString(args[0]) != "collect_pet") return null;
        return Tooltip(Rt.ToUint32(args[1]));
    }

    public AsTooltip Tooltip(uint pet)
    {
        if (Tables?.Pets.Find(pet) is not { } row) return null;
        if (Tables.Items.Get((int)row.GetItemId()) is not { } item) return null;
        int grade = c.CollectCount((int)pet);
        int shown = grade == 0 ? 1 : grade;
        string name = F("s_pet_collect_pet_tooltip_pet_name", Tables.StringTableText(0x3b, row.Id));
        string tip = $"<FONT color='#{Tables.Items.TextColor(shown).ToString("x", CultureInfo.InvariantCulture)}'>{name}</FONT>";
        if (row.Type == 1) tip += T("s_pet_collect_pet_tooltip_battle_pet");
        else if (row.Type == 0) tip += T("s_pet_collect_pet_tooltip_default_pet");
        if (grade > 0) tip += F("s_pet_collect_pet_tooltip_my_grade", T($"s_word_rank_{grade:00}"));
        tip += F("s_pet_collect_pet_tooltip_limit_level", (uint)item.LevelLimit);
        // :396-418: the fields the pet is found in that the world map shows, by name, in table order
        string place = FormatPlaces(c.PetFields(pet));
        if (place.Length > 0) tip += F("s_pet_collect_pet_tooltip_capture_place", place);
        // :420-444: the active battle pet spawn event fields that the world map shows, by name, in event order
        string eventPlace = FormatPlaces(c.EventPetFields(pet));
        if (eventPlace.Length > 0) tip += F("s_pet_collect_pet_tooltip_event_capture_place", eventPlace);
        if (row.SlotNum > 0) tip += F("s_pet_collect_pet_tooltip_bag_size", row.SlotNum);
        var t = new AsTooltip()          /* ASTooltip(1, 2) */;
        t.SetTooltipAlign(5);
        return t.ApplyTextTooltip(tip) ? t : null;
    }

    string FormatPlaces(IEnumerable<uint> fields)
    {
        var sb = new System.Text.StringBuilder();
        foreach (uint f in fields)
        {
            if (!c.FieldOnWorldMap(f)) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(Tables.StringTableText(3, f) ?? "");
        }
        return sb.ToString();
    }

    /// <summary>vfunc_6 (@0x140cae560): "OnCollectAvatar"(pet), only for a pet with a row and pet item data, makes the
    /// preview avatar (UIAvatarPet; SetItemData on the one kept) and gives the preview its grade (setAvatarGrade with the
    /// count); the avatar's load (vfunc_o178_1 @0x140caec10) loads the render target, at once here. "onGotoCollect"(group)
    /// goes to the group; any other call goes to the avatar's OnAvatar* handling (vfunc_27).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        switch (name)
        {
            case "OnCollectAvatar":
            {
                if (root == null || args.Length < 1) return true;
                uint pet = Rt.ToUint32(args[0]);
                if (Tables?.Pets.Find(pet) is not { } row) return true;
                if (Tables.Items.Get((int)row.GetItemId()) is not { } item || !item.IsPetItem) return true;
                if (Avatar != null) Avatar.SetPet(row);
                else
                {
                    Avatar = new PetPreviewAvatar(row);
                    if (c.Native == null) Host.Invoke(root, "loadRenderTarget");          // LoadRenderTarget @0x140caed40
                }
                if (c.Native != null) { c.FillNative(); return true; }
                Host.Invoke(root, "setAvatarGrade", c.CollectCount((int)pet));
                return true;
            }
            case "onGotoCollect":
                if (root != null && args.Length >= 1) GotoGroup(Rt.ToInt32(args[0]));
                return true;
        }
        return Avatar != null && Avatar.OnCallback(name, args);
    }
}

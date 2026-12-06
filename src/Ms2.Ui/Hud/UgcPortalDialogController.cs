using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.WorldMap;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIUGCPortalDialog (uiugcportaldialog.cpp, UI 0x4f1f, movie uiugcportaldialog): the UGC portal cube's edit box, opened by
/// OnHomeAction kind 6 sub 0 (ReadPortal: the cube key, its name, trigger, target type and target, then the home's portal
/// names, sorted empty last). OnLoadComplete binds m_dragBar and the close button m_btnCancel, fills the target list with the
/// portal names, then setData(name, trigger, targetType, target). The movie's calls (vfunc_28): OnApply, onChangeTrigger and
/// onChangeTargetType (0 the portal names, 1 the visited maps, 2 the friends, then updateTarget(target)).
/// </summary>
public sealed class UgcPortalDialogController : UiController
{
    public const int UiId = 0x4f1f;
    /// <summary>The first row of every target list.</summary>
    public const string NoneLabel = "$s_ugcportal_label_target_list_none";
    /// <summary>OnApply's box when the name is another portal's.</summary>
    public const int DuplicateNameBox = 0xc9c;
    /// <summary>FUN_140fb1860: the worlds whose tiles the map list reads.</summary>
    public static readonly int[] MapWorlds = { 0x66, 0x67, 0x69, 0xca };

    public override string Movie => "uiugcportaldialog";
    protected override string EntityMethod => "setData";
    public override string TypeName => "UGCPortalDialog";

    public int CubeKey { get; private set; }                // m_178
    public string Name { get; private set; } = "";          // m_180
    public int Trigger { get; private set; }                // m_188
    public int TargetType { get; private set; }             // m_18c
    public string Target { get; private set; } = "";        // m_190
    public IReadOnlyList<string> Names => names;            // m_198
    readonly List<string> names = new();

    public Func<IOutPacket, bool> Send = _ => false;
    public Action OpenRequested = () => { };
    /// <summary>FUN_140d73bc0(id, 0, 0, ""): the common text box.</summary>
    public Action<int> ShowCommon = id => MessageBoxQueue.ShowCommon(id, 0, null, "");
    /// <summary>FUN_140fb1040's rows after the none row: {id, label}.</summary>
    public Func<IReadOnlyList<(string Id, string Label)>> MapRows = () => Array.Empty<(string, string)>();
    /// <summary>FUN_140fb15a0's rows after the none row: {id, label}.</summary>
    public Func<IReadOnlyList<(string Id, string Label)>> FriendRows = () => Array.Empty<(string, string)>();

    /// <summary>Unk_UgcpStrLess (@0x140fb42f0): empty names last, else ordinal string order.</summary>
    public static int CompareNames(string a, string b)
    {
        if (a.Length != 0 && b.Length == 0) return -1;
        if (a.Length == 0 && b.Length != 0) return 1;
        return string.CompareOrdinal(a, b);
    }

    /// <summary>ReadPortal (@0x140fb0290, uiugcportaldialog.cpp:120-134): keeps the fields and the sorted names, then opens.</summary>
    public void Open(HomeActionPacket.PortalSettings p)
    {
        CubeKey = p.CubeKey;
        Name = p.Name ?? "";
        Trigger = p.Trigger;
        TargetType = p.TargetType;
        Target = p.Target ?? "";
        names.Clear();
        foreach (var n in p.Names ?? Array.Empty<string>()) names.Add(n ?? "");
        names.Sort(CompareNames);
        OpenRequested();
    }

    /// <summary>
    /// FUN_140fb1040 (uiugcportaldialog.cpp:283-339): the fields of the tiles of worlds 0x66 / 0x67 / 0x69 / 0xca whose tile
    /// type is 0 (m_18) and that are visited (DAT_143ab3058), then the portal fields (GetPortalFields) that are visited, sorted
    /// by their string table 3 name (Unk_UgcpNameLess, ordinal); the client keeps duplicates. Rows: {id "{field}", label name}.
    /// </summary>
    public static List<(string Id, string Label)> BuildMapRows(WorldMapTable table, ICollection<uint> visited, Func<int, string> mapName)
    {
        var ids = new List<uint>();
        if (table != null)
        {
            foreach (int world in MapWorlds)
            {
                if (!table.Worlds.TryGetValue(world, out var tiles)) continue;
                foreach (var t in tiles)
                    if (t.TileType == 0 && visited.Contains(t.FieldId)) ids.Add(t.FieldId);
            }
            foreach (uint f in table.PortalFields)
                if (visited.Contains(f)) ids.Add(f);
        }
        string N(uint id) => mapName((int)id) ?? "";
        return ids.OrderBy(N, StringComparer.Ordinal).Select(id => (id.ToString(), N(id))).ToList();
    }

    /// <summary>FUN_140fb15a0 (uiugcportaldialog.cpp:342-368): every buddy that is a friend, in the buddy list's order, as
    /// {id "{m_48}" (unsigned), label name}.</summary>
    public static List<(string Id, string Label)> BuildFriendRows(IEnumerable<BuddyInfo> buddies) =>
        buddies.Where(b => b.IsFriend).Select(b => (((ulong)b.AccountId).ToString(), b.Name ?? "")).ToList();

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Host.Child("m_dragBar") is { } bar) Host.Invoke(Host.Entity, "setDragBar", bar);
        if (Host.Child("m_btnCancel") is { } x)
        {
            Func<object[], object> f = _ => { Close(); return null; };
            Host.Invoke(x, "addEventListener", "buttonClick", f, false, 0, false);   // BindCloseButton
        }
        FillTarget(names.Select(n => (n, n)));                                     // FUN_140fb0e30
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "setData", Name, Trigger, TargetType, Target);
    }

    /// <summary>FUN_140fb0e30 / FUN_140fb1040 / FUN_140fb15a0's combo calls: ClearItems, the none row ({label}), a row per
    /// entry, SetSelectedIndex(0), vfunc_24(true). No m_dropDownTarget: nothing.</summary>
    void FillTarget(IEnumerable<(string Id, string Label)> rows)
    {
        if (Host?.Child("m_dropDownTarget") is not { } combo) return;
        var dp = Host.Get(combo, "dataProvider");
        if (!Rt.IsNullish(dp))
        {
            Host.Invoke(dp, "cleanUp");                                                // ClearItems
            Host.Invoke(dp, "push", Host.Obj(("label", NoneLabel)));                   // AddItemRow
            foreach (var (id, label) in rows) Host.Invoke(dp, "push", Host.Obj(("id", id), ("label", label)));
        }
        Host.Set(combo, "selectedIndex", 0);                                           // SetSelectedIndex(0)
        Host.Invoke(combo, "invalidate");                                              // vfunc_24(true)
        Host.Invoke(combo, "validateNow");
    }

    /// <summary>vfunc_28 (@0x140fb07d0), compared without case: OnApply answers 1; the two change calls are handled but the
    /// client returns 0 for them (nothing else takes them).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, "OnApply")) { OnApply(); return true; }
        if (Is(name, "onChangeTrigger"))
        {
            if (args.Length > 0) Trigger = Atoi(args[0]);
            return true;
        }
        if (Is(name, "onChangeTargetType"))
        {
            if (args.Length == 0) return true;
            ChangeTargetType(Atoi(args[0]));
            return true;
        }
        return false;
    }

    /// <summary>onChangeTargetType: the type's list (0 the names, 1 the maps, 2 the friends; any other none), then updateTarget(m_190).</summary>
    public void ChangeTargetType(int type)
    {
        TargetType = type;
        switch (type)
        {
            case 0: FillTarget(names.Select(n => (n, n))); break;
            case 1: FillTarget(MapRows()); break;
            case 2: FillTarget(FriendRows()); break;
        }
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "updateTarget", Target);
    }

    /// <summary>
    /// OnApply (@0x140fb0a70, uiugcportaldialog.cpp:220-250): the m_textName text; another portal's name shows box 0xc9c and
    /// keeps the box; else the selected row's "id" of m_dropDownTarget (empty without one) and HomeAction 6 / 0 with the cube,
    /// name, trigger, target type and that id, and the box closes.
    /// </summary>
    void OnApply()
    {
        string text = Host?.Child("m_textName") is { } t ? Rt.ToString(Host.Get(t, "text")) : "";
        string id = "";
        if (Host?.Child("m_dropDownTarget") is { } combo)
        {
            int sel = (int)Rt.ToNumber(Host.Get(combo, "selectedIndex"));
            var dp = Host.Get(combo, "dataProvider");
            if (sel >= 0 && !Rt.IsNullish(dp) && sel < (int)Rt.ToNumber(Host.Get(dp, "length")))
            {
                var row = Host.Invoke(dp, "requestItemAt", sel);                       // ASDataProvider::GetItemAt
                if (!Rt.IsNullish(row) && Host.Get(row, "id") is { } v && !Rt.IsNullish(v)) id = Rt.ToString(v);
            }
        }
        Apply(text, id);
    }

    /// <summary>OnApply after the movie reads: the duplicate check, then the send and the close.</summary>
    public void Apply(string name, string targetId)
    {
        name ??= "";
        if (names.Any(n => n == name)) { ShowCommon(DuplicateNameBox); return; }
        Send(new HomeActionPortalSet(CubeKey, name, (byte)Trigger, (byte)TargetType, targetId ?? ""));
        Close();
    }

    static int Atoi(object o)
    {
        string s = Rt.ToString(o).TrimStart();
        int i = 0, sign = 1, v = 0;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) { if (s[i] == '-') sign = -1; i++; }
        while (i < s.Length && char.IsAsciiDigit(s[i])) v = unchecked(v * 10 + (s[i++] - '0'));
        return sign * v;
    }

    static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

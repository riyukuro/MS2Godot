using Ms2.Avm2;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIHouseDemolishDialog (UI 0x4ea1, uihousedemolishdialog, unit_14134fc90.cpp): the outdoor plot's building panel, the own
/// buildings' count against the plot's limit and the key that takes a building down. It has no callbacks (the AS class
/// HouseDemolishDialog only lays out m_textField and m_textKey). The game scene's open list loads it hidden (uiservice.cpp:736;
/// the ctor clears m_58 and sets SetFlag(0, 1)), and the cube map service's 200 ms tick shows it while the local pc stands by an
/// own plot with cubes outside a house, else hides it (FUN_1410ca170, cubemapinformationservice_3.cpp:5018-5023).
/// </summary>
public sealed class HouseDemolishDialogController : UiController
{
    public const int UiId = 0x4ea1;
    /// <summary>FormatStringId 0x700: the building line (count, limit).</summary>
    public const int CountText = 0x700;
    /// <summary>The action whose key the panel names (GetActionKeyName(0x493ed, 0)).</summary>
    public const int DemolishAction = 0x493ed;
    /// <summary>The game option whose change re-reads the key (NotifyChangeGameOptionInput m_nOption 9).</summary>
    public const int KeyOption = 9;
    /// <summary>vfunc_15's dirty refresh period (m_tick.Check(300)).</summary>
    public const int RefreshMs = 300;
    /// <summary>Refresh's flags: 1 the count line, 2 the key.</summary>
    public const int DirtyCount = 1, DirtyKey = 2;

    public override string Movie => "uihousedemolishdialog";
    protected override string EntityMethod => "configUI";
    const string EntityClass = "scaleform.ms2.controls.dialog.HouseDemolishDialog";
    /// <summary>The class only overrides CLIK's protected configUI, so its entity is found by its class.</summary>
    public override AsObject FindEntity() => FindByClass(EntityClass);
    public override string TypeName => "HouseDemolishDialog";
    /// <summary>The ctor's SetFlag(0, 1).</summary>
    public override bool AlwaysOn => true;
    /// <summary>The ctor's m_58 = 0: loaded hidden until <see cref="Show"/>.</summary>
    public override bool VisibleOnLoad => false;
    protected override bool ShownByDialogLoad => false;

    /// <summary>The field is indoors (CFieldDataCli::IsIndoor); the count line is only written outdoors.</summary>
    public Func<bool> Indoor = () => true;
    /// <summary>FUN_1410d27c0(own account, 0): the own plot's buildings and its building limit; null without a local pc.</summary>
    public Func<(int Count, int Limit)?> BuildingCount = () => null;
    /// <summary>CKeyTable::GetActionKeyName(action, 0).</summary>
    public Func<int, string> ActionKeyName = _ => "";
    /// <summary>The format string table (FormatStringId).</summary>
    public Func<int, string> Common = MessageBoxData.Common;

    /// <summary>m_bShown.</summary>
    public bool Shown { get; private set; }
    /// <summary>m_bRefreshed: a first refresh ran.</summary>
    public bool Refreshed { get; private set; }
    /// <summary>m_nDirty.</summary>
    public int Dirty { get; private set; }
    double sinceTick;

    /// <summary>OnLoadComplete (@0x1413500a0): UIDialog's, then the option input and building count notifies, which the host's
    /// <see cref="OnGameOptionInput"/> and <see cref="OnBuildingCount"/> stand for.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Host?.Entity != null) Host.SetVisible(Host.Entity, Shown);
    }

    /// <summary>vfunc_43 (@0x141350260): the entity aligned top centre (vfunc_2(1, 0, 0)).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Host?.Entity != null) Host.Align(Host.Entity, 1, 0, 0);
    }

    /// <summary>Show (@0x1413503b0): shown once; the first show refreshes both lines, a later one marks them dirty.</summary>
    public void Show()
    {
        if (Shown) return;
        Shown = true;
        if (Host?.Entity != null) Host.SetVisible(Host.Entity, true);
        if (!Refreshed) Refresh(DirtyCount | DirtyKey);
        else Dirty |= DirtyCount | DirtyKey;
    }

    /// <summary>Hide (@0x141350440).</summary>
    public void Hide()
    {
        if (!Shown) return;
        Shown = false;
        if (Host?.Entity != null) Host.SetVisible(Host.Entity, false);
    }

    /// <summary>vfunc_15 (@0x141350320): while shown and dirty, the dirty lines are refreshed once 300 ms passed.</summary>
    public void Tick(double deltaMs)
    {
        sinceTick += deltaMs;
        if (Host?.Entity == null || !Shown || Dirty == 0) return;
        if (sinceTick < RefreshMs) return;
        sinceTick = 0;
        Refresh(Dirty);
        Dirty = 0;
    }

    /// <summary>
    /// Refresh (@0x141350490): nothing before the movie or while hidden. Flag 1 outdoors writes 0x700 with the own plot's count
    /// and limit into m_textField (with a local pc); flag 2 writes the demolish action's key into m_textKey.
    /// </summary>
    public void Refresh(int flags)
    {
        if (Host?.Entity == null || !Shown || flags == 0) return;
        if ((flags & DirtyCount) != 0 && !Indoor() && BuildingCount() is { } n && Host.Child("m_textField") is { } text)
            Host.Set(text, "htmlText", ClientFormat.Format(Common(CountText) ?? "", n.Count, n.Limit));
        if ((flags & DirtyKey) != 0 && Host.Child("m_textKey") is { } key)
            Host.Set(key, "htmlText", ActionKeyName(DemolishAction) ?? "");
        Refreshed = true;
    }

    /// <summary>OnNotifyChangeGameOptionInput (@0x141350770): option 9 marks the key dirty while shown.</summary>
    public void OnGameOptionInput(int option)
    {
        if (Host?.Entity == null || !Shown || option != KeyOption) return;
        Dirty |= DirtyKey;
    }

    /// <summary>OnNotifyChangeUIBuildingCount (@0x141350810): an item id of 0 or a building (type 6 subtype 4, FUN_14053f9c0)
    /// marks the count dirty while shown.</summary>
    public void OnBuildingCount(int itemId, bool isBuilding)
    {
        if (Host?.Entity == null || !Shown) return;
        if (itemId == 0 || isBuilding) Dirty |= DirtyCount;
    }

    /// <summary>FUN_14053f9c0 (@0x14053f9c0, itemdata.cpp:1941) through CItemData::FUN_14053d940 (:1062): type 6, subtype 4.</summary>
    public static bool IsBuilding(int type, int subtype) => type == 6 && subtype == 4;

    /// <summary>
    /// FUN_1410ca170's panel rule (:5018-5023): shown when the field has no house owner (f1c0, FUN_1410c3180() == 0: not in
    /// a house) and a group near the pc is an own plot with cubes (FUN_1410ca900); else hidden. The scan is skipped (the panel
    /// left as it is) without a local pc and in cube mode 1.
    /// </summary>
    public static bool ShowsFor(long houseOwner, bool ownGroupNear) => houseOwner == 0 && ownGroupNear;
}

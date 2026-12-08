using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIInteriorBuildDialog (uiinteriorbuilddialog.cpp, UI 0x4ee8, movie uiinteriorbuilddialog): the box a UGCMapPackage item
/// opens (UGCMapPackage @0x140d224d0, unit_140d1ae30_itemfunctiondispatch.cpp:1317: FUN_140f4b4c0(item uid), which keeps
/// the uid in m_178 and opens the dialog). OnLoadComplete is UIDialog's then SetData; the close (vfunc_67) sets the uid back
/// to 0. The movie's one call (vfunc_28 @0x140f4b580) is OnUseItem; it answers 1.
/// </summary>
public sealed class InteriorBuildDialogController : UiController, IMessageBoxListener
{
    public const int UiId = 0x4ee8;
    /// <summary>OnUseItem's boxes (FUN_140d73bc0 common ids).</summary>
    public const int NotHomeBox = 0xb8e, NoPackageBox = 0xb8f, NotOwnerBox = 0xb90, NoUgcMapBox = 0xb92, NoIndoorSizeBox = 0xb93,
        SizeDifferentBox = 0xb9d, NotEmptyBox = 0xb9e;
    /// <summary>The tags of the two yes / no boxes OnMessage answers.</summary>
    public const string SizeDifferentTag = "indoorSizeDifferent", NotEmptyTag = "indoorEmpty";
    /// <summary>SetData's common strings: packageName (with the item name), packageDesc, installName, installDesc (with the
    /// package's indoor size).</summary>
    public const int PackageNameText = 0x6ed, PackageDescText = 0x6ee, InstallNameText = 0x6ef, InstallDescText = 0x6f0;

    public override string Movie => "uiinteriorbuilddialog";
    protected override string EntityMethod => "alignment";
    public override string TypeName => "InteriorBuildDialog";

    /// <summary>m_178: the package item's uid, 0 for none.</summary>
    public long ItemUid { get; private set; }

    /// <summary>Unk_Inventory::FindItemByUid: an inventory item by uid.</summary>
    public Func<long, Item> Find = _ => null;
    /// <summary>GetUGCMapPackageData(name)->m_strIndoorSizeType: null when there is no such package.</summary>
    public Func<string, string> PackageIndoorSize = _ => null;
    /// <summary>CFieldData::FUN_140374410(GetFieldId()): the field's map type is 3 (a home).</summary>
    public Func<bool> FieldIsHome = () => false;
    /// <summary>The house service's owner (FUN_1410c3180) is the own account (DAT_143ab2820).</summary>
    public Func<bool> OwnsHouse = () => false;
    /// <summary>GetUGCMap(GetFieldId())->groups[1].indoorSizeType: null without the map or its group 1.</summary>
    public Func<string> PlotIndoorSize = () => null;
    /// <summary>The house service's FUN_1410c3470 (f2f8) and FUN_1410c34b0 (f2fc), each taken as an unsigned char.</summary>
    public Func<(int Width, int Length)> HouseSize = () => (0, 0);
    /// <summary>FUN_1410d2ee0: the house service's placed cubes (fb8) are empty.</summary>
    public Func<bool> HouseEmpty = () => true;
    /// <summary>FUN_140a63880: the item used with an argument (ItemUseRequest).</summary>
    public Action<long, string> UseItem = (_, _) => { };
    /// <summary>FUN_140d73bc0(id, type, listener, tag): the common text box.</summary>
    public Action<int, int, IMessageBoxListener, string> ShowCommon = (id, type, l, tag) => MessageBoxQueue.ShowCommon(id, type, l, tag);
    /// <summary>GetStringCommon by id.</summary>
    public Func<int, string> Text;
    /// <summary>CItem::FUN_140527b10: the item's name (null uses <see cref="ItemTooltip.FormatName"/>).</summary>
    public Func<Item, string> ItemName;

    string T(int id) => Text != null ? Text(id) ?? "" : Model?.Tables.Common(id) ?? "";
    string NameOf(Item item) => ItemName != null ? ItemName(item) ?? "" : Model != null ? ItemTooltip.FormatName(Model.Tables, item) : "";

    /// <summary>FUN_140f4b4c0 (@0x140f4b4c0): the uid kept (the opener opens the dialog).</summary>
    public void SetItem(long uid) => ItemUid = uid;

    /// <summary>vfunc_67 (@0x140f4b520): UIDialog's close, then the uid back to 0.</summary>
    public override void Close()
    {
        base.Close();
        ItemUid = 0;
    }

    /// <summary>The package name: item function argument 0 (FUN_1408d21c0(0, "")) as a narrow string; empty without one.</summary>
    static string PackageOf(Item item) => item?.Data is { FunctionArgs.Count: > 0 } d ? d.FunctionArgs[0] ?? "" : "";

    /// <summary>OnLoadComplete (@0x140f4b550): UIDialog's, then SetData.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Host?.Entity == null) return;
        if (Data() is { } d)
            Host.Invoke(Host.Entity, "setData", Host.Obj(("itemMovie", d.ItemMovie), ("packageName", d.PackageName),
                ("packageDesc", d.PackageDesc), ("installName", d.InstallName), ("installDesc", d.InstallDesc)));
    }

    /// <summary>
    /// SetData (@0x140f4b7d0, uiinteriorbuilddialog.cpp): nothing without the item, its data or its package; else the
    /// item's movie, packageName FormatStringId(0x6ed, item name), packageDesc 0x6ee, installName 0x6ef and installDesc
    /// 0x6f0 formatted with the package's indoor size.
    /// </summary>
    public (string ItemMovie, string PackageName, string PackageDesc, string InstallName, string InstallDesc)? Data()
    {
        if (Find(ItemUid) is not { Data: { } data } item) return null;
        if (PackageIndoorSize(PackageOf(item)) is not { } size) return null;
        return (data.Movie ?? "", ClientFormat.Format(T(PackageNameText), NameOf(item)), T(PackageDescText), T(InstallNameText),
            ClientFormat.Format(T(InstallDescText), size));
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (!string.Equals(name, "OnUseItem", StringComparison.OrdinalIgnoreCase)) return false;
        OnUseItem();
        return true;
    }

    /// <summary>
    /// OnUseItem (@0x140f4bc40): without the item nothing. Not a home field: box 0xb8e. No argument, an empty package name or
    /// no package: 0xb8f. The house not the own account's: 0xb90. No UGC map for the field or no group 1: 0xb92. Group 1
    /// without an indoor size: 0xb93. The package size (XmlSplit on "x") with fewer than three parts, or wider (part 0) or
    /// longer (part 2) than the house: the yes / no box 0xb9d "indoorSizeDifferent". A house with placed cubes: the yes / no
    /// box 0xb9e "indoorEmpty". Else the item used with "false" and the dialog closed.
    /// </summary>
    public void OnUseItem()
    {
        var item = Find(ItemUid);
        if (item == null) return;
        if (!FieldIsHome()) { ShowCommon(NotHomeBox, 0, null, ""); return; }
        string name = PackageOf(item);
        if (name.Length == 0) { ShowCommon(NoPackageBox, 0, null, ""); return; }
        string package = PackageIndoorSize(name);
        if (package == null) { ShowCommon(NoPackageBox, 0, null, ""); return; }
        if (!OwnsHouse()) { ShowCommon(NotOwnerBox, 0, null, ""); return; }
        string plot = PlotIndoorSize();
        if (plot == null) { ShowCommon(NoUgcMapBox, 0, null, ""); return; }
        if (plot.Length == 0) { ShowCommon(NoIndoorSizeBox, 0, null, ""); return; }
        var (w, l) = HouseSize();
        int width = (byte)w, length = (byte)l;
        var size = Split(package);
        if (size.Count < 3 || width < size[0] || length < size[2]) { ShowCommon(SizeDifferentBox, 1, this, SizeDifferentTag); return; }
        if (!HouseEmpty()) { ShowCommon(NotEmptyBox, 1, this, NotEmptyTag); return; }
        UseItem(ItemUid, "false");
        if (Host != null) Close();
    }

    /// <summary>XmlSplit(text, ints, "x"): the parts between the separators, empty ones skipped, each atoi.</summary>
    public static List<int> Split(string text)
    {
        var list = new List<int>();
        foreach (var part in (text ?? "").Split('x', StringSplitOptions.RemoveEmptyEntries)) list.Add(Atoi(part));
        return list;
    }

    static int Atoi(string s)
    {
        int i = 0, sign = 1, v = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) { if (s[i] == '-') sign = -1; i++; }
        while (i < s.Length && char.IsAsciiDigit(s[i])) v = unchecked(v * 10 + (s[i++] - '0'));
        return sign * v;
    }

    /// <summary>
    /// OnMessage (@0x140f4b5f0): a box answer. Yes (0) on either size box uses the item with "true" (without the item it
    /// stops there and the dialog stays); any answer then closes the box and the dialog. Returns 0 (the box closes).
    /// </summary>
    public bool OnMessageBox(MessageBoxController sender, int button, string tag)
    {
        if (button == 0 && (tag == SizeDifferentTag || tag == NotEmptyTag))
        {
            if (Find(ItemUid) == null) return false;
            UseItem(ItemUid, "true");
        }
        if (Host != null) Close();
        else ItemUid = 0;
        return false;
    }
}

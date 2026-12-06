using Ms2.Ui.Items;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Hud;

/// <summary>
/// The item rename box. FUN_141405440 @0x141405440 (invenslot.cpp:579) opens a type 10 box of common string 0xcd2 whose answer is
/// UIInventoryDialog::FUN_14199b4e0 (uiinventorydialog.cpp:1396-1436); the answer sends NameChange (i64 item uid, the new name).
/// Callers: InvenSlot's double click (invenslot.cpp:782) opens it for a cube texture item without a ugc id whose look is in state 2
/// (CItem::FUN_140525fc0 -> CItemUgc::FUN_1406321d0 -> CUgcItemLook::FUN_140893520, m_n60 == 2, cugcitemlook.h:24); see DoubleClick.
/// BlueprintImport @0x140d1f6d0 opens it for a blueprint with ugc uid 0 under the same predicate
/// (unit_140d1ae30_itemfunctiondispatch.cpp:993; CUgcItemLook::FUN_140893520, ugcdef.cpp:1578).
/// </summary>
public sealed partial class InventoryController
{
    /// <summary>Sends NameChange (the client's SendOp NameChange).</summary>
    public Action<IOutPacket> SendItemRename;
    /// <summary>CBanTextChecker::FUN_140225630(name, message): its message, null when the name passes.</summary>
    public Func<string, string> ItemNameError = _ => null;

    public const int ItemRenameTextId = 0xcd2, ItemRenameSameId = 0xe7, ItemRenameMaxLength = 0xc, ItemRenameNameLimit = 0x20;

    /// <summary>Whether the inventory dialog is closed (UIDialog::vfunc_55); null reads <see cref="UiController.IsClosed"/>.</summary>
    public Func<bool> InventoryClosed;

    /// <summary>FUN_141405440: the rename box of the item, shown at once, only while the inventory dialog is open
    /// (UIDialog::FUN_141924630 = vfunc_55() == 0, invenslot.cpp:587); its answer is the inventory's.</summary>
    public void OpenItemRename(Item item)
    {
        if (item == null || Model == null || (InventoryClosed?.Invoke() ?? IsClosed)) return;
        var box = MessageBoxQueue.Create(10, Model.Tables.Common(ItemRenameTextId) ?? "", null, "");
        box.Append(item.Uid);
        box.AddStringArg(ItemName(item));
        box.SetInput(2, "", ItemRenameMaxLength, 0, 0);
        box.Callback = OnItemRename;
        ShowBox(box);
    }

    /// <summary>
    /// FUN_14199b4e0 (uiinventorydialog.cpp:1396-1436): any button but 0 closes. The typed text with ',' trimmed; empty or 0x20 characters
    /// and over: the box stays. A name the check refuses: its message under the input, the box stays. A name unlike the old one is sent
    /// and the box closes; the same name shows common string 0xe7 and the box stays.
    /// </summary>
    bool OnItemRename(int button, MessageBoxData box)
    {
        if (button != 0) return true;
        long uid = box.ArgLong(0, 0);
        string old = box.ArgString(1, "");
        string name = (box.ClickedTag ?? "").Trim(',');
        if (name.Length == 0 || name.Length >= ItemRenameNameLimit) return false;
        if (ItemNameError(name) is { } error)
        {
            UpdateBoxError?.Invoke(error);
            return false;
        }
        if (old == name)
        {
            UpdateBoxError?.Invoke(Model.Tables.Common(ItemRenameSameId) ?? "");
            return false;
        }
        SendItemRename?.Invoke(new ItemNameChangeRequest(uid, name));
        return true;
    }
}

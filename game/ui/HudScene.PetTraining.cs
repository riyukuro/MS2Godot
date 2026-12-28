using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The pet training window: UIItemPetTrainingDialog (0x4f12) as <see cref="ItemPetTrainingDialogController"/>, opened by using a
/// "PetTraining" item (@0x140d21f50) and done by ResponsePet 0xD. Live only.
/// </summary>
public partial class HudScene
{
    ItemPetTrainingDialogController petTraining;   // from open until the close
    readonly ScrollStage petTrainingStage = new(); // its view, from open until the unload

    bool PetTrainingOpen => petTraining != null && !petTraining.IsClosed;

    /// <summary>PetTraining's open: SetOwner(the item's uid), then the movie.</summary>
    void OpenPetTraining(Item item)
    {
        if (PetTrainingOpen) return;
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("pet training: needs the live session"); return; }
        OpenPetTraining(live, new(item.Uid));
    }

    void OpenPetTraining(Ms2Godot.Net.LiveSession live, ItemScrollController.Held held)
    {
        var tables = hudModel.Tables;
        var c = new ItemPetTrainingDialogController
        {
            TakeOver = held,
            BagItems = () => BagOf(live, Pets),
            UseItem = (uid, arg) => live.Inventory?.RequestUse?.Invoke(uid, arg),
            Find = uid => live.Items.Get(uid) is { } e ? InventoryController.ToItem(e, tables.Items) : null,
            Notice = SystemNoticeText,
            Text = key => tables.Common(key) ?? key,
            ShiftHeld = () => Input.IsKeyPressed(Key.Shift),
        };
        c.SetOwner(held.Scroll);
        live.PetTrainingCompleted += c.OnTrainingComplete;
        c.Closed += () => live.PetTrainingCompleted -= c.OnTrainingComplete;
        ShowPetTraining(c, now => OpenPetTraining(live, now));
    }

    void ShowPetTraining(ItemPetTrainingDialogController c, Action<ItemScrollController.Held> again) => ShowItemScroll(petTrainingStage, petTraining = c, again);

    /// <summary>HandleTrainingBindPetButton's answer (uimessagebox.cpp:1751) on the open window.</summary>
    bool PetTrainingBindPet(int button, long itemUid) =>
        Ms2Godot.Net.LiveSession.Instance is { } live && hudModel.HasLocalPlayer
        && ItemPetTrainingDialogController.AnswerBindPet(petTraining,
            uid => live.Items.Get(uid) is { } e ? InventoryController.ToItem(e, hudModel.Tables.Items) : null, button, itemUid);

    // ---- the scripted live run's hooks -----------------------------------------------------------------------------------

    /// <summary>The open window: its offset, the pet on the slot, the preview level and done; null when not open.</summary>
    public (long Offset, long Pet, int Level, bool Done)? PetTrainingScripted() =>
        PetTrainingOpen ? (petTraining.OffsetExp, petTraining.Pet?.Uid ?? 0, petTraining.Preview?.Level ?? 0, petTraining.Done) : null;

    /// <summary>The bag pet <paramref name="uid"/> dropped on the slot (FUN_140e58300).</summary>
    public bool PetTrainingDropScripted(long uid)
    {
        if (!PetTrainingOpen) return false;
        petTraining.DropPet(uid);
        return petTraining.Pet?.Uid == uid;
    }

    /// <summary>The confirm button (onClickConfirm).</summary>
    public bool PetTrainingConfirmScripted() => PetTrainingOpen && petTraining.OnClickConfirm();

    public bool PetTrainingCloseScripted()
    {
        if (!PetTrainingOpen) return false;
        petTraining.Close();
        return true;
    }
}

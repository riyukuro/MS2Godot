using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemPetBoxDialog (0x4f2c, <see cref="ItemPetBoxDialogController"/>), the pet box OpenPetBox opens (@0x140d222f0:
/// GetItemUseDialog(0x4f2c), open: nothing; else SetBoxItemId and open). Live only. The server's ItemScript mode 1 goes to it
/// while it is open (its vfunc_79). The not enough box's yes opens dialog 0x4ec1, the Merat market (FUN_140e4fc50: OpenDialog).
/// </summary>
public partial class HudScene
{
    ItemPetBoxDialogController petBox;
    MovieDialog petBoxMovie;
    Action<ItemScriptBoxResult> petBoxAnswer;

    bool PetBoxOpen => petBox != null && !petBox.IsClosed;

    /// <summary>OpenPetBox's open: the dialog with the box item's id, loaded.</summary>
    void OpenPetBoxDialog(Item item)
    {
        if (PetBoxOpen) return;
        var live = Ms2Godot.Net.LiveSession.Instance;
        ClosePetBoxMovie();
        var c = new ItemPetBoxDialogController
        {
            TagCount = tag => inventory?.BagCountOfTag(tag) ?? 0,
            FindByTag = tag => inventory?.FindFirstByTag(tag),
            RequestUse = (box, mode) => inventory?.FunctionUse(box, mode) ?? false,
            Self = () => inventory?.Wearer?.Invoke() is { } me ? (me.JobGroup, me.Gender) : null,
            PlaySound = key => FieldAudio.Instance?.PlayUi(key),
            ShowBox = box => MessageBoxQueue.Show(box),
            OpenDialog = id =>
            {
                if (id == ItemPetBoxDialogController.ShopLinkDialogId) OpenMeratMarket();
                else GD.Print($"pet box: dialog 0x{id:x} is not in this HUD");
            },
        };
        c.Unloaded += ClosePetBoxMovie;
        c.SetBoxItemId(item.ItemId);
        petBox = c;
        Action<ItemScriptBoxResult> answer = r => c.OnResult(r);
        petBoxAnswer = answer;
        if (live != null) live.ItemScriptBoxResulted += answer;
        petBoxMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"pet box: item {item.ItemId} load={petBoxMovie.Loaded}");
        uiRoot.AddChild(petBoxMovie);
    }

    void ClosePetBoxMovie()
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        if (live != null && petBoxAnswer != null) live.ItemScriptBoxResulted -= petBoxAnswer;
        petBoxAnswer = null;
        if (petBoxMovie == null) return;
        var m = petBoxMovie;
        petBoxMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    /// <summary>The open pet box: its box item, sent, the result slots bound, the pet cards shown; null when it is not open.</summary>
    public (int Box, bool Sent, int Slots, int Cards)? PetBoxScripted() =>
        PetBoxOpen ? (petBox.BoxItemId, petBox.Sent, petBox.SlotBinds.Count, petBox.Cards.Count) : null;

    /// <summary>The pet box's single (0) or multi (1) open button, with the skip effect checked so the use goes out at once.</summary>
    public bool PetBoxOpenScripted(int mode)
    {
        if (!PetBoxOpen) return false;
        petBox.OnSelectMode(mode);
        petBox.SendOpenBox();   // the "open" animation's onSendOpenBox
        return true;
    }

    public bool PetBoxCloseScripted()
    {
        if (!PetBoxOpen) return false;
        petBox.Close();
        return true;
    }
}

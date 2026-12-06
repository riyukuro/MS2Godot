using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemAutoUseOptionDialog (0x4ef4), the pet's auto-use rows, with its C++ side as <see cref="ItemAutoUseOptionController"/>.
/// The client opens it from the pet info tab's PetInfoSkill::OnAutoItemUse (tabcontentspetinfo.cpp:913); <see cref="OpenItemAutoUse"/>
/// is that open (the pet window's <see cref="PetSystemDialogController.OpenAutoItemUse"/>). Its rows find their items through
/// CPetManager::FindItemById / CountItems: the pet bag first, then the inventory.
/// </summary>
public partial class HudScene
{
    ItemAutoUseOptionController itemAutoUse;
    MovieDialog itemAutoUseMovie;

    bool ItemAutoUseOpen => itemAutoUse != null && !itemAutoUse.IsClosed;

    /// <summary>CUIService::OpenDialog(0x4ef4): opens only a closed dialog.</summary>
    internal bool OpenItemAutoUse()
    {
        if (ItemAutoUseOpen) return true;
        if (itemAutoUseMovie != null) { itemAutoUseMovie.Host.Unload(); itemAutoUseMovie.QueueFree(); itemAutoUseMovie = null; }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new ItemAutoUseOptionController
        {
            Saved = () => live?.Pets.Options ?? System.Array.Empty<Ms2.Net.Packets.PetOption>(),
            Send = p => live?.SendPetOptions(p),
            HasPet = () => live?.Pets.Loot != null,
            SwapSaved = (a, b) => live?.Pets.SwapOptions(a, b),
            FindPetItem = id => PetBagItemById(live, id),
            CountPetItems = id => PetBagCount(live, id),
            FindPetItemByUid = uid => live?.Pets.Inventory?.ItemByUid(uid) is { } e ? InventoryController.ToItem(e, hudModel.Tables.Items) : null,
            ItemSoundById = id => PlayItemSound(hudModel.Tables.Items.Get(id)),
        };
        c.Unloaded += () =>
        {
            itemAutoUseMovie?.Host.Unload(); itemAutoUseMovie?.QueueFree(); itemAutoUseMovie = null;
        };
        itemAutoUse = c;
        itemAutoUseMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        if (Ms2Godot.Net.LiveSession.LiveCheck) GD.Print($"item auto use: load={itemAutoUseMovie.Loaded}");
        uiRoot.AddChild(itemAutoUseMovie);
        return itemAutoUseMovie.Loaded;
    }

    /// <summary>CPetManager::FindItemById (@0x140c892c0): the pet bag's item of the id, else the inventory's (FUN_140a5e2e0).</summary>
    Ms2.Ui.Items.Item PetBagItemById(Ms2Godot.Net.LiveSession live, int id)
    {
        if (id == 0 || live == null) return null;
        var found = FirstOfId(live.Pets.Inventory?.All, id) ?? FirstOfId(live.Items.All, id);
        return found != null ? InventoryController.ToItem(found, hudModel.Tables.Items) : null;
    }

    static Ms2.Net.Packets.EquipItem FirstOfId(System.Collections.Generic.IEnumerable<Ms2.Net.Packets.EquipItem> items, int id)
    {
        if (items == null) return null;
        foreach (var e in items)
            if (e.Id == id) return e;
        return null;
    }

    /// <summary>CPetManager::CountItems(id, 0) (@0x140c89440): the pet bag's count of the id plus the inventory's (FUN_140a5f180).</summary>
    static int PetBagCount(Ms2Godot.Net.LiveSession live, int id)
    {
        if (live == null) return 0;
        int n = live.Items.CountById(id, 0);
        if (live.Pets.Inventory is { } bag)
            foreach (var e in bag.All)
                if (e.Id == id) n += e.Amount;
        return n;
    }

    internal bool OpenItemAutoUseScripted() => OpenItemAutoUse() && ItemAutoUseOpen;

    /// <summary>The live run's step: the dropdown of a row set to a threshold row through the movie's own list, then OK.</summary>
    internal bool ApplyItemAutoUseScripted(int row, int selected)
    {
        if (!ItemAutoUseOpen) return false;
        return itemAutoUse.SelectRow(row, selected) && itemAutoUse.OnCallback("onclickok", System.Array.Empty<object>());
    }
}

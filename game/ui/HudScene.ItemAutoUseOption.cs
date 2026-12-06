using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemAutoUseOptionDialog (0x4ef4), the pet's auto-use rows, with its C++ side as <see cref="ItemAutoUseOptionController"/>.
/// The client opens it from the pet info tab's PetInfoSkill::OnAutoItemUse (tabcontentspetinfo.cpp:913), a tab that is not a
/// controller here yet (STILL-OPEN); <see cref="OpenItemAutoUse"/> is the open the tab's button makes.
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

    internal bool OpenItemAutoUseScripted() => OpenItemAutoUse() && ItemAutoUseOpen;

    /// <summary>The live run's step: the dropdown of a row set to a threshold row through the movie's own list, then OK.</summary>
    internal bool ApplyItemAutoUseScripted(int row, int selected)
    {
        if (!ItemAutoUseOpen) return false;
        return itemAutoUse.SelectRow(row, selected) && itemAutoUse.OnCallback("onclickok", System.Array.Empty<object>());
    }
}

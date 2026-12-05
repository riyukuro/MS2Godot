using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemGetOptionDialog (0x4e6c), the auto-loot options, with its C++ side as <see cref="ItemGetOptionDialogController"/>:
/// the inventory's onClickItemOption opens it in mode 1 on the character options' autoLooting block
/// (<see cref="Ms2Godot.GameOptions.AutoLoot"/>); mode 0, the pet's, loads the pet manager's flags.
/// </summary>
public partial class HudScene
{
    ItemGetOptionDialogController itemGetOption;     // from open until the close
    MovieDialog itemGetOptionMovie;                  // the movie, from open until the unload

    bool ItemGetOptionOpen => itemGetOption != null && !itemGetOption.IsClosed;

    /// <summary>SetMode(mode), then CUIService::OpenDialog(0x4e6c): opens only a closed dialog.</summary>
    void OpenItemGetOption(int mode)
    {
        if (ItemGetOptionOpen) return;
        if (itemGetOptionMovie != null) { itemGetOptionMovie.Host.Unload(); itemGetOptionMovie.QueueFree(); itemGetOptionMovie = null; }
        var c = new ItemGetOptionDialogController
        {
            Mode = mode,
            Saved = () => Ms2Godot.GameOptions.AutoLoot,
            SaveCharacterSettings = Ms2Godot.GameOptions.SaveCharacterSettings,
            Feature = hudModel.IsFeatureEnabled,
            RegionCn = Ms2Godot.GameOptions.RegionCn,
            PetFlags = () => Ms2Godot.Net.LiveSession.Instance?.Pets.Loot,
            SendPetFlags = f => Ms2Godot.Net.LiveSession.Instance?.SendPetFlags(f),
        };
        c.Unloaded += () =>
        {
            itemGetOptionMovie?.Host.Unload(); itemGetOptionMovie?.QueueFree(); itemGetOptionMovie = null;
        };
        itemGetOption = c;
        itemGetOptionMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        if (Ms2Godot.Net.LiveSession.LiveCheck) GD.Print($"item get option: mode {mode} load={itemGetOptionMovie.Loaded}");
        uiRoot.AddChild(itemGetOptionMovie);
    }

    /// <summary>The live run's pet option step: opens the dialog in mode 0 (the bag's pet info button), true when it is open.</summary>
    internal bool OpenPetOptionScripted() { OpenItemGetOption(0); return ItemGetOptionOpen; }

    /// <summary>The live run's pet option step: the check boxes named in <paramref name="on"/> (slash separated: equip, consume, etc,
    /// gemstone, meso, merat, token, other, pet) on and the rest off through the dialog's own callbacks, then OK.</summary>
    internal bool ApplyPetOptionScripted(string on)
    {
        if (!ItemGetOptionOpen) return false;
        var names = new System.Collections.Generic.HashSet<string>(on.Split('/', System.StringSplitOptions.RemoveEmptyEntries));
        foreach (var n in new[] { "equip", "consume", "etc", "gemstone", "meso", "merat", "token", "other", "pet" })
            itemGetOption.OnCallback("oncheck" + n, new object[] { names.Contains(n) });
        return itemGetOption.OnCallback("onclickok", System.Array.Empty<object>());
    }
}

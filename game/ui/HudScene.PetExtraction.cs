using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The pet extraction window: UIPetExtractionScrollDialog (0x4f4a) as <see cref="PetExtractionScrollDialogController"/>, opened by
/// using a "PetExtraction" scroll and answered by PetSkinBadge. Live only.
/// </summary>
public partial class HudScene
{
    PetExtractionScrollDialogController petExtraction;  // from open until the close
    MovieDialog petExtractionMovie;                     // the movie, from open until the unload

    bool PetExtractionOpen => petExtraction != null && !petExtraction.IsClosed;

    /// <summary>PetExtraction (@0x140d21a10): SetScrollUid(the scroll's uid), then the open.</summary>
    void OpenPetExtraction(Item scroll)
    {
        if (PetExtractionOpen) return;
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("pet extraction: needs the live session"); return; }
        if (petExtractionMovie != null) { petExtractionMovie.Host.Unload(); petExtractionMovie.QueueFree(); petExtractionMovie = null; }
        var tables = hudModel.Tables;
        Item ItemOf(EquipItem e) => e == null ? null : InventoryController.ToItem(e, tables.Items);
        var c = new PetExtractionScrollDialogController
        {
            UseItem = (uid, arg) => live.Inventory?.RequestUse?.Invoke(uid, arg),
            Find = uid => ItemOf(live.Items.Get(uid)),
            Notice = SystemNoticeText,
            Text = key => tables.Common(key) ?? key,
            ItemName = item => tables.ItemName(item.ItemId) ?? "",
        };
        c.SetScrollUid(scroll.Uid);
        live.PetSkinBadgeReceived += c.OnResult;
        c.Closed += () => live.PetSkinBadgeReceived -= c.OnResult;
        c.Unloaded += () =>
        {
            petExtractionMovie?.Host.Unload(); petExtractionMovie?.QueueFree(); petExtractionMovie = null;
        };
        petExtraction = c;
        BindBoxAnswers();
        petExtractionMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"pet extraction: load={petExtractionMovie.Loaded}");
        uiRoot.AddChild(petExtractionMovie);
    }
}

using System;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The sale signs over the plots and the names over the building guide, drawn by the engine in the place of their movies: with the option
/// "Original windows", or when the packs lack a part, the movie is there.</summary>
public partial class HudScene
{
    static readonly StringName HouseSignLayer = "signs over the field";
    HouseSigns houseSigns;
    BirdSigns birdSigns;

    /// <summary>The dialog for signs without a movie: a player for the controller, and in its view a node for the signs. They take the size of the
    /// interface themselves, so that their texts are made for it.</summary>
    (MovieDialog Dialog, Node2D Layer) NewSignDialog(UiController c)
    {
        var dialog = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH));
        var layer = new Node2D { Name = HouseSignLayer };
        dialog.View.AddChild(layer);
        return (dialog, layer);
    }

    static void SizeSigns(GaugeSigns signs, MovieDialog dialog)
    {
        float scale = dialog.View.StageScale;
        if (signs.Scale == scale && signs.Started) return;
        if (signs.Host.GetParent() is Node2D layer) layer.Scale = Vector2.One / scale;
        signs.Rescale(scale);
    }

    /// <summary>Its signs are started once it stands in the tree.</summary>
    MovieDialog NewHouseMarkDialog(HouseMarkController c)
    {
        houseSigns = null;
        c.Make = null;
        if (Settings.OriginalInventory || !HouseSignArt.Of(assets).Usable) return new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        var (dialog, layer) = NewSignDialog(c);
        HouseSigns signs = null;
        signs = houseSigns = new HouseSigns(layer, assets, native =>
        {
            if (houseSigns != signs || signs == null) return;
            c.Make = native ? signs.New : null;
            c.Redraw();
        });
        SizeSigns(signs, dialog);
        return dialog;
    }

    MovieDialog NewBirdHeadDialog(BirdHeadController c)
    {
        birdSigns = null;
        c.Draw(null);
        if (Settings.OriginalInventory || !BirdSignArt.Of(assets).Usable) return new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        var (dialog, layer) = NewSignDialog(c);
        BirdSigns signs = null;
        signs = birdSigns = new BirdSigns(layer, assets, native =>
        {
            if (birdSigns == signs && signs != null) c.Draw(native ? signs.New() : null);
        });
        SizeSigns(signs, dialog);
        return dialog;
    }

    /// <summary>The signs in the form the option names now; the marks and what they show stay.</summary>
    void ShowHouseSigns()
    {
        if (houseMark is { } c && houseMarkMovie != null && IsInstanceValid(houseMarkMovie) && Turned(houseSigns, HouseSignArt.Of(assets)))
        {
            houseSigns?.Stop();
            houseMarkMovie = houseMarkMovie.ReplacedBy(() => NewHouseMarkDialog(c));
            houseSigns?.Start();
            c.Redraw();
        }
        if (birdHead is { } b && birdHeadMovie != null && IsInstanceValid(birdHeadMovie) && Turned(birdSigns, BirdSignArt.Of(assets)))
        {
            birdSigns?.Stop();
            birdHeadMovie = birdHeadMovie.ReplacedBy(() => NewBirdHeadDialog(b));
            birdSigns?.Start();
        }

        static bool Turned(GaugeSigns signs, HeadSignArt art) => signs != null == (Settings.OriginalInventory || !art.Usable);
    }

    /// <summary>Before their controllers work: what those start shows from its first frame.</summary>
    void StepHouseSigns(double delta)
    {
        if (houseSigns != null && houseMarkMovie != null) { SizeSigns(houseSigns, houseMarkMovie); houseSigns.Advance(delta); }
        if (birdSigns != null && birdHeadMovie != null) SizeSigns(birdSigns, birdHeadMovie);
    }
}

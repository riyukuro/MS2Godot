using System;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The sale signs over the plots and the names over the building guide, drawn by the engine in the place of their movies: with the option
/// "Original windows", or when the packs lack a part, the movie is there.</summary>
public partial class HudScene
{
    HouseSigns houseSigns;
    BirdSigns birdSigns;

    /// <summary>What the signs over the field stand on, in the view of a dialog without a movie.</summary>
    sealed partial class SignLayer : Node2D, INativeContent
    {
        public GaugeSigns Signs;
        public Node2D ContentOf(AsDisplayObject o) => null;
        public bool ForMouseOnly(AsDisplayObject o) => false;
        public void TextChanged() => Signs.Repaint();
    }

    /// <summary>The dialog for signs without a movie: a player for the controller, and on its stage a place for the signs, which are made
    /// and started with the first frame that shows it. They take the size of the interface themselves, so that their texts are made for it.</summary>
    MovieDialog NewSignDialog(UiController c, Func<Node, GaugeSigns> make)
    {
        var dialog = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH));
        var place = (AsSprite)dialog.Player.RT.GetClass("flash.display.Sprite").Construct();
        dialog.Player.Stage.addChild(place);
        dialog.View.AddNative(place, () =>
        {
            var layer = new SignLayer();
            var signs = layer.Signs = make(layer);
            SizeSigns(signs, dialog);
            layer.TreeEntered += signs.Start;
            return layer;
        });
        return dialog;
    }

    static void SizeSigns(GaugeSigns signs, MovieDialog dialog)
    {
        float scale = dialog.View.StageScale;
        if (signs.Scale == scale && signs.Started) return;
        if (signs.Host.GetParent() is Node2D layer) layer.Scale = Vector2.One / scale;
        signs.Rescale(scale);
    }

    MovieDialog NewHouseMarkDialog(HouseMarkController c)
    {
        houseSigns = null;
        c.Make = null;
        if (Settings.OriginalInventory || !HouseSignArt.Of(assets).Usable) return new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        return NewSignDialog(c, layer =>
        {
            HouseSigns signs = null;
            return signs = houseSigns = new HouseSigns(layer, assets, native =>
            {
                if (houseSigns != signs || signs == null) return;
                c.Make = native ? signs.New : null;
                c.Redraw();
            });
        });
    }

    MovieDialog NewBirdHeadDialog(BirdHeadController c)
    {
        birdSigns = null;
        c.Draw(null);
        if (Settings.OriginalInventory || !BirdSignArt.Of(assets).Usable) return new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        return NewSignDialog(c, layer =>
        {
            BirdSigns signs = null;
            return signs = birdSigns = new BirdSigns(layer, assets, native =>
            {
                if (birdSigns == signs && signs != null) c.Draw(native ? signs.New() : null);
            });
        });
    }

    /// <summary>The signs in the form the option names now; the marks and what they show stay.</summary>
    void ShowHouseSigns()
    {
        if (houseMark is { } c && houseMarkMovie != null && IsInstanceValid(houseMarkMovie) && Turned(c, HouseSignArt.Of(assets)))
        {
            houseSigns?.Stop();
            houseMarkMovie = houseMarkMovie.ReplacedBy(() => NewHouseMarkDialog(c));
            c.Redraw();
        }
        if (birdHead is { } b && birdHeadMovie != null && IsInstanceValid(birdHeadMovie) && Turned(b, BirdSignArt.Of(assets)))
        {
            birdSigns?.Stop();
            birdHeadMovie = birdHeadMovie.ReplacedBy(() => NewBirdHeadDialog(b));
        }

        static bool Turned(UiController c, HeadSignArt art) => c.PartHost != null == (Settings.OriginalInventory || !art.Usable);
    }

    /// <summary>Before their controllers work: what those start shows from its first frame.</summary>
    void StepHouseSigns(double delta)
    {
        if (houseSigns != null && houseMarkMovie != null) { SizeSigns(houseSigns, houseMarkMovie); houseSigns.Advance(delta); }
        if (birdSigns != null && birdHeadMovie != null) SizeSigns(birdSigns, birdHeadMovie);
    }
}

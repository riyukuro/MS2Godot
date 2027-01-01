using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="NativePrizeMoney"/>: the panel comes up once, and new amounts change only the two numbers.</summary>
public sealed partial class PrizeMoneyCanvas : GuildCanvasBase
{
    public const string Movie = "uiprizemoneydialog";
    const string Dialog = "PrizeDialog", PanelName = "m_panel", Panel = Dialog + "/" + PanelName, Line = "m_splitLine";
    static readonly StringName NodeName = "PrizeMoney";

    readonly NativePrizeMoney part;
    LayerTrack panel;
    DrawLayer numbers;
    int last;
    double frame;

    public PrizeMoneyCanvas(NativePrizeMoney part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(Dialog);
        Own(p, Panel);
        Only(p, Panel, Line);
        p.Get(Panel);
    }

    protected override void Make()
    {
        var film = pics.Tracks(Dialog);
        last = film.Parts[0].Frames.Length - 1;
        panel = new LayerTrack(NewLayer(), film.Parts[0]);
        var back = NewLayer(panel.Layer);
        Ground(back, Panel, Vector2.Zero);
        DrawPicture(back, Only(pics, Panel, Line), Vector2.Zero);
        numbers = NewLayer(panel.Layer);
        panel.Show(0);
    }

    protected override void Fill()
    {
        numbers.Clear();
        One(numbers, Panel, "m_prizeMoneyTotal", part.Total, Vector2.Zero);
        One(numbers, Panel, "m_prizeMoneyPerWinner", part.PerWinner, Vector2.Zero);
        part.Drawn();
    }

    protected override bool Moves => frame < last || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (frame >= last) return;
        frame = Math.Min(last, frame + delta * pics.Rate);
        panel.Show((int)frame);
    }
}

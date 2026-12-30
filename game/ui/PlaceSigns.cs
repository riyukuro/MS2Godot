using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The texts of a layer that stand over places: portals and placed cubes.</summary>
public sealed class LabelSigns : GaugeSigns
{
    readonly LabelSignArt art;

    public LabelSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = LabelSignArt.Of(assets);
        Begin();
    }

    internal LabelSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => 60;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public LabelSign New() => Take(new LabelSign(this));
}

/// <summary>A text over a place: cube_ugc_head of the uicubeugchead movie. Nothing in it moves.</summary>
public sealed class LabelSign : GaugeSign, ILabelSign
{
    readonly LabelSigns on;
    string name = "", guild = "";
    Color color;

    internal LabelSign(LabelSigns on) : base(on) => this.on = on;

    protected override bool Seen => name.Length > 0 || guild.Length > 0;
    protected override bool Running => false;
    protected override void Step() { }
    protected override void ShowFrame() { }

    public void Show(string name, string guild, int color)
    {
        (this.name, this.guild, this.color) = (name ?? "", guild ?? "", Color.Color8((byte)(color >> 16), (byte)(color >> 8), (byte)color));
        Paint();
        Refresh();
    }

    void Paint()
    {
        if (!Gone) on.Art.Paint(Tree.Root, on.Host, on.Scale, name, guild, color);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        Paint();
    }
}

/// <summary>The boxes of a layer over furniture that holds an item.</summary>
public sealed class BootySigns : GaugeSigns
{
    readonly BootySignArt art;

    public BootySigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = BootySignArt.Of(assets);
        Begin();
    }

    internal BootySignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public BootySign New() => Take(new BootySign(this));
}

/// <summary>A box over a piece of furniture: BootyPopup of the uibootypopup movie.</summary>
public sealed class BootySign : GaugeSign, IBootySign
{
    readonly BootySigns on;
    readonly PopupSteps steps = PopupSteps.Booty();
    readonly BootySignArt.Parts parts;
    string name, description;

    internal BootySign(BootySigns on) : base(on)
    {
        this.on = on;
        if (!Gone) parts = on.Art.Build(Tree);
    }

    protected override bool Seen => steps.Visible;
    protected override bool Running => steps.Running;
    protected override void Step() => steps.Step();
    protected override void ShowFrame() => parts.Track.Show(steps.Frame);

    public void SetText(string name, string description)
    {
        (this.name, this.description) = (name ?? "", description ?? "");
        Paint();
    }

    public void SetShow(bool show)
    {
        if (show) steps.Open();
        else steps.Close();
        Refresh();
    }

    void Paint()
    {
        if (!Gone && name != null) on.Art.Paint(parts, on.Host, on.Scale, name, description);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        Paint();
    }
}

/// <summary>The marks of a layer over gathering nodes and a home's animals and plants.</summary>
public sealed class MarkSigns : GaugeSigns
{
    readonly MarkSignArt art;

    public MarkSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = MarkSignArt.Of(assets);
        Begin();
    }

    internal MarkSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public MarkSign New() => Take(new MarkSign(this));
}

/// <summary>A mark: UIMasteryObjectMark of the uimasteryobjectmark movie, and its box, which stands over all marks of the layer.</summary>
public sealed class MarkSign : GaugeSign, IMarkSign
{
    readonly MarkSigns on;
    readonly LayerTrack track;
    LayerTree above;
    MarkSignArt.Tooltip box;
    int frame, status, kind;
    bool boxed, boxShown, painted;
    string name = "", chance = "";

    internal MarkSign(MarkSigns on) : base(on)
    {
        this.on = on;
        if (Gone) return;
        track = on.Art.Build(Tree);
        on.Art.Paint(track, status, kind);
    }

    protected override bool Seen => true;
    protected override bool Running => frame < on.Art.Frames - 1;
    protected override void Step() => frame++;

    protected override void ShowFrame()
    {
        track.Show(frame);
        ShowBox(boxed);
        if (!boxed) return;
        box.Line.Show(frame);
        box.Box.Show(frame);
    }

    // the original leaves the box of a node that goes behind the camera where it was; here it goes with its mark
    protected override void Turned(bool visible)
    {
        if (!visible) ShowBox(false);
    }

    void ShowBox(bool show)
    {
        if (boxShown == show || Gone) return;
        boxShown = show;
        if (show && !painted) PaintBox();
        RenderingServer.CanvasItemSetVisible(above.Root.Id, show);
    }

    /// <summary>The box comes, and the mark hops once more with it.</summary>
    public void ShowTooltip(bool show)
    {
        if (Gone || boxed == show) return;
        boxed = show;
        if (show)
        {
            frame = 0;
            int index = on.Next() + Upper;
            if (above != null) RenderingServer.CanvasItemSetDrawIndex(above.Root.Id, index);
            else
            {
                above = on.NewTree(index);
                box = on.Art.BuildBox(above);
                RenderingServer.CanvasItemSetVisible(above.Root.Id, false);
                Place();
            }
        }
        else ShowBox(false);
        Refresh();
    }

    protected override void Placed(in Transform2D at)
    {
        if (above != null) RenderingServer.CanvasItemSetTransform(above.Root.Id, at);
    }

    public void SetData(string name, string chance, string status, string kind)
    {
        if (Gone) return;
        var was = (this.status, this.kind);
        (this.status, this.kind) = (on.Art.StatusFrame(status, this.status), on.Art.KindFrame(kind, this.kind));
        if (was != (this.status, this.kind)) on.Art.Paint(track, this.status, this.kind);
        if (this.name == (name ?? "") && this.chance == (chance ?? "")) return;
        (this.name, this.chance) = (name ?? "", chance ?? "");
        PaintBox();
    }

    // drawn when it is seen: most marks never come near enough
    void PaintBox()
    {
        if (painted = boxShown) on.Art.Paint(box, on.Host, on.Scale, name, chance);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        PaintBox();
    }

    protected override void Dropped()
    {
        above?.Free();
        above = null;
    }
}

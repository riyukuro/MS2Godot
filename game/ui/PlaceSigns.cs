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

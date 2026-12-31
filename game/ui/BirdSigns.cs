using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The names over the local player's building guide.</summary>
public sealed class BirdSigns : GaugeSigns
{
    readonly BirdSignArt art;

    public BirdSigns(Node layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = BirdSignArt.Of(assets);
        Begin();
    }

    internal BirdSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => 60;       // nothing in it moves
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public BirdSign New() => Take(new BirdSign(this));
}

/// <summary>The names over a building guide: BirdHead_Popup of the uibirdhead movie.</summary>
public sealed class BirdSign : GaugeSign, IGuideSign
{
    readonly BirdSigns on;
    string main = "", top = "", below = "";
    Color color;
    bool under;

    internal BirdSign(BirdSigns on) : base(on) => this.on = on;

    protected override bool Seen => main.Length > 0 || top.Length > 0 || under && below.Length > 0;
    protected override bool Running => false;
    protected override void Step() { }
    protected override void ShowFrame() { }

    public void Show(string main, string top, int color)
    {
        var ink = Color.Color8((byte)(color >> 16), (byte)(color >> 8), (byte)color);
        if ((this.main, this.top, this.color) == (main ?? "", top ?? "", ink)) return;
        (this.main, this.top, this.color) = (main ?? "", top ?? "", ink);
        Paint();
        Refresh();
    }

    public void ShowBelow(string text, bool shown)
    {
        if ((below, under) == (text ?? "", shown)) return;
        (below, under) = (text ?? "", shown);
        Paint();
        Refresh();
    }

    void Paint()
    {
        if (!Gone) on.Art.Paint(Tree.Root, on.Host, on.Scale, main, top, under ? below : null, color);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        Paint();
    }
}

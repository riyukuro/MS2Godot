using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The gauge over a tomb: how many hits it still takes until the player in it can stand up.</summary>
public sealed class TombSigns : GaugeSigns
{
    readonly TombSignArt art;

    public TombSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = TombSignArt.Of(assets);
        Begin();
    }

    internal TombSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public TombSign New() => Take(new TombSign(this));
}

/// <summary>One such gauge: tombGaugeBar of the uitombgaugebar movie. It comes, and at each hit it lights up and gets shorter.</summary>
public sealed class TombSign : GaugeSign
{
    readonly TombSigns on;
    readonly TombSteps steps = new();
    readonly TombSignArt.Parts parts;
    string seconds = "";

    internal TombSign(TombSigns on) : base(on)
    {
        this.on = on;
        if (!Gone) parts = on.Art.Build(Tree);
    }

    protected override bool Seen => true;
    protected override bool Running => steps.Running;
    protected override void Step() => steps.Step();
    protected override void ShowFrame() => parts.Show(steps.Frame);

    /// <summary>The frame it shows.</summary>
    public int Frame => steps.Frame;
    public string Seconds => seconds;

    public void Start()
    {
        steps.Start();
        Refresh();
    }

    public void Hit(int stage)
    {
        steps.Hit(stage);
        Refresh();
    }

    /// <summary>As it stands after its last change, without the way there.</summary>
    public void Settle(int? stage)
    {
        if (stage is { } hit) steps.Hit(hit);
        else steps.Start();
        while (steps.Running) steps.Step();
        Refresh();
    }

    public void SetSeconds(string text)
    {
        if (seconds == text) return;
        seconds = text;
        Write();
    }

    void Write()
    {
        if (!Gone) on.Art.Write(parts, on.Host, on.Scale, seconds);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        Write();
    }
}

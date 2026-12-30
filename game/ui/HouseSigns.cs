using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The sale signs over the plots of a field.</summary>
public sealed class HouseSigns : GaugeSigns
{
    readonly HouseSignArt art;

    public HouseSigns(Node layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = HouseSignArt.Of(assets);
        Begin();
    }

    internal HouseSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt()
    {
        art.Opened();
        art.Came += LookAgain;
    }

    protected override void CloseArt()
    {
        art.Came -= LookAgain;
        art.Closed();
    }

    public HouseSign New() => Take(new HouseSign(this));
    /// <summary>The picture of an offer is still being made.</summary>
    internal bool Waits { get { foreach (var s in All) if (s is HouseSign { Waits: true }) return true; return false; } }
}

/// <summary>A sale sign: House_Mark of the uihousemark movie. Its box stands over all signs of the layer.</summary>
public sealed class HouseSign : GaugeSign, IHouseSign
{
    readonly HouseSigns on;
    readonly HouseSignArt.Parts parts;
    readonly PopupSteps line = PopupSteps.SaleLine(), box = PopupSteps.Booty();
    readonly Rid strip;
    LayerTree above;
    HouseSignArt.Bubble bubble;
    PopupInk ink;
    HouseMarkController.AddressArgs address;
    int icon, share, turn, gauge = -1, kind, swing;
    bool lineShown, boxShown, painted, offers, waits;
    internal bool Waits => waits;

    internal HouseSign(HouseSigns on) : base(on)
    {
        this.on = on;
        if (Gone) return;
        parts = on.Art.Build(Tree);
        strip = on.Art.PaintLine(parts.Line);
        on.Art.PaintPlate(parts.Plate, false);
        on.Art.PaintHouse(parts.House, icon);
    }

    bool Waiting => icon < 0;
    bool Turning => Waiting && share <= 0;

    protected override bool Seen => true;
    protected override bool Running => line.Running || box.Running || Turning || offers || waits;

    protected override void Step()
    {
        line.Step();
        box.Step();
        if (Turning) turn = (turn + 1) % HouseSignArt.Turn;
        if (offers) swing = (swing + 1) % on.Art.Swing;
    }

    protected override void ShowFrame()
    {
        if (line.Visible) RenderingServer.CanvasItemSetCustomRect(strip, true, HouseSignArt.LineRoom(line.Frame));
        if (lineShown != line.Visible) RenderingServer.CanvasItemSetVisible(parts.Line.Id, lineShown = line.Visible);
        ShowBox(box.Visible);
        if (boxShown) bubble.Track.Show(box.Frame);
        if (offers) parts.Offer.Show(swing);
        int now = Turning ? turn : Math.Clamp(HouseSignArt.Turn - share, 1, HouseSignArt.Turn) - 1;
        if (!Waiting || now == gauge) return;
        on.Art.PaintGauge(parts.House, gauge = now);
    }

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

    public void ShowPopup(bool show)
    {
        if (Gone) return;
        if (show)
        {
            line.Open();
            box.Open();
            int index = on.Next() + Upper;
            if (above != null) RenderingServer.CanvasItemSetDrawIndex(above.Root.Id, index);
            else
            {
                above = on.NewTree(index);
                bubble = on.Art.BuildBox(above);
                RenderingServer.CanvasItemSetVisible(above.Root.Id, false);
                Place();
            }
        }
        else
        {
            line.Close();
            box.Close();
        }
        Refresh();
    }

    protected override void Placed(in Transform2D at)
    {
        if (above != null) RenderingServer.CanvasItemSetTransform(above.Root.Id, at);
    }

    public void SetAddress(in HouseMarkController.AddressArgs a)
    {
        if (address == a) return;
        address = a;
        PaintBox();
    }

    // drawn when it is seen: most signs are never gone near to
    void PaintBox()
    {
        if (painted = boxShown) on.Art.Paint(bubble, on.Host, on.Scale, address);
    }

    public void SetIcon(string name)
    {
        if (Gone) return;
        int was = icon;
        icon = on.Art.FrameOf(name, icon);
        if (icon == was) return;
        if (Waiting) gauge = -1;
        else on.Art.PaintHouse(parts.House, icon);
        Refresh();
    }

    public void SetWaiting(int share)
    {
        if (this.share == share) return;
        (this.share, turn) = (share, 0);
        Refresh();
    }

    public void SetApart(int kind)
    {
        if (Gone || this.kind == kind) return;
        if (this.kind == 2 != (kind == 2)) on.Art.PaintPlate(parts.Plate, kind == 2);
        this.kind = kind;
        swing = 0;
        PaintOffer();
        Refresh();
    }

    void PaintOffer()
    {
        ink?.Free();
        ink = null;
        offers = waits = false;
        if (kind == 0) return;
        ink = new PopupInk(parts.Offer.Layer, on.Art.Fps, Time.GetTicksMsec() / 1000.0);
        offers = on.Art.PaintOffer(ink, kind == 2, out waits);
    }

    internal override void LookAgain()
    {
        if (!waits) return;
        PaintOffer();
        Refresh();
    }

    public void SetButton(HouseSignButton look)
    {
        if (!Gone) on.Art.PaintPress(parts.Press, look);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        PaintBox();
    }

    protected override void Dropped()
    {
        ink?.Free();
        above?.Free();
        (ink, above) = (null, null);
    }
}

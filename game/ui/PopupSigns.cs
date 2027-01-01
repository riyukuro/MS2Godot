using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>What comes up over the heads of one layer and goes again: chat balloons, profile pictures and the icons of effects.</summary>
public abstract class PopupSigns : GaugeSigns
{
    /// <summary>How often a sign looks for its picture while that is still downloaded, in seconds.</summary>
    const double Look = 0.5;
    double looked;

    protected PopupSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give) => Assets = assets;

    internal readonly UiAssets Assets;
    /// <summary>The signs that wait for a downloaded picture.</summary>
    internal int Waiting;

    public override void Advance(double delta)
    {
        base.Advance(delta);
        if (Waiting == 0 || (looked += delta) < Look) return;
        looked = 0;
        LookAgain();
    }
}

/// <summary>A balloon or a profile picture: it comes, stands and goes as its movie's frames do. Its content is drawn when it opens and when
/// its picture arrives.</summary>
public abstract class PopupSign : GaugeSign, IPopupSign
{
    readonly PopupSigns on;
    readonly PopupSteps steps;
    PopupInk ink;
    double start, hidden;
    /// <summary>When its playing clips began, without the time it was hidden.</summary>
    internal double Began => start;
    string url = "";
    Texture2D picture;
    UiAssets.ImageLoad load;
    bool waits;

    private protected PopupSign(PopupSigns on, PopupSteps steps) : base(on) => (this.on, this.steps) = (on, steps);

    /// <summary>What it comes and goes in; none for one that is just there or not.</summary>
    private protected LayerTrack Track { get; set; }
    /// <summary>What drives the movie's time.</summary>
    protected abstract double Fps { get; }
    private protected abstract void Paint(PopupInk ink, Texture2D picture);
    /// <summary>Whether the movie makes the content anew each time it opens, with clips that begin at their first frame.</summary>
    protected virtual bool Remade => true;

    protected override bool Seen => steps.Visible;
    protected override bool Running => steps.Running;
    protected override void Step() => steps.Step();
    protected override void ShowFrame() => Track?.Show(steps.Frame);

    /// <summary>It comes up anew with what it shows now, and the picture of a url as the movie's loader takes it.</summary>
    protected void Open(string url)
    {
        if (Gone) return;
        steps.Open();
        if (Remade) start = Now;
        LetGo();
        this.url = url;
        picture = Find();
        Paint();
        Refresh();
    }

    static double Now => Time.GetTicksMsec() / 1000.0;

    /// <summary>Its playing clips hold while it is hidden. What is shown again is opened again right after, which draws it.</summary>
    protected override void Turned(bool visible)
    {
        if (visible) start += Now - hidden;
        else hidden = Now;
    }

    public void Close()
    {
        steps.Close();
        Refresh();
    }

    Texture2D Find()
    {
        if (url.Length == 0) return null;
        if (As3View.PackImage(url) is { } entry)
            return on.Assets.EmoticonImage(url) ?? on.Assets.ImageSoon(entry, Arrived, out load);
        var found = As3View.DownloadedImage(url);
        if (found == null != waits) on.Waiting += (waits = found == null) ? 1 : -1;
        return found;
    }

    void Arrived(Texture2D found)
    {
        load = null;
        if (found != null) Take(found);
    }

    internal override void LookAgain()
    {
        if (waits && Find() is { } found) Take(found);
    }

    void Take(Texture2D found)
    {
        picture = found;
        Paint();
    }

    void Paint()
    {
        if (Gone) return;
        ink?.Free();
        Paint(ink = new PopupInk(Track?.Layer ?? Tree.Root, Fps, start), picture);
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        if (ink != null) Paint();
    }

    void LetGo()
    {
        UiAssets.DropImage(load);
        (load, picture) = (null, null);
        if (waits) on.Waiting--;
        waits = false;
    }

    protected override void Dropped()
    {
        LetGo();
        ink?.Free();
        ink = null;
    }
}

/// <summary>The chat balloons of a layer.</summary>
public sealed class BalloonSigns : PopupSigns
{
    readonly BalloonSignArt art;

    public BalloonSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, assets, give)
    {
        art = BalloonSignArt.Of(assets);
        Begin();
    }

    internal BalloonSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt()
    {
        art.Opened();
        art.Came += Kept;
    }
    protected override void CloseArt()
    {
        art.Came -= Kept;
        art.Closed();
    }

    // no balloon waits for a skin, but its pictures take their atlases only while somebody asks for them
    static void Kept() { }

    /// <summary>A player here wears this skin: its pictures are made on a worker now, not by the frame of the first balloon.</summary>
    public void Worn(string skin)
    {
        if (Opened) art.Worn(skin);
    }

    public BalloonSign New() => Take(new BalloonSign(this));
}

/// <summary>A chat balloon: imageballoon_Ani of the uipopupimageballoon movie.</summary>
public sealed class BalloonSign : PopupSign, IBalloonSign
{
    readonly BalloonSigns on;
    string text = "", skin = "";

    internal BalloonSign(BalloonSigns on) : base(on, PopupSteps.Balloon())
    {
        this.on = on;
        if (!Gone) Track = on.Art.Build(Tree);
    }

    protected override double Fps => on.Art.Fps;

    public void Open(string text, string image, string skin)
    {
        (this.text, this.skin) = (text, skin);
        Open(image);
    }

    private protected override void Paint(PopupInk ink, Texture2D picture) => on.Art.Paint(ink, on.Host, on.Scale, text, skin, picture);
}

/// <summary>The profile pictures of a layer.</summary>
public sealed class ProfileSigns : PopupSigns
{
    readonly ProfileSignArt art;

    public ProfileSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, assets, give)
    {
        art = ProfileSignArt.Of(assets);
        Begin();
    }

    internal ProfileSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public ProfileSign New() => Take(new ProfileSign(this));
}

/// <summary>A profile picture: profile_ugc_balloon of the uipopupprofileimage movie.</summary>
public sealed class ProfileSign : PopupSign, IProfileSign
{
    readonly ProfileSigns on;
    readonly DrawLayer sized;
    bool dead;

    internal ProfileSign(ProfileSigns on) : base(on, PopupSteps.Profile())
    {
        this.on = on;
        if (!Gone) Track = on.Art.Build(Tree, sized = Tree.Add(Tree.Root));
    }

    protected override double Fps => on.Art.Fps;

    public void Open(string image, bool dead, double scale)
    {
        this.dead = dead;
        if (!Gone) RenderingServer.CanvasItemSetTransform(sized.Id, new Transform2D(0, new Vector2((float)scale, (float)scale), 0, Vector2.Zero));
        Open(image);
    }

    private protected override void Paint(PopupInk ink, Texture2D picture) => on.Art.Paint(ink, dead, picture);
}

/// <summary>The icons of effects over the heads of a layer.</summary>
public sealed class EffectBalloonSigns : PopupSigns
{
    readonly EffectBalloonArt art;

    public EffectBalloonSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, assets, give)
    {
        art = EffectBalloonArt.Of(assets);
        Begin();
    }

    internal EffectBalloonArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public EffectBalloonSign New() => Take(new EffectBalloonSign(this));
}

/// <summary>The icon of an effect over a head: buff_ballon of the uibuffballoon movie.</summary>
public sealed class EffectBalloonSign : PopupSign, IEffectBalloonSign
{
    readonly EffectBalloonSigns on;

    internal EffectBalloonSign(EffectBalloonSigns on) : base(on, PopupSteps.Effect()) => this.on = on;

    protected override double Fps => on.Art.Fps;
    protected override bool Remade => false;
    void IEffectBalloonSign.Open(string image) => Open(image);
    private protected override void Paint(PopupInk ink, Texture2D picture) => on.Art.Paint(ink, picture);
}

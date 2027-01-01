using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>A shown part that the mouse drags by <see cref="Grip"/>, as the movie's window; beside it the mouse goes to what lies below.</summary>
public abstract class NativeDraggedPart : NativeShownPart
{
    readonly AsSprite window;
    readonly AsPlainFunction up;
    bool fixedPlace, held;

    protected NativeDraggedPart(UiHost host, AsSprite own) : base(host, own)
    {
        window = own;
        up = new AsPlainFunction(host.RT, new NativeMethod("part release", (_, _) => { LetGo(); return Rt.Undef; }));
        Listen("mouseDown", Take);
        MovedBy(_ => !fixedPlace);
        HitsChanged();
    }

    /// <summary>Where the mouse takes it, in the part's own space.</summary>
    protected abstract RectD Grip { get; }

    /// <summary>The place is not the player's to choose, as on a phone, whose layout has a place for the part: the mouse goes to what lies below.</summary>
    public bool Fixed
    {
        get => fixedPlace;
        set
        {
            if (value == fixedPlace) return;
            LetGo();
            fixedPlace = value;
            HitsChanged();
        }
    }

    protected sealed override void AddHits(AsGraphics g) { if (!fixedPlace) g.drawRect(Grip.X, Grip.Y, Grip.W, Grip.H); }

    void Take()
    {
        if (held || fixedPlace) return;
        held = true;
        Host.Player.Stage.addEventListener("mouseUp", up);
        window.startDrag();
        Tell("OnStartDrag");
        Tell("OnTopMostLayer");
    }

    void LetGo()
    {
        if (!held) return;
        held = false;
        Host.Player.Stage.removeEventListener("mouseUp", up);
        Tell("OnStopDrag");
    }

    public override void Remove()
    {
        LetGo();
        base.Remove();
    }

    void Tell(string call) => Host.Player.External?.Invoke(Host.Id, new object[] { call });
}

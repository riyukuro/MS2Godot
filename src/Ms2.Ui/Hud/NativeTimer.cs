using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The clock of the room timer (uitimerdialog) and of the trigger timer (uitriggertimerdialog) as the engine draws it: four digits
/// that turn over, the ground that goes red and beats in the last ten seconds, and the light when time is added or taken. The steps
/// are the movies' own frames, 60 a second, measured on the running movies (the same in both versions).
/// Two things the movies get wrong are not kept: a second that comes while a digit still turns is shown after the turn instead of
/// being lost, and the last ten seconds beat also when the clock jumps past the tenth.
/// The mouse drags it on a bar over its left part, as the movies' windows; beside the bar it goes to what lies below.
/// </summary>
public sealed class NativeTimer : NativeShownPart
{
    /// <summary>One digit: <see cref="Frame"/> 0 = at rest on <see cref="New"/>, else the frame of the turn from <see cref="Old"/>.</summary>
    public struct Digit
    {
        public char Old, New;
        public int Frame;
        internal char Next;
    }

    public const int Digits = 4, TurnFrames = 20, EffectFrames = 60, LowSeconds = 10;
    /// <summary>The window's frames: it comes in, rests, and beats between <see cref="BeatFirst"/> and <see cref="BeatLast"/>.</summary>
    public const int RestFrame = 14, BeatFirst = 20, BeatLast = 38;
    const double Step = 1.0 / 60;

    /// <summary>What the clock covers at rest, in its window's own space: the room timer's, and the trigger timer's.</summary>
    public static readonly RectD RoomFace = new(0, 5, 330.7, 98.8), TriggerFace = new(0, 5, 268.4, 79.4);

    /// <summary>The bar the mouse takes them by, in the same space.</summary>
    public static readonly RectD Bar = new(0, 5, 200, 54);

    readonly Digit[] digits = new Digit[Digits];
    /// <summary>The trigger timer's first time stands without a turn; the room timer is reset to its own.</summary>
    public readonly bool FirstStands;
    bool set, coming = true;
    double time;

    readonly AsSprite window;
    readonly AsPlainFunction up;
    bool fixedPlace, held;

    public NativeTimer(UiHost host, NativePartHost own, bool firstStands) : base(host, own.Entity)
    {
        FirstStands = firstStands;
        window = own.Entity;
        up = new AsPlainFunction(host.RT, new NativeMethod("clock release", (_, _) => { LetGo(); return Rt.Undef; }));
        Listen("mouseDown", Take);
        MovedBy(_ => !fixedPlace);
        HitsChanged();
        for (int i = 0; i < Digits; i++) digits[i] = new() { Old = '0', New = '0', Next = '0' };
    }

    // ---- the mouse

    /// <summary>The clock's place is not the player's to choose, as on a phone, whose layout has a place for it: the mouse goes to what lies below.</summary>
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

    protected override void AddHits(AsGraphics g) { if (!fixedPlace) g.drawRect(Bar.X, Bar.Y, Bar.W, Bar.H); }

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

    public ref readonly Digit this[int i] => ref digits[i];
    /// <summary>The window's frame.</summary>
    public int Frame { get; private set; }
    /// <summary>The last ten seconds: the ground is red and the clock beats.</summary>
    public bool Low { get; private set; }
    /// <summary>The light's frame, or -1; <see cref="Added"/> says which of the two.</summary>
    public int Effect { get; private set; } = -1;
    public bool Added { get; private set; }

    /// <summary>What the clock shows or is turning to.</summary>
    public string Text => string.Create(Digits, digits, static (to, d) => { for (int i = 0; i < Digits; i++) to[i] = d[i].Next; });

    /// <summary>Something runs: with nothing running a frame costs nothing.</summary>
    public bool Moving
    {
        get
        {
            if (coming || Low || Effect >= 0) return true;
            foreach (ref readonly var d in digits.AsSpan()) if (d.Frame > 0) return true;
            return false;
        }
    }

    /// <summary>The movie's resetTime: the clock stands on the time at once.</summary>
    public void Reset(string mmss)
    {
        for (int i = 0; i < Digits; i++) digits[i] = new() { Old = mmss[i], New = mmss[i], Next = mmss[i] };
        (set, coming, Frame) = (true, false, RestFrame);
        Lows(mmss);
        Mark();
    }

    /// <summary>The movie's setTime: each digit that changes turns over.</summary>
    public void Set(string mmss)
    {
        if (!set && FirstStands)
            for (int i = 0; i < Digits; i++) digits[i] = new() { Old = mmss[i], New = mmss[i], Next = mmss[i] };
        set = true;
        for (int i = 0; i < Digits; i++)
        {
            ref var d = ref digits[i];
            d.Next = mmss[i];
            if (d.Frame == 0 && d.New != d.Next) Turn(ref d);
        }
        Lows(mmss);
        Mark();
    }

    public void Increase() => Light(true);
    public void Decrease() => Light(false);

    void Light(bool added)
    {
        (Added, Effect) = (added, 0);
        Mark();
    }

    static void Turn(ref Digit d) => (d.Old, d.New, d.Frame) = (d.New, d.Next, 1);

    void Lows(string mmss)
    {
        bool low = mmss[0] == '0' && mmss[1] == '0' && (mmss[2] - '0') * 10 + mmss[3] - '0' <= LowSeconds;
        if (low == Low) return;
        Low = low;
        if (low) (coming, Frame) = (false, BeatFirst);
        else Frame = RestFrame;
    }

    /// <summary>The frames that have passed; true when a digit's letters changed (the canvas writes them again).</summary>
    public bool Advance(double dt)
    {
        time = Math.Min(time + dt, 1);
        bool letters = false;
        for (; time >= Step - 1e-9; time -= Step) letters |= Tick();
        if (!Moving) time = 0;
        return letters;
    }

    bool Tick()
    {
        bool letters = false;
        if (Low) Frame = Frame >= BeatLast || Frame < BeatFirst ? BeatFirst : Frame + 1;
        else if (coming && ++Frame >= RestFrame) (coming, Frame) = (false, RestFrame);
        if (Effect >= 0 && ++Effect >= EffectFrames) Effect = -1;
        foreach (ref var d in digits.AsSpan())
        {
            if (d.Frame == 0) continue;
            if (d.Frame < TurnFrames) { d.Frame++; continue; }
            (d.Old, d.Frame) = (d.New, 0);
            if (d.New != d.Next) Turn(ref d);
            letters = true;
        }
        return letters;
    }

    /// <summary>The host of a timer whose window has this size.</summary>
    public static NativePartHost NewHost(UiController c, RectD face) => HostOf(c, face);
}

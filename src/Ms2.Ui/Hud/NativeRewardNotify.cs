using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>One reward toast: what the controller handed over, and how far it has played.</summary>
public sealed class RewardToast
{
    /// <summary>The toast's clip in the library is "UIRewardNotify_" + this.</summary>
    public string Type { get; internal init; }
    /// <summary>The title, html.</summary>
    public string Text { get; internal set; } = "";
    /// <summary>The small line beside or above the title of a caught fish: its size.</summary>
    public string Size { get; internal init; } = "";
    public string Icon { get; internal init; } = "";
    public int Grade { get; internal init; }
    public bool Piece { get; internal init; }
    public bool Emblem { get; internal init; }
    public int SkillType { get; internal init; }
    public bool BigFish { get; internal init; }
    public int Medal { get; internal init; }
    public bool Special { get; internal init; }
    public string Tag { get; internal init; } = "";
    /// <summary>What a box opening turns into.</summary>
    internal string Next { get; init; }
    /// <summary>Two toasts of one type and key are the same news; null has none like it.</summary>
    internal double? Key { get; init; }

    /// <summary>The frames since it came. A skill message goes on counting while it stands.</summary>
    public int Clock { get; internal set; }
    /// <summary>The frame of its timeline, from 0.</summary>
    public int Frame => Type == NativeRewardNotify.SkillMessage ? Math.Min(Clock, NativeRewardNotify.MessageStands) : Clock;
    /// <summary>Counts what is rewritten while it shows.</summary>
    public int Version { get; internal set; }

    internal bool SameNews(RewardToast other) => Key != null && Key == other.Key && Type == other.Type;
}

/// <summary>
/// The reward toasts without their movie (ours): one shows, the others wait. <see cref="RewardNotifyController"/> hands them over, a
/// canvas draws the one that shows. When one goes and the next comes, and which are dropped, is measured on the running movie.
/// </summary>
public sealed class NativeRewardNotify : NativeHudPart
{
    public const string SkillMessage = "skill_msg", LevelUp = "skillLevelUp", BoxOpen = "boxOpen", BigFish = "Firework";
    /// <summary>The frame a skill message stands on until it is ended.</summary>
    public const int MessageStands = 98;
    /// <summary>The clock at which the last clip in a standing message is through.</summary>
    const int MessageMoves = 122;
    /// <summary>The frames a toast shows, a skill level toast, and a box before its coupon comes out.</summary>
    public const int Frames = 119, LevelUpFrames = 599, BoxFrames = 59;
    /// <summary>The button of the skill level toast, where it stands once it came in.</summary>
    public static readonly RectD Button = new(157, 43, 156, 42);

    /// <summary>The size the movie names for itself, whatever shows: the client places the toasts by it.</summary>
    public static readonly RectD Bounds = new(0, 0, 484, 90);
    static readonly object ButtonHit = new();

    readonly Func<uint> now;
    readonly Queue<RewardToast> waiting = new();
    NoticeClock clock;
    bool bookOpen;

    /// <summary>The toast that shows, null for none.</summary>
    public RewardToast Shown { get; private set; }
    /// <summary>A toast came: its type, a box's is what it turns into.</summary>
    public Action<string> Came;
    /// <summary>What was in the box comes out.</summary>
    public Action BoxOpened;
    /// <summary>The skill level toast's button was pressed.</summary>
    public Action Pressed;
    /// <summary>The mouse is on the button; it is held down.</summary>
    public bool Hovered { get; private set; }
    public bool Held { get; private set; }

    protected override int TooltipId => -24;

    public NativeRewardNotify(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        Root.visible = false;
        Listen("mouseDown", () => Hold(UnderMouse() != null));
        Listen("mouseUp", () => Hold(false));
    }

    public static NativePartHost NewHost(RewardNotifyController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Bounds);
        return host;
    }

    // ---- the queue

    static readonly HashSet<string> Types = ["icon", "exp", "achieve", "learn_skill", SkillMessage, "merat", "merat_red", "fishing_success",
        "fishing_fail", LevelUp, "stamp", "cashCoupon", BoxOpen];

    RewardToast Read(object reward)
    {
        string type = Text(reward, "type");
        if (!Types.Contains(type)) return null;
        string icon = Text(reward, "icon");
        return new RewardToast
        {
            Type = type, Text = Text(reward, "msg"), Size = Text(reward, "size"), Icon = icon.Length > 0 ? icon : Text(reward, "skillIconPath"),
            Grade = Number(reward, "grade"), Piece = Rt.ToBoolean(Host.Get(reward, "itemPiece")), Emblem = Rt.ToBoolean(Host.Get(reward, "emblem")),
            SkillType = Number(reward, "skillType"), BigFish = Rt.ToBoolean(Host.Get(reward, "bigFish")), Medal = Number(reward, "medal"),
            Special = Rt.ToBoolean(Host.Get(reward, "isSpecial")), Tag = Text(reward, "eventTag"), Next = Text(reward, "nextType"),
            Key = Rt.ToNumber(Host.Get(reward, "key")) is var key && double.IsNaN(key) ? null : key,
        };
    }

    string Text(object of, string field) => Host.Get(of, field) is { } v && !Rt.IsUndef(v) ? Rt.ToString(v) : "";
    int Number(object of, string field) => Rt.ToNumber(Host.Get(of, field)) is var v && double.IsFinite(v) ? (int)v : 0;

    /// <summary>A toast to show now or after those before it. The same news as one that shows or waits is dropped, and so is a new
    /// skill level while the skill book is open.</summary>
    public void Append(object reward)
    {
        if (Read(reward) is not { } toast || toast.Type == LevelUp && bookOpen) return;
        if (Shown != null && Shown.SameNews(toast)) return;
        foreach (var other in waiting) if (other.SameNews(toast)) return;
        waiting.Enqueue(toast);
        if (Shown == null) Next();
    }

    /// <summary>The toast that shows ends, the next one comes at once.</summary>
    public void Complete()
    {
        if (Shown != null) Next();
    }

    /// <summary>The skill book opened or closed: with it open nobody has to be told of a new skill level.</summary>
    public void SkillBook(bool open)
    {
        bookOpen = open;
        if (!open) return;
        for (int n = waiting.Count; n > 0; n--) if (waiting.Dequeue() is { } toast && toast.Type != LevelUp) waiting.Enqueue(toast);
        if (Shown?.Type == LevelUp) Next();
    }

    void Next()
    {
        Show(waiting.Count > 0 ? waiting.Dequeue() : null);
        if (Shown is { } toast) Came?.Invoke(toast.Type == BoxOpen ? toast.Next : toast.Type);
    }

    void Show(RewardToast toast)
    {
        bool button = Shown?.Type == LevelUp || toast?.Type == LevelUp;
        Shown = toast;
        Root.visible = toast != null;
        Held = false;
        if (button) HitsChanged();
        Mark();
    }

    // ---- the toast that shows

    /// <summary>Other words for the title.</summary>
    public void Say(string html)
    {
        if (Shown == null || Shown.Text == html) return;
        Shown.Text = html;
        Shown.Version++;
        Mark();
    }

    /// <summary>The frame a toast of this type has come in by, -1 for one that is all movement.</summary>
    public static int SettledFrame(string type) => type switch { "icon" or "exp" => 20, LevelUp or BoxOpen => -1, _ => 15 };

    /// <summary>On to this frame, never back.</summary>
    public void SkipTo(int frame)
    {
        if (Shown == null || frame <= Shown.Clock) return;
        Shown.Clock = Math.Min(frame, FramesOf(Shown.Type) - 1);
        Mark();
    }

    static int FramesOf(string type) => type switch { SkillMessage => int.MaxValue, LevelUp => LevelUpFrames, BoxOpen => BoxFrames, _ => Frames };

    /// <summary>A picture: the frames since the last one.</summary>
    public void Step()
    {
        // a toast that comes in this frame moves in it, as a clip put on the movie's stage before its frame does
        if (Shown == null) { clock.Rest(now()); return; }
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (Shown is not { } toast) return;
        if (toast.Clock + 1 < FramesOf(toast.Type))
        {
            toast.Clock++;
            if (toast.Type != SkillMessage || toast.Clock <= MessageMoves) Mark();
        }
        else if (toast.Type == BoxOpen)
        {
            Show(new RewardToast { Type = toast.Next, Text = toast.Text, Icon = toast.Icon });
            BoxOpened?.Invoke();
        }
        else Next();
    }

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }
    /// <summary>Everything is written again (another size, font or language). Read once.</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>The width of the title as it is drawn, in units of the movie. The canvas says it.</summary>
    public double TitleWidth { get; set; }

    // ---- the button

    double reach;

    /// <summary>The least height the button takes a finger in, in units of the movie; 0: the button's own.</summary>
    public double Reach
    {
        get => reach;
        set
        {
            if (value == reach) return;
            reach = value;
            if (HasButton) HitsChanged();
        }
    }

    /// <summary>Where the button is pressed.</summary>
    public RectD ButtonHits => Button with { Y = Button.Y - More, H = Button.H + 2 * More };
    double More => Math.Max(0, reach - Button.H) / 2;

    /// <summary>The toast that shows has the button.</summary>
    public bool HasButton => Shown?.Type == LevelUp;

    protected override void AddHits(AsGraphics g)
    {
        if (!HasButton) return;
        var b = ButtonHits;
        g.drawRect(b.X, b.Y, b.W, b.H);
    }

    public override object At(double x, double y)
    {
        if (Shown?.Type != LevelUp) return null;
        var b = ButtonHits;
        return x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H ? ButtonHit : null;
    }

    /// <summary>The button was pressed: what it opens is told first, then the toast goes.</summary>
    public override void Press(object hit)
    {
        if (!ReferenceEquals(hit, ButtonHit) || Shown is not { Type: LevelUp } toast) return;
        Pressed?.Invoke();
        if (ReferenceEquals(Shown, toast)) Next();     // the book it opened may have ended it already
    }

    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => Button;

    protected override void HoverChanged(object hit)
    {
        if (Hovered == (hit != null)) return;
        Hovered = hit != null;
        if (!Hovered) Held = false;
        Mark();
    }

    void Hold(bool on)
    {
        if (Held == on) return;
        Held = on;
        Mark();
    }
}

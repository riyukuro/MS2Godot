namespace Ms2.Ui.Hud;

/// <summary>What comes up over a head, stands there and goes: a chat balloon or a profile picture, drawn without the movie. What each
/// member does to the picture is what the movie's clip shows after the same call.</summary>
public interface IPopupSign
{
    void SetVisible(bool visible);
    /// <summary>Moves it over the other actors' (the local player's), or back among them.</summary>
    void SetUpper(bool upper);
    void Close();
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}

/// <summary>A chat balloon as <see cref="ChatBalloonController"/> works it.</summary>
public interface IBalloonSign : IPopupSign
{
    /// <summary>open({text, imgPath, bNpc, skin}): it comes up anew with the text and the picture; the skin is a balloon gem's id,
    /// "dead", or empty for the plain one.</summary>
    void Open(string text, string image, string skin);
}

/// <summary>A profile picture as <see cref="PopupProfileImageController"/> works it.</summary>
public interface IProfileSign : IPopupSign
{
    /// <summary>open({imgPath, dead}): it comes up anew, <paramref name="scale"/> times as large as the movie has it.</summary>
    void Open(string image, bool dead, double scale);
}

/// <summary>The icon of an effect as <see cref="BuffBalloonController"/> works it. The movie's clip has no way to go: it is hidden.</summary>
public interface IEffectBalloonSign : IPopupSign
{
    /// <summary>open({imgPath}).</summary>
    void Open(string image);
}

/// <summary>Stands for a sign whose pictures are still read: nothing shows, and its controller works on as ever. The controller's Redraw then
/// gives what is up its real sign, which opens with the values of that moment.</summary>
public sealed class UnreadSign : IShieldSign, ITamingSign, IEffectBalloonSign
{
    static readonly UnreadSign one = new();
    public static readonly Func<UnreadSign> New = () => one;

    public void SetVisible(bool visible) { }
    public void SetUpper(bool upper) { }
    public int Open(long cur, long max) => 0;
    public float Open(long cur, long max, int rank) => 0;
    public void Open(string image) { }
    public void Defend(int width) { }
    public void SetWidth(int width) { }
    public int Width => 0;
    public void Close() { }
    public void Place(float x, float y) { }
    public void Free() { }
}

/// <summary>The emoticon over an actor as <see cref="EmoticonController"/> works it.</summary>
public interface IEmoticonSign
{
    void SetVisible(bool visible);
    /// <summary>open(name): the emoticon of the name from its first frame; nothing for a name there is none of.</summary>
    void Open(string name);
    /// <summary>It stands outside the view: nothing of it is drawn, and it goes on so that it comes back at the frame it would be at.</summary>
    void SetAway(bool away);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}

/// <summary>A text over a place (a portal's countdown, the name of a placed cube), drawn without the uicubeugchead movie.</summary>
public interface ILabelSign
{
    /// <summary>setData(name, guild) and setFontColor: the large line and the small one over it. Both are html, and break where the text does.</summary>
    void Show(string name, string guild, int color);
    void SetVisible(bool visible);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}

/// <summary>What lies in a piece of furniture, as <see cref="BootyPopupController"/> works it.</summary>
public interface IBootySign
{
    void SetText(string name, string description);
    /// <summary>setShow: it comes from its first frame, or goes.</summary>
    void SetShow(bool show);
    void SetVisible(bool visible);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}

/// <summary>The mark over something to gather, as <see cref="MasteryObjectMarkController"/> works it.</summary>
public interface IMarkSign
{
    void SetVisible(bool visible);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void ShowTooltip(bool show);
    /// <summary>The status and the kind are labels of the movie; one it does not have leaves the picture as it was.</summary>
    void SetData(string name, string chance, string status, string kind);
    void Free();
}

/// <summary>What the button of a sale sign looks like.</summary>
public enum HouseSignButton { Up, Over, Down }

/// <summary>A sale sign over a plot as <see cref="HouseMarkController"/> works it. What each member does to the picture is what the movie's
/// clip shows after the same call.</summary>
public interface IHouseSign
{
    void SetVisible(bool visible);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    /// <summary>setIconType: a label of the movie; one it does not have leaves the picture as it was.</summary>
    void SetIcon(string name);
    /// <summary>setWaitingProgress: the share of the waiting time that is left, 1 to 100; 0 turns round and round.</summary>
    void SetWaiting(int share);
    /// <summary>setApart: 0 a plot, 1 an apartment, 2 one sold for merets.</summary>
    void SetApart(int kind);
    void SetAddress(in HouseMarkController.AddressArgs address);
    /// <summary>The box over the sign: it comes from its first frame, or goes.</summary>
    void ShowPopup(bool show);
    void SetButton(HouseSignButton look);
    void Free();
}

/// <summary>The names over the building guide as <see cref="BirdHeadController"/> works them.</summary>
public interface IGuideSign
{
    void SetVisible(bool visible);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    /// <summary>setData and setFontColor: the line, and the small one over it. Both are plain, and break where the text does.</summary>
    void Show(string main, string top, int color);
    /// <summary>setAdditional and showAdditional: the line below.</summary>
    void ShowBelow(string text, bool shown);
    void Free();
}

/// <summary>
/// What a balloon or a profile picture shows from frame to frame when no movie runs it: it comes, stands, goes, and is not seen after
/// that. Frames count from 0 and are those of the movie's symbol, which the picture is drawn from.
/// </summary>
/// <param name="open">The first frame of the coming.</param>
/// <param name="stand">The frame it stands at.</param>
/// <param name="close">The first frame of the going.</param>
/// <param name="last">The one that shows nothing any more.</param>
public sealed class PopupSteps(int open, int stand, int close, int last, bool closesAgain = false, bool closesAnyTime = false)
{
    public static PopupSteps Balloon() => new(1, 14, 15, 25);
    public static PopupSteps Profile() => new(10, 21, 22, 31, closesAgain: true);
    public static PopupSteps Booty() => new(0, 17, 28, 43, closesAnyTime: true);
    /// <summary>The line from a sale sign up to its box, which comes and goes as <see cref="Booty"/>.</summary>
    public static PopupSteps SaleLine() => new(0, 26, 27, 44, closesAnyTime: true);
    /// <summary>There at once.</summary>
    public static PopupSteps Effect() => new(0, 1, 1, 2);

    public int First => open;
    public int Going => close;
    public int Last => last;

    public int Frame { get; private set; }
    public bool Visible { get; private set; }
    /// <summary>Whether another step changes anything.</summary>
    public bool Running { get; private set; }

    /// <summary>It comes, from the start again when it is there already.</summary>
    public void Open() => (Frame, Visible, Running) = (open, true, true);

    /// <summary>It goes; nothing happens before it ever came and when it is gone. One that is going goes on, or begins to go
    /// again (<c>closesAgain</c>, the profile pictures). <c>closesAnyTime</c>: the going begins at every call.</summary>
    public void Close()
    {
        if (!closesAnyTime && (Frame < open || Frame >= close && !(closesAgain && Visible))) return;
        (Frame, Running) = (close, true);
    }

    /// <summary>One frame of the movie's time.</summary>
    public void Step()
    {
        if (!Running) return;
        Frame++;
        if (Frame == stand) Running = false;
        else if (Frame == last) Visible = Running = false;
    }
}

/// <summary>A mark of the quest guide (the arrow over a target, the one over a portal, the distance over the player), as
/// <see cref="QuestNavigationController"/> works it.</summary>
public interface INavigationSign
{
    /// <summary>addChild and removeChild: the one shown last stands over the others.</summary>
    void SetShown(bool shown);
    void SetVisible(bool visible);
    /// <summary>0 to 1.</summary>
    void SetAlpha(float alpha);
    void SetDistance(string text);
    /// <summary>Stage units.</summary>
    void Place(float x, float y);
    void Free();
}

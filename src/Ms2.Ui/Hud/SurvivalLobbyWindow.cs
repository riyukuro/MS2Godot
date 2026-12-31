using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum LobbySpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Act, Info, Ranking, GradeInfo, Reward, Take }

/// <summary>The lobby of the survival round, for a mouse, in the places of the original's.</summary>
public sealed class SurvivalLobbyWindow : PlacedWindow
{
    public const double Wide = 760, High = 785, PageX = 28, PageY = 80, RewardX = PageX + 14.5, RewardY = PageY + 527, SlotX = RewardX + 13.8, SlotY = RewardY + 32.3, SlotStep = 71, SlotSize = 60,
        ActX = PageX + 16, ActY = PageY + 278, ActWide = 258, ActHigh = 86, InfoX = PageX + 17, InfoY = PageY + 219, InfoWide = 156, InfoHigh = 42,
        RankingX = PageX + 616, RankingY = PageY + 398, RankingWide = 70, RankingHigh = 31, GradeX = PageX + 590, GradeY = PageY + 402, GradeSize = 22,
        TakeX = RewardX + 254, TakeY = RewardY + 41, TakeWide = 106, TakeHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of((LobbySpot.None, "nothing"), (LobbySpot.Body, "the panel"), (LobbySpot.Bar, "the title bar, which is dragged"),
        (LobbySpot.GradeInfo, "a sign that only explains"), (LobbySpot.Reward, "an item that is only shown"));

    public SurvivalLobbyView View { get; }

    public SurvivalLobbyWindow(SurvivalLobbyView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 60;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)LobbySpot.Info, 0, InfoX, InfoY, InfoWide, InfoHigh);
        into.Add((int)LobbySpot.Act, 0, ActX, ActY, ActWide, ActHigh, View.Waits ? 1 : 0);
        into.Add((int)LobbySpot.GradeInfo, 0, GradeX, GradeY, GradeSize, GradeSize, pad: false);
        into.Add((int)LobbySpot.Ranking, 0, RankingX, RankingY, RankingWide, RankingHigh);
        if (View.RewardOf != null)
        {
            for (int i = 0; i < View.Rewards.Count; i++)
                if (View.Rewards[i] is { } item) into.Add((int)LobbySpot.Reward, i, SlotX + i * SlotStep, SlotY, SlotSize, SlotSize, item.Item?.ItemId ?? 0);
            into.Add((int)LobbySpot.Take, 0, TakeX, TakeY, TakeWide, TakeHigh, off: !View.CanTake);
        }
        into.Add((int)LobbySpot.Close, 0, 719, 16, 26, 27, pad: false);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((LobbySpot)hit.Part)
        {
            case LobbySpot.Act: View.Press(); break;
            case LobbySpot.Info: View.Info(); break;
            case LobbySpot.Ranking: View.Ranking(); break;
            case LobbySpot.Take: View.PressTake(); break;
            case LobbySpot.Close: CloseAsked?.Invoke(); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)LobbySpot.Act, 0);
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class SurvivalLobbyWindowHost : PlacedWindowHost
{
    public readonly SurvivalLobbyWindow Window;
    protected override bool Fits => true;

    public SurvivalLobbyWindowHost(MapleSurvivalDialogController c, SurvivalLobbyView view, Action released) : this(c, new SurvivalLobbyWindow(view), released) { }
    SurvivalLobbyWindowHost(MapleSurvivalDialogController c, SurvivalLobbyWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        var tip = (LobbySpot)at.Part switch { LobbySpot.Reward => Window.View.TipOf(Window.View.Rewards[at.Index]), LobbySpot.GradeInfo => Window.View.GradeTip(), _ => null };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}

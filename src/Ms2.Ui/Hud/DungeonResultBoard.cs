using System;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the reward window the mouse can be on.</summary>
public enum ResultSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Leave, Mark, Item }

/// <summary>
/// The reward window as the engine draws it: the character, what the dungeon or the minigame gave with its items, and the rank a dungeon
/// run reached, over the darkened screen; one button closes it, one leaves the party.
/// </summary>
public sealed class DungeonResultBoard : PlacedWindow
{
    /// <summary>The movie plays its end, from frame 51 to 71, before it is gone.</summary>
    public const double CloseTime = 20 / 60.0;

    static readonly PressSounds sounds = PressSounds.Of((ResultSpot.None, "nothing"), (ResultSpot.Body, "the window"), (ResultSpot.Bar, "it has no title bar"),
        (ResultSpot.Mark, "it only explains"), (ResultSpot.Item, "it only explains"));

    public readonly DungeonResultView View;
    readonly double leastText, leastTap;
    double closing;

    /// <param name="leastText">The least size of a phone's letters in units of the stage, 0 on a PC (<see cref="DungeonResultLayout"/>).</param>
    /// <param name="leastTap">The least size of what a finger hits, the same.</param>
    public DungeonResultBoard(DungeonResultView view, double leastText = 0, double leastTap = 0) : base(1)
    {
        View = view;
        (this.leastText, this.leastTap) = (leastText, leastTap);
        view.CentredSize = (leastText > 0 || leastTap > 0 ? 2 * DungeonResultLayout.Middle : Width, Height);
        view.Changed = Refresh;
        Refresh();
    }

    public DungeonResultLayout Layout { get; private set; }
    public RowList Items => Lists[0];

    public override double Width => DungeonResultLayout.Width;
    public override double Height => DungeonResultLayout.Height;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    void Refresh()
    {
        var l = Layout = new(View.Rank != null, View.CanLeaveParty, leastText, leastTap);
        var (wide, arrow) = l.Bar;
        Items.Place(l.ListX, l.ListY, l.StepX * l.PerRow, l.ListHeight);
        Items.Bar.Place(l.BarX, l.ListY, wide, arrow, l.BarTrack);
        Items.SetRows((View.Items.Length + l.PerRow - 1) / l.PerRow, l.StepY);
        Items.MarkAll();
        Relay();
    }

    protected override void Lay(PlaceList into)
    {
        var l = Layout;
        into.Begin(0);
        for (int row = Items.First; row < Items.End; row++)
        {
            into.In(row);
            double y = Items.YOf(row);
            for (int i = row * l.PerRow; i < Math.Min((row + 1) * l.PerRow, View.Items.Length); i++)
                into.Add((int)ResultSpot.Item, i, l.ListX + i % l.PerRow * l.StepX, y, l.Phone ? l.StepX : l.Cell, l.Phone ? l.StepY : l.Cell, thing: i + 1);
        }
        into.Begin();
        if (View.Bonus) Add(into, ResultSpot.Mark, l.Mark, false, thing: 1);
        Add(into, ResultSpot.Close, l.Close, View.Closing);
        if (View.CanLeaveParty) Add(into, ResultSpot.Leave, l.Leave, View.Asked || View.Closing);
    }

    static void Add(PlaceList into, ResultSpot part, in (double X, double Y, double Width, double Height) at, bool off, long thing = 0) =>
        into.Add((int)part, 0, at.X, at.Y, at.Width, at.Height, thing, off);

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((ResultSpot)hit.Part == ResultSpot.Leave) View.PressLeave();
    }

    protected override bool Runs => View.Closing && closing < CloseTime;

    /// <summary>How long the window's end has been playing.</summary>
    public double ClosingFor => closing;

    protected override void Run(double dt)
    {
        if (!Runs) return;
        closing += dt;
        if (closing >= CloseTime) View.Ended();
    }
}

/// <summary>Puts <see cref="DungeonResultBoard"/> on the stage in place of the movie.</summary>
public sealed class DungeonResultHost : PlacedWindowHost
{
    public readonly DungeonResultBoard Window;
    readonly DungeonRewardDialogController controller;

    public DungeonResultHost(DungeonRewardDialogController controller, double leastText = 0, double leastTap = 0)
        : this(controller, new DungeonResultBoard(new DungeonResultView(), leastText, leastTap)) { }

    DungeonResultHost(DungeonRewardDialogController controller, DungeonResultBoard window) : base(controller.Movie, window)
    {
        (this.controller, Window) = (controller, window);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.CloseAsked = window.View.PressClose;      // the button asks the server in a room that leaves after the reward; it is not a window's close box
        controller.Native = window.View;
    }

    // the columns come and go by the movie's own timeline
    protected override (double Open, double Close)? FadeOnly => (0, 0);
    protected override bool FadesItself => true;

    protected override void ShowTooltip(in Place at)
    {
        var tip = (ResultSpot)at.Part switch
        {
            ResultSpot.Item => Window.View.TipOf(Window.View.Items[at.Index]),
            ResultSpot.Mark => controller.MarkTooltip(),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}

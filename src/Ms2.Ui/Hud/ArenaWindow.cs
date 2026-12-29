using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum ArenaSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Arena, Reward, Act }

/// <summary>The window of the arenas for one player, for a mouse, in the places of the original's. An arena's place has the arena's number.</summary>
public sealed class ArenaWindow : PlacedWindow
{
    public const double Wide = 784, High = 600, ArenaX = 7, ArenaWide = 266, ArenaHigh = 74, RewardX = 292, RewardY = 421, RewardStep = 64, RewardSize = 60,
        ActX = 432, ActY = 498, ActWide = 189, ActHigh = 60;
    /// <summary>The third arena stands between the first and the second.</summary>
    static readonly double[] tops = [46, 196, 121];
    public static double TopOf(int arena) => tops[arena - 1];

    static readonly PressSounds sounds = PressSounds.Of((ArenaSpot.None, "nothing"), (ArenaSpot.Body, "the panel"), (ArenaSpot.Bar, "the title bar, which is dragged"), (ArenaSpot.Reward, "an item that is only shown"));

    public ArenaView View { get; }

    public ArenaWindow(ArenaView view)
    {
        View = view;
        view.CentredSize = (783.95, 572.95);
        view.Moved = () => Relay(PlacedMarks.All);
        view.Sealed = () => Mark(PlacedMarks.Own);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 55;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 1; i <= ArenaView.Arenas; i++)
            if (View.Has(i)) into.Add((int)ArenaSpot.Arena, i, ArenaX, TopOf(i), ArenaWide, ArenaHigh, off: View.IsShut(i));
        for (int i = 0; i < View.Rewards.Count; i++)
            if (View.Rewards[i] is { } item) into.Add((int)ArenaSpot.Reward, i, RewardX + i * RewardStep, RewardY, RewardSize, RewardSize, item.Item.ItemId);
        if (View.Act != ArenaAct.None) into.Add((int)ArenaSpot.Act, 0, ActX, ActY, ActWide, ActHigh, (int)View.Act);
        into.Add((int)ArenaSpot.Close, 0, 747, 10, 26, 27, pad: false);
    }

    public override bool Chosen(PlaceHit hit) => (ArenaSpot)hit.Part == ArenaSpot.Arena && hit.Index == View.Chosen;

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ArenaSpot)hit.Part)
        {
            case ArenaSpot.Arena: View.Choose(hit.Index); break;
            case ArenaSpot.Act: View.Press(); break;
            case ArenaSpot.Close: CloseAsked?.Invoke(); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)ArenaSpot.Arena, Math.Max(1, View.Chosen));
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class ArenaWindowHost : PlacedWindowHost
{
    public readonly ArenaWindow Window;
    protected override bool Fits => true;

    public ArenaWindowHost(IndividualPvPDialogController c, ArenaView view, Action released) : this(c, new ArenaWindow(view), released) { }
    ArenaWindowHost(IndividualPvPDialogController c, ArenaWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    /// <summary>The large button does something else now: what it is under the mouse explains itself.</summary>
    protected override bool TellsNext => (ArenaSpot)Window.Hover.Part == ArenaSpot.Act;

    protected override void ShowTooltip(in Place at)
    {
        if ((ArenaSpot)at.Part == ArenaSpot.Act && Window.View.Act == ArenaAct.Register) TextTooltip(Localize(ArenaView.RegisterTipKey), at.X, at.Y, at.Width, at.Height, 5);
        if ((ArenaSpot)at.Part == ArenaSpot.Reward && Window.View.TipOf(Window.View.Rewards[at.Index]) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}

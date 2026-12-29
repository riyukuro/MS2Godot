namespace Ms2.Ui.Hud;

public enum SalonsSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Salon }

/// <summary>The list of the three salons (UIBeautyListDialog), whoever draws it.</summary>
public sealed class SalonsView : WindowView
{
    /// <summary>From the top to the bottom: the words of a button and what it reports.</summary>
    public static readonly (string Label, string Says)[] Salons =
        [("$s_beauty_list_beauty", "onClickHair"), ("$s_beauty_list_coloring", "onClickColoring"), ("$s_beauty_list_face", "onClickFace")];
    public const string Title = "$s_beauty_list_title";
    public void Go(int salon) => Tell(Salons[salon].Says);
}

/// <summary>The list for a mouse, in the places of uibeautylistdialog.gfx.</summary>
public sealed class SalonsWindow : PlacedWindow
{
    public const double W = 282, H = 192, ButtonX = 10, ButtonY = 56, ButtonWide = 262, ButtonHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of((SalonsSpot.None, "nothing"), (SalonsSpot.Body, "the panel"));

    public SalonsView View { get; }
    public SalonsWindow(SalonsView view)
    {
        View = view;
        view.CentredSize = (W, H);
    }

    public override double Width => W;
    public override double Height => H;
    /// <summary>The original's cannot be moved either.</summary>
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < SalonsView.Salons.Length; i++) into.Add((int)SalonsSpot.Salon, i, ButtonX, ButtonY + i * ButtonHigh, ButtonWide, ButtonHigh);
        into.Begin();
        into.Add((int)SalonsSpot.Close, 0, 246, 12, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift) { if (hit.Part == (int)SalonsSpot.Salon) View.Go(hit.Index); }
    public override (int Part, int Index) PadFirst => ((int)SalonsSpot.Salon, 0);
}

/// <summary>The stage side of <see cref="SalonsWindow"/>.</summary>
public sealed class SalonsWindowHost : PlacedWindowHost
{
    public readonly SalonsWindow Window;

    public SalonsWindowHost(BeautyListDialogController controller) : this(controller, new SalonsWindow(new SalonsView())) { }

    SalonsWindowHost(BeautyListDialogController controller, SalonsWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;
}

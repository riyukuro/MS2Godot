using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum TraitSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Trait, Learn, Kind, Info, Reset }

/// <summary>
/// The window of the abilities for a mouse, in the places of the original's: a row for each kind with its abilities, the points that are
/// left and the button that takes all of them back. What it shows and reports is <see cref="CharacterAbilityView"/>'s.
/// </summary>
public sealed class CharacterAbilityWindow : PlacedWindow
{
    public const double W = 996, H = 764;
    /// <summary>The kinds: how far the first is from the top, and the next from it.</summary>
    static readonly double[] rows = [137.05, 268.05, 400.05, 532.05, 665.05];
    public static int MostKinds => rows.Length;
    /// <summary>The abilities a row has room for.</summary>
    public const int MostInRow = 11;
    public static double RowY(int kind) => rows[kind];
    public const double RowX = 512.05, KindX = RowX - 452, KindDown = -48.05, KindWidth = 68, KindHeight = 80;
    /// <summary>An ability from its row's beginning, its picture and its button.</summary>
    public const double TraitX = RowX - 358, TraitDown = -44.05, TraitStep = 72, SlotIn = 3, SlotSize = 60, LearnX = 22, LearnY = 70, LearnWidth = 24, LearnHeight = 25;
    public const double InfoX = 733, FootY = 741, InfoSize = 22, ResetX = 884, ResetY = 737, ResetWidth = 100.8, ResetHeight = 31;

    static readonly PressSounds sounds = PressSounds.Of(
        (TraitSpot.None, "nothing"), (TraitSpot.Body, "the panel"), (TraitSpot.Bar, "the title bar"), (TraitSpot.Track, "no list"), (TraitSpot.Up, "no list"), (TraitSpot.Down, "no list"), (TraitSpot.Thumb, "no list"),
        (TraitSpot.Trait, "a picture with a tooltip"), (TraitSpot.Kind, "a picture with a tooltip"), (TraitSpot.Info, "a sign with a tooltip"));

    public CharacterAbilityView View { get; }

    public CharacterAbilityWindow(CharacterAbilityView view)
    {
        View = view;
        view.CentredSize = (W, H);     // what shows: the movie counts what it hides too
        view.Moved = _ => Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 70;
    public override PressSounds Sounds => sounds;

    void Put(PlaceList into, TraitSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) =>
        into.Add((int)part, index, x, y, w, h, thing, off, FingerHit.Target, true);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        if (View.Shut.Length == 0)
        {
            for (int k = 0; k < Math.Min(View.Kinds.Count, MostKinds); k++)
            {
                var kind = View.Kinds[k];
                Put(into, TraitSpot.Kind, kind.Id, KindX, RowY(k) + KindDown, KindWidth, KindHeight, kind.Id);
                for (int i = 0; i < kind.Traits.Count; i++)
                {
                    var t = kind.Traits[i];
                    double x = TraitX + i * TraitStep, y = RowY(k) + TraitDown;
                    Put(into, TraitSpot.Trait, t.Id, x + SlotIn, y + SlotIn, SlotSize, SlotSize, t.Id);
                    if (!t.Learned && !t.Locked) Put(into, TraitSpot.Learn, t.Id, x + LearnX, y + LearnY, LearnWidth, LearnHeight, t.Id, !View.CanLearn(t.Id));
                }
            }
            Put(into, TraitSpot.Info, 0, InfoX, FootY, InfoSize, InfoSize);
            Put(into, TraitSpot.Reset, 0, ResetX, ResetY, ResetWidth, ResetHeight, off: !View.CanReset);
        }
        Put(into, TraitSpot.Close, 0, 967, 16, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((TraitSpot)hit.Part)
        {
            case TraitSpot.Learn: View.PickLearn(hit.Index); break;
            case TraitSpot.Reset: View.PickReset(); break;
        }
    }

    public override string PadWord(PlaceHit hit) => (TraitSpot)hit.Part switch
    {
        TraitSpot.Reset => "$s_characterability_reset_button",
        TraitSpot.Trait or TraitSpot.Kind or TraitSpot.Info => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.Kinds is [{ Traits: [var t, ..] }, ..] ? ((int)TraitSpot.Trait, t.Id) : ((int)TraitSpot.Close, 0);
}

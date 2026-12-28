using System;

namespace Ms2.Ui.Hud;

/// <summary>
/// Where the sliders and the places of <see cref="CreateCustom"/> stand under each other, and how the mouse holds a slider's knob: it is
/// held where it was taken, and a press beside it brings it there. The window says where they begin and which parts of its own they are.
/// </summary>
/// <param name="pitch">From one slider to the next.</param>
public sealed class CustomRows(Func<CreateCustom> of, double pitch, int sliderPart, int placePart)
{
    public const double PlaceX = 16, PlaceY = 24, PlaceUp = 0.45, PlacePitchX = 54, PlacePitchY = 60, PlaceWidth = 54, PlaceHeight = 57;
    public const int PlacesInRow = 5;
    /// <summary>A slider from its label's corner: the middle of the knob goes from one end of the track to the other.</summary>
    public const double TrackWidth = 246.4, ThumbX = 6.4, ThumbY = 22, ThumbWidth = 22, SliderRange = 247.4;
    /// <summary>The steps of a slider for the pad's directions.</summary>
    const int PadSteps = 20;

    /// <summary>The corner of the first label.</summary>
    public Func<(double X, double Y)> At = static () => default;

    public CreateCustom Custom => of();
    public int Sliders => Custom?.Sliders ?? 0;
    /// <summary>The places to choose are the first ones; one more that no press takes tells that the hand can put the part anywhere.</summary>
    public int PlaceRows => Custom is { Positions.Count: > 0 and var n } ? n / PlacesInRow + 1 : 0;
    public double Height => Sliders * pitch + (PlaceRows > 0 ? PlaceY + PlaceRows * PlacePitchY : 0);

    public (double X, double Y) SliderAt(int slider) => At() is var (x, y) ? (x, y + slider * pitch) : default;
    public (double X, double Y) PlacesAt => SliderAt(Sliders);
    public (double X, double Y) PositionAt(int i) => PlacesAt is var (x, y) ? (x + PlaceX + i % PlacesInRow * PlacePitchX, y + PlaceY - PlaceUp + i / PlacesInRow * PlacePitchY) : default;

    public void Lay(PlaceList into, bool off)
    {
        if (Custom is not { } custom) return;
        for (int i = 0; i < Sliders; i++)
        {
            var (x, y) = SliderAt(i);
            into.Add(sliderPart, i, x + ThumbX - 4, y + ThumbY - 4, SliderRange + ThumbWidth + 8, 30, i, off);
        }
        for (int i = 0; i < custom.Positions.Count; i++)
        {
            var (x, y) = PositionAt(i);
            into.Add(placePart, i, x, y, PlaceWidth, PlaceHeight, i, off);
        }
    }

    /// <summary>The corner of a slider's knob now.</summary>
    public (double X, double Y) KnobAt(int slider) => SliderAt(slider) is var (x, y) ? (x + ThumbX + SliderRange * (Custom?.ShareOf(slider) ?? 0), y + ThumbY) : default;

    double heldAt;
    /// <summary>The mouse went down on a part; whether it was a slider.</summary>
    public bool Taken(PlaceHit part, double x)
    {
        if (part.Part != sliderPart) return false;
        double knob = KnobAt(part.Index).X;
        bool on = x >= knob && x < knob + ThumbWidth;
        heldAt = on ? knob : x - ThumbWidth / 2;
        if (!on) Slide(part.Index);
        return true;
    }

    public bool Dragged(PlaceHit part, double byX)
    {
        if (part.Part != sliderPart) return false;
        heldAt += byX;
        if (byX != 0) Slide(part.Index);
        return true;
    }

    void Slide(int slider) => Custom?.Slide(slider, (heldAt - SliderAt(slider).X - ThumbX) / SliderRange);

    /// <summary>The pad's directions on a slider.</summary>
    public void Step(int slider, int by) { if (Custom is { } c) c.Slide(slider, (Math.Round(c.ShareOf(slider) * PadSteps) + by) / PadSteps); }
}

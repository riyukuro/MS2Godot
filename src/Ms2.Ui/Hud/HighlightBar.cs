using System;
using System.Numerics;
using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What draws the notice buttons for <see cref="HighlightGameMenuController"/>.</summary>
public interface IHighlightView
{
    AsObject Open(UiHost host);
    /// <summary>The kinds to show, as bits of <see cref="HighlightGameMenuController.Kinds"/>.</summary>
    void ShowKinds(int mask);
    /// <summary>How much higher than the movie's the row is, for what stands over it.</summary>
    double Raise { get; }
}

public enum HighlightPart { None, Button }

/// <summary>
/// The row of notice buttons (movie "uihighlightgamemenu"): one for each kind that has something to do, always in the order of
/// the kinds, the row centred on the point it is placed by. A button that comes in moves the others at once, as in the movie.
/// </summary>
public sealed class HighlightBar : IDrawnWindow
{
    /// <summary>The movie's own measures: a button every 53, its press area 37 x 44 standing a little over the row's line.</summary>
    public const double Step = 53, ButtonY = -10.85, ButtonWidth = 37, ButtonHeight = 44, Foot = ButtonY + ButtonHeight;
    /// <summary>Only the bag's button wears the "new" tag.</summary>
    public const int Tagged = HighlightGameMenuController.Inven;

    /// <summary>A press of a kind's button.</summary>
    public Action<int> Picked;
    /// <summary>The mouse came to another button, -1 for none.</summary>
    public Action<int> Hovered;
    /// <summary>The row is wider or narrower: the hit area follows.</summary>
    public Action Resized;
    public Action Changed { get; set; }
    public bool Dirty { get; private set; } = true;

    /// <summary>How much larger than the movie's a button is. Between two buttons is the movie's room, and the row grows up from the
    /// line it stands on, <see cref="Lift"/> over the movie's.</summary>
    public double Scale { get; private set; } = 1;
    public double Lift { get; private set; }
    /// <summary>From one button to the next, and how much higher than the movie's the row is.</summary>
    public double Pitch => ButtonWidth * Scale + Step - ButtonWidth;
    public double Raise => ButtonHeight * (Scale - 1) + Lift;
    /// <summary>The scale that makes a button <paramref name="finger"/> wide, in stage units; never smaller than the movie's.</summary>
    public static double ScaleFor(double finger) => Math.Max(1, finger / ButtonWidth);

    public void SetSize(double scale, double lift = 0)
    {
        if (scale == Scale && lift == Lift) return;
        (Scale, Lift) = (scale, lift);
        Pressed = -1;
        SetHover(-1);
        Resized?.Invoke();
        MarkAll();
    }

    public int Mask { get; private set; }
    public int Count => BitOperations.PopCount((uint)Mask);
    /// <summary>The kind under the mouse and the one held down, -1 for none.</summary>
    public int Hover { get; private set; } = -1;
    public int Pressed { get; private set; } = -1;

    public bool Shows(int kind) => (Mask >> kind & 1) != 0;

    /// <summary>Where a kind's button begins, from the middle of the row.</summary>
    public double PlaceOf(int kind) => Pitch * (BitOperations.PopCount((uint)(Mask & (1 << kind) - 1)) - Count / 2.0);
    public ChatRect ButtonRect(int kind) => new(PlaceOf(kind), ButtonY - Raise, ButtonWidth * Scale, ButtonHeight * Scale);
    /// <summary>The buttons and what is between them.</summary>
    public ChatRect Panel => Count == 0 ? default : new(-Pitch * Count / 2, ButtonY - Raise, Pitch * (Count - 1) + ButtonWidth * Scale, ButtonHeight * Scale);

    public string StateOf(int kind) => Hover != kind ? "up" : Pressed == kind ? "down" : "over";

    public void MarkAll() { Dirty = true; Changed?.Invoke(); }

    /// <summary>Whether to draw again, once.</summary>
    public bool TakeDirty()
    {
        bool was = Dirty;
        Dirty = false;
        return was;
    }

    public void Show(int mask)
    {
        if (mask == Mask) return;
        Mask = mask;
        // another button may be under the mouse now: neither its tooltip nor a press begun on the old one goes over to it
        Pressed = -1;
        SetHover(-1);
        Resized?.Invoke();
        MarkAll();
    }

    /// <summary>The kind whose button is at a place, -1 for none.</summary>
    public int KindAt(double x, double y)
    {
        for (int kind = 0; Mask >> kind != 0; kind++)
            if (Shows(kind) && ButtonRect(kind).Has(x, y)) return kind;
        return -1;
    }

    public bool Pressing => Pressed >= 0;
    public bool Counting => false;
    public void Advance(double dt) { }
    public void Wake() => Changed?.Invoke();

    void SetHover(int kind)
    {
        kind = Lights.Of(kind, Pressed, -1);
        if (kind == Hover) return;
        Hover = kind;
        MarkAll();
        Hovered?.Invoke(kind);
    }

    void EndPress()
    {
        if (Pressed < 0) return;
        Pressed = -1;
        MarkAll();
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y) => SetHover(KindAt(x, y));
    public void MouseGone() { SetHover(-1); EndPress(); }
    public void PressedOutside() => EndPress();

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        Pressed = Hover;
        MarkAll();
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        int from = Pressed;
        EndPress();
        MouseMove(x, y);
        if (from >= 0 && Hover == from) Picked?.Invoke(from);
    }

    public void RightDown(double x, double y) => MouseMove(x, y);
    public void RightUp(double x, double y) => MouseMove(x, y);
    public bool Wheel(double x, double y, int notches) => false;

    static readonly PressSounds PartSounds = PressSounds.Of((HighlightPart.None, "between the buttons"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => PartSounds[(int)(KindAt(x, y) < 0 ? HighlightPart.None : HighlightPart.Button)];
}

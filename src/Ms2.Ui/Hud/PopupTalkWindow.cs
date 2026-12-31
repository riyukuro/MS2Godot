using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>What a line of the small npc talk shows. <see cref="End"/> null: the button is hidden (the last line).</summary>
public sealed record PopupTalkLine(string Portrait, string Npc, string Text, string End, string Next)
{
    /// <summary>The keys the labels name in brackets.</summary>
    public string EndKey { get; init; } = "";
    public string NextKey { get; init; } = "";
}

/// <summary>The window <see cref="PopupNpcTalkController"/> fills in place of the movie.</summary>
public interface IPopupTalkWindow
{
    /// <summary>The window's clip on the stage of <paramref name="host"/>.</summary>
    AsObject Open(UiHost host);
    void SetLine(PopupTalkLine line);
}

/// <summary>The parts of the small npc talk.</summary>
public enum PopupTalkSpot { None, Panel, End, Next }

/// <summary>
/// The small npc talk of a field quest drawn by the engine: a picture with the speaker's portrait, the npc's name, a line of the talk
/// and one or two buttons. All places are measured on the running movie of both data sets, in the movie's units.
/// </summary>
public sealed partial class PopupTalkWindow : IDrawnWindow, IPopupTalkWindow
{
    public const double Width = 597, Height = 216;
    public const double EndX = 377, NextX = 483, ButtonY = 163, ButtonWidth = 106, ButtonHeight = 42;
    /// <summary>Ours: with fingers the buttons are this much larger. They keep under the text and reach a little over the lower edge.</summary>
    public const double FingerSize = 1.6, FingerY = 165, FingerEdge = 12, FingerGap = 8;
    /// <summary>Without a name over them the words have its room too: about the middle the original gives them (116), and not over the buttons.</summary>
    public const double WordsAloneY = 68, WordsAloneHeight = 96;
    /// <summary>The portrait's corner; its picture has its own size and is cut at the frame's opening.</summary>
    public const double PortraitX = 12, PortraitY = 12;
    /// <summary>A button's words, null for none. With fingers they name no key.</summary>
    public string LabelOf(PopupTalkSpot spot)
    {
        var (label, key) = spot == PopupTalkSpot.End ? (Line.End, Line.EndKey) : (Line.Next, Line.NextKey);
        if (!Fingers || label == null || string.IsNullOrEmpty(key)) return label;
        string bare = label.Replace($"({key})", "", StringComparison.Ordinal).Replace($"[{key}]", "", StringComparison.Ordinal).Trim();
        return bare.Length > 0 ? bare : label;
    }

    /// <summary>The speaker's pictures, by the name the talk script gives.</summary>
    public const string PortraitPath = @"img://icon:Data\Resource\Image\Quest\Portrait\{0}.png";

    public PopupTalkLine Line { get; private set; } = new("", "", "", null, "");

    /// <summary>The window is used with fingers.</summary>
    public bool Fingers
    {
        get => fingers;
        set
        {
            if (fingers == value) return;
            fingers = value;
            MouseGone();
            Mark(true);
        }
    }
    bool fingers;
    public double ShownHeight => fingers ? FingerY + ButtonHeight * FingerSize : Height;

    /// <summary>Where a button stands.</summary>
    public RectD Box(PopupTalkSpot button)
    {
        bool ends = button == PopupTalkSpot.End;
        if (!fingers) return new(ends ? EndX : NextX, ButtonY, ButtonWidth, ButtonHeight);
        double w = ButtonWidth * FingerSize;
        return new(Width - FingerEdge - w - (ends ? w + FingerGap : 0), FingerY, w, ButtonHeight * FingerSize);
    }

    /// <summary>The path of the speaker's picture, null for none.</summary>
    public string Portrait => Line.Portrait.Length > 0 ? string.Format(PortraitPath, Line.Portrait) : null;
    public PopupTalkSpot Hover { get; private set; }
    public PopupTalkSpot Held { get; private set; }

    /// <summary>What the line shows has to be drawn again; without it only the look of the buttons.</summary>
    public bool LineChanged { get; private set; } = true;
    public bool Dirty { get; private set; } = true;
    public Action Changed { get; set; }

    public Func<UiHost, AsObject> Opening;
    /// <summary>A button was clicked: the movie's callback of that name.</summary>
    public Action<string> Report;

    public AsObject Open(UiHost host) => Opening?.Invoke(host);

    public void SetLine(PopupTalkLine line)
    {
        // a button whose words or place change under a held mouse was not what the player pressed
        if (line.End != Line.End || line.Next != Line.Next) Held = PopupTalkSpot.None;
        Line = line;
        Mark(true);
        if (!double.IsNaN(mouseX)) SetHover(HitTest(mouseX, mouseY));
    }

    void Mark(bool line)
    {
        LineChanged |= line;
        if (Dirty) return;
        Dirty = true;
        Changed?.Invoke();
    }

    public void MarkAll() => Mark(true);
    public void Drawn() => Dirty = LineChanged = false;

    public PopupTalkSpot HitTest(double x, double y)
    {
        if (On(PopupTalkSpot.Next)) return PopupTalkSpot.Next;
        if (Line.End != null && On(PopupTalkSpot.End)) return PopupTalkSpot.End;
        return x >= 0 && y >= 0 && x < Width && y < Height ? PopupTalkSpot.Panel : PopupTalkSpot.None;

        bool On(PopupTalkSpot button)
        {
            var b = Box(button);
            return x >= b.X && y >= b.Y && x < b.X + b.W && y < b.Y + b.H;
        }
    }

    static bool IsButton(PopupTalkSpot spot) => spot is PopupTalkSpot.End or PopupTalkSpot.Next;

    /// <summary>The state of a button's picture.</summary>
    public string LookOf(PopupTalkSpot button) => Hover != button ? "up" : Held == button ? "down" : "over";

    // ---- the mouse

    double mouseX = double.NaN, mouseY;

    void SetHover(PopupTalkSpot spot)
    {
        spot = Lights.Of(spot, Held, default);
        if (spot == Hover) return;
        Hover = spot;
        Mark(false);
    }

    void Hold(PopupTalkSpot spot)
    {
        if (spot == Held) return;
        Held = spot;
        Mark(false);
    }

    public bool Pressing => Held != PopupTalkSpot.None;
    public bool Counting => false;
    public void Advance(double dt) { }
    public void Wake() => Changed?.Invoke();

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(HitTest(x, y));
    }

    public void MouseGone()
    {
        mouseX = double.NaN;
        Hold(PopupTalkSpot.None);
        SetHover(PopupTalkSpot.None);
    }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        Hold(IsButton(Hover) ? Hover : PopupTalkSpot.None);
    }

    public void MouseUp(double x, double y, bool shift)
    {
        var held = Held;
        Hold(PopupTalkSpot.None);
        MouseMove(x, y);
        if (held == Hover) Press(held);
    }

    /// <summary>What a click on a button does.</summary>
    public void Press(PopupTalkSpot button)
    {
        if (button == PopupTalkSpot.Next) Report?.Invoke("onClickNext");
        else if (button == PopupTalkSpot.End && Line.End != null) Report?.Invoke("onClickEnd");
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;
    public void PressedOutside() { }

    static readonly PressSounds PartSounds = PressSounds.Of((PopupTalkSpot.None, "no part"), (PopupTalkSpot.Panel, "the window's picture and its texts"));
    public PressSounds Sounds => PartSounds;
    public string PressSound(double x, double y) => PartSounds[(int)HitTest(x, y)];
}

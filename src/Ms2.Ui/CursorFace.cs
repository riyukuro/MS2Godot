using System;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui;

/// <summary>What <see cref="MouseCursorController"/> drives: the cursor movie's clip, or the pointer the game draws itself.</summary>
public interface ICursorFace
{
    /// <summary>The type it shows, one of <see cref="CursorFace.Labels"/>.</summary>
    int Type { get; }
    /// <summary>"fireCursorEvent" of the other movies.</summary>
    void Fire(object type);
    /// <summary>ASMouseCursor::ChangeType.</summary>
    void ChangeType(int type);
    /// <summary>"fireCursorMouseEvent": the shown type plays that label.</summary>
    void Press(string label);
    /// <summary>It shows the picture of a press, where the type has one (<see cref="CursorFace.Frames"/>).</summary>
    bool Pressed { get; }
    void Lock();
    void Unlock();
    /// <summary>The hint beside the talk and interact types; empty: none.</summary>
    void SetText(string text);
    bool HintVisible { get; }
    void SetScale(double scale);
}

/// <summary>The clip of the cursor movie (ASMouseCursor, gfxui/asmousecursor.cpp).</summary>
public sealed class MovieCursorFace(UiHost host, AsObject cursor) : ICursorFace
{
    public int Type => (int)Rt.ToNumber(host.Invoke(cursor, "getCursorType"));
    public void Fire(object type) { host.Invoke(cursor, "fireCursorEvent", type); Turned(); }
    public void ChangeType(int type) { host.Invoke(cursor, "changeType", (uint)type); Turned(); }
    public void Press(string label)
    {
        host.Invoke(cursor, "fireCursorMouseEvent", label);
        int type = Type;
        pressed = label == "down" && CursorFace.Frames(type, CursorFace.Acts.Down) > 0 ? type : -1;
    }

    int pressed = -1;   // the type that plays its press
    public bool Pressed => pressed >= 0;
    void Turned() { if (pressed >= 0 && Type != pressed) pressed = -1; }
    public void Lock() => host.Invoke(cursor, "lock");
    public void Unlock() => host.Invoke(cursor, "unlock");
    public bool HintVisible => AnyHintVisible(cursor);

    /// <summary>An empty hint hides the clip's hint field and its ground, so that over a link only the hand shows.</summary>
    public void SetText(string text)
    {
        bool show = !string.IsNullOrEmpty(text);
        SetHintVisible(cursor, show);
        if (show) host.Invoke(cursor, "setText", text);
    }

    public void SetScale(double scale)
    {
        host.Set(cursor, "scaleX", scale);
        host.Set(cursor, "scaleY", scale);
    }

    static bool AnyHintVisible(AsObject node)
    {
        if (node is not AsContainer c) return false;
        for (int i = 0; i < c.numChildren; i++)
        {
            var child = c.getChildAt(i);
            if (child == null) continue;
            if (child.name is "textField" or "bg") { if (child.visible) return true; }
            else if (AnyHintVisible(child)) return true;
        }
        return false;
    }

    static void SetHintVisible(AsObject node, bool visible)
    {
        if (node is not AsContainer c) return;
        for (int i = 0; i < c.numChildren; i++)
        {
            var child = c.getChildAt(i);
            if (child == null) continue;
            if (child.name is "textField" or "bg") child.visible = visible;
            else SetHintVisible(child, visible);
        }
    }
}

/// <summary>
/// The state of the pointer the game draws itself: its type, what a press or a release plays, and the hint. The rules are those the
/// client's calls have on its cursor clip (PointerFaceTests plays both side by side):
/// a type out of range is the hand; the same type again changes nothing, so a press goes on; a lock holds the type, not the presses;
/// a press plays three pictures and stays at the last, a release plays them back, and the same one again starts neither anew; a hint is kept by a talk or interact pointer only,
/// and goes with it.
/// </summary>
public sealed class CursorFace : ICursorFace
{
    /// <summary>The types by number (Unk_MouseCursorType), which are the labels of the movie's clip.</summary>
    public static readonly string[] Labels = { "hand", "disable", "move", "text", "rotate", "drag", "resizeLT", "resizeRT", "sell", "talk", "gamepad", "interact" };

    const int Hand = MouseCursorController.Hand, Move = 2, Text = 3, Drag = 5;
    public const int Gamepad = 10;

    public enum Acts { Rest, Down, Up }

    public int Type { get; private set; }
    public Acts Act { get; private set; }
    public bool Pressed => Act == Acts.Down;
    /// <summary>The picture of <see cref="Act"/>, from 0; the last one stays.</summary>
    public int Frame { get; private set; }
    public string Hint { get; private set; } = "";
    public bool Locked { get; private set; }

    /// <summary>The picture or the hint changed.</summary>
    public event Action Changed;

    /// <summary>How many pictures a type has for an act; 0 when it shows no presses.</summary>
    public static int Frames(int type, Acts act) => (type, act) switch
    {
        (_, Acts.Rest) => 1,
        (Gamepad, Acts.Down) => 1,
        (Gamepad, Acts.Up) => 18,
        (Hand or Move or Text or Drag, _) => 3,
        _ => 0,
    };

    /// <summary>How long a release lasts: until then another one changes nothing, as a second press does as long as the button is down.</summary>
    const int ReleaseFrames = 10;
    int age;

    /// <summary><see cref="Step"/> still has something to do.</summary>
    public bool Playing => Frame < Frames(Type, Act) - 1 || Act == Acts.Up && Type != Gamepad;

    /// <summary>The next picture, one movie frame later.</summary>
    public void Step()
    {
        if (!Playing) return;
        if (++age >= ReleaseFrames && Act == Acts.Up && Type != Gamepad) { (Act, Frame) = (Acts.Rest, 0); return; }   // the same picture
        if (Frame >= Frames(Type, Act) - 1) return;
        Frame++;
        Changed?.Invoke();
    }

    public void Fire(object type) => ChangeType(type is uint u ? (int)u : Rt.ToInt32(type));

    public void ChangeType(int type)
    {
        if (Locked) return;
        if (type < 0 || type >= Labels.Length) type = Hand;
        if (type == Type) return;
        (Type, Act, Frame, Hint) = (type, Acts.Rest, 0, "");
        Changed?.Invoke();
    }

    public void Press(string label)
    {
        var act = label switch { "down" => Acts.Down, "up" => Acts.Up, "over" or "default" => Acts.Rest, _ => (Acts?)null };
        if (act is not { } to || Frames(Type, to) == 0 || to == Acts.Rest && Act == Acts.Rest) return;
        age = 0;
        if (Act == to) return;
        (Act, Frame) = (to, 0);
        Changed?.Invoke();
    }

    public void Lock() => Locked = true;
    public void Unlock() => Locked = false;

    public void SetText(string text)
    {
        text ??= "";
        if (!SystemCursorShapes.KeepsMovie(Type) || text == Hint) return;
        Hint = text;
        Changed?.Invoke();
    }

    public bool HintVisible => Hint.Length > 0;
    public void SetScale(double scale) => Changed?.Invoke();
}

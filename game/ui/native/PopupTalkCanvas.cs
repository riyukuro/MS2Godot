using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The small npc talk of a field quest, drawn from <see cref="PopupTalkWindow"/>: the frame once, the speaker, the name and the words
/// with each line, the buttons with the mouse. The frame, the buttons and the text formats come from the player's own movie file.
/// </summary>
public sealed partial class PopupTalkCanvas : NativeWindowCanvas
{
    public const string Movie = "uipopupnpctalkdialog";
    const string Window = "UIPopupNpcTalk", EndButton = "export_btn_type_a_apply", NextButton = "export_btn_type_b";
    static readonly StringName NodeName = "PopupTalkCanvas";

    readonly PopupTalkWindow win;
    DrawLayer face, words;
    PictureText nameField, textField;
    Vector2[][] mask;       // the frame's opening, which the speaker shows through
    Part end, next;

    public PopupTalkCanvas(PopupTalkHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static NativePicture Frame(NativePictures pics) => pics.Part(Window, "frame", static (name, cls) => name == null && cls == null, 0, Transform2D.Identity, to: 1);

    /// <summary>Everything the window can show, prepared before it is first opened.</summary>
    public static void Ask(NativePictures pics)
    {
        Frame(pics);
        Only(pics, Window, "m_npc");
        Only(pics, Window, "m_script");
        foreach (string s in new[] { EndButton, NextButton })
            for (int f = pics.Timeline(s).Frames - 1; f >= 0; f--) pics.Get(s, f);
    }

    PictureText FieldOf(string name)
    {
        foreach (var t in Only(pics, Window, name).Texts) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, default, "");
    }

    protected override void Make()
    {
        DrawPicture(NewLayer(), Frame(pics), Vector2.Zero);
        face = NewLayer();
        words = NewLayer();
        (nameField, textField) = (FieldOf("m_npc"), FieldOf("m_script"));
        mask = pics.MaskOver(Window, "m_portrait");
        end = NewPart(EndButton, 0, DrawButton);
        next = NewPart(NextButton, 1, DrawButton);
    }

    protected override void Fill()
    {
        bool line = win.LineChanged;
        win.Drawn();
        if (line) DrawLine();
        ShowButton(end, win.Line.End, PopupTalkSpot.End, line);
        ShowButton(next, win.Line.Next, PopupTalkSpot.Next, line);
    }

    void DrawLine()
    {
        face.Clear();
        if (win.Portrait is { } path && image(path) is { } picture)
        {
            NativeSweep.DrawThrough(face, mask, new Rect2((float)PopupTalkWindow.PortraitX, (float)PopupTalkWindow.PortraitY, picture.GetSize()), picture);
        }
        words.Clear();
        DrawText(words, nameField, win.Line.Npc, Vector2.Zero);
        // a line of the talk too long for its room, or grown by the text size option, is made smaller, not cut
        var room = textField;
        if (win.Line.Npc.Length == 0) room = room with { Rect = new Rect2(room.Rect.Position.X, (float)PopupTalkWindow.WordsAloneY, room.Rect.Size.X, (float)PopupTalkWindow.WordsAloneHeight) };
        DrawRich(words, room, win.Line.Text, Vector2.Zero, middle: true, shrinks: true, freely: true);
    }

    void ShowButton(Part p, string label, PopupTalkSpot spot, bool again)
    {
        if (label == null) { if (p.State != null) Hide(p); return; }
        string look = win.LookOf(spot);
        if (again || p.State != look) Show(p, look);
    }

    void DrawButton(Part p)
    {
        bool ends = p.Index == 0;
        var box = win.Box(ends ? PopupTalkSpot.End : PopupTalkSpot.Next);
        float size = (float)(box.H / PopupTalkWindow.ButtonHeight);
        Put(p.Layer, new Transform2D(0, new Vector2(size, size), 0, new Vector2((float)box.X, (float)box.Y)));
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, Vector2.Zero);
        if (pic.Texts.Count > 0) DrawText(p.Layer, pic.Texts[0], win.LabelOf(ends ? PopupTalkSpot.End : PopupTalkSpot.Next), Vector2.Zero);
    }
}

using System;
using System.Collections.Generic;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The player menu drawn natively: the picture of <see cref="PlayerMenuHost"/>'s window. The menu is drawn once at its own
/// corner; its slide moves the layer that holds it.</summary>
public sealed partial class PlayerMenuCanvas : NativeWindowCanvas
{
    public const string Movie = "uipopupmenu";
    const string Ground = "popupmenu_scrollinglist_items", Slide = "popupmenu_ani_popup", SlideOut = "_hide";
    const string Head = "UIPopupMenu_fla.ch_info_bg_3", Light = "UIPopupMenu_fla.ch_img_over_5";
    const string HeadGround = "m_bg", TrophyIcon = "m_trophyIcon", JobIcon = "m_jobIcon";
    const string NameField = "m_name", LevelField = "m_level", TrophyField = "m_trophy";
    const string TopLine = "export_renderer_menu_top", Line = "export_renderer_menu", LastLine = "export_renderer_menu_bottom", TextField = "textField";
    const string Jobs = "export_job_icon_partysearch";
    static readonly StringName NodeName = "PlayerMenuCanvas";

    /// <summary>The movie's measures: a line's picture is this much wider than drawn; the words of a line begin so far in; the
    /// picture's box; the middle the name and the trophies stand on, with a sign so far left of them.</summary>
    const float LineScale = 187f / 107, TextX = 3, TextWidthOfLine = 181, PictureX = 46, PictureY = 21, PictureSize = 107;
    const float NameMiddle = 107, SignLeft = 21, NameY = 140, JobY = 147, HeadRoom = 164;
    static readonly Transform2D LineSize = new(new Vector2(LineScale, 0), new Vector2(0, 1), Vector2.Zero);

    readonly PlayerMenuWindow win;
    public PlayerMenuWindow Window => win;
    readonly List<Part> lines = [];
    readonly List<DrawLayer> lights = [];
    DrawLayer root, ground, picture, clip, shine, head;
    NativePictures.Placed sweep;
    float restX;
    int hideFrom, shownFrame = -1;
    bool pictureLate;
    double pictureWait;

    public PlayerMenuCanvas(PlayerMenuHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    // ---- the pictures

    static string SymbolOf(int line, int count) => line == 0 ? TopLine : line == count - 1 ? LastLine : Line;
    static NativePicture HeadTexts(NativePictures p, bool profile) => p.Get(Head, p.FrameOf(Head, profile ? "withCharInfo" : "mini"));

    /// <summary>What a menu shows whatever its number of lines; its ground is stretched at the open.</summary>
    public static void Ask(NativePictures p)
    {
        HeadTexts(p, true);
        HeadTexts(p, false);
        Only(p, Head, HeadGround);
        Only(p, Head, TrophyIcon);
        if (SweepOf(p) is { } light) p.Get(light.Symbol);
        foreach (string s in new[] { TopLine, Line, LastLine }) Rests(p, s, f => { p.Get(s, f, LineSize); p.Get(s, f); });
        p.PlaceOf(Slide, "m_dummy");
        p.PlaceOf(Head, JobIcon);
        p.Timeline(Jobs);
    }

    static NativePictures.Placed SweepOf(NativePictures p) => Array.Find(p.PlacedIn(Light), k => k.Add);

    PictureText Named(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    // ---- layers, from the back to the front

    protected override void Make()
    {
        root = NewLayer();
        ground = NewLayer(root);
        picture = NewLayer(root);
        clip = NewLayer(root);
        RenderingServer.CanvasItemSetCustomRect(clip.Id, true, new Rect2(PictureX, PictureY, PictureSize, PictureSize));
        RenderingServer.CanvasItemSetClip(clip.Id, true);
        shine = NewLayer(clip, additive: true);
        head = NewLayer(root);
        sweep = SweepOf(pics);
        if (sweep != null) DrawPicture(shine, pics.Get(sweep.Symbol), Vector2.Zero);
        else pics.Fail("no light in " + Light);
        restX = pics.PlaceAt(Slide, "m_dummy", PlayerMenuWindow.SlideIn)?.At.Origin.X ?? 0;
        hideFrom = pics.FrameOf(Slide, SlideOut);
    }

    protected override void Fill()
    {
        PutRoot();
        if (!win.TakeDirty() || !win.Shows) return;
        ground.Clear();
        DrawPicture(ground, pics.Stretch(Ground, (float)PlayerMenuWindow.Width, (float)win.Height), Vector2.Zero);
        DrawHead();
        DrawPortrait();
        for (int i = lines.Count; i < win.Lines.Count; i++)
        {
            lines.Add(NewPart(Line, i, DrawLine, NewLayer(root)));
            lights.Add(NewLayer(root, additive: true));
        }
        for (int i = 0; i < lines.Count; i++)
        {
            if (i >= win.Lines.Count) { Hide(lines[i]); lights[i].Clear(); continue; }
            Show(lines[i], win.StateOf(i));
        }
    }

    /// <summary>The slide in and out, and the light over the picture, as the movie's frames have them.</summary>
    void PutRoot()
    {
        int frame = !win.Shows ? -1 : win.Leaves ? hideFrom + win.Frame : Math.Min(win.Frame, PlayerMenuWindow.SlideIn);
        if (frame < 0) { Put(root, null as (Transform2D, float)?); shownFrame = -1; return; }
        if (pics.PlaceAt(Slide, "m_dummy", frame) is { } at)
            Put(root, (new Transform2D(0, new Vector2((float)win.X + at.At.Origin.X - restX, (float)win.Y)), at.Alpha));
        int light = win.Head.Profile && !win.Leaves && win.Counting && !string.IsNullOrEmpty(win.Head.Picture) ? win.Frame : -1;
        if (light == shownFrame || sweep == null) return;
        shownFrame = light;
        Put(shine, light < 0 ? null as (Transform2D, float)? : sweep.At(light));
    }

    // ---- what they show

    void DrawHead()
    {
        head.Clear();
        var h = win.Head;
        var texts = HeadTexts(pics, h.Profile);
        var name = Named(texts, NameField);
        if (!h.Profile)
        {
            DrawTextWithin(head, name, h.Name, Vector2.Zero, name.Rect.Size.X - 4, middle: true);
            return;
        }
        DrawPicture(head, Only(pics, Head, HeadGround), Vector2.Zero);
        var level = Named(texts, LevelField);
        DrawTextWithin(head, level, h.Level, Vector2.Zero, level.Rect.Size.X - 4);
        // a job the signs have no frame for keeps the first, as in the movie
        if (pics.TransformOf(Head, JobIcon) is { } sign)
            DrawPicture(head, pics.Get(Jobs, pics.FrameOf(Jobs, "_" + h.Job), new Transform2D(sign.X, sign.Y, Vector2.Zero)), new Vector2(SignX(name, h.Name), JobY));
        DrawCentred(name, h.Name, middle: true);
        if (h.Trophy.Length == 0) return;
        var trophy = Named(texts, TrophyField);
        if (pics.PlaceOf(Head, TrophyIcon) is { } icon) DrawPicture(head, Only(pics, Head, TrophyIcon), new Vector2(SignX(trophy, h.Trophy) - icon.X, 0));
        // larger letters grow to both sides of the line, so that the number stays beside its sign and off the lines below
        var style = StyleOf(trophy);
        float over = MathF.Round((float)TextMeasure.LineHeight(style.FontClass, style.Size, 0) * (1 - 1 / style.Grown) / 2);
        DrawCentred(trophy with { Rect = new Rect2(trophy.Rect.Position - new Vector2(0, over), trophy.Rect.Size) }, h.Trophy);
    }

    /// <summary>Where a text's sign stands: by the width the movie lays the text out with, or by the letters' own when they are
    /// larger; a half goes to the left.</summary>
    float SignX(PictureText t, string s) =>
        MathF.Ceiling(NameMiddle - Math.Min(Math.Max(TextWidth(t, s), (float)LaidOut(t, s)), HeadRoom) / 2 - .5f) - SignLeft;
    void DrawCentred(PictureText t, string s, bool middle = false) =>
        DrawTextWithin(head, t with { Rect = new Rect2(NameMiddle - HeadRoom / 2 - 2, t.Rect.Position.Y, HeadRoom + 4, t.Rect.Size.Y) }, s, Vector2.Zero, HeadRoom, middle: middle);

    void DrawPortrait()
    {
        picture.Clear();
        pictureLate = false;
        if (!win.Head.Profile || string.IsNullOrEmpty(win.Head.Picture)) return;
        if (image(win.Head.Picture) is not { } tex) { pictureLate = IsDownload(win.Head.Picture); pictureWait = 0; return; }
        picture.Pages.Add(tex);
        RenderingServer.CanvasItemAddTextureRect(picture.Id, new Rect2(PictureX, PictureY, PictureSize, PictureSize), tex.GetRid(), false, Colors.White);
    }

    // a portrait that is still on its way is looked for twice a second
    protected override bool Moves => pictureLate && win.Shows;
    protected override void Move(double delta)
    {
        if (!pictureLate || (pictureWait += delta) < 0.5) return;
        pictureWait = 0;
        if (image(win.Head.Picture) != null) DrawPortrait();
    }

    void DrawLine(Part p)
    {
        if (p.Index >= win.Lines.Count) return;
        string symbol = SymbolOf(p.Index, win.Lines.Count);
        var at = new Vector2((float)PlayerMenuWindow.LineX, (float)win.LineY(p.Index));
        var pic = pics.Get(symbol, p.Frame, LineSize);
        DrawPicture(p.Layer, pic, at);
        lights[p.Index].Clear();
        if (pic.HasAdd) DrawPicture(lights[p.Index], pic, at, true);
        var t = Named(pics.Get(symbol, p.Frame), TextField);
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(TextX, t.Rect.Position.Y, TextWidthOfLine, t.Rect.Size.Y) }, win.Lines[p.Index].Label, at, TextWidthOfLine - 4);
    }
}

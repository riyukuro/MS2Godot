using System;
using Godot;
using Ms2.Ui.Hud;
using Spot = Ms2.Ui.Hud.NativeGlobalPortal.Spot;

namespace Ms2Godot.Ui.Native;

/// <summary>The entrance of a mass event, drawn from <see cref="NativeGlobalPortal"/> with the clips of the player's own movie file: the
/// words and the entries are drawn once, then only their layers move and fade.</summary>
public sealed partial class GlobalPortalCanvas : NativeWindowCanvas
{
    public const string Movie = "uiglobalportaldialog";
    static readonly StringName NodeName = "GlobalPortal";
    const string Dialog = "UIGlobalPortalDialog", Words = "m_text", Exit = "export_btn_exit", Ground = Dialog + "/@1,0";
    static readonly string[] Names = ["m_enterButton1", "m_enterButton2", "m_enterButton3", "m_closeButton"];
    static readonly string[] Buttons = [Dialog + "/" + Names[0], Dialog + "/" + Names[1], Dialog + "/" + Names[2], Exit];
    static readonly NoticeFilm.Rules Rules = new() { Holes = [Words, .. Names] };
    /// <summary>A phone's card has the ground in its own size, and no picture beside it.</summary>
    static readonly NoticeFilm.Rules PhoneRules = new() { Holes = [Words, .. Names], Without = [""] };
    /// <summary>The words of an entry keep off its rim.</summary>
    const float EntryRim = 6, EntryPicture = 32;
    /// <summary>The largest letters an entry has the height for.</summary>
    const float EntryLetter = 26;
    static readonly float PhoneWide = (float)((NativeGlobalPortal.PhoneW - 2 * NativeGlobalPortal.PhoneRim) / NativeGlobalPortal.EntryW);

    readonly NativeGlobalPortal part;
    readonly Part[] parts = new Part[Names.Length];
    NoticeFilm film;
    DrawLayer under, ground, words;
    bool phone;
    int presses;

    public GlobalPortalCanvas(NativeGlobalPortal part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of the notice, in both forms.</summary>
    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Dialog, Rules);
        pics.Get(Dialog + "/" + Words);
        foreach (string s in Buttons)
            for (int f = pics.Timeline(s).Frames - 1; f >= 0; f--)
            {
                pics.Get(s, f);
                if (s != Exit) Wide(pics, s, f);
            }
        for (int n = 1; n <= NativeGlobalPortal.Entries; n++) GroundOf(pics, HighOf(n));
    }

    static double HighOf(int entries) => 2 * NativeGlobalPortal.PhoneRim + NativeGlobalPortal.PhoneWords + entries * (NativeGlobalPortal.EntryH + NativeGlobalPortal.PhoneGap) - NativeGlobalPortal.PhoneGap;
    static NativePicture GroundOf(NativePictures pics, double high) => pics.Stretch(Ground, (float)NativeGlobalPortal.PhoneW, (float)high);
    static NativePicture Wide(NativePictures pics, string symbol, int frame) => pics.Get(symbol, frame, new Transform2D(new Vector2(PhoneWide, 0), new Vector2(0, 1), Vector2.Zero));

    protected override void Make() => Build();

    /// <summary>The layers of one form.</summary>
    void Build()
    {
        phone = part.Phone;
        under = NewLayer();
        film = new NoticeFilm(this, pics, under, Dialog, phone ? PhoneRules : Rules);
        var text = film.Hole(Words);
        ground = phone ? NewLayer(text) : null;
        words = NewLayer(text);
        for (int i = 0; i < Names.Length; i++) parts[i] = NewPart(Buttons[i], i, Draw, NewLayer(film.Hole(Names[i])));
    }

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        if (phone != part.Phone)
        {
            RenderingServer.CanvasItemSetVisible(under.Id, false);
            foreach (var p in parts) Hide(p);
            Build();
            anew = true;
        }
        if (anew) Write();
        bool pressed = presses != part.Presses;
        presses = part.Presses;
        for (int i = 0; i < parts.Length; i++)
        {
            var spot = (Spot)(i + 1);
            if (!part.Has(spot)) { if (parts[i].State != null) Hide(parts[i]); }
            else if (part.LookOf(spot) is var look && (anew || parts[i].State != look || pressed && look == "down"))
            {
                if (pressed && look == "down") parts[i].State = "";     // pressed again while it plays: from its start
                Show(parts[i], look);
            }
        }
        film.Show(part.Frame);
        part.Drawn();
    }

    /// <summary>Where a part of a phone's card goes from the place the film has it at.</summary>
    Vector2 Off(string name) => pics.TransformAt(Dialog, name, NativeGlobalPortal.Stands)?.Origin ?? Vector2.Zero;

    void Write()
    {
        words.Clear();
        var field = pics.Get(Dialog + "/" + Words).Texts[0];
        if (phone)
        {
            ground.Clear();
            var to = -Off(Words);
            DrawPicture(ground, GroundOf(pics, part.PhoneBox.H), to);
            const float rim = (float)NativeGlobalPortal.PhoneRim;
            float wide = (float)part.Box(Spot.Close).X - 2 * rim;
            field = field with { Rect = new Rect2(to + new Vector2(rim + 4, rim), new Vector2(wide, (float)NativeGlobalPortal.PhoneWords - 6)) };
        }
        DrawRich(words, field, part.Text, Vector2.Zero, middle: phone, shrinks: true, freely: true);
    }

    void Draw(Part p)
    {
        var spot = (Spot)(p.Index + 1);
        if (spot == Spot.Close)
        {
            float large = phone ? 1.3f : 1;
            var box = part.Box(spot);
            var at = phone ? new Vector2((float)(box.X + (box.W - NativeGlobalPortal.CloseW * large) / 2), (float)(box.Y + (box.H - NativeGlobalPortal.CloseH * large) / 2)) - Off(Names[p.Index]) : Vector2.Zero;
            Put(p.Layer, new Transform2D(new Vector2(large, 0), new Vector2(0, large), at));
            DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);
            return;
        }
        float by = 1;
        if (phone)
        {
            var box = part.Box(spot);
            Put(p.Layer, new Transform2D(0, new Vector2((float)box.X, (float)box.Y) - Off(Names[p.Index])));
            by = PhoneWide;
        }
        var picture = pics.Get(p.Symbol, p.Frame);
        var shown = phone ? Wide(pics, p.Symbol, p.Frame) : picture;
        DrawPicture(p.Layer, shown, Vector2.Zero);
        var t = picture.Texts[0];
        if (by != 1) t = t with { Rect = new Rect2(t.Rect.Position, new Vector2(t.Rect.Size.X + (float)NativeGlobalPortal.EntryW * (by - 1), t.Rect.Size.Y)) };
        float most = 1;
        if (LargeText)
        {
            // a larger name has all of the entry's height
            t = t with { Rect = new Rect2(t.Rect.Position.X, 0, t.Rect.Size.X, (float)NativeGlobalPortal.EntryH) };
            most = Math.Min(1, EntryLetter / StyleOf(t).Size);
            // all of them in one size, off the first one's picture
            for (int i = 0; i < NativeGlobalPortal.Entries; i++)
                if (TextWidth(t, part.Label(i)) is > 0 and var wide) most = Math.Min(most, Math.Max((t.Rect.Size.X - 2 * (i == 0 ? EntryPicture : EntryRim)) / wide, t.Style.Size / StyleOf(t).Size));
        }
        DrawTextWithin(p.Layer, t, part.Label(p.Index), Vector2.Zero, t.Rect.Size.X - 2 * EntryRim, middle: LargeText, most: most);
    }

    protected override bool HasRoom(PictureText t) => true;
}

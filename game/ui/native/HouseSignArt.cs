using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the sale signs over the plots of a field are drawn from: the uihousemark movie. A sign has its plate with the picture of the
/// plot's state, over a waiting plot a gauge, over an apartment an emoticon, and a box with the address on a dashed line.</summary>
public sealed class HouseSignArt : HeadSignArt
{
    public const string Movie = "uihousemark";
    const string Whole = "House_Mark", Inside = "UIHouseMark_fla.", Strip = Inside + "lineEffect_9", Plate = Inside + "bg_UGC_cons_10", House = Inside + "House_11",
        Pie = Inside + "icon_UGC_cons_waiting_12", Press = "House_Mark_btn", Swinging = "house_mark_apart", Offer = "emoticon_movie_npc_lowpriceAPT", ForMerets = "_merat",
        Comes = "house_mark_AddressPopupAni", Box = "house_mark_AddressPopup", Holder = "dynamicContainer";
    const string Ground = "m_bg", Point = "m_bgPoint", State = "m_state", Owner = "m_name", Address = "m_address", Price = "m_meso", Friend = "m_friendIcon", Home = "m_homeIcon";
    const string Waiting = "waiting";

    /// <summary>The least width of the box; the room beside a text, and beside the owner's name when an icon stands before it; the heights
    /// of the box of a free plot and of an owned one, and the point's places in them.</summary>
    const float Width = 257, Beside = 23, BesideIcon = 57, FreeHigh = 110, OwnedHigh = 82, FreePoint = 85, OwnedPoint = 58;
    const float FreeUp = -220, OwnedUp = -192, LineTwo = 35, LineThree = 68, TextX = 8, OwnerX = 11, AfterIcon = 47;
    /// <summary>What an autosized field has beside its text.</summary>
    const float FieldBeside = 4;

    /// <summary>How high the line reaches in the frames it grows in and in those it goes down in; in between it stands. The movie has a
    /// mask that changes its form over it.</summary>
    static readonly float[] grows = [145, 132.68f, 121.53f, 111.55f, 102.75f, 95.12f, 88.67f, 83.39f, 79.28f, 76.35f, 74.59f, 74, 75.17f, 76.19f, 77.06f, 77.78f, 78.34f, 78.75f],
        goes = [79, 74, 93.15f, 109.35f, 122.61f, 132.92f, 140.28f, 144.7f, 145.46f, 146.14f, 146.74f, 147.26f, 147.7f, 148.06f, 148.34f, 148.54f, 148.66f];
    const float LineStands = 79, LineFoot = 149;

    static readonly ConditionalWeakTable<UiAssets, HouseSignArt> all = new();
    static readonly Func<string, string, bool> everything = static (_, _) => true;

    NativeSweep comes;
    NativeSweep.Part swing;
    PictureText state, owner, address, price;
    Vector2 lineAt, plateAt, houseAt, pressAt, offerAt;

    HouseSignArt(UiAssets assets) : base(assets, Movie, "sale signs", Ask, NativeWindowArt.StartPart(assets, Movie, HouseSignArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static HouseSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new HouseSignArt(a));

    /// <summary>The pictures the signs take, so that they are made beforehand. The offers of apartments, which few fields have, come with the
    /// first one.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Comes);
        pics.Tracks(Swinging);
        StripOf(pics);
        PlateOf(pics, false);
        PlateOf(pics, true);
        foreach (var (name, frame) in pics.Timeline(House).Labels) if (name != Waiting) HouseOf(pics, frame);
        LeftOf(pics); RightOf(pics); FrontOf(pics);
        PressOf(pics, HouseSignButton.Over);
        PressOf(pics, HouseSignButton.Down);
        BackOf(pics, new Vector2(Width, FreeHigh));
        BackOf(pics, new Vector2(Width, OwnedHigh));
        foreach (string part in new[] { Point, Friend, Home }) PartOf(pics, part);
        foreach (string field in new[] { State, Owner, Address, Price }) TextOf(pics, field);
    }

    static NativePicture StripOf(NativePictures pics) => pics.Part(Strip, "strip", everything, 0, Transform2D.Identity, from: 2);
    static NativePicture PlateOf(NativePictures pics, bool merets) => pics.Get(Plate, merets ? pics.FrameOf(Plate, "merat") : 0, Transform2D.Identity);
    static NativePicture HouseOf(NativePictures pics, int frame) => pics.Part(House, "house", everything, frame, Transform2D.Identity, to: 1);
    static NativePicture LeftOf(NativePictures pics) => pics.Part(Pie, "left", everything, 0, Transform2D.Identity, from: 3, to: 3);
    static NativePicture RightOf(NativePictures pics) => pics.Part(Pie, "right", everything, 0, Transform2D.Identity, from: 6, to: 6);
    static NativePicture FrontOf(NativePictures pics) => pics.Part(Pie, "front", everything, 0, Transform2D.Identity, from: 11);
    static NativePicture PressOf(NativePictures pics, HouseSignButton look) => pics.Get(Press, pics.FrameOf(Press, look == HouseSignButton.Down ? "down" : "over"), Transform2D.Identity);
    static NativePicture BackOf(NativePictures pics, Vector2 size) => pics.Fitted(Box, Ground, 0, size);
    static NativePicture PartOf(NativePictures pics, string part) => pics.Part(Box, part, part switch
    {
        Point => static (n, _) => n == Point, Friend => static (n, _) => n == Friend, _ => static (n, _) => n == Home,
    }, 0, Transform2D.Identity);
    // the address has a second field below the first that the script leaves empty
    static PictureText TextOf(NativePictures pics, string field) => pics.Part(Box, field, field switch
    {
        State => static (n, _) => n == State, Owner => static (n, _) => n == Owner, Address => static (n, _) => n == Address, _ => static (n, _) => n == Price,
    }, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    internal double Fps => comes.Fps;
    internal int Swing => swing.Frames.Length;
    /// <summary>The frames in which the gauge of a plot whose waiting time is not known turns once.</summary>
    internal const int Turn = 100;

    protected override string LayOut(NativePictures pics)
    {
        comes = pics.Tracks(Comes);
        var steps = PopupSteps.Booty();
        if (comes.Parts.Count != 1 || comes.Frames != steps.Last + 1) return "the frames of the box";
        if (pics.Timeline(Strip).Frames != PopupSteps.SaleLine().Last + 1) return "the frames of the line";
        if (pics.Timeline(Pie).Frames != Turn) return "the frames of the gauge";
        if ((swing = pics.Tracks(Swinging).Parts.Find(static p => p.Name == Holder)) == null) return "how an offer rises and sinks";
        foreach (string field in new[] { State, Owner, Address, Price }) if (TextOf(pics, field) == null) return "the field " + field;
        (state, owner, address, price) = (At(State, 7.5f, LineThree), At(Owner, 0, LineTwo), At(Address, TextX, 8), At(Price, TextX, LineTwo));
        if (pics.PlaceOf(Whole, "m_lineEffect") is not { } line || pics.PlaceOf(Whole, "m_icon_bg") is not { } plate || pics.PlaceOf(Whole, "m_icon") is not { } house
            || pics.PlaceOf(Whole, "m_btn") is not { } press || pics.PlaceOf(Whole, "m_emoticon") is not { } offer) return "the places of the parts";
        (lineAt, plateAt, houseAt, pressAt, offerAt) = (line, plate, house, press, offer);
        return null;

        // the field where the script puts it
        PictureText At(string field, float x, float y)
        {
            var t = TextOf(pics, field);
            var by = new Vector2(x, y) - (pics.PlaceOf(Box, field) ?? Vector2.Zero);
            return t with { Rect = new Rect2(t.Rect.Position + by, t.Rect.Size), Start = t.Start + by };
        }
    }

    /// <summary>The frame of a state's picture, -1 for the gauge; <paramref name="now"/> for a state the movie does not have.</summary>
    internal int FrameOf(string icon, int now) => icon == Waiting ? -1 : !string.IsNullOrEmpty(icon) && Art.Pictures.Timeline(House).Labels.TryGetValue(icon, out int f) ? f : now;

    /// <summary>The picture of an offer is there now.</summary>
    internal event Action Came { add => Art.Pictures.Came += value; remove => Art.Pictures.Came -= value; }

    // ---- the sign

    internal readonly record struct Parts(DrawLayer Line, DrawLayer Plate, DrawLayer House, DrawLayer Press, LayerTrack Offer);

    internal Parts Build(LayerTree tree)
    {
        var parts = new Parts(tree.Add(tree.Root), tree.Add(tree.Root), tree.Add(tree.Root), tree.Add(tree.Root), null);
        Stand(parts.Line, lineAt); Stand(parts.Plate, plateAt); Stand(parts.House, houseAt); Stand(parts.Press, pressAt);
        RenderingServer.CanvasItemSetVisible(parts.Line.Id, false);
        var offer = tree.Add(tree.Root);
        Stand(offer, offerAt);
        return parts with { Offer = tree.Track(offer, swing) };
    }

    static void Stand(DrawLayer layer, Vector2 at) => RenderingServer.CanvasItemSetTransform(layer.Id, new Transform2D(0, at));

    static void Draw(DrawLayer layer, NativePicture picture)
    {
        for (int i = 0; i < picture.Quads.Count;) i = picture.DrawRun(layer.Id, i);
    }

    internal void PaintPlate(DrawLayer layer, bool merets)
    {
        layer.Clear();
        Draw(layer, PlateOf(Art.Pictures, merets));
        Painted();
    }

    internal void PaintHouse(DrawLayer layer, int frame)
    {
        layer.Clear();
        Draw(layer, HouseOf(Art.Pictures, frame));
        Painted();
    }

    internal void PaintPress(DrawLayer layer, HouseSignButton look)
    {
        layer.Clear();
        if (look != HouseSignButton.Up) Draw(layer, PressOf(Art.Pictures, look));
    }

    /// <summary>The line's picture, to be shown as far as <see cref="LineRoom"/> says.</summary>
    internal Rid PaintLine(DrawLayer layer)
    {
        layer.Clear();
        var strip = StripOf(Art.Pictures);
        var cut = layer.Cut(LineRoom(0));
        for (int i = 0; i < strip.Quads.Count;) i = strip.DrawRun(cut, i);
        return cut;
    }

    internal static Rect2 LineRoom(int frame)
    {
        int going = frame - PopupSteps.SaleLine().Going;
        float top = going >= 0 ? goes[Math.Min(going, goes.Length - 1)] : frame < grows.Length ? grows[frame] : LineStands;
        return new Rect2(-12, top, 27, LineFoot - top);
    }

    /// <summary>The gauge at a frame of the movie's: a disc that goes away clockwise from the top, its two halves cut where the movie
    /// turns a mask over them.</summary>
    internal void PaintGauge(DrawLayer layer, int frame)
    {
        layer.Clear();
        const int half = 49;
        var pics = Art.Pictures;
        if (frame < half) Slice(layer.Id, LeftOf(pics), new Vector2(16.15f, 15.15f), 360 - frame * 180f / half);
        if (frame <= half) Draw(layer, RightOf(pics));
        else Slice(layer.Id, RightOf(pics), new Vector2(15.25f, 15), 180 - (frame - half) * 3.6f);
        Draw(layer, FrontOf(pics));
        Painted();
    }

    /// <summary>What of the pieces lies before the hand at <paramref name="degrees"/> from the top.</summary>
    static void Slice(Rid ci, NativePicture picture, Vector2 middle, float degrees)
    {
        var hand = Vector2.Up.Rotated(Mathf.DegToRad(degrees));
        foreach (var q in picture.Drawn)
        {
            if (q.Turned || q.Outline != null || q.Tex == null) continue;
            var (outline, uvs) = (new List<Vector2>(6), new List<Vector2>(6));
            var page = q.Tex.GetSize();
            Vector2 from = q.Dst.Position, to = q.Dst.End;
            Span<Vector2> corners = [from, new(to.X, from.Y), to, new(from.X, to.Y)];
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4];
                float sideA = hand.Cross(a - middle), sideB = hand.Cross(b - middle);
                if (sideA <= 0) Add(a);
                if (sideA < 0 && sideB > 0 || sideA > 0 && sideB < 0) Add(a.Lerp(b, sideA / (sideA - sideB)));
            }
            if (outline.Count > 2) RenderingServer.CanvasItemAddPolygon(ci, outline.ToArray(), new Color[] { q.Mul }, uvs.ToArray(), q.Tex.GetRid());

            void Add(Vector2 p)
            {
                outline.Add(p);
                uvs.Add((q.Src.Position + (p - q.Dst.Position) / q.Dst.Size * q.Src.Size) / page);
            }
        }
    }

    /// <summary>Draws the offer of an apartment. False when it <paramref name="waits"/> for <see cref="Came"/>, or the movie has none.</summary>
    internal bool PaintOffer(PopupInk ink, bool merets, out bool waits)
    {
        string name = merets ? Offer + ForMerets : Offer;
        waits = !Art.Pictures.Later(name, Transform2D.Identity, 0, p => p.Has(name) ? [p.Playing(name, Transform2D.Identity)] : [], out var made);
        if (made.Length == 0) return false;
        ink.Put(made[0]);
        return true;
    }

    // ---- the box

    internal readonly record struct Bubble(DrawLayer Place, LayerTrack Track, DrawLayer Back, DrawLayer Point, DrawLayer Words);

    internal Bubble BuildBox(LayerTree tree)
    {
        var place = tree.Add(tree.Root);
        var track = tree.Track(place, comes.Parts[0]);
        var parts = new Bubble(place, track, tree.Add(track.Layer), tree.Add(track.Layer), tree.Add(track.Layer));
        Draw(parts.Point, PartOf(Art.Pictures, Point));
        return parts;
    }

    /// <summary>The map's and the owner's names, but on the own plot, where they have their fields' colour.</summary>
    static readonly Color named = Colors.White;

    /// <summary>Draws the texts and makes the box as wide as they need. They may have markup. A box that was wide once stays so in the movie,
    /// and there a long name goes over the edge; not here.</summary>
    internal void Paint(Bubble parts, CanvasItem host, float zoom, in HouseMarkController.AddressArgs a)
    {
        parts.Back.Clear();
        parts.Words.Clear();
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        var pics = Art.Pictures;
        bool free = a.State == 0;
        float width = Math.Max(Width, Line(parts.Words, address, a.Map, a.State == 1 ? address.Style.Color : named) + Beside);
        if (free)
        {
            string costs = string.IsNullOrEmpty(a.Item) ? a.Price : a.Item + " x " + a.Price;
            width = Math.Max(width, Line(parts.Words, price, costs, price.Style.Color) + Beside);
            width = Math.Max(width, Line(parts.Words, state, a.Address, state.Style.Color) + Beside - FieldBeside);
        }
        else
        {
            string icon = a.State switch { 1 => Home, 2 => Friend, _ => null };
            var at = new Vector2(icon != null ? AfterIcon : OwnerX, 0);
            if (icon != null) PartOf(pics, icon).Draw(parts.Words.Id, new Vector2(OwnerX, LineTwo) - (pics.PlaceOf(Box, icon) ?? Vector2.Zero));
            width = Math.Max(width, Line(parts.Words, owner with { Rect = new Rect2(owner.Rect.Position + at, owner.Rect.Size), Start = owner.Start + at }, a.Owner, a.State == 1 ? owner.Style.Color : named) + (icon != null ? BesideIcon : Beside));
        }
        Art.Text.Zoom = 1;
        TextPainter.End();
        Draw(parts.Back, BackOf(pics, new Vector2(width, free ? FreeHigh : OwnedHigh)));
        var point = pics.PlaceOf(Box, Point) ?? Vector2.Zero;
        Stand(parts.Point, new Vector2((width - Width) / 2, (free ? FreePoint : OwnedPoint) - point.Y));
        Stand(parts.Place, new Vector2(-width / 2 + 2, free ? FreeUp : OwnedUp));
        Painted();
    }

    // the width of the field the text gets
    float Line(DrawLayer layer, PictureText t, string text, Color color)
    {
        var block = string.IsNullOrEmpty(text) ? null : Art.Text.Rich(t.Style.Unbroken(), text, 4096, static _ => default);
        if (block == null || block.Text.Length == 0) return FieldBeside;
        double widest = 0;
        foreach (var line in block.Text.AsSpan().EnumerateLines()) widest = Math.Max(widest, Ms2.Avm2.Flash.TextMeasure.Width(t.Style.FontClass, t.Style.Size, line.ToString()));
        float width = (float)widest + FieldBeside;       // the script's textWidth, not the drawn one
        var field = new Rect2(t.Rect.Position, Math.Max(width, block.Width + FieldBeside), Math.Max(t.Rect.Size.Y, block.Height + FieldBeside));
        if (block is { Lines.Length: 1, Formatted: false }) Art.Text.Draw(layer.Id, t.Style.Unbroken(), block.Text, field, t.Start, Vector2.One, color, layer.Pages);
        else Art.Text.Draw(layer.Id, t.Style.Unbroken(), block, field, t.Start, color, layer.Pages);
        return width;
    }
}

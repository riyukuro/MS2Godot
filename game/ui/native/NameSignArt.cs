using System;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// Draws the name signs over the heads (<see cref="NameSign"/>) from the pictures and fields of the name tag's movie: the skin
/// behind the name, the guild line, the name and the symbol, each at the place UINameTag::Entity's setData (uinametag.cpp) leaves it.
/// One for all layers that show signs: they share the pictures, the shaped texts and the glyph shadows.
/// </summary>
public sealed class NameSignArt : HeadSignArt
{
    public const string Movie = "uinametag";
    const string SymbolClip = "m_symbol", SkinClip = "m_bgSkin", NameClip = "m_name", GuildClip = "m_guild";

    static readonly ConditionalWeakTable<UiAssets, NameSignArt> all = new();

    PictureText name, guild;                 // the two fields, null when the tag lacks one
    float nameX = 1, nameCentre;             // m_name's x scale, and the centre of its field
    string tag;                              // the tag's class
    Transform2D symbol, mark;                // m_symbol in the tag, m_mark in it
    float skinY;
    bool hasSymbol, hasSkin;

    NameSignArt(UiAssets assets) : base(assets, Movie, "name signs", Ask, NativeWindowArt.StartPart(assets, Movie, NameSignArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static NameSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new NameSignArt(a));

    static string TagOf(NativePictures pics) => pics.Has("NameTag") ? "NameTag" : "UINameTag";
    static NativePicture Field(NativePictures pics, string clip) =>
        clip == NameClip ? pics.Part(TagOf(pics), NameClip, static (n, _) => n == NameClip, 0, Transform2D.Identity)
                         : pics.Part(TagOf(pics), GuildClip, static (n, _) => n == GuildClip, 0, Transform2D.Identity);

    public static void Ask(NativePictures pics)
    {
        Field(pics, NameClip);
        Field(pics, GuildClip);
    }

    protected override string LayOut(NativePictures pics)
    {
        tag = TagOf(pics);
        var fields = Field(pics, NameClip).Texts;
        if (fields.Count == 0) return "the name field";
        name = Middle(fields[0]);
        nameX = Math.Abs(pics.TransformOf(tag, NameClip)?.X.X ?? 1);
        nameCentre = fields[0].Rect.GetCenter().X;
        guild = Field(pics, GuildClip).Texts is { Count: > 0 } g ? g[0] : null;
        hasSymbol = pics.TransformOf(tag, SymbolClip) is not null;
        symbol = pics.TransformOf(tag, SymbolClip) ?? Transform2D.Identity;
        mark = pics.TransformOf(tag + "/" + SymbolClip, "m_mark") ?? Transform2D.Identity;
        hasSkin = pics.TransformOf(tag, SkinClip) is not null;
        skinY = pics.PlaceOf(tag, SkinClip)?.Y ?? 0;
        return null;
    }

    // the name line stands in the middle of its field's height (TextNode.AlignCenter)
    PictureText Middle(PictureText t)
    {
        float room = TextPainter.TextRect(t.Rect, t.Scale).Size.Y - Assets.LineRatios(t.Style.FontClass).Height * t.Style.Size * t.Scale.Y;
        return room > 0 ? t with { Rect = new Rect2(t.Rect.Position + new Vector2(0, room / 2), t.Rect.Size) } : t;
    }


    /// <summary>The name's width in its field's own units (TextField.textWidth).</summary>
    public float NameWidth(string text, float zoom)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        float was = Art.Text.Zoom;
        Art.Text.Zoom = zoom;
        float width = Art.Text.WholeWidth(name.Style, text, name.Scale.Y);
        Art.Text.Zoom = was;
        return width / nameX;
    }

    /// <summary>Takes the scale and oversampling of the layer the next signs stand in.</summary>
    internal void Begin(CanvasItem host) => Art.Text.Follow(host);
    internal void End()
    {
        TextPainter.End();
        Painted();
    }

    /// <summary>The frame every moving part stands at (for a comparison of pictures), below 0 when they play.</summary>
    internal static int Still = -1;
    static CanvasItemMaterial glow;

    /// <summary>What a sign is drawn in: one canvas item, and more over it only for a background or symbol with lights in it (added
    /// colours need an item of their own, and the lines stand over the background's).</summary>
    internal sealed class Layers
    {
        public readonly DrawLayer All;
        readonly DrawLayer[] over = new DrawLayer[3];
        /// <summary>The second the moving parts begin at, so that signs do not all twinkle together.</summary>
        public readonly double Start = Time.GetTicksMsec() / 1000.0;

        public Layers(Rid parent, int index) => All = new DrawLayer(parent, index);
        /// <summary>The background it shows; it stays while the one for a new name's width is made.</summary>
        public (NativePicture Picture, string Class, float Width) Skin;
        public DrawLayer SkinLights => over[0] ??= Light(0);
        public DrawLayer Lines => over[1] ??= new DrawLayer(All.Id, 1);
        public DrawLayer SymbolLights => over[2] ??= Light(2);
        bool tinted;

        /// <summary>Takes the material for colour offsets for the background, or gives it back.</summary>
        public void Tint(bool on)
        {
            if (tinted == on) return;
            tinted = on;
            RenderingServer.CanvasItemSetMaterial(All.Id, on ? NativeTint.Normal.GetRid() : default);
            if (over[0] != null || on) RenderingServer.CanvasItemSetMaterial(SkinLights.Id, on ? NativeTint.Light.GetRid() : glow.GetRid());
        }

        DrawLayer Light(int index) => new(All.Id, index, glow ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add });

        public void Clear()
        {
            All.Clear();
            foreach (var l in over) l?.Clear();
        }

        public void Free()
        {
            foreach (var l in over) l?.Free();
            All.Free();
        }
    }

    /// <summary>A symbol or background a sign waits for is there (<see cref="NameSign.Waits"/>).</summary>
    internal event Action Came { add => Art.Pictures.Came += value; remove => Art.Pictures.Came -= value; }

    void Show(NativePicture picture, DrawLayer layer, DrawLayer lights, Vector2 at, double start)
    {
        double fps = Art.Pictures.Rate;
        picture.Play(layer.Id, at, fps, start, false, Still);
        if (lights != null) picture.Play(lights.Id, at, fps, start, true, Still);
    }

    /// <summary>Fills <paramref name="sign"/> with the sign, in the tag's own units; it is shown <paramref name="zoom"/> times as large.</summary>
    internal void Paint(NameSign s, Layers sign, float zoom)
    {
        sign.Clear();
        s.Waits = false;
        bool tint = false;
        var layer = sign.All;
        var pics = Art.Pictures;
        Art.Text.Zoom = zoom;
        if (s.NameOn && hasSkin && s.Skin.Length > 0)
        {
            // NameTag.setSkin, with the label's auto-sized place (NameTagSkin)
            float tw = NameWidth(s.Name, zoom) * nameX;
            string cls = NameTagSkin.ClassOf(s.Skin), clip = tag + "/" + SkinClip;
            if (pics.Later(cls, Transform2D.Identity, tw + NameTagSkin.Extra, p => p.Through(clip, "m_bg", cls, tw + NameTagSkin.Extra) is { } skin ? [skin] : [], out var made))
                sign.Skin = (made.Length > 0 ? made[0] : null, cls, tw + NameTagSkin.Extra);
            else
            {
                s.Waits = true;
                if (sign.Skin.Class != cls) sign.Skin = default;
            }
            if (sign.Skin is { Picture: { } skin, Width: var width })
            {
                float x = nameCentre - MathF.Ceiling(tw + 5) * 0.5f + (tw - width) * 0.5f + 3;
                bool lit = skin.HasAdd;
                tint = skin.HasTint;
                Show(skin, layer, lit ? sign.SkinLights : null, new Vector2(x, skinY), sign.Start);
                if (lit || tint) layer = sign.Lines;
            }
        }
        sign.Tint(tint);
        if (s.NameOn)
        {
            Line(layer, guild, s.Guild, s.Color);
            Line(layer, name, s.Name, s.Color);
        }
        if (hasSymbol && s.Symbol.Shows)
        {
            var at = new Transform2D(symbol.X, symbol.Y, new Vector2(symbol.Origin.X, s.Symbol.Y ?? symbol.Origin.Y));
            // a line whose class the movies lack shows what the clip was authored with
            NativePicture picture = null;
            if (s.Symbol.Mark is not { } cls) picture = pics.Get(tag + "/" + SymbolClip, 0, at);
            else
            {
                var place = at * mark;
                s.Waits |= !pics.Later(cls, place, 0, p => [p.Playing(cls, place)], out var made);
                if (made.Length > 0) picture = made[0];
            }
            if (picture != null) Show(picture, layer, picture.HasAdd ? sign.SymbolLights : null, Vector2.Zero, sign.Start);
            if (s.Symbol.MarkText.Length > 0 && picture?.Texts.Count > 0)
            {
                var t = picture.Texts[0];
                Art.Text.Draw(layer.Id, t.Style, s.Symbol.MarkText, t.Rect, t.Start, t.Scale, t.Style.Color, layer.Pages);
            }
        }
        Art.Text.Zoom = 1;
    }

    /// <summary>Whether the movies have the class.</summary>
    internal bool Has(string cls) => Art.Pictures.Has(cls);

    void Line(DrawLayer layer, PictureText t, string text, Color color)
    {
        if (t == null || string.IsNullOrEmpty(text)) return;
        // autoSize "center": the field takes its text's width about its middle (TextNode.AutoSizeCenter). The 5 it adds are less
        // than its gutters at scale 2, and the movie centres the line in the whole field: the gutters come on top here
        float width = MathF.Ceiling(Art.Text.WholeWidth(t.Style, text, t.Scale.Y)) + 5 + 2 * TextPainter.Gutter * t.Scale.X;
        float left = (t.Rect.Size.X - width) / 2;
        var rect = new Rect2(t.Rect.Position.X + left, t.Rect.Position.Y, width, t.Rect.Size.Y);
        var start = t.Start + new Vector2(left / t.Scale.X, 0);
        Art.Text.Draw(layer.Id, t.Style, text, rect, start, t.Scale, color, layer.Pages);
    }
}

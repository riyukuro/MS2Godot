using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// The damage numbers as the engine draws them: each number is a few canvas items on one layer, all from the shared page and in one
/// material, so that a fight's numbers are drawn together in the order they overlap. <see cref="DamageText"/> keeps the rules (what is
/// shown, where and for how long); this only draws. A number that is over is kept and painted again for the next one of its animation.
/// </summary>
internal sealed class DamageSigns : HeadSigns, IDamageGlyphs
{
    readonly UiAssets assets;
    readonly DamageSignArt art;
    readonly DamageWordArt words;
    readonly Action drop, raise;
    readonly Dictionary<string, DamageFontArt> fonts = new();
    readonly HashSet<DamageFontArt> openFonts = new();
    readonly DamageNumberLayout layout = new();
    readonly Dictionary<string, Stack<DamageSign>> pool = new();
    readonly List<DamageSign> made = new();
    readonly DrawLayer[] containers = new DrawLayer[4];
    DrawLayer stage;
    bool chosen;

    // drop: the owner lets go of all it draws, either way; raise: it draws again what is on, as Engine now says
    public DamageSigns(Node layer, UiAssets assets, Action drop, Action raise) : base(layer)
    {
        (this.assets, this.drop, this.raise) = (assets, drop, raise);
        art = DamageSignArt.Of(assets);
        words = DamageWordArt.Of(assets);
        Begin();
    }

    /// <summary>The engine draws the numbers. The first question decides it, and waits for the pictures when they are not read yet.</summary>
    public bool Engine
    {
        get
        {
            if (!chosen) { chosen = true; Choose(); }
            return Native;
        }
    }

    /// <summary>Engine, without deciding it.</summary>
    public bool Expected => chosen ? Native : Wanted;
    /// <summary>The pictures are read: <see cref="Engine"/> does not wait.</summary>
    public bool Read => art.Read && words.Read;
    /// <summary>The movie's rate; 0 before the first number, when nothing moves yet.</summary>
    public double Fps => chosen ? art.Fps : 0;
    /// <summary>What the pictures lack of what the movies draw, for the checks; null when nothing.</summary>
    internal string Gap
    {
        get
        {
            string gap = art.Gap ?? words.Gap;
            foreach (var font in fonts.Values) gap ??= font.Gap;
            return gap;
        }
    }
    public int Kept { get { int n = 0; foreach (var signs in pool.Values) n += signs.Count; return n; } }

    protected override int Count => 1;
    protected override bool Usable => art.Usable && words.Usable;

    protected override void OpenArt()
    {
        art.Opened();
        words.Opened();
        words.Came += Nothing;
        foreach (string name in fonts.Keys) words.Worn(name);
        stage = new DrawLayer(Host.GetCanvasItem(), 0, material ??= new ShaderMaterial { Shader = new Shader { Code = ShaderCode } });
        for (int i = 0; i < containers.Length; i++) Under(containers[i] = new DrawLayer(stage.Id, i));
    }

    protected override void CloseArt()
    {
        if (stage == null) return;      // the owner went before its place in the tree
        foreach (var sign in made) sign.Free();
        made.Clear();
        pool.Clear();
        foreach (var layer in containers) layer.Free();
        stage.Free();
        stage = null;
        Forget();
        foreach (var font in openFonts) font.Closed();
        openFonts.Clear();
        words.Came -= Nothing;
        words.Closed();
        art.Closed();
    }

    protected override void RaiseAll() => raise();
    protected override void DropAll() => drop();

    /// <summary>The owner goes for good: a layer that was never in a tree lets go here.</summary>
    public void End() => LetGo();

    // ---------- the damage fonts

    /// <summary>Starts reading a damage font.</summary>
    public void LoadFont(string name)
    {
        if (fonts.TryAdd(name, DamageFontArt.Of(assets, name)) && Opened) words.Worn(name);
    }

    // no number waits for a font's words, but their pictures take their atlases only while somebody asks for them
    static void Nothing() { }

    /// <summary>The words in the look of a font are there too (the checks).</summary>
    internal bool FontWordsRead(string name) => !Opened || words.WordsRead(name);

    public bool FontReady(string name) => fonts.TryGetValue(name, out var font) && font.Read && font.Usable;

    public void UnloadFont(string name)
    {
        if (!fonts.Remove(name, out var font)) return;
        Forget();
        if (openFonts.Remove(font)) font.Closed();
    }

    // ---------- the pictures by class

    readonly Dictionary<string, int> known = new();
    readonly List<DamageGlyph> glyphs = new();
    DamageFontArt from;

    // the pictures belong to pages that may go
    void Forget()
    {
        known.Clear();
        glyphs.Clear();
        from = null;
    }

    /// <summary>
    /// A class by name as getnerateMovieClipFromString finds it (getDefinitionByName over every loaded movie): the damage font's
    /// movie, then commondamagefont, then uidamagetext. The data's movies share no class name.
    /// </summary>
    int Find(string cls)
    {
        if (cls == null) return -1;
        if (known.TryGetValue(cls, out int at)) return at;
        bool there = false;
        DamageGlyph glyph = default;
        if (from != null) there = from.Find(cls, out glyph);
        if (!there) there = words.Find(cls, out glyph) || art.Find(cls, out glyph);
        if (there) { at = glyphs.Count; glyphs.Add(glyph); }
        else at = -1;
        return known[cls] = at;
    }

    int IDamageGlyphs.Glyph(string cls, out Rect2 bounds)
    {
        int at = Find(cls);
        bounds = at < 0 ? default : glyphs[at].Bounds;
        return at;
    }

    /// <summary>For the checks: the pictures the number painted last is made of, as "movie/class".</summary>
    internal void NamesOf(DamageSign sign, List<string> into)
    {
        for (int i = 0; i < layout.Count; i++) if (layout[i].Kind == DamagePieceKind.Glyph) Name(layout[i].Source);
        for (int i = 0; i < sign.Slots; i++) if (sign.Slot(i) == DamageSlot.Word) Name(word);
        if (sign.Holds(DamageSlot.Effect) && effect >= 0) Name(effect);
        void Name(int glyph) => into.Add(glyphs[glyph].Movie + "/" + glyphs[glyph].Class);
    }
    int word = -1, effect = -1;     // the critical word and the extra effect of the number painted last

    // ---------- the letters of a shortened number

    readonly Vector2[] letterSizes = new Vector2[DamageNumberLayout.Letters * DamageNumberLayout.Styles];
    float letterScale;

    /// <summary>The pixels of the window per pixel of the movie: the letters are made for it.</summary>
    public float Scale { get; set; } = 1;

    int IDamageGlyphs.Suffix(int letter, int style, out Vector2 size)
    {
        if (letterScale != Scale) { Array.Clear(letterSizes); letterScale = Scale; }
        int slot = letter * DamageNumberLayout.Styles + style;
        if (letterSizes[slot] == default)
        {
            var label = SuffixLabel(letter, style, Scale);
            letterSizes[slot] = label.GetMinimumSize() / Scale;
            label.Free();
        }
        size = letterSizes[slot];
        return slot;
    }

    internal static Label SuffixLabel(int letter, int style, float scale)
    {
        var (font, edge) = DamageNumberLayout.SuffixSizes(letter, style, scale);
        var label = new Label { Text = DamageNumberLayout.SuffixText(letter), UseParentMaterial = true, Scale = new Vector2(1 / scale, 1 / scale) };
        label.AddThemeFontSizeOverride(fontSize, font);
        label.AddThemeConstantOverride(outlineSize, edge);
        label.AddThemeColorOverride(fontColor, DamageNumberLayout.SuffixColor(style));
        label.AddThemeColorOverride(outlineColor, Colors.Black);
        return label;
    }
    static readonly StringName fontSize = "font_size", outlineSize = "outline_size", fontColor = "font_color", outlineColor = "font_outline_color";

    void DrawLetter(Rid item, int slot, Vector2 at, Color flags)
    {
        int letter = slot / DamageNumberLayout.Styles, style = slot % DamageNumberLayout.Styles;
        var (size, edge) = DamageNumberLayout.SuffixSizes(letter, style, Scale);
        var font = ThemeDB.FallbackFont;
        string text = DamageNumberLayout.SuffixText(letter);
        var line = new Vector2(0, font.GetAscent(size));
        RenderingServer.CanvasItemAddSetTransform(item, new Transform2D(0, new Vector2(1 / Scale, 1 / Scale), 0, at));
        // never quite without red, whose sign says that it is light
        font.DrawStringOutline(item, line, text, fontSize: size, size: edge, modulate: new Color(Trace, 0, 0, flags.A));
        var color = DamageNumberLayout.SuffixColor(style) * flags;
        color.R = Math.Max(color.R, Trace);
        font.DrawString(item, line, text, fontSize: size, modulate: color);
        RenderingServer.CanvasItemAddSetTransform(item, Transform2D.Identity);
    }

    // ---------- an item's picture

    Texture2D itemPicture;

    bool IDamageGlyphs.Icon(string path, out Vector2 at, out Rect2 bounds, out float scale)
    {
        (at, bounds, scale) = (default, default, 1);
        itemPicture = null;
        if (art.Item is not { } item) return false;
        (at, bounds, scale) = (item.Place.Origin, item.Box, item.Place.Scale.X);
        itemPicture = DamageText.IconTexture(assets, path);
        if (itemPicture != null && itemPicture.GetWidth() > 0) scale = bounds.Size.X * scale / itemPicture.GetWidth();
        return true;
    }

    // ---------- the numbers

    /// <summary>A number of an animation, on top of the ones in the container; hidden until it is placed. Null for an unknown animation.</summary>
    public DamageSign Take(string ani, int container)
    {
        if (stage == null) return null;
        if (!pool.TryGetValue(ani, out var kept)) pool[ani] = kept = new();
        if (!kept.TryPop(out var sign))
        {
            if (art.Ani(ani) is not { } picture) return null;
            made.Add(sign = new DamageSign(picture, containers[container].Id));
        }
        sign.Stand(containers[container].Id, NextIndex());
        return sign;
    }

    public void Give(DamageSign sign)
    {
        sign.Hide();
        pool[sign.Ani.Class].Push(sign);
    }

    /// <summary>Fills a number: false when a picture it cannot do without is missing. <paramref name="grade"/> is the colour-blind
    /// material of its pictures, null without one.</summary>
    public bool Paint(DamageSign sign, DamageLook look, ReadOnlySpan<char> value, bool isNumber, string gradeName, string iconPath, float alpha, Material grade)
    {
        from = null;
        if (look.Font != null && (!fonts.TryGetValue(look.Font, out from) || !FontReady(look.Font))) return false;
        if (from != null && openFonts.Add(from)) from.Opened();
        if (!layout.Lay(look, value, isNumber, gradeName, iconPath, this)) return false;
        word = look.Ani.HasCritText || sign.Holds(DamageSlot.Word) ? Find(look.FontCritText) : -1;
        if (word < 0) word = Find(look.CritText);
        if (word < 0 && sign.Holds(DamageSlot.Word)) return false;
        effect = Find(look.ExEffect);
        // damageText: mesoeff.x = (m_dmg.x + child 0's x) x 0.8, y = m_dmg.y + child 0's y
        Vector2? coins = layout.Count > 0 && layout[0].Kind != DamagePieceKind.Suffix
            ? new Vector2((layout.Origin.X + layout[0].At.X) * 0.8f, layout.Origin.Y + layout[0].At.Y) : null;
        sign.Size(layout.Height, alpha, coins);
        for (int i = 0; i < sign.Slots; i++)
        {
            var slot = sign.Slot(i);
            if (slot is DamageSlot.Empty or DamageSlot.Light or DamageSlot.Coins) continue;
            var layer = sign.Clear(i, grade);
            // the grade's own shader takes the place of the matrix
            var flags = new Color(1, grade == null && sign.Boost(i) && !Plain ? -1 : 1, 1, slot == DamageSlot.Copy && alpha >= 0 ? alpha : 1);
            if (slot == DamageSlot.Word) Put(layer, word, Vector2.Zero, flags);
            else if (slot == DamageSlot.Effect) { if (effect >= 0) Put(layer, effect, Vector2.Zero, flags); }
            else DrawNumber(layer, flags, slot == DamageSlot.Copy);
        }
        art.Used();
        words.Used();
        return true;
    }

    void DrawNumber(DrawLayer layer, Color flags, bool copy)
    {
        for (int i = 0; i < layout.Count; i++)
        {
            ref readonly var piece = ref layout[i];
            var at = layout.Origin + piece.At;
            if (piece.Kind == DamagePieceKind.Glyph) Put(layer, piece.Source, at, flags);
            else if (piece.Kind == DamagePieceKind.Suffix) DrawLetter(layer.Id, piece.Source, at, flags);
            else if (itemPicture != null && !copy)
            {
                itemPicture.DrawRect(layer.Id, new Rect2(at, itemPicture.GetSize() * piece.Scale), false, flags);
                layer.Pages.Add(itemPicture);
            }
        }
    }

    void Put(DrawLayer layer, int glyph, Vector2 at, Color flags)
    {
        var picture = glyphs[glyph].Picture;
        picture.Draw(layer.Id, at, flags);
        Keep(layer, picture);
    }

    internal static void Keep(DrawLayer layer, NativePicture picture)
    {
        foreach (ref readonly var q in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(picture.Quads)) if (q.Tex != null) SignSheet.Keep(layer.Pages, q.Tex);
    }

    // ---------- the material

    internal static void Under(DrawLayer layer) => RenderingServer.CanvasItemSetUseParentMaterial(layer.Id, true);

    /// <summary>For the check against the movies: without the colour matrix, without light in the colours for the colour blind, and with
    /// the coins at their first frame.</summary>
    internal static bool Plain;

    const float Trace = 1e-4f;
    static ShaderMaterial material;

    // One material for plain and for added light: the colour goes out multiplied, light with no cover of its own. What a picture is
    // stands in the signs of its colour, which nothing else here needs: red below zero is light, green below zero goes through the
    // colour matrix of the critical numbers. Where the engine turns the colours linear (2D in HDR) a value below zero is only divided.
    internal const string ShaderCode = """
        shader_type canvas_item;
        render_mode blend_premul_alpha;
        global uniform float ms2_hdr_2d;
        varying flat vec2 marks;

        vec3 to_linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
        vec3 to_srgb(vec3 c) { return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }

        void vertex() {
            marks = step(COLOR.rg, vec2(-1e-6));
            vec3 size = abs(COLOR.rgb);
            if (ms2_hdr_2d > 0.5) size = mix(size, to_linear(size * 12.92), vec3(marks, 0.0));
            COLOR.rgb = size;
        }

        void fragment() {
            vec4 c = COLOR;
            if (marks.y > 0.5) {
                vec3 s = ms2_hdr_2d > 0.5 ? to_srgb(c.rgb) : c.rgb;
                s = clamp(s * 1.25 - 15.875 / 255.0, 0.0, 1.0);
                c.rgb = ms2_hdr_2d > 0.5 ? to_linear(s) : s;
            }
            COLOR = vec4(c.rgb * c.a, marks.x > 0.5 ? 0.0 : c.a);
        }
        """;
}

/// <summary>One number on the stage: an item for the whole of it and one for each part of its animation.</summary>
internal sealed class DamageSign
{
    struct Part
    {
        public DrawLayer Layer;
        public DamageSlot Slot;
        public bool Light, Boost, Shown, Graded;
        public bool[] Lights;
        public Transform2D Xf;
        public Color Mul;
    }

    public readonly DamageAniPicture Ani;
    readonly DrawLayer root;
    readonly Part[] parts;
    readonly Part[] coins = [];
    readonly int coinsPart = -1;
    Rid container;
    Vector2? coinsAt;
    float half, alpha = -1;
    int frame = -1;
    bool shown = true;

    public DamageSign(DamageAniPicture ani, Rid container)
    {
        (Ani, this.container) = (ani, container);
        DamageSigns.Under(root = new DrawLayer(container, 0));
        Hide();
        parts = Lay(ani.Sweep, root, ani);
        if (ani.Coins == null) return;
        coinsPart = Array.IndexOf(ani.Slots, DamageSlot.Coins);
        coins = Lay(ani.Coins, parts[coinsPart].Layer, null);
    }

    static Part[] Lay(NativeSweep sweep, DrawLayer under, DamageAniPicture ani)
    {
        var to = new Part[sweep.Parts.Count];
        for (int i = 0; i < to.Length; i++)
        {
            var from = sweep.Parts[i];
            var layer = new DrawLayer(under.Id, i);
            DamageSigns.Under(layer);
            to[i] = new Part { Layer = layer, Slot = ani?.Slots[i] ?? DamageSlot.Light, Light = from.Add, Lights = from.Lights, Boost = ani?.Boost[i] ?? false, Shown = true, Xf = Transform2D.Identity, Mul = Colors.White };
            if (to[i].Slot != DamageSlot.Light || from.Pictures == null) continue;
            var flags = new Color(from.Add ? -1 : 1, to[i].Boost ? -1 : 1, 1);
            from.Pictures[0].Draw(layer.Id, Vector2.Zero, flags);
            from.Pictures[0].Draw(layer.Id, Vector2.Zero, new Color(-1, flags.G, 1), add: true);
            DamageSigns.Keep(layer, from.Pictures[0]);
        }
        return to;
    }

    public int Slots => parts.Length;
    public DamageSlot Slot(int i) => parts[i].Slot;
    public bool Boost(int i) => parts[i].Boost;
    public bool Holds(DamageSlot slot) => Array.IndexOf(Ani.Slots, slot) >= 0;

    public void Stand(Rid under, int index)
    {
        if (under != container) RenderingServer.CanvasItemSetParent(root.Id, container = under);
        RenderingServer.CanvasItemSetDrawIndex(root.Id, index);
        frame = -1;
    }

    /// <summary>What the number's own height, transparency (below zero: none) and first glyph change.</summary>
    public void Size(float height, float alpha, Vector2? coinsAt)
    {
        half = -height / 2;
        float to = alpha >= 0 ? alpha : 1;
        if (to != this.alpha) RenderingServer.CanvasItemSetModulate(root.Id, new Color(1, 1, 1, this.alpha = to));
        if (coinsAt != this.coinsAt) { this.coinsAt = coinsAt; frame = -1; }
    }

    public DrawLayer Clear(int i, Material grade)
    {
        ref var part = ref parts[i];
        part.Layer.Clear();
        if (grade != null || part.Graded)
        {
            part.Graded = grade != null;
            RenderingServer.CanvasItemSetMaterial(part.Layer.Id, grade?.GetRid() ?? default);
            RenderingServer.CanvasItemSetUseParentMaterial(part.Layer.Id, grade == null);
        }
        return part.Layer;
    }

    public void Place(Vector2 at, float layerScale, float scale)
    {
        RenderingServer.CanvasItemSetTransform(root.Id, new Transform2D(0, new Vector2(scale, scale) * layerScale, 0, at + new Vector2(0, half * layerScale)));
        if (shown) return;
        shown = true;
        RenderingServer.CanvasItemSetVisible(root.Id, true);
    }

    public void Hide()
    {
        if (!shown) return;
        shown = false;
        RenderingServer.CanvasItemSetVisible(root.Id, false);
    }

    /// <summary>The animation at a frame.</summary>
    public void Show(int to)
    {
        if (to == frame) return;
        frame = to;
        Show(Ani.Sweep, parts, to);
        if (coinsPart < 0) return;
        int since = to - Ani.Sweep.Parts[coinsPart].First;
        if (since >= 0 && Ani.Coins.Frames > 0) Show(Ani.Coins, coins, DamageSigns.Plain ? 0 : since % Ani.Coins.Frames);
    }

    void Show(NativeSweep sweep, Part[] of, int at)
    {
        for (int i = 0; i < of.Length; i++)
        {
            ref var part = ref of[i];
            var frames = sweep.Parts[i].Frames;
            bool seen = (uint)at < (uint)frames.Length && frames[at].Mul.A > 0;
            if (seen != part.Shown) RenderingServer.CanvasItemSetVisible(part.Layer.Id, part.Shown = seen);
            if (!seen) continue;
            var (xf, mul) = frames[at];
            // the lights brought theirs along when they were drawn
            if (part.Slot != DamageSlot.Light && !(part.Graded && DamageSigns.Plain) && (part.Lights?[at] ?? part.Light)) mul.R = -mul.R;
            if (part.Slot == DamageSlot.Coins && coinsAt is { } place) xf.Origin = place;
            if (xf != part.Xf) RenderingServer.CanvasItemSetTransform(part.Layer.Id, part.Xf = xf);
            if (mul != part.Mul) RenderingServer.CanvasItemSetModulate(part.Layer.Id, part.Mul = mul);
        }
    }

    public void Free()
    {
        foreach (var part in coins) part.Layer.Free();
        foreach (var part in parts) part.Layer.Free();
        root.Free();
    }
}

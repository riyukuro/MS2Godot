using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The pages the signs over the heads draw from: glyphs, their shadows, symbols and backgrounds side by side in one texture. The
/// signs of a crowd overlap, so they are drawn one after the other; as long as the texture stays the same the renderer still takes
/// them in one draw. With a texture for each font size, one for shadows and one for each atlas it broke off three to five times a
/// sign. A piece is copied in once, by the graphics card, from the texture it has anyway, with its neighbours' texels around it:
/// a filter reads the same there as in the original.
/// </summary>
public static class SignSheet
{
    const int Size = 1024, MaxPages = 6;
    /// <summary>A larger piece keeps its own texture: a few of them would fill a page.</summary>
    const int Largest = 320;

    /// <summary>A copied piece: its page, and how far its texels moved.</summary>
    public readonly record struct Slot(Texture2D Page, Vector2 Shift);
    readonly record struct Glyph(Texture2D Page, Rect2 Region, Vector2 At, bool Coloured);
    readonly record struct Copy(DrawableTexture2D Page, Vector2I To, Rect2I From, Texture2D Texture, Rid Font, int Ramp, long Index);

    sealed class Shelf { public int Y, H, X; }
    sealed class Page
    {
        public readonly DrawableTexture2D Texture = new();
        readonly List<Shelf> shelves = new();
        int top;

        public Page() => Texture.Setup(Size, Size, DrawableTexture2D.DrawableFormat.Rgba8, Colors.Transparent, false);

        public bool Place(Vector2I size, out Vector2I at)
        {
            int high = (size.Y + 7) & ~7;
            foreach (var s in shelves)
            {
                if (s.H != high || s.X + size.X > Size) continue;
                at = new Vector2I(s.X, s.Y);
                s.X += size.X;
                return true;
            }
            at = default;
            if (top + high > Size) return false;
            shelves.Add(new Shelf { Y = top, H = high, X = size.X });
            at = new Vector2I(0, top);
            top += high;
            return true;
        }
    }

    static readonly List<Page> pages = new();
    static readonly Dictionary<(string, Rid, Rect2I), Slot> pieces = new();
    static readonly Dictionary<(Rid, int, long), Glyph> glyphs = new();
    static readonly List<Copy> copies = new();
    static readonly Callable FlushCall = Callable.From(Flush);

    /// <summary>Where the texels <paramref name="region"/> of a texture lie in a page. No page: the piece is to be drawn from its own.
    /// An atlas is known by its <paramref name="file"/>: it is let go and loaded again as signs come and go. With
    /// <paramref name="shift"/> the texels are read that far from their place: from the page they went to before.</summary>
    public static Slot Take(Texture2D texture, Rect2 region, string file = null, Vector2I shift = default)
    {
        var from = Texels(region);
        if (from.Size.X <= 0 || from.Size.Y <= 0 || from.Size.X > Largest || from.Size.Y > Largest) return default;
        var key = (file, file == null ? texture.GetRid() : default, from);
        if (pieces.TryGetValue(key, out var slot)) return slot;
        var (page, to) = Room(from.Size);
        if (texture == page) OntoItself++;
        copies.Add(new Copy(page, to, new Rect2I(from.Position + shift, from.Size), texture, default, 0, 0));
        return pieces[key] = new Slot(page, to - from.Position);
    }

    static Rect2I Texels(Rect2 region)
    {
        var from = new Rect2I((Vector2I)region.Position.Floor(), Vector2I.Zero);
        from.End = (Vector2I)region.End.Ceil();
        return from;
    }

    /// <summary>Where the texels of an atlas lie when they were copied before: the atlas itself is not needed then.</summary>
    public static Slot Held(Rect2 region, string file) => pieces.TryGetValue((file, default, Texels(region)), out var slot) ? slot : default;
    public static bool Holds(Rect2 region, string file) => pieces.ContainsKey((file, default, Texels(region)));

    /// <summary>Goes up when the pages are begun anew.</summary>
    internal static int Edition { get; private set; }

    /// <summary>Begins the pages anew. What waits to be copied still goes to the page it was promised.</summary>
    internal static void Anew()
    {
        pages.Clear();
        pieces.Clear();
        glyphs.Clear();
        Edition++;
    }

    static Task<Page> next;
    /// <summary>For the checks: how many pages a drawing thread had to make itself, the first aside.</summary>
    internal static int MadeInDraw { get; private set; }

    /// <summary>A new page, and the one after it begun on a worker: making its texture waits for the graphics card's copy queue, which in
    /// a crowd is as long as the frame that runs. One page (4 MB) lies ready.</summary>
    static Page NextPage()
    {
        Page page = null;
        if (next is { IsCompleted: true } made)
        {
            page = made.IsCompletedSuccessfully ? made.Result : null;
            next = null;
        }
        if (page == null)
        {
            page = new Page();
            if (pages.Count > 0) MadeInDraw++;
        }
        next ??= Task.Run(MakeAhead);
        return page;
    }

    static Page MakeAhead()
    {
        if (!EngineCalls.Enter()) return null;
        try { return new Page(); }
        finally { EngineCalls.Leave(); }
    }

    static (DrawableTexture2D Page, Vector2I At) Room(Vector2I size)
    {
        size += new Vector2I(2, 2);
        Page page = null;
        Vector2I at = default;
        for (int i = pages.Count; page == null && i-- > 0;) if (pages[i].Place(size, out at)) page = pages[i];
        if (page == null)
        {
            // full: start over. What is drawn keeps its page (DrawLayer.Pages) until it is drawn again
            if (pages.Count == MaxPages) Anew();
            pages.Add(page = NextPage());
            page.Place(size, out at);
        }
        if (copies.Count == 0) FlushCall.CallDeferred();
        return (page.Texture, at + Vector2I.One);
    }

    /// <summary>Draws a glyph as TextServer.FontDrawGlyph does in a viewport without oversampling: at the half or quarter pixel under its
    /// place, in its raster's pixels.</summary>
    internal static void DrawGlyph(TextServer ts, Rid font, Rid canvas, int ramp, Vector2 at, long index, Color color, List<Texture2D> used)
    {
        if (index == 0) return;
        double x = at.X;
        index &= 0xffffff;
        var steps = ts.FontGetSubpixelPositioning(font);
        bool auto = steps == TextServer.SubpixelPositioning.Auto;
        if (steps == TextServer.SubpixelPositioning.OneQuarter || auto && ramp <= (int)TextServer.SubpixelPositioning.OneQuarterMaxSize)
        {
            x += 0.125;
            index |= (long)(Math.Floor(4 * x) - 4 * Math.Floor(x)) << 27;
        }
        else if (steps == TextServer.SubpixelPositioning.OneHalf || auto && ramp <= (int)TextServer.SubpixelPositioning.OneHalfMaxSize)
        {
            x += 0.25;
            index |= (long)(Math.Floor(2 * x) - 2 * Math.Floor(x)) << 27;
        }
        if (!glyphs.TryGetValue((font, ramp, index), out var g)) g = Put(ts, font, ramp, index);
        if (g.Page == null) return;
        if (g.Coloured) color = new Color(1, 1, 1, color.A);
        var to = new Vector2(MathF.Floor((float)x), MathF.Floor(at.Y)) + g.At;
        g.Page.DrawRectRegion(canvas, new Rect2(to, g.Region.Size), g.Region, color, false, false);
        Keep(used, g.Page);
    }

    static Glyph Put(TextServer ts, Rid font, int ramp, long index)
    {
        var size = new Vector2I(ramp, 0);
        long texture = ts.FontGetGlyphTextureIdx(font, size, index);
        Glyph g = default;
        if (texture >= 0)
        {
            var uv = (Rect2I)ts.FontGetGlyphUVRect(font, size, index);
            if (uv.Size.X > 0 && uv.Size.Y > 0)
            {
                bool coloured;
                // the font's own image, which others hold as well (GlyphShadow): not to be disposed
                coloured = ts.FontGetTextureImage(font, size, texture).GetFormat() == Image.Format.Rgba8;
                var (page, to) = Room(uv.Size);
                copies.Add(new Copy(page, to, uv, null, font, ramp, index));
                g = new Glyph(page, new Rect2(to, uv.Size), ts.FontGetGlyphOffset(font, size, index), coloured);
            }
        }
        return glyphs[(font, ramp, index)] = g;
    }

    internal static void Keep(List<Texture2D> used, Texture2D page)
    {
        if (used.Count == 0 || used[^1] != page) used.Add(page);
    }

    static ShaderMaterial copy;
    /// <summary>Texel for texel: the constant holds the first texel and the size.</summary>
    static ShaderMaterial Copier => copy ??= new() { Shader = new Shader { Code = """
        shader_type texture_blit;
        render_mode blend_disabled;
        uniform sampler2D source : hint_blit_source0;
        void blit() {
            ivec2 last = textureSize(source, 0) - ivec2(1);
            COLOR0 = texelFetch(source, clamp(ivec2(MODULATE.xy + floor(UV * MODULATE.zw)), ivec2(0), last), 0);
        }
        """ } };

    /// <summary>
    /// Copies what was asked for since the last frame: a deferred call of the first asker, so after everything was drawn and before the frame
    /// renders. The glyphs of a frame are in their atlas by then, which is uploaded once. The render thread reads the two arrays of a copy
    /// later, from the same memory: an array once handed over is never written again. Copies in a row with the same texture share theirs.
    /// </summary>
    static void Flush()
    {
        GlyphShadow.Flush();      // shadows are copied from their pages
        var ts = TextServerManager.GetPrimaryInterface();
        var material = Copier.GetRid();
        Rid page = default, texture = default;
        Godot.Collections.Array<Rid> to = null, source = null;
        try
        {
            foreach (var c in copies)
            {
                var from = c.From.Grow(1);
                var toRid = c.Page.GetRid();
                var sourceRid = c.Font.IsValid ? ts.FontGetGlyphTextureRid(c.Font, new Vector2I(c.Ramp, 0), c.Index) : c.Texture.GetRid();
                if (to == null || toRid != page) to = One(page = toRid);
                if (source == null || sourceRid != texture) source = One(texture = sourceRid);
                RenderingServer.TextureDrawableBlitRect(to, new Rect2I(c.To - Vector2I.One, from.Size), material,
                    new Color(from.Position.X, from.Position.Y, from.Size.X, from.Size.Y), source);
            }
        }
        finally { copies.Clear(); }     // the next asker calls for a flush only when nothing waits
    }

    static Godot.Collections.Array<Rid> One(Rid rid) => new() { rid };

    /// <summary>For the checks: how many pieces a page was asked to copy from itself, which a graphics card need not be able to do.</summary>
    internal static int OntoItself { get; private set; }

    /// <summary>For the checks: how many pages, pieces and glyphs there are.</summary>
    internal static (int Pages, int Pieces, int Glyphs) Count => (pages.Count, pieces.Count, glyphs.Count);
}

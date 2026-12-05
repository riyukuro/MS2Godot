using Godot;
using Godot.NativeInterop;

namespace Ms2Godot.Ui;

/// <summary>
/// The glyphs of a shaped text (TextServer.ShapedTextGetGlyphs) read straight from the engine's array, without a managed wrapper per
/// glyph. Enumerating the returned Array of Dictionaries makes a Godot.Collections.Dictionary for every glyph, and each of those
/// registers a finalizable WeakReference in GodotSharp's disposables tracker, which a Dispose does not undo: a gear tooltip of a few
/// hundred glyphs queued thousands of finalizable objects per hover, and every GC then kept them and what they hold alive for one more
/// collection (GitHub issue #12). Here the array is read through one native Variant and each glyph's values through the dictionary's
/// own lookup, with its keys made once per call (a godot_variant is a ref struct, so it cannot be kept in a static).
/// </summary>
static class ShapedGlyphs
{
    public struct Glyph
    {
        public int Start, End, Repeat, Count;
        public long Index, Flags;
        public float Advance;
        public Rid FontRid;
        public Vector2 Offset;
    }

    // main thread only (the layout and LineFace); a reader takes the span before the next Read
    static Glyph[] buffer = new Glyph[256];

    /// <summary>The glyphs of the shaped text <paramref name="rid"/>, in a buffer the next call reuses.</summary>
    public static unsafe ReadOnlySpan<Glyph> Read(TextServer ts, Rid rid)
    {
        var glyphs = ts.ShapedTextGetGlyphs(rid);
        using var owner = (Godot.Collections.Array)glyphs;
        var v = VariantUtils.CreateFromArray(glyphs);
        var kStart = VariantUtils.CreateFromString("start");
        var kEnd = VariantUtils.CreateFromString("end");
        var kRepeat = VariantUtils.CreateFromString("repeat");
        var kCount = VariantUtils.CreateFromString("count");
        var kIndex = VariantUtils.CreateFromString("index");
        var kFlags = VariantUtils.CreateFromString("flags");
        var kAdvance = VariantUtils.CreateFromString("advance");
        var kFont = VariantUtils.CreateFromString("font_rid");
        var kOffset = VariantUtils.CreateFromString("offset");
        try
        {
            var array = v.Array;
            int n = array.Size;
            if (buffer.Length < n) buffer = new Glyph[Math.Max(n, buffer.Length * 2)];
            var elements = array.Elements;
            for (int i = 0; i < n; i++)
            {
                var d = elements[i].Dictionary;
                ref var g = ref buffer[i];
                g.Start = (int)Int(ref d, kStart);
                g.End = (int)Int(ref d, kEnd);
                g.Repeat = (int)Int(ref d, kRepeat);
                g.Count = (int)Int(ref d, kCount);
                g.Index = Int(ref d, kIndex);
                g.Flags = Int(ref d, kFlags);
                NativeFuncs.godotsharp_dictionary_try_get_value(ref d, kAdvance, out var adv);
                g.Advance = (float)adv.Float;
                NativeFuncs.godotsharp_dictionary_try_get_value(ref d, kFont, out var font);
                g.FontRid = font.Rid;
                NativeFuncs.godotsharp_dictionary_try_get_value(ref d, kOffset, out var off);
                g.Offset = off.Vector2;
            }
            return buffer.AsSpan(0, n);
        }
        finally
        {
            NativeFuncs.godotsharp_variant_destroy(ref v);
            NativeFuncs.godotsharp_variant_destroy(ref kStart);
            NativeFuncs.godotsharp_variant_destroy(ref kEnd);
            NativeFuncs.godotsharp_variant_destroy(ref kRepeat);
            NativeFuncs.godotsharp_variant_destroy(ref kCount);
            NativeFuncs.godotsharp_variant_destroy(ref kIndex);
            NativeFuncs.godotsharp_variant_destroy(ref kFlags);
            NativeFuncs.godotsharp_variant_destroy(ref kAdvance);
            NativeFuncs.godotsharp_variant_destroy(ref kFont);
            NativeFuncs.godotsharp_variant_destroy(ref kOffset);
        }
    }

    // the int values (start, end, repeat, count, index, flags) hold nothing to free
    static long Int(ref godot_dictionary d, in godot_variant key)
    {
        NativeFuncs.godotsharp_dictionary_try_get_value(ref d, key, out var value);
        return value.Int;
    }
}

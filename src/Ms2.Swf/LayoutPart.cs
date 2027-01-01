using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Ms2.Swf;

/// <summary>
/// A part of a stored layout (<see cref="LayoutCodec"/>) that few readers ask for, left as the layout's bytes: its root timeline,
/// its image lists, and what only the tools read. As a tree they are most of what a read layout holds. A reader takes it through
/// <see cref="Of"/> or <see cref="Copy"/>, which give a built layout's node as well.
/// </summary>
[JsonConverter(typeof(LayoutPart.Converter))]
public sealed class LayoutPart
{
    readonly LayoutCodec.Reader reader;
    readonly int start, end;

    internal LayoutPart(LayoutCodec.Reader reader, int start, int end) { this.reader = reader; this.start = start; this.end = end; }

    /// <summary>The names of a layout's parts, and of a library entry's, that a read leaves as bytes.</summary>
    internal static bool Is(string name) => name is "root" or "images" or "subImages" or "namedInstances" or "coverage";

    /// <summary>The node to read (shared when the layout holds it as a tree, decoded for this call when it does not); null for null.</summary>
    public static JsonNode Of(JsonNode node) => On(node) is { } p ? p.Decode() : node;

    /// <summary>The node as a tree of the caller's own, which it may change.</summary>
    public static JsonNode Copy(JsonNode node) => On(node) is { } p ? p.Decode() : node?.DeepClone();

    /// <summary>A layout's root timeline as the plain values of a clip, null when the layout has none.</summary>
    public static LayoutSymbol Stage(JsonNode root)
    {
        if (On(root) is { } p) return p.reader.Stage(p.start, p.end);
        if (root is not JsonObject tree) return null;
        return LayoutSymbols.Of(new JsonObject { ["0"] = new JsonObject { ["kind"] = "sprite", ["timeline"] = tree.DeepClone() } }).Read(0);
    }

    internal static LayoutPart On(JsonNode node) => node is JsonValue v && v.TryGetValue<LayoutPart>(out var p) ? p : null;

    JsonNode Decode() => reader.Tree(start, end);

    internal void Rows(List<LayoutImages.Image> to) => reader.ImageRows(start, end, to);

    internal void Rows(List<LayoutImages.Piece> to) => reader.PieceRows(start, end, to);

    /// <summary>Writes the part as the node it stands for.</summary>
    public sealed class Converter : JsonConverter<LayoutPart>
    {
        public override LayoutPart Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("a layout's part is read from a layout file, not JSON");

        public override void Write(Utf8JsonWriter writer, LayoutPart value, JsonSerializerOptions options)
        {
            if (value.Decode() is { } n) n.WriteTo(writer, options); else writer.WriteNullValue();
        }
    }
}

/// <summary>
/// The images of a layout, or of one of its library entries (its "images" and "subImages"), as plain rows in id order: one for all
/// who ask for the same layout, on any thread.
/// </summary>
public sealed class LayoutImages
{
    /// <summary>A whole image: its file (null for one in the movie itself) and its size, 0 where the movie tells none.</summary>
    public readonly record struct Image(int Id, string File, int Width, int Height);

    /// <summary>A rectangle of a whole image, in its pixels.</summary>
    public readonly record struct Piece(int Id, int Image, float X, float Y, float W, float H);

    readonly Image[] images;
    readonly Piece[] pieces;

    LayoutImages(List<Image> images, List<Piece> pieces)
    {
        this.images = images.OrderBy(i => i.Id).ToArray();
        this.pieces = pieces.OrderBy(p => p.Id).ToArray();
    }

    static readonly ConditionalWeakTable<JsonObject, LayoutImages> made = new();
    static readonly LayoutImages none = new([], []);

    public static LayoutImages Of(JsonObject layout) => layout == null ? none : made.GetValue(layout, static l =>
    {
        var images = new List<Image>();
        var pieces = new List<Piece>();
        var (i, s) = (l["images"], l["subImages"]);
        if (LayoutPart.On(i) is { } ip) ip.Rows(images);
        else foreach (var n in i as JsonArray ?? new JsonArray()) images.Add(new Image(Int(n["id"]), (string)n["file"], Int(n["width"]), Int(n["height"])));
        if (LayoutPart.On(s) is { } sp) sp.Rows(pieces);
        else foreach (var n in s as JsonArray ?? new JsonArray()) pieces.Add(new Piece(Int(n["id"]), Int(n["image"]), Num(n["x"]), Num(n["y"]), Num(n["w"]), Num(n["h"])));
        return images.Count + pieces.Count == 0 ? none : new LayoutImages(images, pieces);
    });

    static int Int(JsonNode n) => (int)Num(n);
    static float Num(JsonNode n) => n is not JsonValue v ? 0
        : v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) ? (float)d : v.TryGetValue<float>(out var f) ? f : v.TryGetValue<long>(out var l) ? l : 0;

    public ReadOnlySpan<Image> Images => images;
    public ReadOnlySpan<Piece> Pieces => pieces;

    public bool TryImage(int id, out Image image)
    {
        int lo = 0, hi = images.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (images[mid].Id == id) { image = images[mid]; return true; }
            if (images[mid].Id < id) lo = mid + 1; else hi = mid - 1;
        }
        image = default;
        return false;
    }

    public bool TryPiece(int id, out Piece piece)
    {
        int lo = 0, hi = pieces.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (pieces[mid].Id == id) { piece = pieces[mid]; return true; }
            if (pieces[mid].Id < id) lo = mid + 1; else hi = mid - 1;
        }
        piece = default;
        return false;
    }
}

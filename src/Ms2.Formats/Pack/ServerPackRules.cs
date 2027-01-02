using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Ms2.Formats.Pack;

/// <summary>A server's data pack that breaks a rule of docs/server-data.md: nothing of it is used. The message is for the player and the author.</summary>
public sealed class ServerPackException : Exception
{
    public ServerPackException(string message, Exception inner = null) : base(message, inner) { }

    /// <summary>It is not broken: it is for a later version of this client.</summary>
    public bool Newer { get; init; }
}

/// <summary>
/// The rules for the names and the content of a server data pack's files (docs/server-data.md, "Safety"). A pack comes from a stranger:
/// the client asks these before it uses anything of one, and the author's tool asks the same ones.
/// </summary>
public static class ServerPackRules
{
    public const int MaxList = 8 << 20, MaxFiles = 20_000, MaxFile = 64 << 20, MaxChanges = 200_000, MaxXmlDepth = 64, MaxPicture = 4096, MaxPath = 200, MaxAssets = 20_000,
        MaxRowBytes = 64 << 20, MaxTables = 20_000, MaxStar = 100, MaxRowChange = 4 << 20,
        MaxBlock = 16 << 10, MaxBlockPanels = 64, MaxBlockDepth = 16, MaxBlockName = 40;
    public const long MaxAll = 1L << 30;

    public enum Kind { Xml, Model, Animation, ModelList, Png, Dds, TextureList, SoundBank, SoundProject, Block }

    /// <summary>The kind of a file by its ending, or null: no file of another ending can be in a pack.</summary>
    public static Kind? KindOf(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".xml" or ".flat" or ".xblock" => Kind.Xml,
        ".nif" => Kind.Model,
        ".kf" => Kind.Animation,
        ".kfm" => Kind.ModelList,
        ".png" => Kind.Png,
        ".dds" => Kind.Dds,
        ".ifl" => Kind.TextureList,
        ".fsb" => Kind.SoundBank,
        ".fev" => Kind.SoundProject,
        ".json" => Kind.Block,
        _ => null,
    };

    /// <summary>A pack may add to this archive. The others hold code (movies, shaders, scripts) or are not named by the rules.</summary>
    public static bool ArchiveAllowed(string archive) => OwnSpelling(archive) != null;

    static readonly string[] archives = ["Xml", "Resource/Exported", "Resource/Image", "Resource/Library"];
    const string Models = "Resource/Model/";

    /// <summary>The archive's name as this client writes it, null for one that a pack may not add to.</summary>
    internal static string OwnSpelling(string archive)
    {
        if (archive == null) return null;
        foreach (string a in archives) if (a.Equals(archive, StringComparison.OrdinalIgnoreCase)) return a;
        if (!archive.StartsWith(Models, StringComparison.OrdinalIgnoreCase) || PathFault(archive) != null) return null;
        string name = archive[Models.Length..];
        return name.Contains('/') || name.Contains('.') ? null : Models + name;
    }

    /// <summary>What is wrong with a path of a pack, or null.</summary>
    public static string PathFault(string path)
    {
        if (string.IsNullOrEmpty(path)) return "it is empty";
        if (path.Length > MaxPath) return $"it has more than {MaxPath} characters";
        foreach (char c in path)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '/' or ' ' or '_' or '-' or '.' or '(' or ')' or '+' or '&' or '\'' or ','))
                return "it has a character that is not allowed";
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0) return "it has an empty part";
            if (part[^1] is '.' or ' ') return "a part of it ends in a dot or a space";
            if (part[0] == ' ') return "a part of it begins with a space";
            int dot = part.IndexOf('.');
            if (IsDevice((dot < 0 ? part : part[..dot]).TrimEnd(' '))) return "it has a name that Windows keeps for a device";
        }
        return null;
    }

    static bool IsDevice(string name) => name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || name.Length == 4 && name[3] is >= '0' and <= '9' && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));

    /// <summary>What is wrong with the place of a file, or null. <paramref name="archive"/> null: a loose file.</summary>
    internal static string PlaceFault(string archive, string name)
    {
        if (PathFault(name) is { } fault) return fault;
        if (KindOf(name) is not { } kind) return "files with this ending can not be in a pack";
        if (kind == Kind.Block) return archive == null && IsBlock(name) ? null : $"a pack has {BlockPanels}<name>.json, with a name of a-z, 0-9, _ - . and {MaxBlockName} characters at most, and {BlockWords}";
        bool sound = kind is Kind.SoundBank or Kind.SoundProject;
        if (archive == null)
        {
            if (!sound) return "only sounds are loose files";
            return name.StartsWith("Sound/", StringComparison.OrdinalIgnoreCase) && name.IndexOf('/', 6) < 0 ? null : "a sound lies directly in Sound/";
        }
        if (sound) return "a sound is a loose file in Sound/";
        if (archive == "Resource/Image" && kind is not (Kind.Png or Kind.Dds)) return "Resource/Image has pictures only";
        if (archive == "Xml" && kind != Kind.Xml) return "Xml has .xml files only";
        return null;
    }

    /// <summary>Where a pack has what its server draws (docs/server-blocks.md): a panel in each file, and the words.</summary>
    public const string BlockPanels = "blocks/panels/", BlockWords = "blocks/words.json";
    const string BlockEnd = ".json";

    internal static bool IsBlockPanel(string name) => name.StartsWith(BlockPanels, StringComparison.Ordinal) && name.EndsWith(BlockEnd, StringComparison.Ordinal)
        && name.Length - BlockPanels.Length - BlockEnd.Length is > 0 and <= MaxBlockName
        && name.AsSpan(BlockPanels.Length).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyz0123456789_-.") < 0;

    // a later kind of file gets its name here, and a word in ServerPack's abilities that tells an older client why it can not use the pack
    internal static bool IsBlock(string name) => name == BlockWords || IsBlockPanel(name);

    /// <summary>An optional pack may leave this out: a model, a sound, a picture that shows no item, or what its server draws.</summary>
    internal static bool MayBeOptional(string archive, string name)
    {
        if (KindOf(name) == Kind.Xml || archive == "Xml") return false;
        return archive != "Resource/Image" || !name.StartsWith("item/", StringComparison.OrdinalIgnoreCase);
    }

    static readonly UTF8Encoding strict = new(false, true);

    /// <summary>A file that a pack can only add: one the game has already is changed by rows.</summary>
    internal static bool IsTable(string name) => KindOf(name) == Kind.Xml && !name.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase);

    /// <summary>A file that only <see cref="ModelCheck"/> can tell the use of, which needs the description of the model files.</summary>
    internal static bool IsModel(string name) => KindOf(name) is Kind.Model or Kind.Animation or Kind.ModelList;

    /// <summary>Refuses a file whose content is not what its ending says.</summary>
    /// <param name="models">The description of the model files. Without it a model is only looked at from outside: enough for no pack.</param>
    /// <exception cref="ServerPackException"/>
    public static void CheckContent(string name, byte[] b, Nif.NifSpec models = null, string place = null)
    {
        string fault;
        try
        {
            fault = KindOf(name) switch
            {
                Kind.Xml => XmlFault(b, MapCheck.For(name)),
                Kind.Model or Kind.Animation => ModelFault(b),
                Kind.ModelList => b.AsSpan().StartsWith(";Gamebryo KFM File Version "u8) ? null : "it is no model list",
                Kind.Png => PngFault(b, PictureSide(place ?? name)),
                Kind.Dds => DdsFault(b, PictureSide(place ?? name)),
                Kind.TextureList => TextureListFault(b),
                Kind.SoundBank => SoundBankFault(b),
                Kind.Block => BlockContentFault(b),
                Kind.SoundProject => b.Length > 12 && b.AsSpan().StartsWith("RIFF"u8) && b.AsSpan(8, 4).SequenceEqual("FEV "u8) ? null : "it is no sound project",
                _ => "files with this ending can not be in a pack",
            };
        }
        catch (ArgumentOutOfRangeException) { fault = "it is cut off"; }
        if (fault != null) throw new ServerPackException($"{name}: {fault}");
        if (models == null || !IsModel(name)) return;
        try { ModelCheck.Check(models, name, b); }
        catch (InvalidDataException e) { throw new ServerPackException($"{name}: {e.Message}", e); }
    }

    /// <summary>What can be told of a panel or the words without the parts and the words a client has: who draws them reads them once more.</summary>
    static string BlockContentFault(byte[] b)
    {
        if (b.Length > MaxBlock) return $"it has {b.Length} bytes; at most {MaxBlock}";
        try
        {
            int mark = Mark(b);
            using var doc = JsonDocument.Parse(b.AsMemory(mark), new JsonDocumentOptions { MaxDepth = MaxBlockDepth });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return "it is no object";
            return TextWithAddress(doc.RootElement) ? "it has a web address in it" : null;
        }
        catch (JsonException e) { return "it does not read: " + e.Message; }
        catch (InvalidOperationException) { return "it has a text that is not UTF-8"; }
    }

    static bool TextWithAddress(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => HasAddress(e.GetString()),
        JsonValueKind.Array => e.EnumerateArray().Any(TextWithAddress),
        JsonValueKind.Object => e.EnumerateObject().Any(p => HasAddress(p.Name) || TextWithAddress(p.Value)),
        _ => false,
    };

    static string XmlFault(byte[] b, MapCheck map)
    {
        try
        {
            using var x = Reader(b);
            string At(string fault, int line = 0) => $"{fault} (line {(line > 0 ? line : ((IXmlLineInfo)x).LineNumber)})";
            var texts = new StringBuilder();            // a reader joins the texts of an element, whatever stands between them
            while (x.Read())
            {
                if (x.Depth > MaxXmlDepth) return At($"it is more than {MaxXmlDepth} elements deep");
                // the readers of the game obey the declaration
                if (x.NodeType == XmlNodeType.XmlDeclaration && x.GetAttribute("encoding") is { } other && !other.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
                    return At("it names another encoding than UTF-8");
                if (x.NodeType is XmlNodeType.EntityReference or XmlNodeType.DocumentType) return At("it has a document type or an entity of its own");
                if (HasAddress(x.Value)) return At("it has a web address in it");
                int line = ((IXmlLineInfo)x).LineNumber;
                if (map != null && x.NodeType == XmlNodeType.Element && map.Fault(x) is { } wild) return At(wild, line);
                if (x.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) texts.Append(x.Value);
                while (x.MoveToNextAttribute())
                    if (HasAddress(x.Value) || NamesAddress(x.Name) && x.Value.Length > 0) return At($"it has a web address in it ({x.Name})");
            }
            return HasAddress(texts.ToString()) ? "it has a web address in it" : null;
        }
        catch (XmlException e) { return "it is not well-formed XML: " + e.Message; }
        catch (DecoderFallbackException) { return "it is not UTF-8"; }
    }

    /// <summary>The length of the byte order mark some editors begin a file with: a JSON reader takes it for a fault.</summary>
    internal static int Mark(ReadOnlySpan<byte> b) => b.StartsWith((ReadOnlySpan<byte>)[0xef, 0xbb, 0xbf]) ? 3 : 0;

    /// <summary>A strict reader of a pack's XML: UTF-8 whatever the declaration says, with or without its byte order mark, no document type.</summary>
    internal static XmlReader Reader(byte[] b)
    {
        int mark = Mark(b);
        return XmlReader.Create(new StreamReader(new MemoryStream(b, mark, b.Length - mark, false), strict, false), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true, MaxCharactersInDocument = MaxFile,
        });
    }

    /// <summary>A text with a web address the game could open in the browser.</summary>
    public static bool HasAddress(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (Holds(text)) return true;
        // the text of a window is HTML once more: "&#104;ttp:" is an address there
        for (int i = 0; i < 3 && text.Contains('&'); i++)
        {
            string plain = System.Net.WebUtility.HtmlDecode(text);
            if (plain == text) return false;
            if (Holds(text = plain)) return true;
        }
        return false;
    }

    static bool Holds(string text)
    {
        // white space and control characters inside do not hide one: a browser passes over them
        if (text.AsSpan().IndexOfAnyInRange('\0', ' ') >= 0) text = string.Concat(text.Where(c => c > ' '));
        foreach (string head in heads) if (text.Contains(head, StringComparison.OrdinalIgnoreCase)) return true;
        return text.StartsWith("api:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("search:", StringComparison.OrdinalIgnoreCase);
    }

    // the game's own short forms (WebBrowserService.ExpandUrlPrefix, ReservedWords.ExternalWeb) beside the plain ones
    static readonly string[] heads = ["://", "http:", "https:", "www.", "maview:", "external:", "externalWeb", "webPage", "$maview", "file:", "ftp:", "javascript:"];

    /// <summary>The name of an attribute that says it holds an address (<c>webURL</c>, <c>indirectURL</c>, <c>url</c>).</summary>
    internal static bool NamesAddress(string name) => name != null && name.Contains("url", StringComparison.OrdinalIgnoreCase);

    static uint U32(ReadOnlySpan<byte> b, long at) => at < 0 || at > b.Length - 4 ? throw new ArgumentOutOfRangeException(nameof(at)) : BinaryPrimitives.ReadUInt32LittleEndian(b[(int)at..]);

    /// <summary>A nif or kf: the header's counts and lengths against the file (as <see cref="Nif.NifFile.Load"/> walks it).</summary>
    static string ModelFault(ReadOnlySpan<byte> b)
    {
        int line = b[..Math.Min(b.Length, 128)].IndexOf((byte)'\n');
        if (line < 0 || !b.StartsWith("Gamebryo File Format"u8)) return "it is no model";
        long at = line + 1;
        uint version = U32(b, at);
        if (version is < 0x14000000 or > 0x1e020003) return $"a model of version {version:x8}, which this client does not read";
        if (at + 4 >= b.Length || b[(int)at + 4] != 1) return "a model for another kind of machine";
        long blocks = U32(b, at + 9);
        at += 13;
        if (version >= 0x14090001u) at += 4L + U32(b, at);
        if (at > b.Length - 2) return "it is cut off";
        int types = BinaryPrimitives.ReadUInt16LittleEndian(b[(int)at..]);
        at += 2;
        for (int i = 0; i < types; i++) at += 4L + U32(b, at);
        if (blocks * 6 > b.Length - at) return "its block count does not fit its size";
        for (int i = 0; i < blocks; i++)
            if ((BinaryPrimitives.ReadUInt16LittleEndian(b[(int)(at + 2 * i)..]) & 0x7fff) >= types) return "a block of a type it does not name";
        at += 2 * blocks;
        long body = 0;
        for (int i = 0; i < blocks; i++) body += U32(b, at + 4 * i);
        at += 4 * blocks;
        long strings = U32(b, at);
        at += 8;
        if (strings * 4 > b.Length - at) return "its string count does not fit its size";
        for (long i = 0; i < strings; i++) at += 4L + U32(b, at);
        long groups = U32(b, at);
        at += 4 + 4 * groups;
        return at + body + 4 > b.Length ? "its blocks do not fit its size" : null;
    }

    /// <summary>The longest side of a picture at <paramref name="place"/> (archive and entry). The windows show many at once and keep them, a
    /// bag full of items above all; the largest of the game are 960 x 600 for an item and 1920 x 1080 for any other window.</summary>
    static int PictureSide(string place) => place.StartsWith("Resource/Image/item/", StringComparison.OrdinalIgnoreCase) ? 1024
        : place.StartsWith("Resource/Image/", StringComparison.OrdinalIgnoreCase) ? 2048 : MaxPicture;

    static string SizeFault(uint wide, uint high, int side) =>
        wide == 0 || high == 0 ? "a picture without a size" : wide > side || high > side ? $"a picture of {wide} x {high}; at most {side} x {side} here" : null;

    /// <summary>A PNG of more than <see cref="FreePixels"/> bytes of pixels has at most this many for each byte of the file: 216 in the game's own.</summary>
    const int MaxPngGrowth = 256, FreePixels = 4 << 20;

    /// <summary>Why a stranger's PNG is not given to a decoder, null for nothing: its header and the lengths of its parts are read, no pixels.</summary>
    public static string PngFault(ReadOnlySpan<byte> b, int side)
    {
        if (!b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])) return "it is no PNG picture";
        bool data = false;
        for (long at = 8; ;)
        {
            if (at > b.Length - 12) return "it is cut off";
            long length = BinaryPrimitives.ReadUInt32BigEndian(b[(int)at..]);
            var type = b.Slice((int)at + 4, 4);
            if (length > b.Length - at - 12) return "it is cut off";
            if (at == 8)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13) return "it is no PNG picture";
                uint wide = BinaryPrimitives.ReadUInt32BigEndian(b[16..]), high = BinaryPrimitives.ReadUInt32BigEndian(b[20..]);
                if (SizeFault(wide, high, side) is { } fault) return fault;
                long pixels = (long)wide * high * (b[24] == 16 ? 8 : 4);
                if (pixels > FreePixels && pixels / MaxPngGrowth > b.Length) return $"a picture of {wide} x {high} in {b.Length} bytes; its pixels are more than {MaxPngGrowth} times its size";
            }
            if (type.SequenceEqual("IDAT"u8)) data = true;
            if (type.SequenceEqual("IEND"u8)) return data ? null : "a picture without pixels";
            at += 12 + length;
        }
    }

    static string DdsFault(ReadOnlySpan<byte> b, int side)
    {
        if (b.Length < 128 || !b.StartsWith("DDS "u8) || U32(b, 4) != 124 || U32(b, 76) != 32) return "it is no DDS picture";
        uint high = U32(b, 12), wide = U32(b, 16), mips = U32(b, 28), flags = U32(b, 80), bits = U32(b, 88);
        if (SizeFault(wide, high, side) is { } fault) return fault;
        if (mips > 13) return "too many smaller sizes";
        if ((U32(b, 112) & 0x20_0000) != 0) return "a picture with a depth";
        long pixels;
        if ((flags & 4) != 0)
        {
            uint code = U32(b, 84);
            int block = code switch { 0x31545844 => 8, 0x33545844 or 0x35545844 => 16, _ => 0 };      // DXT1, DXT3, DXT5
            if (block == 0) return "a DDS picture that is not DXT1, DXT3, DXT5 or plain";
            pixels = (wide + 3L) / 4 * ((high + 3L) / 4) * block;
        }
        else
        {
            if (bits is not (8 or 16 or 24 or 32)) return "a DDS picture that is not DXT1, DXT3, DXT5 or plain";
            pixels = (long)wide * high * (bits / 8);
        }
        return 128 + pixels > b.Length ? "it is cut off" : null;
    }

    static string TextureListFault(ReadOnlySpan<byte> b)
    {
        if (b.Length > 1 << 16) return "a texture list of more than 64 KB";
        foreach (byte c in b) if ((char)c is '/' or '\\' or ':' || c < ' ' && (char)c is not ('\r' or '\n' or '\t') || c >= 0x7f) return "a texture list has file names without folders only";
        return null;
    }

    static string SoundBankFault(ReadOnlySpan<byte> b)
    {
        if (!b.StartsWith("FSB5"u8)) return "it is no sound bank of this game's kind";
        long head = U32(b, 4) == 0 ? 64 : 60, samples = U32(b, 8), table = U32(b, 12), names = U32(b, 16), data = U32(b, 20);
        if (head + table + names + data > b.Length) return "it is cut off";
        if (samples * 8 > table || names > 0 && samples * 4 > names) return "its sound count does not fit its size";
        return null;
    }
}

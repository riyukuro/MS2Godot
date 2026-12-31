using System.Xml;

namespace Ms2.Formats.Nif;

/// <summary>One field of a struct or niobject, as listed in nif.xml (version filters already applied).</summary>
public sealed class NifField
{
    public string Name, Type, Template, OnlyT, ExcludeT;
    public NifExpr Cond, Length, Width;
    public string WidthName;                     // raw width text: may name an array field (per-row widths)
    public bool Binary;
    public (string key, NifExpr expr)[] Args = Array.Empty<(string, NifExpr)>();

    // resolved once when the field list is built, for a type that is not the template (#T#): its storage type, its basic
    // read (Fmt 0 when it is a struct), and that struct's own fields on first read
    internal string Store;
    internal char Fmt;
    internal int Size;
    /// <summary>Whether the value names blocks: ones it holds (Ref), or ones it only points at (Ptr).</summary>
    internal enum RefKind : byte { None, Holds, Points }
    internal RefKind Refs;
    internal List<NifField> Sub;
}

/// <summary>
/// The nif.xml format description (niftools nifxml, BSD), interpreted at run time for one file version.
/// The file is not shipped with this project; the caller passes its path.
/// </summary>
public sealed class NifSpec
{
    public const uint V30_2_0_3 = 0x1E020003;

    public uint Version { get; }
    public uint UserVersion { get; }
    public uint BsVersion { get; }
    /// <summary>The nif.xml this spec was read from (a cache of parsed output keys on its contents).</summary>
    public string Source { get; }

    readonly List<(string token, string str)> tokens = new();
    readonly Dictionary<string, string> storage = new();
    /// <summary>A struct or niobject as the file describes it: its base and, per field, the attributes that are read, in the file's
    /// order. The descriptions and the other attributes are most of the file and nothing asks for them.</summary>
    sealed record Described(string Inherit, (string Name, string Value)[][] Fields);

    readonly Dictionary<string, Described> structs = new();
    readonly Dictionary<string, Described> objs = new();
    // filled on first use; concurrent (a field's navmesh loads on a worker with the spec the main thread builds models with,
    // and one spec serves the whole process): a racing fill computes the same value twice
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, NifExpr> exprCache = new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<NifField>> fieldCache = new();

    public NifSpec(string path, uint version = V30_2_0_3, uint userVersion = 0, uint bsVersion = 0)
    {
        Version = version; UserVersion = userVersion; BsVersion = bsVersion;
        Source = path;
        using var xml = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, MaxCharactersFromEntities = 10_000_000 });
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);   // equal attribute values once
        string Attribute(string name) => xml.GetAttribute(name) is { } v ? texts.TryGetValue(v, out var same) ? same : texts[v] = v : null;
        var fields = new List<(string, string)[]>();
        bool inTokens = false;
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.Depth == 2 && inTokens) tokens.Add((Attribute("token"), Attribute("string")));
            if (xml.Depth != 1) continue;
            inTokens = xml.LocalName == "token";
            switch (xml.LocalName)
            {
                case "enum": case "bitfield": case "bitflags": storage[Attribute("name")] = Attribute("storage"); break;
                case "struct": structs[Attribute("name")] = Read(); break;
                case "niobject": objs[Attribute("name")] = Read(); break;
            }
        }

        Described Read()
        {
            string inherit = Attribute("inherit");
            fields.Clear();
            if (!xml.IsEmptyElement)
                while (xml.Read() && xml.Depth > 1)
                {
                    if (xml.NodeType != XmlNodeType.Element || xml.Depth != 2 || xml.LocalName != "field") continue;
                    var kept = new List<(string, string)>();
                    for (bool more = xml.MoveToFirstAttribute(); more; more = xml.MoveToNextAttribute())
                        if (IsRead(xml.LocalName)) kept.Add((xml.LocalName, texts.TryGetValue(xml.Value, out var same) ? same : texts[xml.Value] = xml.Value));
                    xml.MoveToElement();
                    fields.Add(kept.ToArray());
                }
            return new Described(inherit, fields.ToArray());
        }
    }

    /// <summary>Whether <see cref="Fields"/> reads the attribute.</summary>
    static bool IsRead(string attribute) => attribute is "name" or "type" or "template" or "onlyT" or "excludeT" or "binary" or "cond" or "length" or "width"
        or "abstract" or "since" or "until" or "vercond" || attribute.StartsWith("arg", StringComparison.Ordinal);

    public bool HasObject(string name) => objs.ContainsKey(name);
    public bool IsStruct(string name) => structs.ContainsKey(name);

    /// <summary>Underlying storage type of an enum/bitfield, or the name itself.</summary>
    public string Storage(string t) => storage.TryGetValue(t, out var s) ? s : t;

    public string Expand(string s)
    {
        for (int i = 0; i < 4; i++)
            foreach (var (t, r) in tokens)
                if (s.Contains(t)) s = s.Replace(t, r);
        return s;
    }

    public NifExpr Expr(string s)
    {
        if (!exprCache.TryGetValue(s, out var e))
            exprCache[s] = e = NifExpr.Compile(Expand(s));
        return e;
    }

    /// <summary>Evaluates a version-only expression (vercond).</summary>
    double Global(string name) => name switch
    {
        "Version" => Version,
        "User Version" => UserVersion,
        _ when name.StartsWith("BS Header") => BsVersion,
        _ => 0,
    };

    public double EvalGlobal(NifExpr e) => e.Eval(Global);

    public bool IsA(string t, string baseName)
    {
        while (t != null)
        {
            if (t == baseName) return true;
            t = objs.TryGetValue(t, out var e) ? e.Inherit : null;
        }
        return false;
    }

    /// <summary>Field list of a struct or niobject (inherited fields first), filtered for this version.</summary>
    public List<NifField> Fields(string name)
    {
        if (fieldCache.TryGetValue(name, out var f)) return f;
        Described e;
        if (objs.TryGetValue(name, out e))
        {
            var inh = e.Inherit;
            f = inh != null ? new List<NifField>(Fields(inh)) : new List<NifField>();
        }
        else if (structs.TryGetValue(name, out e)) f = new List<NifField>();
        else throw new KeyNotFoundException("nif.xml has no struct or niobject " + name);

        foreach (var attributes in e.Fields)
        {
            string A(string k)
            {
                foreach (var (name, value) in attributes)
                    if (name == k) return value;
                return null;
            }
            if (A("abstract") == "true") continue;
            if (A("since") != null && Version < NifExpr.ParseVersion(A("since"))) continue;
            if (A("until") != null && Version > NifExpr.ParseVersion(A("until"))) continue;
            if (A("vercond") != null && EvalGlobal(Expr(A("vercond"))) == 0) continue;
            var nf = new NifField
            {
                Name = A("name"), Type = A("type"), Template = A("template"),
                OnlyT = A("onlyT"), ExcludeT = A("excludeT"), Binary = A("binary") == "true",
                Cond = A("cond") != null ? Expr(A("cond")) : null,
                Length = A("length") != null ? Expr(A("length")) : null,
                Width = A("width") != null ? Expr(A("width")) : null,
                WidthName = A("width"),
            };
            var args = new List<(string, NifExpr)>();
            foreach (var (k, value) in attributes)
            {
                if (!k.StartsWith("arg", StringComparison.Ordinal)) continue;
                args.Add((k == "arg" ? "ARG" : "ARG" + k[3..], Expr(value)));
            }
            nf.Args = args.ToArray();
            if (nf.Type != "#T#")
            {
                nf.Store = Storage(nf.Type);
                NifReader.BasicOf(nf.Store, out nf.Fmt, out nf.Size);
                nf.Refs = nf.Store switch { "Ref" => NifField.RefKind.Holds, "Ptr" => NifField.RefKind.Points, _ => NifField.RefKind.None };
            }
            f.Add(nf);
        }
        fieldCache[name] = f;
        return f;
    }
}

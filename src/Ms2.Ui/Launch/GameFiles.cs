using System.Buffers.Binary;
using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>What a file of the client's Data folder is for. The first two are needed, the others the player may leave out.</summary>
public enum FilePart { Game, Sound, Films, EnglishVoices, KoreanVoices, ChineseVoices }

/// <summary>What is wrong with a needed file. Short: only its beginning is there, or the two files of an archive are not of one version.
/// Wrong: it is not the kind of file its name says. Closed: it is there and the app may not read it.</summary>
public enum FileFault { None, Missing, Short, Wrong, Closed }

/// <summary>One file: its place under the Data folder with '/' (in the case it has there), and what the tree opens it by.</summary>
public sealed record GameFile(string Path, FilePart Part, string Id, long Size, FileFault Fault = FileFault.None, long Needs = 0)
{
    /// <summary>What the tree lists its folder by, null when that is not known.</summary>
    public string In { get; init; }
    /// <summary>A second file has this name, in the same letters or in other ones: which of them is the player's right one is not known.</summary>
    public bool Twin { get; init; }
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>What of the client's files is in a folder.</summary>
public sealed class GameFiles
{
    /// <summary>What the Data folder is opened by, null when there is none.</summary>
    public string Folder { get; private init; }
    /// <summary>Its place under the folder that was looked into, "" for that folder itself.</summary>
    public string Place { get; private init; } = "";
    /// <summary>There are game files, but the folder is one inside of Data: the one above it is wanted.</summary>
    public bool Inside { get; private init; }
    /// <summary>A folder may not be looked into.</summary>
    public bool Closed { get; private init; }
    /// <summary>The files the game reads and those it lacks, never one it does not read.</summary>
    public IReadOnlyList<GameFile> Files { get; private init; } = Array.Empty<GameFile>();

    /// <summary>The archives the client's data has in every version (the Korean, the global and the Chinese one), by the names our reads ask for.</summary>
    internal static readonly string[] Archives =
    {
        "Xml", "Resource/Exported", "Resource/Gfx", "Resource/Image", "Resource/asset-web-metadata",
        "Resource/Model/Camera", "Resource/Model/Character", "Resource/Model/Effect", "Resource/Model/Item", "Resource/Model/Map",
        "Resource/Model/Npc", "Resource/Model/Path", "Resource/Model/Textures", "Resource/Model/Tool",
    };
    /// <summary>The sound project and the banks without a language.</summary>
    internal static readonly string[] Sounds =
    {
        "MS2Sound.fev", "MS2Sound_AMB.fsb", "MS2Sound_BGM.fsb", "MS2Sound_BGM2.fsb", "MS2Sound_BGM3.fsb", "MS2Sound_BGM4.fsb", "MS2Sound_effect.fsb",
        "MS2Sound_Mob.fsb", "MS2Sound_Object.fsb", "MS2Sound_Ride.fsb", "MS2Sound_System.fsb", "MS2Sound_UI.fsb",
    };
    internal static readonly string[] Films = { "Resource/Movie/Common", "Resource/Movie/Emotion", "Resource/Movie/Item" };

    /// <summary>About how much a part takes, for a page that has not seen the files (the three versions differ by some percent).</summary>
    public static long About(FilePart part) => part switch
    {
        FilePart.Game => 7_500_000_000, FilePart.Sound => 860_000_000, FilePart.Films => 4_750_000_000,
        FilePart.EnglishVoices => 460_000_000, _ => 770_000_000,
    };

    public static bool Needed(FilePart part) => part is FilePart.Game or FilePart.Sound;

    public IEnumerable<GameFile> Of(FilePart part) => Files.Where(f => f.Part == part);
    public long Bytes(FilePart part) => Of(part).Where(f => f.Id != null).Sum(f => f.Size);
    public bool Has(FilePart part) => Files.Any(f => f.Part == part && f.Fault == FileFault.None);
    public IEnumerable<GameFile> Faults => Files.Where(f => f.Fault != FileFault.None);
    /// <summary>Every needed file is there and whole.</summary>
    public bool Complete => Folder != null && Files.Count > 0 && Files.All(f => f.Fault == FileFault.None || !Needed(f.Part));

    /// <summary>The names, sizes and faults as one text: the same as long as nobody touched the files.</summary>
    public string Stamp => string.Join('|', Files.Where(f => f.Id != null).Select(f => f.Path + ":" + f.Size));

    /// <summary>The names and sizes of all files of a folder in short, without a look into them: the same print, the same files. Null when it
    /// does not read.</summary>
    public static string Print(string folder)
    {
        try
        {
            var all = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f.FullName) + ":" + f.Length).Order(StringComparer.Ordinal);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder + "\n" + string.Join('\n', all))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    // ---- the search

    const int Deepest = 4, MostFolders = 400;

    /// <summary>The Data folder in <paramref name="tree"/> with what is in it. It may lie some folders deeper: the whole client was copied or
    /// chosen, or Data into Data. Of several the one nearest to the top counts, first one named Data.</summary>
    public static GameFiles Find(IFileTree tree) => FindAll(tree, 1).FirstOrDefault() ?? None(tree);

    /// <summary>What is in a folder that is known to be the Data folder, however little that is yet.</summary>
    public static GameFiles In(IFileTree data) => Look(data, data.Root, "", data.List(data.Root));

    /// <summary>Every Data folder in the tree, the nearest to the top first.</summary>
    public static List<GameFiles> FindAll(IFileTree tree, int most = int.MaxValue)
    {
        var found = new List<GameFiles>();
        var next = new List<(string Id, string Place)> { (tree.Root, "") };
        int looked = 0;
        for (int depth = 0; depth <= Deepest && next.Count > 0 && found.Count < most; depth++)
        {
            var deeper = new List<(string, string)>();
            foreach (var (id, place) in next)
            {
                if (found.Count >= most || looked++ >= MostFolders) break;
                IReadOnlyList<TreeItem> items;
                try { items = tree.List(id); }
                catch (UnauthorizedAccessException)
                {
                    // a folder the PC made before the app had its own can be seen and not opened
                    if (NamedData(place)) found.Add(new() { Folder = id, Place = place, Closed = true });
                    continue;
                }
                // Xml may be the last file of a copy that still runs
                bool data = items.Any(i => !i.Folder && (Is(i.Name, "Xml.m2h") || Is(i.Name, "Xml.m2d")))
                    || NamedData(place) && items.Any(i => i.Folder && (Is(i.Name, "Resource") || Is(i.Name, "Sound")));
                if (data && !place.Split('/').Any(p => p.StartsWith('!')))
                    found.Add(Look(tree, id, place, items));
                else
                    foreach (var i in items.Where(i => i.Folder).OrderBy(i => Is(i.Name, "Data") ? 0 : 1).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                        deeper.Add((i.Id, place == "" ? i.Name : place + "/" + i.Name));
            }
            next = deeper;
        }
        return found;
    }

    static GameFiles None(IFileTree tree)
    {
        try
        {
            var items = tree.List(tree.Root);
            bool inside = items.Any(i => i.Folder ? Is(i.Name, "Model") || Is(i.Name, "Movie") : Is(i.Name, "Gfx.m2d") || Is(i.Name, "Npc.m2d") || Is(i.Name, "MS2Sound.fev"));
            // everything but Xml.m2d: a Data folder that lacks it
            if (!inside && items.Any(i => i.Folder && Is(i.Name, "Resource")) && items.Any(i => i.Folder && Is(i.Name, "Sound")))
                return Look(tree, tree.Root, "", items);
            return new() { Inside = inside };
        }
        catch (UnauthorizedAccessException) { return new() { Closed = true }; }
    }

    static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    /// <summary>Data, or Data2 and so on for one server's own.</summary>
    static bool NamedData(string place) => NameOf(place) is var n && n.StartsWith("Data", StringComparison.OrdinalIgnoreCase) && n.AsSpan(4).IndexOfAnyExceptInRange('0', '9') < 0;
    static string NameOf(string place) => place[(place.LastIndexOf('/') + 1)..];

    // ---- one Data folder

    static GameFiles Look(IFileTree tree, string folder, string place, IReadOnlyList<TreeItem> top)
    {
        var folders = new Dictionary<string, (string Path, string Id, IReadOnlyList<TreeItem> Items)>(StringComparer.OrdinalIgnoreCase) { [""] = ("", folder, top) };
        bool closed = false;
        // the folder's place under Data in the case it has there, and its names; none when it is not there
        (string Path, string Id, IReadOnlyList<TreeItem> Items) At(string path)
        {
            if (folders.TryGetValue(path, out var known)) return known;
            int cut = path.LastIndexOf('/');
            var above = At(cut < 0 ? "" : path[..cut]);
            var it = Named(above.Items, true, path[(cut + 1)..]).It;
            (string, string, IReadOnlyList<TreeItem>) here = (path, null, Array.Empty<TreeItem>());
            if (it.Id != null)
                try { here = ((above.Path == "" ? "" : above.Path + "/") + it.Name, it.Id, tree.List(it.Id)); }
                catch (UnauthorizedAccessException) { closed = true; }
            return folders[path] = here;
        }
        var files = new List<GameFile>();
        GameFile Made(string path, FilePart part)
        {
            int cut = path.LastIndexOf('/');
            var (dir, at, items) = At(cut < 0 ? "" : path[..cut]);
            var (it, twin) = Named(items, false, path[(cut + 1)..]);
            return it.Id == null ? new(path, part, null, 0, FileFault.Missing) : new((dir == "" ? "" : dir + "/") + it.Name, part, it.Id, it.Size) { In = at, Twin = twin };
        }
        void Archive(string name, FilePart part)
        {
            var index = Made(name + ".m2h", part);
            IReadOnlyDictionary<string, long> data = null;
            if (index.Id != null)
            {
                var (bytes, fault) = Bytes(tree, index, int.MaxValue);
                data = fault == FileFault.None ? PackIndex.DataFiles(index.Name, bytes) : null;
                index = index with { Fault = fault != FileFault.None ? fault : data == null ? FileFault.Wrong : FileFault.None };
            }
            files.Add(index);
            string dir = name[..(name.LastIndexOf('/') + 1)];
            foreach (var (file, needs) in data ?? new Dictionary<string, long> { [NameOf(name) + ".m2d"] = 0 })
            {
                var f = Made(dir + file, part) with { Needs = needs };
                if (f.Id != null && f.Size < needs) f = f with { Fault = FileFault.Short };
                else if (f.Id != null) f = f with { Fault = Bytes(tree, f, 1).Fault };
                files.Add(f);
            }
        }
        foreach (var name in Archives) Archive(name, FilePart.Game);
        foreach (var name in Sounds) files.Add(Sound(tree, Made("Sound/" + name, FilePart.Sound)));
        foreach (var i in At("Sound").Items.Where(i => !i.Folder && VoicesOf(i.Name) != null).DistinctBy(i => i.Name, StringComparer.OrdinalIgnoreCase).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
            files.Add(Sound(tree, Made("Sound/" + i.Name, VoicesOf(i.Name).Value)));
        // films the folder has: none is no fault
        foreach (var name in Films)
            if (Made(name + ".m2d", FilePart.Films).Id != null || Made(name + ".m2h", FilePart.Films).Id != null) Archive(name, FilePart.Films);
        return new() { Folder = folder, Place = place, Files = files, Closed = closed || files.Any(f => f.Fault == FileFault.Closed) };
    }

    /// <summary>The entry of a name. Of several that differ only in their letters' case always the same one: the name itself, else the first by
    /// its letters.</summary>
    static (TreeItem It, bool Twin) Named(IReadOnlyList<TreeItem> items, bool folder, string name)
    {
        var all = items.Where(i => i.Folder == folder && Is(i.Name, name)).ToList();
        return all.Count < 2 ? (all.FirstOrDefault(), false)
            : (all.OrderBy(i => i.Name == name ? 0 : 1).ThenBy(i => i.Name, StringComparer.Ordinal).ThenBy(i => i.Id, StringComparer.Ordinal).First(), true);
    }

    /// <summary>The voices a bank of the Sound folder holds, null for another file.</summary>
    internal static FilePart? VoicesOf(string name)
    {
        if (!name.StartsWith("MS2Sound_", StringComparison.OrdinalIgnoreCase)) return null;
        return name.EndsWith("_en.fsb", StringComparison.OrdinalIgnoreCase) ? FilePart.EnglishVoices
            : name.EndsWith("_Kor_def.fsb", StringComparison.OrdinalIgnoreCase) ? FilePart.KoreanVoices
            : name.EndsWith("_cn.fsb", StringComparison.OrdinalIgnoreCase) ? FilePart.ChineseVoices : null;
    }

    static GameFile Sound(IFileTree tree, GameFile f)
    {
        if (f.Id == null) return f;
        var (head, fault) = Bytes(tree, f, 64);
        if (fault == FileFault.None && head.Length < 64) fault = FileFault.Short;
        if (fault != FileFault.None) return f with { Fault = fault };
        bool project = Is(Path.GetExtension(f.Name), ".fev");
        if (!head.AsSpan().StartsWith(project ? "RIFF"u8 : "FSB5"u8)) return f with { Fault = FileFault.Wrong };
        long U(int at) => BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(at));
        // a bank: the header, the table of the sounds, their names and their data (Fsb5)
        long needs = project ? 8 + U(4) : (U(4) == 0 ? 64 : 60) + U(12) + U(16) + U(20);
        return f with { Needs = needs, Fault = f.Size < needs ? FileFault.Short : FileFault.None };
    }

    /// <summary>The beginning of a file.</summary>
    static (byte[] Data, FileFault Fault) Bytes(IFileTree tree, GameFile f, int most)
    {
        if (f.Size == 0) return (Array.Empty<byte>(), FileFault.Short);
        try
        {
            using var h = tree.Open(f.Id);
            var data = new byte[(int)Math.Min(most, Math.Min(f.Size, 64 << 20))];
            int n = 0;
            while (n < data.Length && RandomAccess.Read(h, data.AsSpan(n), n) is > 0 and var got) n += got;
            return n == data.Length ? (data, FileFault.None) : (data, FileFault.Short);
        }
        catch (UnauthorizedAccessException) { return (null, FileFault.Closed); }
        catch (IOException) { return (null, FileFault.Closed); }
    }
}

using System.Security.Cryptography;

namespace Ms2.Formats.Pack;

/// <summary>
/// The packs this client has fetched, of all servers (docs/server-data.md): <c>lists/&lt;hash&gt;.json</c>, beside it <c>&lt;hash&gt;.ok</c> once
/// all of the pack was checked, and <c>files/&lt;hash&gt;</c>, each file once however many packs name it. Several clients may share the folder:
/// one that loads or uses a pack holds the store together with the others (<see cref="Use"/>), and only a client that has it alone deletes.
/// </summary>
public sealed class ServerPackStore(string root)
{
    /// <summary>What <c>.ok</c> says. Another number (the rules have changed) has the pack checked again.</summary>
    const string CheckedMark = "2";
    const string PartEnd = ".part";

    public string Root { get; } = Path.GetFullPath(root);
    string Lists => Path.Combine(Root, "lists");
    string Files => Path.Combine(Root, ServerPack.FilesFolder);
    string ListOf(string hash) => Path.Combine(Lists, Sound(hash) + ".json");
    string MarkOf(string hash) => Path.Combine(Lists, Sound(hash) + ".ok");
    string FileOf(string hash) => Path.Combine(Files, Sound(hash));

    public static bool IsHash(string text) => text is { Length: 64 } && text.All(char.IsAsciiHexDigitLower);
    static string Sound(string hash) => IsHash(hash) ? hash : throw new ArgumentException("no hash");

    /// <summary>Holds the store so that no other client cleans it; null when one is cleaning right now.</summary>
    public IDisposable Use()
    {
        Directory.CreateDirectory(Root);
        return Lock(FileAccess.Read, FileShare.Read);
    }

    FileStream Lock(FileAccess access, FileShare share)
    {
        try { return new FileStream(Path.Combine(Root, "store.lock"), FileMode.OpenOrCreate, access, share, 1); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public bool HasList(string hash) => File.Exists(ListOf(hash));

    /// <summary>The kept list with this hash, read alone; null when there is none or it is not that list any more.</summary>
    public ServerPack ListOnly(string hash)
    {
        try
        {
            var info = new FileInfo(ListOf(hash));
            if (!info.Exists || info.Length > ServerPackRules.MaxList) return null;
            var pack = ServerPack.OfList(File.ReadAllBytes(info.FullName));
            return pack.Hash == hash ? pack : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ServerPackException) { return null; }
    }

    /// <summary>Keeps a list under its hash.</summary>
    public void KeepList(byte[] list)
    {
        Directory.CreateDirectory(Lists);
        string hash = Convert.ToHexString(SHA256.HashData(list)).ToLowerInvariant(), part = Part(ListOf(hash));
        try
        {
            File.WriteAllBytes(part, list);
            Put(part, ListOf(hash));
        }
        finally { Drop(part); }
    }

    /// <summary>The files of a pack that are not here, each once: its hash and size.</summary>
    public List<(string Hash, int Size)> Missing(ServerPack list)
    {
        var missing = new List<(string, int)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in list.Files)
            if (seen.Add(f.Hash) && !(new FileInfo(FileOf(f.Hash)) is { Exists: true } here && here.Length == f.Size)) missing.Add((f.Hash, f.Size));
        return missing;
    }

    /// <summary>A name of its own to write a file under before it is known to be right: two clients that fetch the same one do not meet.</summary>
    public string PartOf(string hash)
    {
        Directory.CreateDirectory(Files);
        return Part(FileOf(hash));
    }

    static string Part(string path) => $"{path}.{Guid.NewGuid():N}{PartEnd}";

    /// <summary>Takes a file written under <see cref="PartOf"/> whose content the caller has found to be that of the hash.</summary>
    public void Keep(string part, string hash) => Put(part, FileOf(hash));

    /// <summary>Another client that loads the same pack may have put the file there and read it just now, and Windows replaces no file that
    /// is open. Its name is its hash, so the other one is as good; the check of the pack reads it in any case.</summary>
    static void Put(string part, string to)
    {
        try { File.Move(part, to, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (new FileInfo(to) is not { Exists: true } there || there.Length != new FileInfo(part).Length) throw;
        }
    }

    public static void Drop(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public bool WasChecked(string hash)
    {
        try { return File.Exists(MarkOf(hash)) && File.ReadAllText(MarkOf(hash)) == CheckedMark; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Opens a kept pack: the first time with the check of all of it, which is kept; later its names and sizes only. A file that
    /// turns out damaged is deleted and the pack is checked again the next time, so that the file is fetched anew.</summary>
    /// <exception cref="ServerPackException">It breaks a rule, or a file is missing or damaged.</exception>
    /// <param name="passed">Told the size of each file that the check of all of it is through with, on any thread.</param>
    public ServerPack Open(string hash, Action<string> log = null, Func<string> nifXml = null, Action<int> passed = null, CancellationToken stop = default)
    {
        bool before = WasChecked(hash);
        var pack = ServerPack.OpenKept(Root, ListOf(hash), before, log, nifXml, Damaged, passed, stop);
        if (pack.Hash != hash)
        {
            Drop(ListOf(hash));
            Damaged(null);
            throw new ServerPackException("its list is damaged");
        }
        if (!before)
        {
            string part = Part(MarkOf(hash));
            try
            {
                File.WriteAllText(part, CheckedMark);
                File.Move(part, MarkOf(hash), true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }     // checked again the next time
            finally { Drop(part); }
        }
        return pack;

        void Damaged(string file)
        {
            Drop(MarkOf(hash));
            if (file != null) Drop(FileOf(file));
        }
    }

    /// <summary>
    /// Deletes every pack but those <paramref name="names"/> gives (the servers of the player's list name them), every file that no remaining
    /// pack names, and what broken downloads left. The names are asked for once nobody else holds the store: a pack that another client has just
    /// loaded is among them. Null: they are not known, and nothing goes. Does nothing and returns false while any client, this one too, holds the store.
    /// </summary>
    public bool Clean(Func<IReadOnlySet<string>> names)
    {
        if (!Directory.Exists(Root)) return true;
        using var alone = Lock(FileAccess.ReadWrite, FileShare.None);
        if (alone == null) return false;
        if (names() is not { } named) return true;
        try
        {
            var kept = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in Those(Lists))
            {
                string name = Path.GetFileName(path), hash = Path.GetFileNameWithoutExtension(path);
                if (!IsHash(hash) || !named.Contains(hash)) Drop(path);
                else if (name.EndsWith(".json", StringComparison.Ordinal))
                {
                    if (ListOnly(hash) is { } pack) foreach (var f in pack.Files) kept.Add(f.Hash);
                    else { Drop(path); Drop(MarkOf(hash)); }
                }
            }
            foreach (string path in Those(Files))
                if (!kept.Contains(Path.GetFileName(path))) Drop(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }     // the rest goes the next time
        return true;

        // a link is no file of the store: what it leads to is not looked at, and Drop takes the link away only
        static string[] Those(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }
}

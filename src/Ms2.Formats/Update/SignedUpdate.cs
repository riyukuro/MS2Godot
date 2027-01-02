using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ms2.Formats.Options;

namespace Ms2.Formats.Update;

/// <summary>What a release offers is not known to come from us: its signed text is damaged, another release's, or signed by nobody we know.</summary>
public sealed class UnsignedUpdateException(string why) : Exception("the signed text: " + why);

/// <summary>
/// The signed text of a release, <see cref="AssetName"/> among its files (tools/release/sign-update.sh makes it on the owner's PC, after
/// GitHub made the release). It binds the repository, the tag, the full commit, the commit's time and each archive's name, size and
/// SHA-256 together, so whoever may change the releases but has no key cannot offer another file, nor an old release under a new tag.
/// There is no way to have one but <see cref="Check"/>, and the download takes nothing else.
/// </summary>
public sealed class SignedUpdate
{
    public const string AssetName = "MS2Godot-update.txt";
    /// <summary>The first line: what the text is and the form of it. Our keys sign nothing without it.</summary>
    public const string Head = "MS2Godot update 1";
    public const int MostBytes = 16 << 10;
    const string SignatureLine = "signature ";

    readonly Dictionary<string, (string Sha256, long Size)> files = new(StringComparer.Ordinal);

    public string Repository { get; private set; }
    public string Tag { get; private set; }
    /// <summary>The release's commit, 40 small hex digits.</summary>
    public string Commit { get; private set; }
    /// <summary>The time of that commit in seconds since 1970.</summary>
    public long Time { get; private set; }

    SignedUpdate() { }

    public bool TryGet(string name, out string sha256, out long size)
    {
        bool there = files.TryGetValue(name ?? "", out var f);
        (sha256, size) = f;
        return there;
    }

    /// <summary>
    /// The text when it is signed by one of <paramref name="keys"/> (public keys, PEM), is of this repository and this tag, and its commit
    /// is later than <paramref name="running"/>, the time of the commit the running game was built from, whose <paramref name="number"/> it may
    /// follow (<see cref="ReleaseName.MayFollow"/>). Throws
    /// <see cref="UnsignedUpdateException"/> otherwise, <see cref="UpdateRefusedException"/> for a genuine release that is not newer.
    /// </summary>
    public static SignedUpdate Check(byte[] text, IReadOnlyList<string> keys, string repository, string tag, long running, string number)
    {
        if (text == null || text.Length > MostBytes) throw new UnsignedUpdateException("too large");
        foreach (byte b in text)
            if (b != '\n' && b is < (byte)' ' or > (byte)'~') throw new UnsignedUpdateException("a letter that cannot be in it");
        string all = Encoding.ASCII.GetString(text);
        // the last line is the signature over every byte before it
        int last = all.EndsWith('\n') ? all.LastIndexOf('\n', Math.Max(0, all.Length - 2)) + 1 : 0;
        if (last == 0 || !all.AsSpan(last).StartsWith(SignatureLine)) throw new UnsignedUpdateException("no signature at its end");
        string letters = all[(last + SignatureLine.Length)..^1];
        byte[] signature;
        try { signature = Convert.FromBase64String(letters); }
        catch (FormatException) { throw new UnsignedUpdateException("no signature at its end"); }
        // one way to write it: the library also takes blanks, and last letters with bits that say nothing
        if (Convert.ToBase64String(signature) != letters) throw new UnsignedUpdateException("no signature at its end");
        if (!keys.Any(k => Signs(k, text.AsSpan(0, last), signature))) throw new UnsignedUpdateException("not signed by a key of this game");

        var s = Parse(all[..last]) ?? throw new UnsignedUpdateException("not of the form this game reads");
        if (!string.Equals(s.Repository, repository, StringComparison.OrdinalIgnoreCase)) throw new UnsignedUpdateException("of another repository");
        if (s.Tag != tag) throw new UnsignedUpdateException("of another release");
        if (running <= 0) throw new UnsignedUpdateException("the running game does not know its own age");
        if (s.Time <= running || !ReleaseName.MayFollow(s.Tag, number)) throw new UpdateRefusedException(null);
        return s;
    }

    static bool Signs(string key, ReadOnlySpan<byte> text, byte[] signature)
    {
        using var ec = ECDsa.Create();
        ec.ImportFromPem(key);
        // openssl writes a signature as DER; the library's own default is the other form
        try { return ec.VerifyData(text, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence); }
        catch (CryptographicException) { return false; }
    }

    /// <summary>The head, "repository", "tag", "commit", "time", then a "file sha256 size name" for each archive: each once, in this order, and
    /// nothing else. Null for any other text.</summary>
    static SignedUpdate Parse(string text)
    {
        var line = text.Split('\n');
        if (line.Length < 7 || line[0] != Head || line[^1].Length != 0) return null;
        var s = new SignedUpdate { Repository = After(line[1], "repository "), Tag = After(line[2], "tag "), Commit = After(line[3], "commit ") };
        if (!UpdateCheck.IsValidRepoSlug(s.Repository) || !UpdateCheck.IsClientReleaseTag(s.Tag)) return null;
        if (s.Commit is not { Length: 40 } || !s.Commit.All(char.IsAsciiHexDigitLower)
            || ReleaseName.CommitOf(s.Tag) is string named && !s.Commit.StartsWith(named, StringComparison.Ordinal)) return null;
        if (!Number(After(line[4], "time "), out long time)) return null;
        s.Time = time;
        foreach (string l in line[5..^1])
        {
            var part = l.Split(' ');
            if (part.Length != 4 || part[0] != "file" || !PackageList.IsSha256(part[1]) || !Number(part[2], out long size)
                || size > UpdateDownload.MostArchiveBytes || part[3].Contains('/') || PackageNames.Problem(part[3]) != null || !s.files.TryAdd(part[3], (part[1], size))) return null;
        }
        return s;
    }

    static string After(string line, string word) => line.StartsWith(word, StringComparison.Ordinal) ? line[word.Length..] : null;
    static bool Number(string s, out long n) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0;
}

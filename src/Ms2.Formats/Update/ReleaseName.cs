using System.Globalization;
using System.Text.RegularExpressions;

namespace Ms2.Formats.Update;

/// <summary>
/// The names of the client's releases, in this one place (tools/release/release_name.py is the same for the scripts). A release has a number,
/// "0.826": one higher for every published client, compared as numbers (0.1000 is after 0.999, 1.0 after both). Its tag is "version-0.826";
/// "v0.826" is read too. The releases before the numbers, and one kept for the games of that time, have "client-" and the first letters
/// of their commit: those games know no other tag their update button works with, and do not look past a "v" one, while they pass over "version-".
/// </summary>
public static partial class ReleaseName
{
    [GeneratedRegex(@"\Aclient-([0-9a-fA-F]{7,40})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ByCommit();

    // no leading zeros, and no more digits than an int holds: each number has one way to be written
    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,8})(?:\.(?:0|[1-9][0-9]{0,8})){1,2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();

    static readonly string[] BeforeNumber = ["version-", "v"];

    public static bool IsNumber(string text) => text != null && Numbers().IsMatch(text);

    /// <summary>The number a tag names, "0.826"; null for a tag without one.</summary>
    public static string NumberOf(string tag)
    {
        foreach (string word in BeforeNumber)
            if (tag != null && tag.StartsWith(word, StringComparison.Ordinal) && IsNumber(tag[word.Length..])) return tag[word.Length..];
        return null;
    }

    /// <summary>The first letters of the commit a tag names; null for a tag without them.</summary>
    public static string CommitOf(string tag) => tag != null && ByCommit().Match(tag) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>A release of the client, not one of the engine or of the runtime.</summary>
    public static bool IsClient(string tag) => CommitOf(tag) != null || NumberOf(tag) != null;

    /// <summary>What stands for the release in the names of its files; null for another tag.</summary>
    public static string InFiles(string tag) => CommitOf(tag) ?? NumberOf(tag);

    /// <summary>What the player reads: the number, or the tag of a release without one.</summary>
    public static string Shown(string tag) => NumberOf(tag) ?? tag ?? "";

    /// <summary>What the running game calls itself: the number in its informational version ("0.826+0123abcdef01"), and "source build" behind it when
    /// it is not a package of a release (<paramref name="release"/>): such a build has the number of the release before it or after it.</summary>
    public static string Own(string informationalVersion, bool release)
    {
        Options.UpdateCheck.SplitInformationalVersion(informationalVersion, out string number, out _);
        bool known = IsNumber(number) && number != None;
        return release ? known ? number : "" : known ? number + " source build" : "source build";
    }

    /// <summary>What a build without a number has for one.</summary>
    public const string None = "1.0.0";

    /// <summary>Below 0, 0 or above it, as <paramref name="a"/> is before, the same as or after <paramref name="b"/>; both are numbers (<see cref="IsNumber"/>).</summary>
    public static int Compare(string a, string b)
    {
        int[] x = Parts(a), y = Parts(b);
        for (int i = 0; i < 3; i++)
            if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return 0;
    }

    /// <summary>Whether a release of this tag may be a newer one for a game of this number. A lower number is none, whenever its commit was made, and
    /// a tag without a number is from before all of them. The same number says nothing (a build between two releases has one of theirs), nor does
    /// a game without one: there the times of the commits decide. The notice and the download both ask here.</summary>
    public static bool MayFollow(string tag, string own) => !IsNumber(own) || own == None || NumberOf(tag) is string number && Compare(number, own) >= 0;

    static int[] Parts(string number)
    {
        var parts = new int[3];
        var words = number.Split('.');
        for (int i = 0; i < words.Length; i++) parts[i] = int.Parse(words[i], NumberStyles.None, CultureInfo.InvariantCulture);
        return parts;
    }
}

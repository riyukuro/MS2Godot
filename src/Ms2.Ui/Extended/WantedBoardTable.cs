using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Ui.Extended;

/// <summary>What a notice asks for.</summary>
public enum WantedKind { Hunt, Elite, FieldBoss, Errand }

/// <summary>What the data knows of a notice: its kind, how dangerous it is (0 to 5) and the sign it shows instead of who is wanted.</summary>
public readonly record struct WantedPoster(WantedKind Kind, int Danger, int Icon);

/// <summary>The data of an extended server's wanted board: table/wantedboard.xml (the npc that is the board, how many notices can be held, and
/// the notices by their quests) and the line under each, stringwantedboard.xml of the language.</summary>
public sealed class WantedBoardTable
{
    public const string File = "table/wantedboard.xml";
    /// <summary>The signs in the order of the window's pictures; 0 is none.</summary>
    static readonly string[] icons = ["", "fish", "forage", "mine", "drink", "music", "letter", "dungeon"];
    public const int Signs = 7;
    public const int MostDanger = 5;

    readonly Dictionary<int, WantedPoster> posters = new();
    readonly Dictionary<int, string> lines = new();

    /// <summary>The npc that is the board, 0 for none.</summary>
    public int Npc { get; private set; }
    /// <summary>How many notices can be held at once.</summary>
    public int MostHeld { get; private set; }
    public IReadOnlyDictionary<int, WantedPoster> Posters => posters;

    /// <summary>A notice the data does not know is a hunt without a sign.</summary>
    public WantedPoster Find(int quest) => posters.GetValueOrDefault(quest);
    public string Line(int quest) => lines.GetValueOrDefault(quest, "");

    static readonly PackCache<Dictionary<string, WantedBoardTable>> known = new();

    /// <summary>The table of a data set in a language, read once; an empty one for data without it.</summary>
    public static WantedBoardTable Of(PackSet packs, string language)
    {
        var all = known.GetOrCreateValue(packs);
        lock (all) return all.TryGetValue(language ?? "", out var t) ? t : all[language ?? ""] = Read(packs, language);
    }

    static WantedBoardTable Read(PackSet packs, string language)
    {
        var t = new WantedBoardTable();
        if (!packs.Exists("Xml", File)) return t;
        using (var x = TableXml.Read(packs, "Xml", File)) t.ReadBoard(x.Root);
        // the language's own lines over the English ones, so that a missing one is not blank
        foreach (string l in new[] { "en", language })
            if (!string.IsNullOrEmpty(l) && $"string/{l}/stringwantedboard.xml" is var file && packs.Exists("Xml", file))
                using (var x = TableXml.Read(packs, "Xml", file)) t.ReadLines(x.Root);
        return t;
    }

    internal static WantedBoardTable Of(TableXml board, TableXml lines = null)
    {
        var t = new WantedBoardTable();
        t.ReadBoard(board.Root);
        if (lines != null) t.ReadLines(lines.Root);
        return t;
    }

    void ReadBoard(TableXml.Node root)
    {
        var board = root.Element("board");
        (Npc, MostHeld) = (Number(board["npc"]), Math.Max(0, Number(board["maxInProgress"])));
        foreach (var n in root.Elements("notice"))
        {
            WantedKind? kind = n["kind"] switch { "hunt" => WantedKind.Hunt, "elite" => WantedKind.Elite, "fieldBoss" => WantedKind.FieldBoss, "errand" => WantedKind.Errand, _ => null };
            if (kind is not { } k || Number(n["id"]) is not (> 0 and var id)) continue;
            posters[id] = new(k, Math.Clamp(Number(n["danger"]), 0, MostDanger), Math.Max(0, Array.IndexOf(icons, n["icon"] ?? "")));
        }
    }

    void ReadLines(TableXml.Node root)
    {
        foreach (var k in root.Elements("key"))
            if (Number(k["id"]) is > 0 and var id && k["name"] is { Length: > 0 } line) lines[id] = line;
    }

    static int Number(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}

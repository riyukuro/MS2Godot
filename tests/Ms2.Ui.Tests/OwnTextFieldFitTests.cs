using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Swf;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Our own texts in the game's own windows (wedding, mentoring, collection event): a movie's field cuts off what is wider
/// than it, so every text we wrote for one is measured against that field, in every language, with the letters of the game's font
/// library.</summary>
[DataFixture]
public class OwnTextFieldFitTests
{
    /// <summary>The buttons, whose labels the movies' scripts set: the key, the room of one line in pixels (the button's placed width
    /// without its margins) and the letter size. A label that needs a second line loses it.</summary>
    static readonly (string Key, double Room, double Size)[] Buttons =
    {
        ("$s_wedding_dialog_picture_change", 92, 15), ("$s_wedding_dialog_divorce", 94, 15), ("$s_wedding_dialog_skill_receive", 94, 15),
        ("$s_wedding_dialog_message_save", 64, 15), ("$s_wedding_dialog_message_cancel", 64, 15),
        ("$s_wedding_billboard_attend", 94, 15), ("$s_wedding_billboard_refresh", 96, 16), ("$s_wedding_hall_list_enter", 77, 15),
        ("$s_wedding_guest_add", 146, 16), ("$s_wedding_guest_tab_stranger_find", 94, 15),
        ("$s_wedding_invitation_add", 88, 15), ("$s_wedding_invitation_send", 146, 16),
        ("$s_mentoring_shop", 94, 15), ("$s_mentoring_mentee_search_mentor", 82, 15), ("$s_mentoring_mentor_search_mentor", 82, 15),
        ("$s_mentoring_party_request", 94, 15), ("$s_mentoring_reward_button", 156, 20), ("$s_mentoring_register_button", 156, 20),
        ("$s_mentoring_invite_mentee_renderer_accept", 82, 15), ("$s_mentoring_invite_mentee_renderer_reject", 82, 15),
        ("$s_mentoring_invite_mentor_invite_button", 94, 15), ("$s_mentoring_invite_mentor_renderer_invite", 121, 15),
        ("$s_mentoring_invite_renderer_whisper", 64, 15),
    };

    const double Gutter = 2;   // a text field keeps 2 pixels free on every side

    static byte[] Movie(PackSet packs, string name) =>
        packs.FindByFileName("Resource/Gfx", name + ".gfx") is { } key ? packs.Read("Resource/Gfx", key) : null;

    /// <summary>The width of a letter in pixels; one the font does not draw counts as a full square.</summary>
    static double Width(Dictionary<int, double> advance, char c, double size) => advance.TryGetValue(c, out double a) ? a * size : size;

    /// <summary>How many lines a text takes in a field, or -1 when one of them is cut off.</summary>
    static int Lines(string text, EditText field, double room, Dictionary<int, double> advance)
    {
        double size = field.Size ?? 12;
        int lines = 0;
        foreach (string line in text.Split('\n'))
        {
            lines++;
            double all = line.Sum(c => Width(advance, c, size));
            if (all <= room) continue;
            if (!field.WordWrap) return -1;
            double x = 0;
            foreach (string word in line.Split(' '))
            {
                double w = word.Sum(c => Width(advance, c, size)), space = Width(advance, ' ', size);
                if (x > 0 && x + w > room) { lines++; x = 0; }
                while (w > room) { lines++; w -= room; }   // a text without spaces breaks between two letters
                x += w + space;
            }
        }
        return lines;
    }

    [Test]
    [GameData]
    public void OurTextsFitTheFieldsOfTheGamesWindows()
    {
        using var packs = new PackSet(DataSets.Dir());
        byte[] library = Movie(packs, "gfxfontlib");
        var light = SwfMovie.ParseLight(library);
        var fonts = new Dictionary<string, (Dictionary<int, double> Advance, double Line)>();
        (Dictionary<int, double> Advance, double Line) FontOf(string cls)
        {
            if (fonts.TryGetValue(cls, out var f)) return f;
            var c = TtfWriter.Find(light, cls);
            Assert.That(c, Is.Not.Null, cls);
            var font = SwfMovie.ParseLight(library, c.Id).Characters[c.Id].Font;
            var map = new Dictionary<int, double>();
            foreach (var g in font.Glyphs) map[g.Code] = (double)g.Advance / font.EmSquare;
            return fonts[cls] = (map, (double)(font.Ascent + font.Descent) / font.EmSquare);
        }

        var tables = new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en"] = GameStrings.OwnFlashText, ["kr"] = OwnKoreanText.Rows };
        foreach (string folder in OwnPhoneText.Languages.Keys) tables[folder] = OwnPhoneText.Languages[folder];
        var cut = new List<string>();
        int seen = 0;
        foreach (string movie in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx")))
        {
            foreach (var c in SwfMovie.Parse(packs.Read("Resource/Gfx", movie)).Characters.Values.Where(c => c.Text?.InitialText?.StartsWith('$') == true).OrderBy(c => c.Id))
            {
                var field = c.Text;
                foreach (var (folder, rows) in tables)
                {
                    if (!rows.TryGetValue(field.InitialText, out string text)) continue;
                    seen++;
                    var (advance, line) = FontOf(field.FontClass);
                    int lines = Lines(text, field, c.Bounds.W - 2 * Gutter, advance);
                    double height = lines * (line * (field.Size ?? 12)) + (lines - 1) * field.Leading;
                    if (lines < 0 || height > c.Bounds.H)
                        cut.Add($"{System.IO.Path.GetFileNameWithoutExtension(movie)} {folder} {field.InitialText}: {(lines < 0 ? $"wider than {c.Bounds.W}" : $"{lines} lines, {height:0} of {c.Bounds.H}")}");
                }
            }
        }
        foreach (var (key, room, size) in Buttons)
            foreach (var (folder, rows) in tables)
            {
                Assert.That(rows, Does.ContainKey(key), folder);
                double w = rows[key].Sum(c => Width(FontOf("$Font_SD_Neo_1").Advance, c, size));
                if (w > room) cut.Add($"{folder} {key}: the button has {room}, the label takes {w:0}");
            }
        Assert.That(seen, Is.GreaterThan(100));
        Assert.That(cut.Distinct(), Is.Empty, string.Join("\n", cut.Distinct()));
    }

    /// <summary>A window we wrote texts for is whole: none of its fields is left with the bare key.</summary>
    [Test]
    [GameData]
    public void AWindowWithOurTextsShowsNoKey()
    {
        using var packs = new PackSet(DataSets.Dir());
        var english = GameStrings.FlashTable(packs, "en", "NA");
        var bare = new List<string>();
        int windows = 0;
        foreach (string movie in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx")))
        {
            var keys = SwfMovie.Parse(packs.Read("Resource/Gfx", movie)).Characters.Values.Select(c => c.Text?.InitialText?.Trim()).Where(k => k?.StartsWith("$s_") == true).ToHashSet();
            if (!keys.Any(GameStrings.OwnFlashText.ContainsKey)) continue;
            windows++;
            bare.AddRange(keys.Where(k => !english.TryGetValue(k, out string text) || GameStrings.IsUntranslated(text)).Select(k => System.IO.Path.GetFileNameWithoutExtension(movie) + " " + k));
        }
        Assert.That(windows, Is.GreaterThan(5));
        Assert.That(bare, Is.Empty);
    }
}

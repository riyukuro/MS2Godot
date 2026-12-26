using System.Text.RegularExpressions;

namespace Ms2.Formats.World;

public static partial class TouchWords
{
    // The bag of the phone windows: a tap picks an item and the main button beside it does what the double click and the right button do on a
    // PC; holding an item starts to move it. So "touch and hold" is wrong for an item of the bag. It stays right for a character or an
    // emote of the list, and for what is held to be dragged: the conditions behind and before the words.

    /// <summary>A long touch, as the rules above write it, and the tap in its place.</summary>
    static readonly (string From, string To)[] HoldToTap =
    {
        // English
        (@"\btouch and hold\b(?! (?:on )?(?:the|their|your|another|an?) (?:\w+ )?(?:character|player|emote)\b)", "tap"),
        (@"\btouching and holding\b(?! (?:on )?(?:the|their|your|another|an?) (?:\w+ )?(?:character|player|emote)\b)", "tapping"),
        (@"\ba long touch\b", "a tap"),
        // German
        (@"\blange (auf)(?= [^.!?\u2028]{1,40}? tippst\b)", "$1"),
        (@"\blange (tipp|antipp)", "$1"),
        (@"\blanges (tippen)\b", "$1"),
        (@"(?<=\btippe\b[^.!?\u2028]{0,60}) lange\b(?! auf (?:(?:den|einen|seinen|ihren|deinen) \w*charakter|das emote|ein emote))", ""),
        // Portuguese
        (@"\btoque e segure\b(?! (?:(?:em cima d|n)?o personagem|(?:em )?um emote|(?:n?[oa]|em) [^.!?\u2028]{0,60}\barrast))", "toque"),
        (@"\btocar e segurar\b(?! (?:(?:em cima d|n)?o personagem|(?:em )?um emote))", "tocar"),
        (@"\btocando e segurando\b(?! (?:(?:em cima d|n)?o personagem|(?:em )?um emote))", "tocando"),
        (@"\bcom um toque longo\b", "com um toque"),
        // Japanese
        (@"(?<!(?:キャラクター|エモーション)を~)長押し", "タップ"),
        // Chinese
        (@"长按(?!并拖放|[^，。！!]{0,10}的角色)", "点击"),
        // Korean: "for long" before "press"
        ("(?<!\uCE90\uB9AD\uD130\uB97C )\uAE38\uAC8C (?=[\uB204\uB20C])", ""),
    };

    /// <summary>The bag in a sentence, and not as the place something is moved to.</summary>
    const string Bag = @"(?:(?<!\bto (?:the|your)\s)inventory|(?<!\bins\s)\binventar|(?<!\bpara (?:o|seu|o seu)\s)inventário|インベントリ(?!に移動)|(?<!移动到|放回)背包|物品窗"
        + "|\uC778\uBCA4|\uC18C\uC9C0\uD488)";

    /// <summary>In any text: only where the same sentence names the bag.</summary>
    static readonly (Regex, string)[] BagTaps = Rules(Array.ConvertAll(HoldToTap,
        r => ($@"(?:(?<={Bag}[^.!?。！？\u2028]*)|(?=[^.!?。！？\u2028]*{Bag}))(?:{r.From})", r.To)));

    /// <summary>In the text of an item with a main button: everywhere.</summary>
    static readonly (Regex, string)[] ItemTaps = Rules(HoldToTap);

    // the guides that point at an item of the bag without naming the bag: equipment, emote, mount, pet, fishing rod, bait, the float, designed outfit,
    // air mount (string/<language>/stringguide.xml, the same ids in both data sets)
    static readonly HashSet<uint> bagGuides = new() { 3191, 10093, 10112, 10532, 60050, 60140, 60230, 60470, 60931 };

    /// <summary>A guide's sentence by its id: one that points at an item of the bag asks for a tap.</summary>
    /// <inheritdoc cref="GuideShown(string, Func{string, string})"/>
    public static string GuideShown(uint id, string text, Func<string, string> caption)
    {
        if (!On) return text;
        if (bagGuides.Contains(id) && OfItem(text, out var tap)) text = tap;
        return GuideSwapped(text, caption);
    }

    static readonly Dictionary<string, string> ofItems = new();

    /// <summary>The text of an item the bag has a main button for (use, open, read, learn, equip): the words of <see cref="Swapped"/>, with a
    /// tap where they have a long touch on the item.</summary>
    /// <returns>The text did ask for a long touch on the item, so what it promises is what the main button does.</returns>
    public static bool OfItem(string text, out string shown)
    {
        shown = Swapped(text);
        if (ReferenceEquals(shown, text) || string.IsNullOrEmpty(text)) return false;
        lock (ofItems)
        {
            if (!ofItems.TryGetValue(text, out var tap))
            {
                if (ofItems.Count >= Kept) ofItems.Clear();
                // from the words before the bag's rule: a sentence that rule has changed counts as well
                var held = Swap(text, Swaps, Left, false);
                tap = Swap(held, ItemTaps, null, false);
                ofItems[text] = ReferenceEquals(tap, held) ? tap = null : tap;
            }
            if (tap == null) return false;
            shown = tap;
            return true;
        }
    }
}

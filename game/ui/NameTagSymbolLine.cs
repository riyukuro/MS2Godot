using System.Collections.Generic;
using Godot;
using Ms2.Ui;

namespace Ms2Godot.Ui;

/// <summary>
/// A player's name tag symbol line (m_symbol), for the own tag (<see cref="PlayerNameTag"/>) and the other players'
/// (Net.LiveNameTags). UINameTag::Entity::FUN_141a5ff60 (uinametag.cpp:515-530) sets "symbol" only with the insignia shown
/// (PC m_n10fc), to the symbol table's icon (GetIcon @0x1406c6360: the trophy step from the player's proxy, level50..level90,
/// else GetIconRanked; <see cref="NametagSymbols.Icon"/>), and "level" for a level symbol (condition 1: the PC's level;
/// 0xb: the adventure level); then NameTag.setSymbol (uinametag.gfx):
/// - no symbol: m_symbol hides and its mark stays;
/// - the class nametag_mark_&lt;symbol&gt; through getDefinitionByName, which looks in every movie of the shared root, so
///   commonNameTag's own classes resolve though uinametag imports only Namemark and Nameplate from it; a class not found
///   leaves the mark as it is;
/// - the same class as the mark: only its text; another class: the mark is replaced; the text is the level when the
///   symbol's name holds "level";
/// - m_symbol shows per visibleSymbol (the Display Player Symbol option) at y -88 under a guild line, else -66.
/// The inputs (the symbol, its shown flag, the levels, the guild line and the option) are the line's key: the PC's level and
/// adventure level setters refresh the tag (PC::vfunc_131 / vfunc_140 -> FUN_141a60f00, pc.cpp), and the tag layers set it
/// again when the option changed since (<see cref="OptionChanged"/>).
/// Before the insignia FUN_141a5ff60 (uinametag.cpp:480-511) takes the field's property 5 symbol for a PC of team 1 or 2,
/// else a PvP mode 3 team's red_team / blue_team (<see cref="FieldOrTeam"/>); either shows without the shown flag.
/// An enchant symbol (condition 2, uinametag.cpp:517-525) needs no shown flag: the best shown enchanted item
/// (<see cref="NametagSymbols.BestEnchant"/>) gives "symbol" = enchant, "grade" = its enchant level and "rank" = its rarity;
/// setSymbol takes the mark class nametag_mark_&lt;excellent|legendary|artifact&gt; of the rank (4, 5, 6; another rank has no
/// class, so the mark stays) and the level as its text. Without such an item no symbol is set and m_symbol hides.
/// </summary>
public sealed class NameTagSymbolLine
{
    const string Library = "commonNameTag";
    /// <summary>NameTag.setSymbol (uinametag.gfx): m_symbol.y over a guild line (-88) and without one (-66).</summary>
    public const float GuildY = -88, PlainY = -66;
    (ushort Id, bool Shown, int Level, int AdventureLevel, int? Trophy, bool GuildLine, bool Visible, string Special, (int Level, int Rarity)? Best)? last;

    /// <summary>Whether m_symbol shows.</summary>
    public bool Shows { get; private set; }
    /// <summary>m_symbol's y once a symbol was set, null before (the movie's own).</summary>
    public float? Y { get; private set; }
    /// <summary>The mark in place and its text; it stays while the line hides or names a class the movies do not have.</summary>
    public string Mark { get; private set; }
    public string MarkText { get; private set; } = "";
    ushort markSymbol;
    ulong inNode;                        // the tag clip that holds the mark
    string wanted, wantedText = "";      // the class the last inputs name, null when they name none

    /// <summary>
    /// FUN_141a5ff60's symbols before the insignia (uinametag.cpp:480-511): with a field property 5 (FindFieldProperty(5)),
    /// team 1 (PCBase::FUN_141678320, m_unk_af8) takes its first name and team 2 its second; else, in a PvP of mode 3
    /// (CPvPInfo::IsMode3), the point 0xc9 is "red_team" and 0xca "blue_team". Null for none (the insignia's turn).
    /// </summary>
    public static string FieldOrTeam((string Team1, string Team2)? field, byte team, int pvpPoint, byte pvpMode)
    {
        if (field is { } f)
        {
            if (team == 1) return f.Team1 ?? "";
            if (team == 2) return f.Team2 ?? "";
        }
        if (pvpMode == 3)
        {
            if (pvpPoint == 0xc9) return "red_team";
            if (pvpPoint == 0xca) return "blue_team";
        }
        return null;
    }

    /// <summary>visibleSymbol: the Display Player Symbol option (on without the option store); a global session's Mushking Royale
    /// field does not read it (@gms 0x140dfd520).</summary>
    static bool OptionShown => (GameOptions.Current?.StatusOption?.DisplayPlayerSymbol ?? true)
        || Net.LiveSession.Instance is { GlobalSurvivalKind: not 0 };

    /// <summary>Whether the option changed since the line was last set.</summary>
    public bool OptionChanged => last is { } k && k.Visible != OptionShown;

    /// <summary>The line set again with its last inputs (after an option change).</summary>
    public bool Refresh(NametagSymbols table) =>
        last is { } k && Set(table, k.Id, k.Shown, k.Level, k.AdventureLevel, k.GuildLine, k.Special, k.Trophy, k.Best);

    /// <summary>The levels the line was last set with ((-1, -1) before any); the checks' view.</summary>
    public (int Level, int AdventureLevel) SetLevels => last is { } k ? (k.Level, k.AdventureLevel) : (-1, -1);

    /// <summary>The mark class the line shows while m_symbol is visible (nametag_mark_...), else null.</summary>
    public string ShownMark => Shows ? Mark : null;

    /// <summary>The symbol the line shows: the insignia its mark was built for while m_symbol is visible, else 0 (0 too for a
    /// field or team symbol).</summary>
    public ushort Shown => Shows && Mark != null ? markSymbol : (ushort)0;

    /// <summary>setData's symbol part for the player's insignia, or for <paramref name="special"/> (<see cref="FieldOrTeam"/>)
    /// when set; <paramref name="trophy"/> is the player's proxy trophy tally (null without a proxy). False when the same inputs
    /// come again, which changes nothing; else the sign puts the line up (<see cref="Put"/>, or drawn from
    /// <see cref="TakeMark"/>).</summary>
    public bool Set(NametagSymbols table, ushort id, bool shown, int level, int adventureLevel, bool guildLine, string special = null,
                    int? trophy = null, (int Level, int Rarity)? bestEnchant = null)
    {
        bool visible = OptionShown;
        var best = special == null && table?.Get(id) is { Condition: NametagSymbols.Condition.Enchant } ? bestEnchant : null;
        var key = (id, shown, level, adventureLevel, trophy, guildLine, visible, special, best);
        if (last == key) return false;
        last = key;
        wanted = null;
        Shows = false;
        string icon, text;
        if (special != null)
        {
            // no "level" member is set for these: int(undefined)
            icon = special;
            text = icon.Contains("level", StringComparison.OrdinalIgnoreCase) ? "0" : "";
        }
        else if (table?.Get(id) is { Condition: NametagSymbols.Condition.Enchant })
        {
            if (best is not { } b) return true;
            icon = b.Rarity switch { 4 => "excellent", 5 => "legendary", 6 => "artifact", _ => "undefined" };
            text = b.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        else if (!shown || table?.Get(id) is not { } sym) return true;
        else
        {
            var player = new NametagSymbols.Player(level, adventureLevel, 0, Array.Empty<uint>(), 0);
            icon = table.Icon(id, player, trophy);
            text = !icon.Contains("level", StringComparison.OrdinalIgnoreCase) ? "" : sym.Condition switch
            {
                NametagSymbols.Condition.Level => level.ToString(System.Globalization.CultureInfo.InvariantCulture),
                NametagSymbols.Condition.AdventureLevel => adventureLevel.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => "0",                                   // int(undefined)
            };
        }
        (wanted, wantedText) = ("nametag_mark_" + icon, text);
        Shows = visible;
        Y = guildLine ? GuildY : PlainY;
        return true;
    }

    /// <summary>The class the last inputs name becomes the mark when the movies have it (<paramref name="has"/>).</summary>
    public void TakeMark(bool has)
    {
        if (wanted == null || !has) return;
        if (wanted != Mark || wantedText.Length > 0) MarkText = wantedText;
        Mark = wanted;
        markSymbol = last is { Special: null } k ? k.Id : (ushort)0;
    }

    /// <summary>The class the last inputs name, null for none.</summary>
    public string Wanted => wanted;

    /// <summary>The line put into the movie's name tag.</summary>
    public void Put(MovieClipNode node, UiMovie movie, double scale)
    {
        var symbol = node?.FindClip("m_symbol");
        if (symbol == null) return;
        if (wanted != null && symbol.FindClip("m_mark") is { } mark && movie != null)
        {
            if (Mark == wanted && inNode == node.GetInstanceId() && mark.GetChildCount() > 0)
            {
                TakeMark(true);
                if (wantedText.Length > 0 && mark.GetChild(0) is MovieClipNode first) first.SetText(wantedText);
            }
            else if ((movie.BuildClass(wanted, scale) ?? movie.External(Library)?.BuildClass(wanted, scale)) is { } built)
            {
                for (int i = mark.GetChildCount() - 1; i >= 0; i--) { var c = mark.GetChild(i); mark.RemoveChild(c); c.QueueFree(); }
                TakeMark(true);
                if (wantedText.Length > 0) built.SetText(wantedText);
                mark.AddChild(built);
                inNode = node.GetInstanceId();
            }
        }
        node.SetNamedVisible("m_symbol", Shows);
        if (wanted == null || Y is not { } y) return;
        // Update m_symbol's timeline Child.Base (SetChildY), not symbol.Position alone: any later GotoFrame on the
        // NameTag (e.g. NameTagSkin.Set showing, resizing or clearing m_bgSkin) restores every child from Child.Base,
        // which uinametag.gfx authors at y = -88.
        if (node.Direct("m_symbol") is { } symbolChild) node.SetChildY(symbolChild, y);
        else symbol.Position = new Vector2(symbol.Position.X, y);
    }
}

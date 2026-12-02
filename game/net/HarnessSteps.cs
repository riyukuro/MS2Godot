using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Ms2Godot.Net;

/// <summary>
/// The live harness's step grammar that needs no engine: which steps may stand among the field moves of MS2_LIVE_MOVES, how
/// the arguments of the harness steps (place, sysshop, displayimage, trigger) parse, and the body of the Trigger packet a
/// trigger step feeds to the packet handler. Kept apart from LiveSession so the unit tests can link it.
/// </summary>
public static class HarnessSteps
{
    /// <summary>The combat steps (MS2_LIVE_COMBAT_STEP, comma separated) that also run among the pipe separated moves: the ones that
    /// act on the field the player stands in. "combat:a,b" runs any combat steps in a row.</summary>
    static readonly string[] AmongMoves =
    {
        "combat:", "place:", "interact:", "reactable:", "telescope:", "sysshop:", "displayimage:", "trigger:", "learningauto:",
    };

    /// <summary>The step is a combat-grammar step the moves run through the combat step runner.</summary>
    public static bool RunsAmongMoves(string step) => AmongMoves.Any(p => step.StartsWith(p, StringComparison.Ordinal)) || EquipWithOptions(step);

    /// <summary>"equip:id:copies:options" (the combat grammar's equip with item command options) is the combat step among the moves
    /// too. The moves' own "equip:id[:slot]" (a bag item put on by slot) keeps its form: its second part is a slot, the combat
    /// grammar's a copy count, so only the form with options, which the slot form never had, is told apart.</summary>
    static bool EquipWithOptions(string step) => step.StartsWith("equip:", StringComparison.Ordinal) && step.Split(':').Length > 3;

    /// <summary>The comma separated combat steps of a moves step ("combat:a,b" gives "a,b"; a bare step is its own list).</summary>
    public static string CombatSteps(string step) => step.StartsWith("combat:", StringComparison.Ordinal) ? step[7..] : step;

    /// <summary>An argument written for a comma or pipe separated list: "%2C", "%7C" and "%25" stand for a comma, a pipe and a percent sign.</summary>
    public static string Decode(string s) => s.Replace("%2C", ",", StringComparison.Ordinal).Replace("%7C", "|", StringComparison.Ordinal).Replace("%25", "%", StringComparison.Ordinal);

    /// <summary>
    /// "place:x y z" (map points, the server's axes; a part may be ~ or ~N for a step from the present one): the GM chat line that
    /// moves the player there, "/coord x y z --force". The server answers it with the move-by-portal packet the client applies
    /// for any server placed move. Null when the argument is not three numbers.
    /// </summary>
    public static string PlaceLine(string arg)
    {
        var p = arg.Split(new[] { ' ', ',', ':' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3 || !p.All(IsCoord)) return null;
        return $"/coord {p[0]} {p[1]} {p[2]} --force";
    }

    static bool IsCoord(string s)
    {
        if (s.StartsWith('~')) return s.Length == 1 || float.TryParse(s[1..], NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    /// <summary>The map point of a "place:" argument with no relative part; null for a relative or a malformed one.</summary>
    public static (float X, float Y, float Z)? PlacePoint(string arg)
    {
        var p = arg.Split(new[] { ' ', ',', ':' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3 || p.Any(s => s.StartsWith('~'))) return null;
        if (!p.All(IsCoord)) return null;
        float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        return (F(p[0]), F(p[1]), F(p[2]));
    }

    /// <summary>"sysshop:N" or "sysshop:N:close": the shop tab N (1-9 or more, the client's ToggleShopTab argument); the second form
    /// is the same tab asked once more, which the client answers by closing the shop. Null when the tab is not a number.</summary>
    public static (int Tab, bool Close)? SysShop(string arg)
    {
        var p = arg.Split(':');
        if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int tab) || tab < 0) return null;
        if (p.Length == 1) return (tab, false);
        return p.Length == 2 && p[1] == "close" ? (tab, true) : null;
    }

    /// <summary>"displayimage:xml" or "displayimage:name=xml": the xml of the ranking answer (an element with the name, rank, trophy,
    /// score and build_point attributes); a comma or pipe inside it is written %2C or %7C. The name part picks the object by its name.</summary>
    public static (string Name, string Xml)? DisplayImage(string arg)
    {
        if (string.IsNullOrWhiteSpace(arg)) return null;
        string name = "";
        int lt = arg.IndexOf('<');
        if (lt > 0)
        {
            string head = arg[..lt];
            if (!head.EndsWith('=')) return null;
            name = head[..^1];
        }
        else if (lt < 0) return null;
        return (name, Decode(arg[lt..]));
    }

    /// <summary>The GM item line of an equip step: "/item id" and the options of the step's third part, as written ("--limit-break 30").</summary>
    public static string ItemLine(int id, string options) => string.IsNullOrWhiteSpace(options) ? $"/item {id}" : $"/item {id} {options.Trim()}";

    /// <summary>The name part "type1" to "type5" of a displayimage step picks the objects of that display type (1 and 3 a guild's flag, 2, 4 and 5 a character's) instead of one object by name.</summary>
    public static int? DisplayType(string name) =>
        name.StartsWith("type", StringComparison.Ordinal) && name.Length == 5 && name[4] is >= '1' and <= '5' ? name[4] - '0' : null;

    /// <summary>The trigger step's kinds and what each takes after the id: camera:id:on|off, cameras:id;id:end (or 1/0), actor:id:show|hide[:anim].</summary>
    public static readonly string[] TriggerKinds = { "camera", "cameras", "actor" };

    /// <summary>
    /// "trigger:kind:id:args": the Trigger packet body (the packet's type byte and its events, no opcode) for the kind. The id is
    /// a number, or "first" which the caller resolves to the first trigger object of that kind the field holds. The type is 3
    /// (an object update) for camera and actor, 5 (the camera object list) for cameras; both types are numbered alike in the
    /// KMS and the GMS2 data. Null when the step does not parse.
    /// </summary>
    public static byte[] TriggerBody(string arg, Func<string, int> firstOf)
    {
        var p = arg.Split(':');
        if (p.Length < 3 || !TriggerKinds.Contains(p[0]) || OnWord(p[2]) is not bool isOn) return null;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms, Encoding.Unicode);
        bool on() => isOn;
        int Id(string s) => s == "first" ? firstOf(p[0] == "cameras" ? "camera" : p[0]) : int.Parse(s, CultureInfo.InvariantCulture);
        try
        {
            switch (p[0])
            {
                case "camera":
                    w.Write((byte)3); w.Write(Id(p[1])); w.Write((byte)(on() ? 1 : 0));
                    break;
                case "cameras":
                {
                    var ids = p[1].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Id).ToArray();
                    w.Write((byte)5); w.Write((byte)ids.Length);
                    foreach (int i in ids) w.Write(i);
                    w.Write((byte)(on() ? 1 : 0));
                    break;
                }
                case "actor":
                {
                    string anim = p.Length > 3 ? p[3] : "";
                    w.Write((byte)3); w.Write(Id(p[1])); w.Write((byte)(on() ? 1 : 0));
                    w.Write((ushort)anim.Length);
                    foreach (char c in anim) w.Write((ushort)c);
                    break;
                }
            }
        }
        catch (Exception e) when (e is FormatException or OverflowException) { return null; }
        return ms.ToArray();
    }

    /// <summary>The on/off part of a trigger step: 1, on, show or end; 0, off or hide. Another word is not a trigger step.</summary>
    static bool? OnWord(string s) => s switch { "1" or "on" or "show" or "end" => true, "0" or "off" or "hide" => false, _ => null };
}

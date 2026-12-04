using System.Collections.Generic;
using System.Globalization;
using Ms2.Formats.Pack;

namespace Ms2.Ui;

/// <summary>
/// StateEffectMgr (stateeffectmgr.cpp): the effects a PC keeps while in a state, from Table/StateEffectPC.xml, which
/// State::FUN_1417b92a0 (state.cpp:934-939) asks for with the state's type and stops at the state's entry and exit.
/// </summary>
public sealed class StateEffectPcTable
{
    /// <summary>StateEffectData (@0x140c9f7a0): the state type, the effect xml and the Info's emotionSkillID, setID, skillID
    /// and gender (2, either, when the Info has none).</summary>
    public sealed record Row(int StateType, string Effect, int EmotionSkillId, int SetId, int SkillId, int Gender);

    /// <summary>The state types whose rows' emotionSkillID is tested (GetEffects, stateeffectmgr.cpp:133): StateEmotion,
    /// StateEmotionIdle, StateCoupleEmotion.</summary>
    public const int Emotion = 0xb, EmotionIdle = 0xf, CoupleEmotion = 0x3a;

    readonly Dictionary<int, List<Row>> rows = new();
    readonly List<Row> all = new();

    /// <summary>Every kept row, in the file's order.</summary>
    public IReadOnlyList<Row> Rows => all;

    /// <summary>
    /// StateEffectMgr::Load (@0x140c9f8f0) and LoadXml (@0x140c9fc90, :169-205): under &lt;ms2&gt;, from the first
    /// &lt;StateEffect&gt; on through its sibling elements, each whose stateType names a state (<see cref="StateType"/>,
    /// not 0) and that has an effect attribute and an Info child, added to its state's list in the file's order.
    /// No file or no &lt;ms2&gt; root: none.
    /// </summary>
    public static StateEffectPcTable Load(PackSet packs)
    {
        const string path = "table/stateeffectpc.xml";
        if (!packs.Exists("Xml", path)) return new StateEffectPcTable();
        return Load(Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", path)).Root);
    }

    /// <summary>LoadXml's rows of a parsed file (see <see cref="Load(PackSet)"/>).</summary>
    public static StateEffectPcTable Load(System.Xml.Linq.XElement root)
    {
        var t = new StateEffectPcTable();
        if (root == null || root.Name.LocalName != "ms2") return t;
        bool started = false;
        foreach (var e in root.Elements())
        {
            // FirstChild("StateEffect") then NextSiblingElement(): the elements before the first one are skipped
            if (!started && e.Name.LocalName != "StateEffect") continue;
            started = true;
            int type = StateType((string)e.Attribute("stateType"));
            if (type == 0) continue;
            var effect = (string)e.Attribute("effect");
            if (effect == null) continue;
            var info = e.Element("Info");
            if (info == null) continue;
            var row = new Row(type, effect, Attr(info, "emotionSkillID", 0), Attr(info, "setID", 0), Attr(info, "skillID", 0),
                Attr(info, "gender", 2));
            if (!t.rows.TryGetValue(type, out var list)) t.rows[type] = list = new List<Row>();
            list.Add(row);
            t.all.Add(row);
        }
        return t;
    }

    /// <summary>XmlGetAttr(..., unsigned&amp;) (FUN_140873220): the attribute read as a number, the default kept when it is
    /// missing.</summary>
    static int Attr(System.Xml.Linq.XElement e, string name, int fallback)
    {
        var s = (string)e.Attribute(name);
        if (s == null) return fallback;
        return long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? unchecked((int)v) : 0;
    }

    /// <summary>
    /// StateEffectMgr::GetEffects (@0x140c9fa00, :116-146) for a PC (class ids 0x6200003/4/44, IsPlayerObject): the
    /// state's rows in order, each of another gender than 2 kept only for a PC of that gender (PC::GetGender), each with an
    /// emotionSkillID kept only in StateEmotion / StateEmotionIdle / StateCoupleEmotion when the PC's emotion
    /// (PCBase::FUN_14166f6d0, pcbase.cpp:1544-1555) is that skill; their effect xmls.
    /// </summary>
    public IEnumerable<string> Effects(int stateType, int gender, int emotionId)
    {
        if (!rows.TryGetValue(stateType, out var list)) yield break;
        foreach (var r in list)
        {
            if (r.Gender != 2 && r.Gender != gender) continue;
            if (r.EmotionSkillId != 0 && (stateType is not (Emotion or EmotionIdle or CoupleEmotion) || emotionId != r.EmotionSkillId))
                continue;
            yield return r.Effect;
        }
    }

    /// <summary>
    /// FUN_1417b90f0 (state.cpp:914-930): the state type of a name, from a map made of GetStateName (@0x1417b85a0,
    /// state.cpp:843-911) for 0..0x47, a name's first state kept; an unknown name gives 0. The states without a name give
    /// "" first at 0x13, so an empty or missing name is 0x13.
    /// </summary>
    public static int StateType(string name) => names.TryGetValue(name ?? "", out int t) ? t : 0;

    static readonly Dictionary<string, int> names = MakeNames();

    static Dictionary<string, int> MakeNames()
    {
        var d = new Dictionary<string, int>(System.StringComparer.Ordinal);
        for (int i = 0; i < 0x48; i++) d.TryAdd(StateName(i), i);
        return d;
    }

    /// <summary>GetStateName @0x1417b85a0 (state.cpp:843-911): the "gos" name of a state type, "" for none.</summary>
    public static string StateName(int state) => state switch
    {
        0 => "gosNone", 1 => "gosIdle", 2 => "gosWalk", 3 => "gosCrawl", 4 => "gosLand", 5 => "gosFall", 6 => "gosJump",
        7 => "gosJumpTo", 8 => "gosLadder", 9 => "gosRope", 10 => "gosSit", 0xb => "gosEmotion", 0xc => "gosDead",
        0xd => "gosHit", 0xe => "gosWaittingSelect", 0xf => "gosEmotionIdle", 0x10 => "gosPcSkill", 0x11 => "gosSpawn",
        0x12 => "gosStun", 0x14 => "gosDash", 0x15 => "gosPush", 0x16 => "gosTalk", 0x17 => "gosRegen",
        0x18 => "gosRevival", 0x19 => "gosInteraction", 0x1a => "gosInteractionNpc", 0x1b => "gosSwim",
        0x1c => "gosSwimDash", 0x1d => "gosClimb", 0x1e => "gosGlide", 0x1f => "gosFallDamage", 0x20 => "gosHold",
        0x21 => "gosRide", 0x22 => "gosTransform", 0x23 => "gosPuppet", 0x24 => "gosFloat", 0x25 => "gosTaxiCall",
        0x26 => "gosSummon", 0x27 => "gosGotoHome", 0x28 => "gosPvPWinLose", 0x29 => "gosUseFurniture",
        0x2a => "gosCashCall", 0x2b => "gosGrabTarget", 0x2c => "gosRecall", 0x2d => "gosFishing",
        0x2e => "gosFishingFloat", 0x2f => "gosPlayInstrument", 0x30 => "gosSummonRevive", 0x31 => "gosSummonExpire",
        0x32 => "gosSummonItemPick", 0x33 => "gosWarp", 0x34 => "gosTrace", 0x35 => "gosTriggerEmotion",
        0x36 => "gosHomeConvenient", 0x37 => "gosHomemade", 0x38 => "gosSummonPortal", 0x3a => "gosCoupleEmotion",
        0x3b => "gosBanner", 0x3c => "gosMiniGameRps", 0x3d => "gosReact", 0x3e => "gosTreeWatering",
        0x3f => "gosObserver", 0x40 => "gosNurturing", 0x47 => "gosWeddingEmotion",
        _ => "",
    };
}

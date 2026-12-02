using System.Globalization;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Skills;

/// <summary>
/// The own skill state's casting bar (StateSkill as the bar's ICastingEventListener, client/ms2/stateskill.cpp): a cast of a
/// skill with &lt;ui showCastingBar&gt; times a bar when its motion starts (<see cref="Activated"/>, FUN_1417f2150 at the end
/// of AnimActivated), shows it once the start key's time has passed (<see cref="Due"/> and <see cref="Start"/>, vfunc_3 and
/// StartCastingBar) and stops it when an attack fires or the state is left (<see cref="Stop"/>, StopCastingBar). One per
/// own pc: m_nCastId is set only by the ctor and StartCastingBar, so a cast whose bar was shown shows none again.
/// StateSkill keeps the listener's empty OnCastingFinished and OnCastingCancelled.
/// </summary>
public sealed class SkillCastingBar : ICastingEventListener
{
    /// <summary>m_nCastEnd: the tick the bar shows at (0 none); m_nCastDuration: its gauge time in ms; m_nCastId: the
    /// cast whose bar was shown last.</summary>
    public long CastEnd;
    public int CastDuration;
    public long CastId;

    public void OnCastingFinished() { }
    public void OnCastingCancelled() { }

    /// <summary>
    /// FUN_1417f2150's times (stateskill.cpp:2411-2470): the bar runs from the sequence's "casting_start" key (else
    /// "startAutoChangeSkill"; 0 without it) to its "casting_end" key (else "endAutoChangeSkill"; the sequence's end
    /// without the start key or the end key) at the state's speed, plus the motion's loops (loopstart to loopend times the
    /// loop count, at the speed) when it has both loop keys, less 100 ms (not below 0). Times in ms truncated
    /// (FUN_14028d260). False when the start is not before the end.
    /// </summary>
    /// <param name="keyTime">a key's time in the sequence at speed 1, below 0 for none.</param>
    /// <param name="duration">the sequence's length in seconds.</param>
    public static bool Times(float speed, int loopCount, Func<string, float> keyTime, float duration, out int startMs, out int durationMs)
    {
        startMs = durationMs = 0;
        float loops = 0f;
        if (loopCount != 0)
        {
            float ls = keyTime("loopstart"), le = keyTime("loopend");
            if (ls >= 0 && le >= 0) loops = (le - ls) * loopCount / speed;
        }
        float castingStart = keyTime("casting_start");
        float start = castingStart >= 0 ? castingStart : keyTime("startAutoChangeSkill");
        string endName = keyTime("casting_end") >= 0 ? "casting_end" : "endAutoChangeSkill";
        float fStart = start >= 0 ? start / speed : 0f;
        float fEnd = duration / speed;
        // FUN_141b6fe90 of the end key: the key's time, the sequence's end without it; read only with the start key
        if (start >= 0 && keyTime(endName) is var end && end >= 0) fEnd = end / speed;
        fEnd += loops;
        int nStart = (int)(long)(fStart * 1000.0f);
        int nLast = Math.Max(0, (int)(long)(fEnd * 1000.0f) - 100);
        if (nStart >= nLast) return false;
        startMs = nStart;
        durationMs = nLast - nStart;
        return true;
    }

    /// <summary>
    /// FUN_1417f2150 (@0x1417f2150, stateskill.cpp:2411): the cast's duration is cleared; with the casting bar not running a
    /// cast, a cast other than the last shown one, a skill that shows the bar and a sequence, the bar is timed
    /// (<see cref="Times"/>) to show <c>now</c> plus the start's ms.
    /// </summary>
    public void Activated(CastingBarController bar, long castId, SkillData skill, bool hasSequence, long now,
        float speed, int loopCount, Func<string, float> keyTime, float duration)
    {
        CastDuration = 0;
        if (bar == null || bar.IsCasting) return;
        if (castId == CastId) return;
        if (skill == null || !skill.ShowCastingBar || !hasSequence) return;
        if (!Times(speed, loopCount, keyTime, duration, out int startMs, out int durationMs)) return;
        CastEnd = now + startMs;
        CastDuration = durationMs;
    }

    /// <summary>The end of StateSkill::vfunc_3 (stateskill.cpp:626-628): the bar is due once its tick has passed.</summary>
    public bool Due(long now) => CastEnd > 0 && CastEnd < now;

    /// <summary>
    /// StartCastingBar (@0x1417f27d0, stateskill.cpp:2476): with a duration, the bar starts with the caption
    /// "s_action_skill_cating_progress" of the skill's name (<paramref name="caption"/>) and the skill's paramCastingBar
    /// (<see cref="Param"/>); the timing is cleared and the cast is kept as the last shown.
    /// </summary>
    public void Start(CastingBarController bar, SkillData skill, long castId, string caption, Func<string, string> commonByKey)
    {
        if (skill == null || CastDuration == 0 || bar == null) return;
        bar.StartCasting(this, Param(CastDuration, caption, skill.ParamCastingBar, commonByKey));
        CastEnd = 0;
        CastDuration = 0;
        CastId = castId;
    }

    /// <summary>
    /// StopCastingBar (@0x1417f2a90): a bar this state started is set full when <paramref name="finish"/>, then stopped
    /// without a callback (FUN_1418e1390). The exe also tests the bar's vfunc_9 (not identified), which the listener test
    /// covers here: a bar that ran out or was replaced has another listener or none.
    /// </summary>
    public void Stop(CastingBarController bar, bool finish)
    {
        if (bar == null || !ReferenceEquals(bar.Listener, this)) return;
        if (finish) bar.UpdateValue(1f);
        bar.Cancel();
    }

    /// <summary>
    /// StartCastingBar's param: the duration and caption, then FUN_1418e0ad0 (@0x1418e0ad0, uicameraeditdialog.cpp:885) over
    /// the skill's values: tick, startFrame, color, startGauge, maxGauge and ease replace the field when present; a
    /// non-empty text replaces the caption with that common string.
    /// </summary>
    public static CastingParam Param(int duration, string caption, IReadOnlyDictionary<string, string> values, Func<string, string> commonByKey)
    {
        var p = new CastingParam { Duration = duration, Text = caption ?? "" };
        if (values == null || values.Count == 0) return p;
        if (values.TryGetValue("tick", out var v)) p.Duration = Atoi(v);
        if (values.TryGetValue("startFrame", out v)) p.Str18 = v;
        if (values.TryGetValue("color", out v)) p.Str20 = v;
        if (values.TryGetValue("startGauge", out v)) p.Start = Atof(v);
        if (values.TryGetValue("maxGauge", out v)) p.Scale = Atof(v);
        if (values.TryGetValue("text", out v) && !string.IsNullOrEmpty(v)) p.Text = commonByKey?.Invoke(v) ?? "";
        if (values.TryGetValue("ease", out v)) p.N10 = Atoi(v);
        return p;
    }

    static int Atoi(string s) => int.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
    static float Atof(string s) => float.TryParse(s?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f;
}

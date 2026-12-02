using System.Xml.Linq;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own skill state's casting bar (<see cref="SkillCastingBar"/>): &lt;ui showCastingBar paramCastingBar&gt;
/// (skilloverlapcompare.cpp:830-834), the bar's times from the sequence's keys (StateSkill::FUN_1417f2150,
/// stateskill.cpp:2411), its start with the skill's param (StartCastingBar :2476, FUN_1418e0ad0) and its stop
/// (StopCastingBar :2503). The data sweep is Ms2.Net.Tests' SkillCastingBarSweepTests.
/// </summary>
public class SkillCastingBarTests
{
    static SkillData Skill(string ui) =>
        new SkillDataTable(() => new[] { XDocument.Parse("<ms2><skill id=\"100\"><basic><ui " + ui + "/></basic><level value=\"1\">"
            + "<motion sequenceName=\"A\"/></level></skill></ms2>") }, (e, n, _) => e.Elements(n).ToList()).GetSkillData(100);

    static Func<string, float> Keys(params (string, float)[] keys) =>
        k => keys.FirstOrDefault(p => string.Equals(p.Item1, k, StringComparison.OrdinalIgnoreCase)) is { Item1: not null } p ? p.Item2 : -1f;

    [Test]
    public void TheSkillReadsShowCastingBarAndItsParam()
    {
        var s = Skill("showCastingBar=\"1\" paramCastingBar=\"&lt;v startFrame=&quot;show&quot; color=&quot;green&quot; text=&quot;s_a&quot; ease=&quot;1&quot;/&gt;\"");
        Assert.That(s.ShowCastingBar, Is.True);
        Assert.That(s.ParamCastingBar, Is.EqualTo(new Dictionary<string, string> { ["startFrame"] = "show", ["color"] = "green", ["text"] = "s_a", ["ease"] = "1" }));
        var none = Skill("showCastingBar=\"0\"");
        Assert.That(none.ShowCastingBar, Is.False);
        Assert.That(none.ParamCastingBar, Is.Null);
    }

    [Test]
    public void TheBarRunsFromTheCastingStartKeyToTheCastingEndKeyLess100Ms()
    {
        // both key pairs: casting_* first; times at the speed, truncated to ms
        Assert.That(SkillCastingBar.Times(0.5f, 0, Keys(("casting_start", 0.125f), ("casting_end", 0.75f), ("startAutoChangeSkill", 0.25f),
            ("endAutoChangeSkill", 0.5f)), 3f, out int s, out int d), Is.True);
        Assert.That((s, d), Is.EqualTo((250, 1500 - 100 - 250)));
        // the auto change keys without casting_*
        Assert.That(SkillCastingBar.Times(1f, 0, Keys(("startAutoChangeSkill", 0.5f), ("endAutoChangeSkill", 0.875f)), 3f, out s, out d), Is.True);
        Assert.That((s, d), Is.EqualTo((500, 275)));
        // a start key without an end key: the sequence's end
        Assert.That(SkillCastingBar.Times(1f, 0, Keys(("casting_start", 0.5f)), 3f, out s, out d), Is.True);
        Assert.That((s, d), Is.EqualTo((500, 2400)));
        // no start key: from 0 to the sequence's end, an end key alone not read
        Assert.That(SkillCastingBar.Times(2f, 0, Keys(("casting_end", 1f)), 3f, out s, out d), Is.True);
        Assert.That((s, d), Is.EqualTo((0, 1400)));
    }

    [Test]
    public void TheMotionsLoopsLengthenTheBar()
    {
        var keys = Keys(("casting_start", 0.125f), ("casting_end", 1f), ("loopstart", 0.25f), ("loopend", 0.75f));
        Assert.That(SkillCastingBar.Times(1f, 5, keys, 2f, out int s, out int d), Is.True);
        Assert.That((s, d), Is.EqualTo((125, 1000 + 2500 - 100 - 125)));
        // at speed 0.5 the loops take twice as long
        Assert.That(SkillCastingBar.Times(0.5f, 5, keys, 2f, out s, out d), Is.True);
        Assert.That((s, d), Is.EqualTo((250, 2000 + 5000 - 100 - 250)));
        // a loop count without both loop keys adds nothing
        Assert.That(SkillCastingBar.Times(1f, 5, Keys(("casting_start", 0.125f), ("casting_end", 1f), ("loopstart", 0.25f)), 2f, out s, out d), Is.True);
        Assert.That((s, d), Is.EqualTo((125, 775)));
    }

    [Test]
    public void ABarNotLongerThanItsStartIsNotShown()
    {
        Assert.That(SkillCastingBar.Times(1f, 0, Keys(("casting_start", 0.5f), ("casting_end", 0.5625f)), 3f, out _, out _), Is.False);
        Assert.That(SkillCastingBar.Times(1f, 0, Keys(), 0.0625f, out _, out _), Is.False);
    }

    [Test]
    public void TheBarShowsOncePerCastAfterItsStartTick()
    {
        long clock = 1000;
        var bar = new CastingBarController { NowMs = () => clock };
        var s = Skill("showCastingBar=\"1\" paramCastingBar=\"&lt;v color=&quot;red&quot; text=&quot;s_b&quot; startGauge=&quot;1&quot; ease=&quot;1&quot;/&gt;\"");
        var cb = new SkillCastingBar();
        var keys = Keys(("casting_start", 0.25f), ("casting_end", 1.25f));
        cb.Activated(bar, 7, s, true, 5000, 1f, 0, keys, 2f);
        Assert.That((cb.CastEnd, cb.CastDuration), Is.EqualTo((5250L, 900)));
        Assert.That(cb.Due(5250), Is.False);
        Assert.That(cb.Due(5251), Is.True);
        cb.Start(bar, s, 7, "caption", k => k == "s_b" ? "B" : "?");
        Assert.That(bar.Listener, Is.SameAs(cb));
        Assert.That(bar.IsCasting, Is.True);
        Assert.That((cb.CastEnd, cb.CastDuration, cb.CastId), Is.EqualTo((0L, 0, 7L)));
        // the next motion of the same cast (or the cast again) shows no bar
        cb.Stop(bar, false);
        Assert.That(bar.Listener, Is.Null);
        cb.Activated(bar, 7, s, true, 6000, 1f, 0, keys, 2f);
        Assert.That(cb.CastDuration, Is.EqualTo(0));
        // a bar already running another cast is left as it is
        var other = new SkillCastingBar();
        bar.StartCasting(other, new CastingParam { Duration = 5000 });
        cb.Activated(bar, 8, s, true, 6000, 1f, 0, keys, 2f);
        Assert.That(cb.CastDuration, Is.EqualTo(0));
        cb.Stop(bar, false);
        Assert.That(bar.Listener, Is.SameAs(other), "a stop leaves another listener's cast");
        bar.Cancel();
        // a skill without the flag, or without a sequence, times nothing
        cb.Activated(bar, 9, Skill("showCastingBar=\"0\""), true, 6000, 1f, 0, keys, 2f);
        Assert.That(cb.CastDuration, Is.EqualTo(0));
        cb.Activated(bar, 9, s, false, 6000, 1f, 0, keys, 2f);
        Assert.That(cb.CastDuration, Is.EqualTo(0));
        cb.Activated(bar, 9, s, true, 6000, 1f, 0, keys, 2f);
        Assert.That(cb.CastDuration, Is.EqualTo(900));
    }

    [Test]
    public void TheParamTakesTheSkillsValuesOverTheCaption()
    {
        var p = SkillCastingBar.Param(900, "Skill casting", new Dictionary<string, string>
        {
            ["startFrame"] = "showchargingred_start", ["color"] = "red2", ["text"] = "s_max", ["startGauge"] = "1", ["ease"] = "1",
        }, k => k == "s_max" ? "Max" : "?");
        Assert.That((p.Duration, p.Str18, p.Str20, p.Text, p.Start, p.Scale, p.N10, p.Active, p.ShowTime),
            Is.EqualTo((900, "showchargingred_start", "red2", "Max", 1f, 1f, 1, true, false)));
        // without values: the caption and the param's defaults; tick and maxGauge replace the duration and scale
        var q = SkillCastingBar.Param(900, "Skill casting", null, _ => "?");
        Assert.That((q.Duration, q.Str18, q.Str20, q.Text, q.Start, q.Scale, q.N10), Is.EqualTo((900, "show", "yellow", "Skill casting", 0f, 1f, 0)));
        var r = SkillCastingBar.Param(900, "c", new Dictionary<string, string> { ["tick"] = "1500", ["maxGauge"] = "0.5", ["text"] = "" }, _ => "?");
        Assert.That((r.Duration, r.Scale, r.Text), Is.EqualTo((1500, 0.5f, "c")));
    }
}

using System.Text;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The gauges over the heads that are drawn without their movies show in every frame what the movie's clips show.</summary>
[DataFixture]
public class HeadGaugeStepsTests
{
    static UiHost Load(UiController c)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var (_, player) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        player.StageW = 1280;
        player.StageH = 720;
        var host = new UiHost(player, c, new UiModel(GameTables.Shared(packs, "en")));
        host.Load();
        for (int i = 0; i < 5; i++) player.Tick();
        return host;
    }

    static int Frame(UiHost host, object clip) => (int)Rt.ToNumber(host.Get(clip, "currentFrame")) - 1;
    static bool Seen(UiHost host, object clip) => Rt.ToBoolean(host.Get(clip, "visible"));

    static void Judge(StringBuilder wrong)
    {
        if (wrong.Length > 0) Assert.Fail(wrong.ToString(0, Math.Min(wrong.Length, 4000)));
    }

    [Test, GameData]
    public void TheHexagonGoesThroughTheMoviesFrames()
    {
        var host = Load(new EpProgressController());
        object ep = host.Entity, clip = host.Child("m_ep");
        var parts = Enumerable.Range(0, EpSteps.Parts).Select(i => host.Child("gauge" + i, clip)).ToArray();
        var own = new EpSteps();
        var wrong = new StringBuilder();
        string Theirs() => Seen(host, ep) ? Frame(host, ep) + ": " + string.Join(",", parts.Select(p => Frame(host, p))) : "hidden";
        string Ours() => own.Visible ? own.Frame + ": " + string.Join(",", Enumerable.Range(0, EpSteps.Parts).Select(own.Part)) : "hidden";
        void Compare(string at)
        {
            if (Theirs() != Ours()) wrong.AppendLine($"{at}: the movie {Theirs()}, ours {Ours()}");
        }
        // the frames that pass before the next change: in the coming, in the standing, in the going, after the end
        (uint Old, uint Now, uint Max, int Then)[] changes =
        {
            (120, 100, 120, 4), (100, 60, 120, 3), (60, 0, 120, 40), (0, 120, 120, 90), (120, 119, 120, 86), (119, 118, 120, 87), (118, 60, 120, 100),
            (60, 61, 120, 5), (61, 19, 120, 5), (19, 20, 120, 5), (20, 130, 120, 5), (130, 10, 0, 5), (7, 3, 7, 5), (3, 6, 7, 5), (6, 7, 7, 5),
            (1, 6, 6, 5), (99, 100, 100, 5), (83, 84, 100, 5), (16, 17, 100, 5), (5, 5, 5, 120), (0, 1, 3, 100),
        };
        Compare("at the start");
        foreach (var (old, now, max, then) in changes)
        {
            host.Invoke(ep, "setEP", old, now, max);
            own.Set(old, now, max);
            int before = wrong.Length;
            Compare($"{old} to {now} of {max}");
            for (int i = 1; i <= then; i++)
            {
                host.Player.Tick();
                own.Step();
                // the first frames that differ say it all
                if (wrong.Length < before + 200) Compare($"{old} to {now} of {max}, {i} frames later");
            }
        }
        Judge(wrong);
        Assert.That(own.Running, Is.False);
    }

    [Test, GameData]
    public void TheShieldGaugeGoesThroughTheMoviesFrames()
    {
        var c = new ShieldBarController();
        var host = Load(c);
        var e = c.BarOf(new ShieldBarController.Actor { ObjectId = 7 }, true);
        object shield = host.Get(e.Clip, "m_shield"), gauge = host.Get(shield, "m_gauge"), bar = host.Get(gauge, "gauge");
        var own = new ShieldSteps();
        var wrong = new StringBuilder();
        string Theirs() => Seen(host, shield) ? $"{Frame(host, shield)}/{Frame(host, gauge)} {Rt.ToNumber(host.Get(bar, "width")):0.#}" : "hidden";
        string Ours() => own.Visible ? $"{own.Frame}/{own.Gauge} {own.Bar:0.#}" : "hidden";
        void Then(string what, int frames)
        {
            for (int i = 0; ; i++)
            {
                if (Theirs() != Ours()) wrong.AppendLine($"{what}, {i} frames later: the movie {Theirs()}, ours {Ours()}");
                double width = Math.Ceiling(Rt.ToNumber(host.Get(e.Clip, "width")));
                if (width != 147) wrong.AppendLine($"{what}, {i} frames later: {width} wide");
                if (i == frames) return;
                host.Player.Tick();
                own.Step();
            }
        }
        void Open(long cur, long max, int frames) { host.Invoke(e.Clip, "open", (double)cur, (double)max); own.Open(cur, max); Then($"open {cur} of {max}", frames); }
        void Close(int frames) { host.Invoke(shield, "gotoAndPlay", "_hide"); own.Close(); Then("close", frames); }
        void Defend(int width, int frames)
        {
            host.Set(bar, "width", (double)width);
            host.Invoke(gauge, "gotoAndPlay", "defence");
            own.Defend(width);
            Then($"width {width}", frames);
        }
        Then("made", 2);
        host.SetVisible(e.Clip, true);
        Open(1000, 1000, 50);
        Defend(40, 5); Defend(30, 30); Defend(0, 30); Defend(7, 3);
        Close(30);
        Open(700, 900, 3); Defend(60, 3);
        Close(5);
        Open(1, 3, 10);
        Close(2); Close(40);
        Close(3);
        Open(1500, 1000, 60);
        Judge(wrong);
        Assert.That(own.Running, Is.False);
    }

    [Test, GameData]
    public void TheTamingGaugeShowsWhatTheMoviesShows()
    {
        var c = new TamingBarController();
        var host = Load(c);
        var e = c.GetEntity(new TamingBarController.Actor { ObjectId = 7, GradeFx = 1 });
        object bar = host.Get(e.Clip, "m_bar");
        var own = new TamingSteps();
        var wrong = new StringBuilder();
        string Theirs() => $"{Frame(host, bar)} {Rt.ToNumber(host.Get(bar, "width")):0.#}";
        string Ours() => $"{own.Frame} {own.Bar:0.#}";
        void Then(string what)
        {
            for (int i = 0; i < 8; i++, host.Player.Tick())
                if (Theirs() != Ours()) { wrong.AppendLine($"{what}, {i} frames later: the movie {Theirs()}, ours {Ours()}"); return; }
        }
        Then("made");
        foreach (var (cur, max, rank) in new[] { (0L, 10000L, 1), (2500, 10000, 2), (10000, 10000, 3), (1, 10000, 4), (3333, 10000, 1), (9999, 10000, 4), (12000, 10000, 2), (5, 0, 3), (70, 100, 0), (70, 100, 5) })
        {
            host.Invoke(e.Clip, "open", (double)cur, (double)max, rank);
            own.Open(cur, max, rank);
            Then($"open {cur} of {max}, grade {rank}");
            Assert.That(Rt.ToNumber(host.Get(e.Clip, "m_barWidth")), Is.EqualTo(TamingSteps.Whole).Within(0.01), "the full width");
        }
        foreach (int width in new[] { 40, 0, 1, 81, 7 })
        {
            host.Set(bar, "width", (double)width);
            own.SetWidth(width);
            Then($"width {width}");
        }
        Judge(wrong);
    }
}

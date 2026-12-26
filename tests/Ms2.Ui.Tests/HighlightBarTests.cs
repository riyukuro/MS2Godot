using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The row of notice buttons drawn by the engine, without data.</summary>
public class HighlightBarTests
{
    readonly List<int> picked = new(), hovered = new();
    HighlightBar bar;

    [SetUp]
    public void Row()
    {
        picked.Clear(); hovered.Clear();
        bar = new HighlightBar { Picked = picked.Add, Hovered = hovered.Add };
    }

    (double X, double Y) Middle(int kind)
    {
        var r = bar.ButtonRect(kind);
        return (r.X + r.W / 2, r.Y + r.H / 2);
    }

    [Test]
    public void EverySetStandsInOrderAroundItsMiddle([Range(0, 63)] int mask)
    {
        bar.Show(mask);
        var kinds = Enumerable.Range(0, HighlightGameMenuController.Kinds.Length).Where(k => (mask >> k & 1) != 0).ToArray();
        Assert.That(bar.Count, Is.EqualTo(kinds.Length));
        for (int i = 0; i < kinds.Length; i++)
        {
            Assert.That(bar.PlaceOf(kinds[i]), Is.EqualTo(-HighlightBar.Step * kinds.Length / 2 + i * HighlightBar.Step));
            var (x, y) = Middle(kinds[i]);
            Assert.That((bar.KindAt(x, y), bar.Panel.Has(x, y)), Is.EqualTo((kinds[i], true)));
            Assert.That(bar.KindAt(x + HighlightBar.Step / 2, y), Is.EqualTo(-1), "between two buttons");
        }
        Assert.That(Enumerable.Range(0, 6).Where(bar.Shows), Is.EqualTo(kinds));
    }

    /// <summary>For a finger the buttons are larger, with the movie's room between them, and stand on the movie's line.</summary>
    [Test]
    public void ALargerRowStandsOnTheSameLine([Values(0, 20, 37, 70.5)] double finger, [Values(0, 40)] double lift, [Range(1, 6)] int count)
    {
        bar.SetSize(HighlightBar.ScaleFor(finger), lift);
        bar.Show((1 << count) - 1);
        double wide = Math.Max(finger, HighlightBar.ButtonWidth), foot = HighlightBar.ButtonY + HighlightBar.ButtonHeight - lift;
        for (int i = 0; i < count; i++)
        {
            var r = bar.ButtonRect(i);
            Assert.That((r.W, r.Y + r.H), Is.EqualTo((wide, foot)).Within(1e-9));
            Assert.That(r.H / r.W, Is.EqualTo(44 / 37.0).Within(1e-9));
            Assert.That(r.X >= bar.Panel.X - 1e-9 && r.X + r.W <= bar.Panel.X + bar.Panel.W + 1e-9 && Math.Abs(r.Y - bar.Panel.Y) < 1e-9);
            if (i > 0) Assert.That(r.X - bar.ButtonRect(i - 1).X - wide, Is.EqualTo(HighlightBar.Step - HighlightBar.ButtonWidth).Within(1e-9));
            Assert.That(bar.KindAt(r.X + r.W - 1, r.Y + 1), Is.EqualTo(i));
        }
        Assert.That(bar.Panel.H - HighlightBar.ButtonHeight, Is.EqualTo(bar.Raise - lift).Within(1e-9));
    }

    [Test]
    public void ARowThatGrowsForgetsThePress()
    {
        bar.Show(1);
        var (x, y) = Middle(0);
        bar.MouseDown(x, y);
        bar.SetSize(2);
        bar.MouseUp(Middle(0).X, Middle(0).Y);
        Assert.That(picked, Is.Empty);
        bar.TakeDirty();
        bar.SetSize(2);
        Assert.That(bar.Dirty, Is.False, "the same size again is no work");
    }

    [Test]
    public void AClickPicksOnceAndOnlyWhereItBegan()
    {
        bar.Show(0b1011);
        var (x, y) = Middle(1);
        bar.MouseDown(x, y);
        Assert.That((bar.StateOf(1), bar.StateOf(0), picked.Count), Is.EqualTo(("down", "up", 0)));
        bar.MouseUp(x, y);
        bar.MouseUp(x, y);
        Assert.That((bar.StateOf(1), picked), Is.EqualTo(("over", new List<int> { 1 })));
        bar.MouseDown(x, y);
        bar.MouseUp(Middle(3).X, y);
        bar.MouseDown(x + 30, y);
        bar.MouseUp(x, y);
        bar.MouseDown(x, y);
        bar.MouseGone();
        bar.MouseUp(x, y);
        Assert.That(picked, Is.EqualTo(new[] { 1 }));
    }

    /// <summary>The mail button goes while the skill book's is held: what moves under the mouse is neither pressed nor explained.</summary>
    [Test]
    public void ARowThatMovesForgetsThePressAndTheTooltip()
    {
        bar.Show(0b1010);
        var (x, y) = Middle(1);
        bar.MouseDown(x, y);
        bar.Show(0b0111);
        Assert.That((bar.Pressing, bar.Hover, hovered.Last()), Is.EqualTo((false, -1, -1)));
        bar.MouseUp(x, y);
        Assert.That(picked, Is.Empty);
    }

    [Test]
    public void TheSameRowAgainIsNoWork()
    {
        int changed = 0;
        bar.Show(5);
        bar.TakeDirty();
        bar.Changed = () => changed++;
        bar.Show(5);
        bar.MouseMove(-500, 0);
        Assert.That((changed, bar.Dirty), Is.EqualTo((0, false)));
        bar.MouseMove(Middle(0).X, Middle(0).Y);
        Assert.That((changed, bar.TakeDirty(), bar.Dirty), Is.EqualTo((1, true, false)));
    }
}

public partial class HighlightGameMenuTests
{
    /// <summary>The same controller with the engine's row in the movie's place.</summary>
    static HighlightBarHost LoadNative(Rig g)
    {
        var native = new HighlightBarHost(g.C);
        (native.Player.StageW, native.Player.StageH) = (1920, 1080);
        g.P = native.Player;
        g.H = new UiHost(g.P, g.C, new UiModel(tables));
        Assert.That(g.H.Load(), Is.True);
        for (int i = 0; i < 5; i++) g.P.Tick();
        return native;
    }

    /// <summary>A larger row takes more of the stack at the bottom of the screen: the recall notices stand higher by as much.</summary>
    [Test, GameData]
    public void WhatStandsOverTheRowMovesWithItsSize()
    {
        var g = New(load: false);
        var row = LoadNative(g);
        var stack = g.C.AlignManager = new BottomCenterAlignManager { Menu = g.C, Recall = new RecallScrollNotifyController() };
        g.StatLeft = 1;
        g.C.UpdateMenu();
        Assert.That(stack.Height, Is.EqualTo(BottomCenterAlignManager.Step));
        typeof(RecallScrollNotifyController).GetMethod("SetActive", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(stack.Recall, [true]);
        row.SizeFor(74, 40);
        Assert.That(stack.Height, Is.EqualTo(2 * BottomCenterAlignManager.Step + 84));
        Assert.That(stack.Recall.Offset, Is.EqualTo(-BottomCenterAlignManager.Step - 84), "an open notice goes up at once");
        row.SizeFor(0);
        Assert.That((stack.Height, stack.Recall.Offset), Is.EqualTo((2 * BottomCenterAlignManager.Step, -BottomCenterAlignManager.Step)));
    }

    /// <summary>Every button on the stage and what a click on it asks for, by the engine's row and by the movie's.</summary>
    [Test, GameData]
    public void OurRowStandsAndAnswersAsTheMovies()
    {
        List<(string Kind, double X, double Y, string Asked)> Seen(bool own)
        {
            var g = New(load: !own);
            var native = own ? LoadNative(g) : null;
            g.StatLeft = 1; g.SkillLeft = 1;
            g.Mail.Apply(new Ms2.Net.Packets.MailMessage.New(1, true, 1), false, g.Now);
            Bagged(g, Equipment(), 0, 11, g.Now);
            g.C.UpdateMenu();
            for (int i = 0; i < 40; i++) g.P.Tick();
            var seen = new List<(string, double, double, string)>();
            foreach (var kind in new[] { "characterinfo", "skillbook", "inven", "mail" })
            {
                int k = System.Array.IndexOf(HighlightGameMenuController.Kinds, kind);
                double x, y;
                if (own)
                {
                    var r = native.Bar.ButtonRect(k);
                    (x, y) = ((AsDisplayObject)g.H.Entity).LocalToGlobal(r.X + r.W / 2, r.Y + r.H / 2);
                }
                else
                {
                    var button = g.H.Invoke(g.H.Invoke(g.H.Entity, "getChildByName", kind), "getChildByName", "m_button");
                    var b = ((AsDisplayObject)g.H.Get(button, "m_hitArea")).GetBounds(null);
                    (x, y) = (b.X + b.W / 2, b.Y + b.H / 2);
                }
                g.Toggled.Clear(); g.Actions.Clear();
                g.P.Click(x, y);
                for (int i = 0; i < 3; i++) g.P.Tick();
                seen.Add((kind, System.Math.Round(x), System.Math.Round(y), string.Join(",", g.Toggled) + "/" + string.Join(",", g.Actions.Select(a => a.Name))));
            }
            return seen;
        }
        var movie = Seen(false);
        Assert.That(movie.Select(s => s.Asked.Length), Has.All.GreaterThan(1));
        Assert.That(Seen(true), Is.EqualTo(movie));
    }

    [Test, GameData]
    public void OurRowShowsAKindsTooltipWhileTheMouseIsOnIt()
    {
        var g = New(load: false);
        var native = LoadNative(g);
        g.StatLeft = 1;
        g.C.UpdateMenu();
        var r = native.Bar.ButtonRect(0);
        string text = tables.Common("s_highlightgamemenu_characterinfo");
        // what the row asks of the tooltip movie, a stage of its own
        var asked = new List<string>();
        var to = g.P.External;
        g.P.External = (name, args) =>
        {
            if (name == "Tooltip") asked.Add(args[0] + (args[0] is "createTooltip" ? " " + g.H.Get(args[2], "text") : ""));
            return to(name, args);
        };
        var (x, y) = ((AsDisplayObject)g.H.Entity).LocalToGlobal(r.X + 5, r.Y + 5);
        Assert.That(text, Is.Not.Empty);
        g.P.MouseMove(x, y);
        for (int i = 0; i < 5; i++) g.P.Tick();
        Assert.That(asked.Last(), Is.EqualTo("createTooltip " + text));
        g.StatLeft = 0;
        g.C.UpdateMenu();
        for (int i = 0; i < 5; i++) g.P.Tick();
        Assert.That((native.Bar.Hover, native.Bar.Mask, asked.Last()), Is.EqualTo((-1, 0, "destroyTooltip")));
    }
}

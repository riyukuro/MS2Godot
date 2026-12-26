using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The rules that the limit break and the enchant transfer windows share on the PC and on the phone.</summary>
[TestFixture]
public class BoardWindowStateTests
{
    sealed class Layout : BoardWindowState
    {
        public BoardWait Out;
        public int Wakes;
        public readonly List<string> Done = new();
        public Layout(BoardKind kind) : base(kind)
        {
            Wait = () => Out;
            Choose = uid => { Done.Add("choose " + uid); Out = BoardWait.Choose; };
            Pay = uid => { Done.Add("pay " + uid); Out = BoardWait.Pay; };
            Again = uid => Done.Add("again " + uid);
        }
        protected override void Mark(BoardDirty what) => Wakes++;
        public override void Wake() => Wakes++;
        protected override void SlotFilled(string binding) => Wakes++;
        public bool Busy => Runs;
        public Layout Run(double seconds) { for (double t = 0; t < seconds - 1e-9; t += 1 / 60d) Step(1 / 60d); return this; }
        public Layout Item(long uid) { Out = BoardWait.None; Show(new BoardInfo { Uid = uid }); return Run(1); }
    }

    [Test]
    public void TheButtonPaysOnceForTheItemAtRest([Values] BoardKind kind)
    {
        var w = new Layout(kind);
        w.Start(); w.Run(1);
        Assert.That((w.ButtonOn, w.Frame), Is.EqualTo((false, BoardWindowState.EmptyRest)));
        w.Press();
        w.Run(1);
        w.Show(new BoardInfo { Uid = 7 });
        w.Press();
        Assert.That(w.Done, Is.Empty, "the board still moves in");
        w.Run(1);
        w.Press(); w.Press(); w.Run(10); w.Press();
        Assert.That(w.Done, Is.EqualTo(new[] { "pay 7" }));
        Assert.That((w.ButtonOn, w.CanChoose), Is.EqualTo((false, false)));
        w.ChooseItem(8);
        Assert.That(w.Done, Has.Count.EqualTo(1), "no other item while a payment is out");
    }

    /// <summary>A double click whose second half meets the button of the result does not go on with the next step.</summary>
    [Test]
    public void ASecondPressRightAfterOneDoesNothing([Values] BoardKind kind)
    {
        var w = new Layout(kind).Item(7);
        w.Press();
        w.Out = BoardWait.None;                             // refused at once
        w.Run(.1);
        w.Press();
        Assert.That(w.Done, Is.EqualTo(new[] { "pay 7" }));
        w.Run(BoardWindowState.DoublePress + .1);
        w.Press();
        Assert.That(w.Done, Has.Count.EqualTo(2));
    }

    [Test]
    public void APressAtRestKeepsTheWindowCounting()
    {
        var w = new Layout(BoardKind.Transfer);
        w.Start(); w.Run(1);
        int before = w.Wakes;
        w.Press();
        Assert.That((w.Wakes > before, w.Busy), Is.EqualTo((true, true)));
        Assert.That(w.Run(1).Busy, Is.False, "and lets it rest again");
    }

    [Test]
    public void TheResultComesOnlyWithTheAnswerAndTheButtonAfterItsFilm([Values] BoardKind kind)
    {
        var w = new Layout(kind).Item(7);
        w.Press();
        w.Run(5);
        Assert.That((w.Phase, w.Film), Is.EqualTo((BoardPhase.Chosen, -1)));
        w.Out = BoardWait.None;
        w.Result();
        Assert.That((w.Phase, w.ButtonOn), Is.EqualTo((BoardPhase.Done, false)));
        w.Run(.5);
        w.Press();
        w.Run(1.5);
        Assert.That((w.ButtonOn, w.Frame), Is.EqualTo((true, BoardWindowState.FilmRest)));
        w.Press(); w.Press();
        Assert.That(w.Done, Is.EqualTo(new[] { "pay 7", "again 7" }));
    }

    /// <summary>The item of a limit break is still there beside its result and can be put in again, once; a transferred one is used up.</summary>
    [Test]
    public void OnlyALimitBrokenItemStaysMarkedBesideItsResult([Values] BoardKind kind)
    {
        var w = new Layout(kind).Item(7);
        w.Press();
        w.Out = BoardWait.None;
        w.Result();
        w.Run(5);
        bool stays = kind == BoardKind.LimitBreak;
        Assert.That(w.Marked, Is.EqualTo(stays ? 7L : 0L));
        w.Done.Clear();
        w.ChooseItem(7); w.ChooseItem(7);
        Assert.That(w.Done, Is.EqualTo(stays ? new[] { "choose 7" } : Array.Empty<string>()));
    }

    [Test]
    public void AMarkWithoutAnAnswerGoesBack()
    {
        var w = new Layout(BoardKind.LimitBreak).Item(7);
        w.ChooseItem(8);
        w.ChooseItem(8);
        Assert.That((w.Marked, w.Uid, w.Done.Single()), Is.EqualTo((8L, 7L, "choose 8")));
        w.Out = BoardWait.None;
        w.Run(.1);
        Assert.That((w.Marked, w.ButtonOn), Is.EqualTo((7L, true)));
    }
}

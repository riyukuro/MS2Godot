using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The places and the mouse of the drawn limit break and transfer window, without a controller.</summary>
public class BoardWindowTests
{
    sealed class Rig
    {
        public readonly BoardWindow W;
        public readonly List<string> Told = new();
        public BoardWait Out;

        public Rig(BoardKind kind, int items = 6)
        {
            W = new BoardWindow(kind)
            {
                Choose = uid => { Told.Add("choose " + uid); Out = BoardWait.Choose; },
                Pay = uid => { Told.Add("pay " + uid); Out = BoardWait.Pay; },
                Again = uid => Told.Add("again " + uid),
                Wait = () => Out,
                ItemAt = EnchantWindowState.UidOf,
                SlotMembers = (_, m) => { m.Add(("iconPath", "x")); return true; },
            };
            W.Start();
            W.SetItems(Enumerable.Range(1, items).Select(i => ItemRemakeOptionDialogController.BagName(i)).ToList());
            Run(30);
        }

        public void Run(int ticks) { for (int i = 0; i < ticks; i++) W.Advance(1 / 60.0); }
        public (double X, double Y) At(BoardPart part, int index = 0)
        {
            if (part == BoardPart.Submit) return (BoardWindow.ButtonX + 80, BoardWindow.ButtonY + 27);
            var (x, y) = W.PlaceOf(new(part, index));
            return (x + 30, y + 30);
        }
        public void Click(BoardPart part, int index = 0) { var (x, y) = At(part, index); W.MouseDown(x, y); W.MouseUp(x, y); }
        public Rig Item(long uid = 1, int lines = 2)
        {
            Out = BoardWait.None;
            W.Show(new BoardInfo
            {
                Uid = uid, Binding = "item", Name = "a", ResultBinding = "result", ResultName = "b", Fee = "1,000",
                Lines = Enumerable.Range(0, lines).Select(i => new BoardLine("line" + i, "1 / 1")).ToList(),
            });
            Run(40);
            Told.Clear();
            return this;
        }
        public Rig Result() { Out = BoardWait.None; W.Result(); Run(120); return this; }
        public BoardHit Hit(BoardPart part, int index = 0) { var (x, y) = At(part, index); return W.HitTest(x, y); }
    }

    [Test]
    public void EveryPartIsFoundAtItsPlace([Values] BoardKind kind)
    {
        var r = new Rig(kind, 40).Item();
        void Found(BoardPart part, int index = 0) => Assert.That(r.Hit(part, index), Is.EqualTo(new BoardHit(part, index)));
        Found(BoardPart.Item); Found(BoardPart.Item, 34); Found(BoardPart.Chosen); Found(BoardPart.Line); Found(BoardPart.Line, 1); Found(BoardPart.Submit);
        if (kind == BoardKind.LimitBreak) Found(BoardPart.Result);
        r.Result();
        if (kind == BoardKind.LimitBreak) Found(BoardPart.Result);
        else { Found(BoardPart.Line); Found(BoardPart.Line, 1); }
        Assert.That(r.W.HitTest(3, 3).Part, Is.EqualTo(BoardPart.None), "the corner lets the mouse through");
    }

    /// <summary>One item that comes out stands under the item it comes from, two stand as far to its left as to its right.</summary>
    [Test]
    public void WhatComesOutStandsInTheMiddle([Values(1, 2)] int lines)
    {
        var r = new Rig(BoardKind.Transfer).Item(lines: lines);
        double middle = Enumerable.Range(0, lines).Average(i => r.W.PlaceOf(new(BoardPart.Line, i)).X);
        Assert.That(middle, Is.EqualTo(r.W.PlaceOf(new(BoardPart.Chosen)).X).Within(1));
    }

    /// <summary>The materials of a limit break stand in the middle of their row, one or five of them.</summary>
    [Test]
    public void TheMaterialsStandInTheMiddle([Values(1, 2, 4, 5)] int lines)
    {
        var r = new Rig(BoardKind.LimitBreak).Item(lines: lines);
        double middle = Enumerable.Range(0, lines).Average(i => r.W.PlaceOf(new(BoardPart.Line, i)).X);
        Assert.That(middle, Is.EqualTo(r.W.PlaceOf(new(BoardPart.Chosen)).X).Within(3));
    }

    /// <summary>The global movie holds four materials, wider apart: a fifth still finds room, between the same edges as five in the Korean one.</summary>
    [Test]
    public void AWiderRowMovesTheMaterialsAndStillHoldsFive([Values(1, 4, 5)] int lines)
    {
        var r = new Rig(BoardKind.LimitBreak).Item(lines: lines);
        r.W.Row = (130, 4);
        var x = Enumerable.Range(0, lines).Select(i => r.W.PlaceOf(new(BoardPart.Line, i)).X).ToArray();
        Assert.That(x.Average(), Is.EqualTo(r.W.PlaceOf(new(BoardPart.Chosen)).X).Within(3));
        Assert.That(x.Zip(x.Skip(1), (a, b) => b - a), Is.All.EqualTo(lines > 4 ? BoardWindow.MaterialStep : 130));
        for (int i = 0; i < lines; i++) Assert.That(r.Hit(BoardPart.Line, i), Is.EqualTo(new BoardHit(BoardPart.Line, i)));
        Assert.That(x[0], Is.GreaterThanOrEqualTo(BoardWindow.BoardX - 3));   // on the board, as wide as the movie draws it
        Assert.That(x[^1] + BoardWindow.SlotSize, Is.LessThanOrEqualTo(BoardWindow.BoardX + 467));
    }

    /// <summary>The limit break shows its button with the first item; the transfer has it from the start, greyed.</summary>
    [Test]
    public void OnlyTheTransferHasAButtonWithoutAnItem([Values] BoardKind kind)
    {
        var r = new Rig(kind);
        bool there = kind == BoardKind.Transfer;
        Assert.That((r.W.ButtonShown, r.Hit(BoardPart.Submit).Part, r.W.ButtonOn), Is.EqualTo((there, there ? BoardPart.Submit : BoardPart.Body, false)));
        r.Item();
        Assert.That((r.W.ButtonShown, r.Hit(BoardPart.Submit).Part), Is.EqualTo((true, BoardPart.Submit)));
    }

    [Test]
    public void ADoubleClickPaysOnceAndAPressThatLeavesDoesNothing([Values] BoardKind kind)
    {
        var r = new Rig(kind).Item();
        var (x, y) = r.At(BoardPart.Submit);
        r.W.MouseDown(x, y); r.W.MouseMove(x, y + 60); r.W.MouseUp(x, y + 60);
        r.W.MouseDown(x, y); r.W.MouseGone(); r.W.MouseUp(x, y);
        Assert.That(r.Told, Is.Empty);
        r.Click(BoardPart.Submit); r.Click(BoardPart.Submit); r.Run(600); r.Click(BoardPart.Submit);
        Assert.That(r.Told, Is.EqualTo(new[] { "pay 1" }));
        r.Result();
        r.Click(BoardPart.Submit); r.Click(BoardPart.Submit);
        Assert.That(r.Told, Is.EqualTo(new[] { "pay 1", "again 1" }));
    }

    [Test]
    public void TheListScrollsByRowsAndTheClickedItemIsTheShownOne()
    {
        var r = new Rig(BoardKind.Transfer, 40);
        Assert.That(r.W.Wheel(BoardWindow.BagX + 10, BoardWindow.BagY + 10, -1), Is.True);
        int first = r.W.ItemScroll.First * BoardWindow.Columns;
        Assert.That(first, Is.EqualTo(5));
        r.Click(BoardPart.Item, first);
        Assert.That(r.Told, Is.EqualTo(new[] { "choose 6" }));
        // the list changes under a held button
        var (x, y) = r.At(BoardPart.Item, first);
        r.Out = BoardWait.None;
        r.Told.Clear();
        r.W.MouseDown(x, y);
        r.W.SetItems(Enumerable.Range(11, 40).Select(i => ItemRemakeOptionDialogController.BagName(i)).ToList());
        r.W.MouseUp(x, y);
        Assert.That(r.Told, Is.Empty, "another item came into the slot");
    }

    [Test]
    public void AtRestNothingIsMade([Values] BoardKind kind, [Values] bool done)
    {
        var r = new Rig(kind).Item();
        if (done) r.Result();
        r.Run(100);
        Assert.That(r.W.Counting, Is.False);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) r.W.Advance(1 / 60.0);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(500));
    }
}

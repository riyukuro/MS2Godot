using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

// the palette's window for a mouse drawn by the engine, over the same controller
public partial class UgcCubePaletteDialogTests
{
    /// <summary>The window as the engine draws it, with a mouse on it.</summary>
    sealed class WindowRig
    {
        public readonly Rig R;
        public readonly CubePaletteWindow W;
        public readonly CubePaletteWindowHost Shown;
        public UgcCubePaletteDialogController C => R.C;
        uint clock = 10_000;

        public WindowRig(bool helps = false, Action<Rig> before = null, double stageW = 1280, double stageH = 720)
        {
            var (_, _, tables) = Data();
            R = NewRig(true);
            R.Craft.Owner = new FakeCraftOwner(isLocal: true);
            if (helps) R.Ctx.InOwnersHouse = () => true;
            before?.Invoke(R);
            Shown = new CubePaletteWindowHost(C);
            W = Shown.Window;
            W.Now = () => clock;
            R.P = Shown.Player;
            (R.P.StageW, R.P.StageH) = (stageW, stageH);
            R.Host = new UiHost(R.P, C, new UiModel(tables) { HasLocalPlayer = true });
            Assert.That(R.Host.Load(), Is.True);
            Answer();
        }

        public void Wait(double seconds = 1.2)
        {
            for (int i = 0; i < seconds * 20; i++)
            {
                R.Now += 50;
                clock += 50;
                R.P.Tick();
                C.Tick();
                if (Shown.Running) Shown.Advance(.05);
            }
        }

        /// <summary>The server's answer to the last cube that was asked for.</summary>
        public void Answer()
        {
            if (R.Craft.Current.RequestPending && C.Holder.FindByIndex(C.ShownRow + 1) is { } asked) R.Craft.SetCraftItem(asked.Info);
            Wait();
            R.Sent.Clear();
        }

        (double X, double Y) Middle(CubePaletteSpot spot, int index)
        {
            var p = W.PlaceOf(new((int)spot, index));
            Assert.That(p, Is.Not.Null, $"{spot} {index} is there");
            var at = (X: p.Value.X + p.Value.Width / 2, Y: p.Value.Y + p.Value.Height / 2);
            Assert.That(W.HitTest(at.X, at.Y), Is.EqualTo(new PlaceHit((int)spot, index)), $"{spot} {index} is on top");
            return at;
        }

        /// <summary>A click by the player's mouse, through the stage.</summary>
        public void Click(CubePaletteSpot spot, int index = 0, bool right = false, bool quick = false)
        {
            if (!quick) clock += 1000;
            var (x, y) = Middle(spot, index);
            var (sx, sy) = Shown.Entity.LocalToGlobal(x, y);
            R.P.MouseMove(sx, sy);
            if (right) { W.MouseMove(x, y); W.RightDown(x, y); W.RightUp(x, y); }
            else { R.P.MouseButton(true); R.P.MouseButton(false); }
            clock += 30;
        }

        public void Point(CubePaletteSpot spot, int index = 0)
        {
            var (x, y) = Middle(spot, index);
            var (sx, sy) = Shown.Entity.LocalToGlobal(x, y);
            R.P.MouseMove(sx, sy);
        }

        public void Choose(CubePaletteSpot of, int index)
        {
            Click(of);
            Assert.That(W.Dropped, Is.EqualTo(of));
            if (W.PlaceOf(new((int)CubePaletteSpot.Choice, index)) == null) W.Box.Show(index, CubePaletteWindow.ChoiceHigh);
            W.Advance(0);
            Click(CubePaletteSpot.Choice, index);
        }
    }

    static (int, int, int, int, string, bool, bool) Filter(UgcCubePaletteDialogController c) => (c.Filter.Category, c.Filter.Box, c.Filter.Tag, c.Filter.SortType, c.Filter.Text ?? "", c.Filter.UsableOnly, c.Filter.OwnedOnly);

    /// <summary>What stands in for the list of building steps behind the two buttons.</summary>
    sealed class FakeSteps
    {
        public bool Undo, Redo;
        public readonly List<string> Presses = new();
        public void Wire(Rig r)
        {
            (r.C.CanUndoStep, r.C.CanRedoStep) = (() => Undo, () => Redo);
            (r.C.UndoStep, r.C.RedoStep) = (() => Presses.Add("undo"), () => Presses.Add("redo"));
            r.C.StepKeyName = redo => redo ? "" : "Ctrl+Z";
        }
    }

    /// <summary>Undo and redo of the window: grey without a step, each press is one step, and nothing else in the window is chosen or asked for.</summary>
    [Test, GameData]
    public void TheWindowsUndoAndRedoTakeOneStepAPress()
    {
        var steps = new FakeSteps();
        var r = new WindowRig(before: steps.Wire);
        var shown = (r.C.ShownRow, r.C.Holder.Cubes.Count, Filter(r.C));
        bool Off(CubePaletteSpot s) => r.W.PlaceOf(new((int)s, 0)).Value.Off;
        void Changed() { ((INativeCubePalette)r.C.Native).StepsChanged(); r.Wait(.1); }
        Assert.That((Off(CubePaletteSpot.Undo), Off(CubePaletteSpot.Redo)), Is.EqualTo((true, true)));
        r.Click(CubePaletteSpot.Undo);
        r.Click(CubePaletteSpot.Redo);
        Assert.That(steps.Presses, Is.Empty, "grey");

        steps.Undo = true;
        Changed();
        Assert.That((Off(CubePaletteSpot.Undo), Off(CubePaletteSpot.Redo)), Is.EqualTo((false, true)));
        r.Click(CubePaletteSpot.Undo);
        r.Click(CubePaletteSpot.Undo, quick: true);
        r.Click(CubePaletteSpot.Redo);
        Assert.That(steps.Presses, Is.EqualTo(new[] { "undo", "undo" }), "a quick second press is a second step");

        (steps.Undo, steps.Redo) = (false, true);
        Changed();
        Assert.That((Off(CubePaletteSpot.Undo), Off(CubePaletteSpot.Redo)), Is.EqualTo((true, false)));
        r.Click(CubePaletteSpot.Redo);
        r.Click(CubePaletteSpot.Undo);
        Assert.That(steps.Presses, Is.EqualTo(new[] { "undo", "undo", "redo" }));
        Assert.That(r.R.Sent, Is.Empty);
        Assert.That((r.C.ShownRow, r.C.Holder.Cubes.Count, Filter(r.C)), Is.EqualTo(shown));
    }

    /// <summary>The tip names the key where the player has one; the two stand clear of the checks beside them.</summary>
    [Test, GameData]
    public void TheWindowsUndoSaysItsKeyAndStandsClearOfTheChecks()
    {
        var steps = new FakeSteps { Undo = true, Redo = true };
        var r = new WindowRig(before: steps.Wire);
        Assert.That(r.W.View.StepTip(false), Does.EndWith(" (Ctrl+Z)"));
        Assert.That(r.W.View.StepTip(true), Is.Not.Empty.And.Not.Contain("("));
        var row = new[] { CubePaletteSpot.Usable, CubePaletteSpot.Undo, CubePaletteSpot.Redo, CubePaletteSpot.Owned }.Select(s => r.W.PlaceOf(new((int)s, 0)).Value).ToArray();
        for (int i = 1; i < row.Length; i++) Assert.That(row[i].X, Is.GreaterThanOrEqualTo(row[i - 1].X + row[i - 1].Width), $"{i}");
        Assert.That(row.Select(p => p.Y + p.Height / 2).Max() - row.Select(p => p.Y + p.Height / 2).Min(), Is.LessThanOrEqualTo(1), "one line");
    }

    /// <summary>Every click in the window leaves the list, and asks the server for, what the movie's callback does.</summary>
    [Test, GameData]
    public void InTheWindowTheSameChoicesAskForTheSameAsInTheMovie()
    {
        var movie = Open();
        movie.Craft.Owner = new FakeCraftOwner(isLocal: true);
        movie.C.Tick();
        var own = new WindowRig();
        var (m, w) = (movie.C, own.C);
        Assert.That((w.Types, w.MainCategories, w.SubCategories, w.Sorts), Is.EqualTo((m.Types, m.MainCategories, m.SubCategories, m.Sorts)));
        void Same(string after)
        {
            Assert.That(w.Holder.Cubes.Select(x => x.ItemId), Is.EqualTo(m.Holder.Cubes.Select(x => x.ItemId)), after);
            Assert.That(Filter(w), Is.EqualTo(Filter(m)), after);
        }
        Same("opened");
        void Do(string name, object[] args, Action click)
        {
            m.OnCallback(name, args);
            own.R.Craft.Current.RequestPending = false;
            click();
            m.Tick();        // the list is read again in the next frame
            w.Tick();
            Same(name);
        }
        int sort = m.Sorts.Count - 1, sub;
        Do("onSortCategoryChange", [(uint)m.Sorts[sort].Id], () => own.Choose(CubePaletteSpot.Order, sort));
        for (int i = 1; m.SubCategories.Count == 0; i++) { int main = i; Do("onMainCategoryChange", [m.MainCategories[main].Id], () => own.Choose(CubePaletteSpot.Main, main)); }
        sub = m.SubCategories.Count - 1;
        Do("onSubCategoryChange", [(uint)m.SubCategories[sub].Id], () => own.Choose(CubePaletteSpot.Sub, sub));
        Do("onUseableCube", [true], () => own.Click(CubePaletteSpot.Usable));
        Do("onUseableCube", [false], () => own.Click(CubePaletteSpot.Usable));
        Do("onOwnershipCube", [true], () => own.Click(CubePaletteSpot.Owned));
        Do("onOwnershipCube", [false], () => own.Click(CubePaletteSpot.Owned));
        Do("onCubeTypeChange", [(uint)m.Types[1].Id, (uint)m.Types[1].Box], () => own.Click(CubePaletteSpot.Type, 1));
        Do("onSearchCubeItem", ["a"], () => { own.W.View.Line.SetText("a"); own.Click(CubePaletteSpot.Magnifier); });
        Assert.That(w.Holder.Cubes, Is.Not.Empty);
    }

    [Test, GameData]
    public void InTheWindowAPieceIsAskedForOnceAndASecondQuickClickBuysIt()
    {
        var r = new WindowRig();
        r.Click(CubePaletteSpot.Piece, 3);
        Assert.That(r.C.ShownRow, Is.EqualTo(3));
        Assert.That(r.R.Sent, Has.Count.EqualTo(1), string.Join(", ", r.R.Sent.Select(Hex)));
        r.Answer();
        r.Click(CubePaletteSpot.Piece, 3);
        Assert.That(r.R.Sent, Is.Empty, "the chosen piece again asks for nothing");

        // the second of two quick clicks is what the movie calls a double click
        var twice = new List<object[]>();
        var report = r.W.View.Report;
        r.W.View.Report = (name, args) => { if (name == "onDoubleClickCube") twice.Add(args); return report(name, args); };
        r.Click(CubePaletteSpot.Piece, 5);
        r.Click(CubePaletteSpot.Piece, 5, quick: true);
        r.Click(CubePaletteSpot.Piece, 5, quick: true);
        Assert.That(twice, Has.Count.EqualTo(1), "three quick clicks are one double click");
        Assert.That(twice[0], Is.EqualTo(new object[] { 5u }));
        r.Click(CubePaletteSpot.Piece, 5);
        r.Click(CubePaletteSpot.Piece, 6, quick: true);
        Assert.That(twice, Has.Count.EqualTo(1), "two pieces are no double click");
        r.Click(CubePaletteSpot.Piece, 6, right: true);
        Assert.That(r.C.ShownRow, Is.EqualTo(6), "the right button shows it and chooses nothing");
    }

    [Test, GameData]
    public void InTheWindowOnlyTheRowsInSightHavePlaces()
    {
        var r = new WindowRig();
        int all = r.C.Holder.Cubes.Count;
        Assert.That(all, Is.GreaterThan(60));
        int Shown() => Enumerable.Range(0, r.W.Places.Count).Count(i => r.W.Places[i].Part == (int)CubePaletteSpot.Piece);
        Assert.That(Shown(), Is.LessThanOrEqualTo(3 * CubePaletteWindow.Columns));
        for (int i = 0; i < all / CubePaletteWindow.Columns; i++) { r.W.Wheel(700, 100, -1); r.Wait(.1); Assert.That(Shown(), Is.LessThanOrEqualTo(3 * CubePaletteWindow.Columns)); }
        Assert.That(r.W.Pieces.End * CubePaletteWindow.Columns, Is.GreaterThanOrEqualTo(all), "to the last row");
        r.Click(CubePaletteSpot.Piece, all - 1);
        Assert.That(r.C.ShownRow, Is.EqualTo(all - 1));
        // the wheel over the pieces costs no memory for those that do not show
        Assert.That(((INativeCubePalette)r.W.View).FirstRow, Is.EqualTo(r.W.Pieces.First * CubePaletteWindow.Columns));
    }

    [Test, GameData]
    public void TheListOfAChoiceStandsAboveTheWindowUnderTheMouse()
    {
        var r = new WindowRig();
        r.Click(CubePaletteSpot.Order);
        var box = r.W.DropBox;
        Assert.That(box.Y, Is.LessThan(0));
        Assert.That(box.Y + box.High, Is.EqualTo(CubePaletteWindow.BoxBottom));
        r.Point(CubePaletteSpot.Choice, 1);
        Assert.That(r.W.Hover, Is.EqualTo(new PlaceHit((int)CubePaletteSpot.Choice, 1)), "above the window's own edge");
        // chosen already: it closes and nothing is read again
        var before = r.C.Holder.Cubes.ToList();
        r.Click(CubePaletteSpot.Choice, r.W.ChosenOf(CubePaletteSpot.Order));
        Assert.That((r.W.Dropped, r.C.Holder.Cubes.SequenceEqual(before)), Is.EqualTo((CubePaletteSpot.None, true)));
        var (x, y) = r.Shown.Entity.LocalToGlobal(CubePaletteWindow.OrderX + 20, -20);
        r.R.P.MouseMove(x, y);
        Assert.That(r.W.Hover.Part, Is.EqualTo(0), "closed, the place over the window is the field's");
        r.Click(CubePaletteSpot.Main);
        r.Click(CubePaletteSpot.Order);
        Assert.That(r.W.Dropped, Is.EqualTo(CubePaletteSpot.None), "a press beside the open list closes it");
        r.Click(CubePaletteSpot.Order);
        Assert.That(r.W.Dropped, Is.EqualTo(CubePaletteSpot.Order));
        Assert.That(r.C.BackInside(), Is.True, "Esc closes the list first");
        Assert.That((r.W.Dropped, r.C.BackInside()), Is.EqualTo((CubePaletteSpot.None, false)));
    }

    [Test, GameData]
    public void AHelperSeesNothingOfWhatTheOwnerHas()
    {
        var owner = new WindowRig();
        var helper = new WindowRig(helps: true);
        Assert.That((owner.W.View.CanAskOwned, helper.W.View.CanAskOwned), Is.EqualTo((true, false)));
        Assert.That(helper.W.PlaceOf(new((int)CubePaletteSpot.Owned, 0))?.Off, Is.True);
        helper.Click(CubePaletteSpot.Owned);
        Assert.That(helper.C.Filter.OwnedOnly, Is.False);
        Assert.That(owner.C.Types.Select(t => t.Id).Except(helper.C.Types.Select(t => t.Id)), Is.Not.Empty, "the owner's own boxes");
        helper.Click(CubePaletteSpot.Piece, 2);
        Assert.That(helper.R.Sent, Has.Count.EqualTo(1), "he builds all the same");
    }

    [Test, GameData]
    public void TheSearchIsWrittenInTheWindowAndEnterStartsIt()
    {
        var r = new WindowRig();
        int all = r.C.Holder.Cubes.Count;
        r.Click(CubePaletteSpot.Search);
        Assert.That(r.W.View.Line.Focused, Is.True);
        r.W.View.Line.SetText("a");
        Assert.That(r.C.Holder.Cubes, Has.Count.EqualTo(all), "nothing is searched while it is written");
        Assert.That(r.C.EnterKey(), Is.True);
        Assert.That((r.W.View.Line.Focused, r.C.Filter.Text), Is.EqualTo((false, "a")));
        Assert.That(r.C.EnterKey(), Is.True, "and Enter takes the field again");
        Assert.That(r.W.View.Line.Focused, Is.True);
    }

    /// <summary>The window goes with the build mode, whatever is open in it, and a late press reaches nobody.</summary>
    [Test, GameData]
    public void LeavingTheHouseWithTheListOpenLeavesNothing([Values] bool menu)
    {
        var r = new WindowRig();
        if (menu) r.Click(CubePaletteSpot.Main); else r.Click(CubePaletteSpot.Search);
        r.C.Close();
        r.Wait();
        r.Shown.Release();
        Assert.That((r.C.IsClosed, r.C.Native, r.C.BackInside, r.C.TypePlace), Is.EqualTo((true, (INativeCubePalette)null, (Func<bool>)null, (Func<int, (double, double)?>)null)));
        r.R.Sent.Clear();
        r.W.View.PickPiece(4);
        r.W.View.PickType(1);
        Assert.That(r.R.Sent, Is.Empty);
    }

    /// <summary>"Original windows" or a changed screen puts another window in this one's place: it shows the same.</summary>
    [Test, GameData]
    public void TheNextWindowShowsWhatWasChosen()
    {
        var r = new WindowRig();
        r.Click(CubePaletteSpot.Type, 1);
        r.Click(CubePaletteSpot.Usable);
        r.W.View.Line.SetText("a");
        r.Click(CubePaletteSpot.Magnifier);
        var chosen = r.C.Chosen;
        var next = new WindowRig();
        next.C.Choose(chosen);
        next.Wait();
        r.Wait();
        Assert.That(Filter(next.C), Is.EqualTo(Filter(r.C)));
        Assert.That(next.C.Holder.Cubes.Select(c => c.ItemId), Is.EqualTo(r.C.Holder.Cubes.Select(c => c.ItemId)));
        Assert.That((next.W.View.Line.Text, next.W.View.UsableOnly, next.W.View.IsType(1)), Is.EqualTo(("a", true, true)));
    }

    [Test, GameData]
    public void TheWindowStandsWhereTheMovieDoes([Values(1920, 1280)] int wide)
    {
        int high = wide == 1920 ? 1080 : 720;
        var r = new WindowRig(before: static x => x.C.AdventureLevel = static () => true, stageW: wide, stageH: high);
        var e = r.Shown.Entity;
        if (wide == 1920) Assert.That((e.x, e.y, r.W.View.Fit), Is.EqualTo((634.0, 790.0, 1.0)));
        Assert.That(e.x + (int)(CubePaletteWindow.StandsWide * r.W.View.Fit), Is.EqualTo(wide + 5), "the original's lies five units past the screen's edge");
        Assert.That(e.y + CubePaletteWindow.H * r.W.View.Fit, Is.LessThanOrEqualTo(high));
        Assert.That(r.C.TypePlace(r.C.Types[0].Id), Is.EqualTo((e.x + CubePaletteWindow.TypeX * e.scaleX, e.y + CubePaletteWindow.TypeY * e.scaleY)));
    }

    [Test, GameData]
    public void WhatChangesInTheWindowIsDrawnAgainAndRestCostsNothing()
    {
        var r = new WindowRig();
        void Redraws(string when, Action what) { r.W.TakeMarks(); what(); Assert.That(r.W.Dirty, Is.True, when); }
        Redraws("another piece", () => r.C.SelectRow(3));
        Redraws("the space refuses it", () => r.C.OnMenusChanged());
        Redraws("a count", () => { r.C.OnItemCountChanged(); r.Wait(); });
        Redraws("the mouse on a piece", () => r.Point(CubePaletteSpot.Piece, 1));
        r.Wait(3);
        r.W.TakeMarks();
        r.Wait(1);
        Assert.That(r.W.Dirty, Is.False, "nothing changed");
        Assert.That(r.W.Counting, Is.False);
        void Frames() { for (int i = 0; i < 100; i++) { r.C.Tick(); r.W.Advance(1 / 60.0); } }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
        PadWalk.ReachesAll(PadWalk.On(r.Shown), (_, _) => { });
    }
}

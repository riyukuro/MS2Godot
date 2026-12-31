using System;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pointer the game draws itself (<see cref="CursorFace"/>) against the clip of the cursor movie: the same calls to both, and the
/// same type, picture, hint and lock after each.</summary>
[NonParallelizable]
[DataFixture]
public class PointerFaceTests
{
    sealed class Pair
    {
        public readonly MouseCursorController Movie = new(), Drawn = new();
        public readonly CursorFace Face = new();
        public readonly Player Player;

        public Pair()
        {
            var packs = TestData.Packs(DataSets.Dir());
            (_, Player) = TestData.Movies(packs).Open(Movie.Movie, r => r.Budget = 20_000_000);
            (Player.StageW, Player.StageH) = (1280, 720);
            new UiHost(Player, Movie, new UiModel(GameTables.Shared(packs, "en"))).Load();
            for (int i = 0; i < 5 && !Movie.Ready; i++) Player.Tick();
            Assert.That(Movie.Ready, "the cursor movie shows its clip");
            Drawn.Show(Face);
        }

        public void Both(Action<MouseCursorController> call) { call(Movie); call(Drawn); }
        public void Tick() { Player.Tick(); Face.Step(); }

        /// <summary>The picture the clip of the type stands at, as the act and its frame; the end of a release is the picture at rest.</summary>
        public string MoviePicture()
        {
            string name = CursorFace.Labels[Movie.GetCursorType()];
            if (name is "sell" || SystemCursorShapes.KeepsMovie(Movie.GetCursorType())) return "Rest 0";   // one picture, or a loop of its own
            var clip = Find(Player.Stage, "m_" + name);
            Assert.That(clip, Is.Not.Null, "the clip of the type " + name);
            if (Inner(clip) is not { } film) return "Rest 0";
            return Named(Movie.GetCursorType(), clip.currentFrame > 30 ? CursorFace.Acts.Up : CursorFace.Acts.Down, film.currentFrame - 1);
        }

        public string DrawnPicture() => Named(Face.Type, Face.Act, Face.Frame);

        static string Named(int type, CursorFace.Acts act, int frame) =>
            act == CursorFace.Acts.Rest || act == CursorFace.Acts.Up && type != CursorFace.Gamepad && frame == CursorFace.Frames(type, act) - 1 ? "Rest 0" : $"{act} {Math.Min(frame, CursorFace.Frames(type, act) - 1)}";   // the pad's press is the same picture three times

        static AsMovieClip Find(AsDisplayObject at, string name)
        {
            if (at is AsMovieClip clip && at.name == name) return clip;
            if (at is AsContainer c) for (int i = 0; i < c.numChildren; i++) if (Find(c.getChildAt(i), name) is { } found) return found;
            return null;
        }

        static AsMovieClip Inner(AsContainer of)
        {
            for (int i = 0; i < of.numChildren; i++) if (of.getChildAt(i) is AsMovieClip { totalFrames: > 1 } clip) return clip;
            return null;
        }

        public string MovieHint()
        {
            string text = "";
            void Walk(AsDisplayObject at)
            {
                if (at is AsTextField { name: "textField", visible: true } t) text = t.text;
                if (at is AsContainer c) for (int i = 0; i < c.numChildren; i++) Walk(c.getChildAt(i));
            }
            if (Movie.HintVisible) Walk(Player.Stage);
            return text;
        }
    }

    [Test, GameData]
    public void TheDrawnPointerIsInTheStateOfTheMovies()
    {
        var pair = new Pair();
        var random = new Random(49);
        var hints = new[] { "", "A", "Talk to the guard", "a\nb" };
        bool hinted = false;   // the movie has a word of its own in the hint until the first text; the drawn one shows none
        for (int step = 0; step < 6000; step++)
        {
            int before = pair.Movie.GetCursorType(), n = random.Next(-1, 14);
            string what;
            switch (random.Next(12))
            {
                case 0 or 1: what = $"change {n}"; pair.Both(c => c.ChangeType(n)); break;
                case 2: what = $"event {n}"; pair.Both(c => c.Call("fireCursorEvent", new object[] { (uint)Math.Max(n, 0) })); break;
                case 3 or 4: what = "down"; pair.Both(c => c.MouseDown()); break;
                case 5 or 6: what = "up"; pair.Both(c => c.MouseUp()); break;
                case 7: { string s = random.Next(2) == 0 ? "over" : "default"; what = s; pair.Both(c => c.Call("fireCursorMouseEvent", new object[] { s })); break; }
                case 8: { bool on = random.Next(3) == 0; what = on ? "lock" : "unlock"; pair.Both(c => { if (on) c.Lock(); else c.Unlock(); }); break; }
                case 9: { string s = hints[random.Next(hints.Length)]; what = $"text '{s}'"; pair.Both(c => c.SetText(s)); hinted |= SystemCursorShapes.KeepsMovie(before); break; }
                default: { int ticks = random.Next(1, 14); what = $"{ticks} frames"; for (int i = 0; i < ticks; i++) pair.Tick(); break; }
            }
            int type = pair.Movie.GetCursorType();
            if (type != before) hinted = false;
            string at = $"step {step}, {what}, type {before} -> {type}";
            Assert.That(pair.Drawn.GetCursorType(), Is.EqualTo(type), at);
            Assert.That(pair.DrawnPicture(), Is.EqualTo(pair.MoviePicture()), at);
            Assert.That(pair.Movie.Pressed, Is.EqualTo(pair.Drawn.Pressed), at + ": the pressed picture");
            if (hinted || !SystemCursorShapes.KeepsMovie(type)) Assert.That(pair.Face.Hint, Is.EqualTo(pair.MovieHint().Replace('\r', '\n')), at);
        }
    }

    [Test]
    public void ANewFaceTakesOverTypeHintAndLock()
    {
        var controller = new MouseCursorController();
        CursorFace first = new(), second = new();
        controller.Show(first);
        controller.ChangeType(9);
        controller.SetText("A hint");
        controller.Lock();
        controller.Show(second);
        Assert.Multiple(() =>
        {
            Assert.That(second.Type, Is.EqualTo(9));
            Assert.That(second.Hint, Is.EqualTo("A hint"));
            Assert.That(second.Locked);
        });
        controller.Unlock();
        controller.ChangeType(0);
        Assert.That(second.Type, Is.Zero);
        Assert.That(second.HintVisible, Is.False);
    }

    [Test]
    public void APointerAtRestAsksForNoPicture()
    {
        var face = new CursorFace();
        int changes = 0;
        face.Changed += () => changes++;
        face.ChangeType(0);
        face.Press("over");
        for (int i = 0; i < 50; i++) face.Step();
        Assert.That(changes, Is.Zero);
        face.Press("down");
        for (int i = 0; i < 50; i++) face.Step();
        Assert.That(changes, Is.EqualTo(3), "three pictures, then it stays");
    }
}

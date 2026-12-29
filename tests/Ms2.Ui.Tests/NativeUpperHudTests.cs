using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The bar at the top drawn by the engine beside the movie's: the same texts, buttons, badges and lights stand at the same places in
/// the same frames, the mouse finds the same things with the same tooltips, and the same presses are said
/// (<see cref="NativeUpperHud"/>).
/// </summary>
[DataFixture]
public class NativeUpperHudTests
{
    sealed class Rig
    {
        public readonly PartyBook Party = new();
        public readonly UpperHudController C;
        public readonly List<string> Said = [];
        public readonly UiModel Model = HudTests.Model();
        public UiHost H;
        public double Now = 100_000;
        public int Maids;
        /// <summary>The tooltip on the screen with its place.</summary>
        public string Tip = "";
        public RectD TipAt;

        public Rig(bool native, params int[] features)
        {
            Model.Features.UnionWith([Feature.SearchTooltip, Feature.InputMode, Feature.GamePad, Feature.Merat]);
            Model.Features.UnionWith(features);
            C = new() { TickMs = () => (uint)Now, Party = Party, Notices = new GameNotices(null), HotTimes = new SpecialAbilityHotTimes(_ => false) };
            C.ToggleTokenPocket += () => Said.Add("token");
            C.ToggleMaidStatus += () => Said.Add("maid");
            C.ToggleFishingBook += () => Said.Add("fishing");
            C.PcBangClick += () => Said.Add("pc bang");
            C.ToggleKeyboardGuide += () => Said.Add("guide");
            C.ToggleKeySettingSelect += () => Said.Add("mode");
            C.GamePadClick += on => Said.Add("pad " + on);
            C.ToggleDictionary += () => Said.Add("search");
            C.OpenLink += Said.Add;
            Load(native);
        }

        void Load(bool native)
        {
            if (native) H = new UiHost(NativeUpperHud.NewHost(C).Player, C, Model);
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                (p.StageW, p.StageH) = (1920, 1080);
                H = new UiHost(p, C, Model);
            }
            H.Player.Clock = () => Now;
            // the pictures' sizes in the players' files
            H.Player.ExportedImageSize = (_, name) => name == "icon_hottime.PNG" ? (26, 12) : name.StartsWith("Spark_F_") ? (128, 50) : null;
            Assert.That(H.Load(), Is.True);
            if (native) C.Native.PcBangCounts = Badged();
            Tip = "";
            var outer = H.Player.External;
            H.Player.External = (name, args) =>
            {
                if (name == "Tooltip")
                {
                    bool made = args[0] as string == "createTooltip";
                    Tip = made ? string.Join(" ", new[] { "text", "onDelay", "offsetX", "offsetY" }.Select(k => Rt.ToString(H.Get(args[2], k)))) : "";
                    double At(string k) => made ? Rt.ToNumber(H.Get(args[3], k)) : 0;
                    TipAt = new(At("x"), At("y"), At("width"), At("height"));
                }
                return outer?.Invoke(name, args);
            };
        }

        // the fixtures of the data sets run beside each other
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> badged = new();
        /// <summary>Whether these files' button of the PC bang has a badge, as the picture tells the bar that is drawn.</summary>
        static bool Badged()
        {
            if (!badged.TryGetValue(DataSets.Dir(), out bool has))
                badged[DataSets.Dir()] = has = ((AsContainer)new Rig(false).Child("m_pcBangButton")).Children.Any(c => c.name == "badge");
            return has;
        }

        public void Switch()
        {
            bool native = C.PartHost == null;
            H.Unload();
            C.PartHost?.Release();
            Load(native);
        }

        /// <summary>A frame of both; the movie sets its row anew only when it is told to.</summary>
        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            C.Native?.Step();
            H.Player.Tick();
        }

        public void Arrange() { if (C.Native == null) H.Invoke("arrangePos"); }

        public AsContainer Entity => (AsContainer)H.Entity;
        public AsDisplayObject Child(string name) => Entity.Children.FirstOrDefault(c => c.name == name);

        public static readonly (TopButton Kind, string Name)[] Names =
        [
            (TopButton.TokenPocket, "m_tokenPocketButton"), (TopButton.MaidStatus, "m_maidStatusButton"), (TopButton.FishingBook, "m_fishingBookButton"),
            (TopButton.PcBang, "m_pcBangButton"), (TopButton.PcBangCn1, "m_pcBangButtonCn1"), (TopButton.PcBangCn2, "m_pcBangButtonCn2"),
            (TopButton.KeyboardGuide, "m_keyboardGuideButton"), (TopButton.KeyboardMode, "m_keyboardMode"), (TopButton.MouseMode, "m_mouseMode"),
            (TopButton.GamePadOn, "m_gamePadOn"), (TopButton.GamePadOff, "m_gamePadOff"), (TopButton.Search, "m_searchButton"),
        ];

        static string Clean(string text) => text.TrimEnd('\r', '\n').Replace('\r', '\n');

        /// <summary>All that is seen, a line for each thing.</summary>
        public string Look()
        {
            var lines = new List<string>();
            if (C.Native is { } n)
            {
                lines.Add($"ground {n.GroundW:0.0}");
                lines.Add($"time {n.Time} {NativeUpperHud.TimeX}");
                lines.Add($"meso {n.Meso} {n.MesoX:0.0}");
                if (n.HasMerat) lines.Add($"merat {n.Merat} {n.MeratX:0.0}");
                foreach (var b in n.Buttons) if (b.Shown) lines.Add(Of(b.Kind, b.X, b.Y, b.State, n.BadgeOf(b) > 0 ? n.BadgeOf(b).ToString() : ""));
                if (n.HasVersion) lines.Add($"version {n.Version} {n.End:0.0}");
                if (n.NoticeRun.Length > 0) lines.Add($"notice {n.NoticeRun.Replace("&amp;", "&")} {n.NoticeX}");
                if (n.Searching) lines.Add($"searching {n.SearchFrame}");
                if (n.HotTime) lines.Add("hot time");
                Gain("merat", n.MeratGain, n.MeratX - NativeUpperHud.GainBefore);
                Gain("token", n.TokenGain, n[TopButton.TokenPocket].X - NativeUpperHud.GainBefore);
            }
            else
            {
                string Text(string name) => Clean(((AsTextField)H.FindNamed(name, Entity)).Text);
                lines.Add($"ground {Rt.ToNumber(H.Get(Child("m_bg"), "width")):0.0}");
                lines.Add($"time {Text("timeText")} {Child("m_time").x}");
                lines.Add($"meso {Text("mesoText")} {Child("m_meso").x:0.0}");
                if (Child("m_marat").visible) lines.Add($"merat {Text("maratText")} {Child("m_marat").x:0.0}");
                foreach (var (kind, name) in Names)
                    if (Child(name) is AsMovieClip { visible: true } b)
                        lines.Add(Of(kind, b.x, b.y, Math.Min(3, b.Frame / 10), b.Children.FirstOrDefault(c => c.name == "badge") is AsContainer { visible: true } badge
                            ? Clean(((AsTextField)badge.Children.First(c => c.name == "badgeCount")).Text) : ""));
                if (Child("m_version") is AsTextField { visible: true } v) lines.Add($"version {Clean(v.Text)} {v.x:0.0}");
                if (Child("m_eventText") is AsContainer { visible: true } e && e.Children.OfType<AsTextField>().First() is { } field)
                    lines.Add($"notice {Clean(field.Text)} {field.x}");
                if (Child("m_searchDungeon") is AsMovieClip { visible: true } s) lines.Add($"searching {s.Frame}");
                if (Child("m_effectHotTime").visible) lines.Add("hot time");
                Gain("merat", Child("m_effectMerat") is AsMovieClip { visible: true } g ? g.Frame : -1, Child("m_effectMerat").x);
                Gain("token", Child("m_effectTokenPocket") is AsMovieClip { visible: true } t ? t.Frame : -1, Child("m_effectTokenPocket").x);
            }
            return string.Join("\n", lines);
            static string Of(TopButton kind, double x, double y, int state, string badge) => $"{kind} {x:0.0} {y:0.0} {state} [{badge}]";
            // its last frame is empty, and the movie stands on it
            void Gain(string of, int frame, double x) { if (frame >= 0 && frame < NativeUpperHud.GainFrames - 1) lines.Add($"gain {of} {frame} {x:0.0}"); }
        }

        ulong seconds = 1_000_000;
        /// <summary>The next of the second's steps, with no time gone for the clips.</summary>
        public void Second() => C.Process(seconds += 1000);

        public void Search(bool on)
        {
            Party.Apply(new PartyDungeonMatchRegister(1, on, false, on ? 1 : 0), 1, false);
            C.UpdateSearchDungeon();
        }

        public void Notice(string text) { C.SetNotice(text); }

        static SpecialAbilityHotTimeEvent[] Rows(bool on) => on ? [new(3, false, "35", "0.5", "Double EXP")] : [];
        public void HotTime(bool on)
        {
            C.HotTimes.Apply(on ? new GameEventMessage(1, [], [], false) { HotTimes = Rows(true) } : new GameEventMessage(2, [], [3], false));
            Second();
        }

        public void PcBang(int grade, int receivable) { (C.PcBangGrade, C.PcBangReceivable) = (grade, receivable); C.RefreshPcBang(); Arrange(); }
    }

    static Rig[] Both(params int[] features) => [new(false, features), new(true, features)];

    /// <summary>The same words, and places that differ by no more than the movie's own rounding.</summary>
    static void Same(Rig[] both, string when)
    {
        string movie = both[0].Look(), ours = both[1].Look();
        if (movie == ours) return;
        var (m, o) = (movie.Split(' ', '\n'), ours.Split(' ', '\n'));
        bool same = m.Length == o.Length;
        for (int i = 0; same && i < m.Length; i++)
            same = m[i] == o[i] || m[i].Contains('.') && double.TryParse(m[i], out double a) && double.TryParse(o[i], out double b) && Math.Abs(a - b) < .11;
        if (!same) Assert.That(ours, Is.EqualTo(movie), when);
    }

    [Test, GameData]
    public void StandsLikeTheMovieAtTheStart()
    {
        var both = Both();
        Same(both, "loaded");
        TestContext.WriteLine(both[1].Look());
        Assert.That((both[1].Entity.x, both[1].Entity.y), Is.EqualTo((both[0].Entity.x, both[0].Entity.y)));
        Assert.That(both[1].Look(), Does.Contain("GamePadOff").And.Contain("Search").And.Contain("KeyboardMode"));
        Assert.That(both[1].C.Native[TopButton.KeyboardGuide].X, Is.GreaterThan(both[1].C.Native[TopButton.FishingBook].X));
    }

    /// <summary>All that can happen to it at random; every frame looks the same.</summary>
    [Test, GameData]
    public void SameAsTheMovieInEveryFrame()
    {
        var both = Both();
        var random = new Random(11);
        long[] amounts = [0, 7, 1_284_530, 99_999_999_999];
        for (int i = 0; i < 3000; i++)
        {
            if (random.Next(25) == 0)
            {
                int what = random.Next(10), pick = random.Next(4);
                foreach (var r in both)
                {
                    switch (what)
                    {
                        case 0: r.Model.Player.Mesos = amounts[pick]; r.Model.Notify(StatusEvent.Meso, 5); break;
                        case 1: r.Model.Player.Merats = amounts[pick]; r.Model.Notify(StatusEvent.Merat, pick - 1); break;
                        case 2: r.Model.Notify(StatusEvent.TokenMoney, pick); break;
                        case 3: r.PcBang(pick - 1, pick * 5); break;
                        case 4: r.C.SetMouseMode(pick > 1); r.Arrange(); break;
                        case 5: r.C.SetGamePadMode(pick > 1); r.Arrange(); break;
                        case 6: r.C.OnSkillSetMode(pick > 1); break;
                        case 7: r.Search(pick > 1); break;
                        case 8: r.HotTime(pick > 1); break;
                        case 9: r.Notice(pick == 0 ? "" : new string('w', pick * 9) + " news &amp; more       "); break;
                    }
                }
            }
            foreach (var r in both) { r.Frame(); if (i % 60 == 0) r.Second(); }
            Same(both, $"frame {i}");
        }
    }

    /// <summary>The mouse over all of it, a few units apart: the same things take it, look so, and say the same tooltip at the same place.</summary>
    [Test, GameData]
    public void TheMouseFindsTheSame([Values] bool hot)
    {
        var both = Both();
        foreach (var r in both)
        {
            r.PcBang(1, 2);
            r.Search(true);
            r.Notice("news       ");
            if (hot) r.HotTime(true);
            for (int i = 0; i < 5; i++) r.Frame();
        }
        Same(both, "before");
        var wrong = new List<string>();
        var tips = new HashSet<string>();
        double x0 = both[0].Entity.x, y0 = both[0].Entity.y;
        for (double y = -14.5; y < 108; y += 5)
            for (double x = -20.5; x < both[1].C.Native.GroundW + 20; x += 7)
            {
                var (seen, taken) = (new string[2], new bool[2]);
                for (int i = 0; i < 2; i++)
                {
                    both[i].H.Player.MouseMove(x0 + x, y0 + y);
                    both[i].Frame();
                    both[i].Frame();
                    taken[i] = both[i].H.Player.HitTestShapes(x0 + x, y0 + y);
                    seen[i] = $"{(taken[i] ? "taken" : "through")} '{both[i].Tip}' {string.Join(" ", both[i].Look().Split('\n').Where(l => l.Contains(" 1 [")))}";
                }
                // the movie lets go of the amount in the slit between its sign and its number
                if (y is > 7 and < 30 && x - both[1].C.Native.MeratX is > 22 and < 26) continue;
                var (m, o) = (both[0].TipAt, both[1].TipAt);
                bool at = Math.Abs(m.X - o.X) < .1 && Math.Abs(m.Y - o.Y) < .1 && Math.Abs(m.W - o.W) < .1 && Math.Abs(m.H - o.H) < .1;
                if (seen[0] != seen[1] || !at) wrong.Add($"{x} {y}: movie {seen[0]} {m}, ours {seen[1]} {o}".Replace("\n", " "));
                if (both[1].Tip.Length > 0) tips.Add(both[1].Tip);
            }
        foreach (var t in tips) TestContext.WriteLine(t);
        Assert.That(wrong, Is.Empty, $"{wrong.Count} places");
        Assert.That(tips, Has.Count.GreaterThanOrEqualTo(hot ? 9 : 8));
    }

    /// <summary>Every button, the notice, the ground: pressed, held and let go elsewhere, the same is said.</summary>
    [Test, GameData]
    public void TheSamePressesAreSaid()
    {
        var both = Both();
        foreach (var r in both)
        {
            r.PcBang(1, 0);
            r.C.Notices.Apply(new GameEventMessage(1, [], [], false) { EventContexts = [new StringBoardEvent(7, 0, "news"), new StringBoardLinkEvent(8, "https://example.invalid/news")] });
            r.C.ShowPendingNotice();
            r.Frame();
        }
        double x0 = both[0].Entity.x, y0 = both[0].Entity.y;
        var at = both[1].C.Native.Buttons.Where(b => b.Shown).Select(b => (b.X + 14, b.Y + 14)).Append((60, 45)).Append((both[1].C.Native.End + 40, 20)).Append((50, 20)).Append((both[1].C.Native.MeratX + 10, 20)).ToArray();
        var tips = new List<string>();
        for (int from = 0; from < at.Length; from++)
            foreach (int to in new[] { from, (from + 1) % at.Length, from })
            {
                var told = new List<string>[] { [], [] };
                for (int i = 0; i < 2; i++)
                {
                    var r = both[i];
                    foreach (var (step, down) in new[] { (from, true), (to, false) })
                    {
                        r.H.Player.MouseMove(x0 + at[step].Item1, y0 + at[step].Item2);
                        r.Frame();
                        told[i].Add(r.Tip);
                        r.H.Player.MouseButton(down);
                        r.Frame();
                        told[i].Add(r.Tip);
                    }
                }
                if (!told[0].SequenceEqual(told[1])) tips.Add($"{from} to {to}: movie {string.Join(" | ", told[0])}, ours {string.Join(" | ", told[1])}");
                Same(both, $"{from} to {to}");
                Assert.That(both[1].Said, Is.EqualTo(both[0].Said), $"{from} to {to}");
            }
        Assert.That(tips, Is.Empty, "the tooltips");
        TestContext.WriteLine(string.Join(", ", both[1].Said));
        Assert.That(both[1].Said.Distinct(), Is.SupersetOf(new[] { "token", "maid", "fishing", "pc bang", "guide", "mode", "pad True", "search", "https://example.invalid/news" }));
    }

    /// <summary>The Chinese client's two buttons stand where the Korean one does, or right behind it.</summary>
    [Test, GameData]
    public void TheOtherPcBangButtonsStandLikeTheMovies([Values(0, 1, 2, 3)] int shown)
    {
        var both = Both();
        both[1].C.Native.Says(TopButton.PcBang, (shown & 1) != 0);
        both[0].Child("m_pcBangButton").visible = (shown & 1) != 0;
        ((AsContainer)both[0].Child("m_pcBangButton")).Children.Where(c => c.name == "badge").ToList().ForEach(c => c.visible = false);
        both[1].C.Native.Says((shown & 2) != 0 ? TopButton.PcBangCn1 : TopButton.PcBangCn2, true);
        both[0].Child((shown & 2) != 0 ? "m_pcBangButtonCn1" : "m_pcBangButtonCn2").visible = true;
        both[0].Arrange();
        Same(both, "shown");
    }

    /// <summary>The line behind the row: hidden, the watermark, a build's commit, and the date the server says.</summary>
    [Test, GameData]
    public void TheVersionIsTheMovies([Values] bool watermark, [Values("", "abc1234")] string commit)
    {
        Rig[] both = watermark ? Both(Feature.VersionText) : Both();
        foreach (var r in both) { r.C.BuildCommit = commit; r.Switch(); r.Switch(); }
        Same(both, "loaded");
        foreach (var r in both) r.C.SetVersionText(1_700_000_000, 3);
        Same(both, "said");
        Assert.That(both[1].C.ToggleVersionText(), Is.EqualTo(both[0].C.ToggleVersionText()));
        // the movie's stands where it did until the row is set the next time
        both[0].Arrange();
        Same(both, "toggled");
        Assert.That(both[1].C.ToggleVersionText(), Is.EqualTo(both[0].C.ToggleVersionText()));
        Same(both, "and back");
    }

    [Test, GameData]
    public void WithoutMeratsTheRowIsTheMovies()
    {
        var both = Both();
        foreach (var r in both) { r.Model.Features.Remove(Feature.Merat); r.Switch(); r.Switch(); }
        Same(both, "loaded");
        Assert.That(both[1].Look(), Does.Not.Contain("merat"));
    }

    /// <summary>Switched to the other form it shows what it showed, but for a notice that ran, which begins anew.</summary>
    [Test, GameData]
    public void GoesOnInTheOtherForm([Values] bool native)
    {
        var r = new Rig(native);
        r.PcBang(1, 4);
        r.HotTime(true);
        r.C.SetGamePadMode(true);
        r.C.SetMouseMode(true);
        r.Search(true);
        r.Notice("news       ");
        string look = r.Look();
        r.Switch();
        Assert.That(r.Look(), Is.EqualTo(look));
    }

    /// <summary>What was said about the version and the skills' keys is there in the other form too, and after coming back.</summary>
    [Test, GameData]
    public void TheVersionAndTheSkillKeysGoOn([Values] bool native)
    {
        var r = new Rig(native, Feature.VersionText);
        r.C.SetVersionText(1_700_000_000, 3);
        r.C.ToggleVersionText();
        r.C.OnSkillSetMode(true);
        r.Arrange();
        r.Frame();
        string look = r.Look();
        for (int i = 0; i < 2; i++)
        {
            r.Switch();
            r.Arrange();
            r.Frame();
            Assert.That(r.Look(), Is.EqualTo(look));
        }
        r.C.ToggleVersionText();
        r.Arrange();
        r.Frame();
        look = r.Look();
        r.Switch();
        r.Frame();
        Assert.That(r.Look(), Is.EqualTo(look));
    }

    /// <summary>The maid's button counts the crafts that are done, and has no badge without one.</summary>
    [Test, GameData]
    public void TheMaidsBadgeIsTheMovies()
    {
        var both = Both();
        long now = 1000;
        var tables = both[0].Model.Tables;
        int recipe = tables.MaidRecipeGroup(tables.Items.Get(50800001).MaidId).First(m => tables.MaidRecipe(m.RecipeId) != null).RecipeId;
        var book = new MaidBook();
        book.Apply(new UserMaidPacket.List([Maid(1), Maid(2)]));
        book.Apply(new MaidCraftItemPacket.List([new(0, 1, recipe, 900, 60, 60), new(0, 2, recipe, 1000, 60, 60)]));
        foreach (var r in both) { r.C.Maids = () => book; r.C.ServerTime = () => now; }
        foreach (int ready in new[] { 1, 2, 0 })
        {
            if (ready == 2) now = 1060;
            if (ready == 0) book.Apply(new MaidCraftItemPacket.List([]));
            foreach (var r in both) r.Second();
            Assert.That(both[1].C.MaidReady, Is.EqualTo(ready));
            Assert.That(both[1].C.Native.BadgeOf(both[1].C.Native[TopButton.MaidStatus]), Is.EqualTo(ready));
            Same(both, $"{ready} ready");
        }

        static MaidRecord Maid(long uid) => new(0, 0, uid, 0, 0, 0, 50800001, 1, 1, 50, 2, 10, 90_000, [], MaidProfile.Empty);
    }

    /// <summary>Nothing happens for a frame in which nothing changes, and a frame of what moves costs nothing either.</summary>
    [Test, GameData]
    public void AFrameAllocatesNothing()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        void Frame() { r.Now += NoticeClock.FrameMs; n.Step(); r.C.Process((ulong)r.Now); }
        Frame();
        n.TakeMarks();
        for (int i = 0; i < 200; i++) Frame();
        Assert.That((n.TakeMarks(), n.Dirty), Is.EqualTo((UpperHudMarks.None, false)));
        Assert.That(Alloc.Least(Frame), Is.Zero);
        r.Search(true);
        r.Notice("news       ");
        r.Model.Notify(StatusEvent.Merat, 1);
        Assert.That(Alloc.Least(Frame), Is.Zero);
        n.TakeMarks();
        Frame();
        Assert.That(n.TakeMarks() & ~(UpperHudMarks.Frames | UpperHudMarks.NoticeAt), Is.EqualTo(UpperHudMarks.None), "the texts stay as they are drawn");
    }

    /// <summary>At rest the bar does not even ask for the time, and what begins to move after that begins with one frame.</summary>
    [Test, GameData]
    public void AtRestItAsksForNothing()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        int asked = 0;
        r.C.TickMs = () => { asked++; return (uint)r.Now; };
        void Step(double ms) { r.Now += ms; n.Step(); }
        for (int i = 0; i < 300; i++) Step(NoticeClock.FrameMs);
        Assert.That(asked, Is.Zero);
        n.Gained(false);
        Step(NoticeClock.FrameMs);
        Assert.That(n.MeratGain, Is.EqualTo(1));
        // another gain meanwhile holds nothing up
        r.Now += NoticeClock.FrameMs;
        n.Gained(true);
        n.Step();
        Assert.That((n.MeratGain, n.TokenGain), Is.EqualTo((2, 1)));
        while (n.MeratGain >= 0 || n.TokenGain >= 0) Step(NoticeClock.FrameMs);
        asked = 0;
        for (int i = 0; i < 300; i++) Step(NoticeClock.FrameMs);
        Assert.That(asked, Is.Zero, "after the gain");
        n.SetSearching(true);
        Step(NoticeClock.FrameMs);
        Assert.That(n.SearchFrame, Is.EqualTo(1));
    }

    /// <summary>A button that is off says nothing, whoever presses it: a pad reaches it without the mouse.</summary>
    [Test, GameData]
    public void AButtonThatIsOffIsNotPressed()
    {
        var r = new Rig(true);
        var mode = r.C.Native[TopButton.KeyboardMode];
        r.C.OnSkillSetMode(true);
        r.C.Native.Press(mode);
        Assert.That(r.Said, Is.Empty);
        r.C.OnSkillSetMode(false);
        r.C.Native.Press(mode);
        Assert.That(r.Said, Is.EqualTo(new[] { "mode" }));
    }

    /// <summary>The tooltip of the merats says the new amount when they change under the mouse.</summary>
    [Test, GameData]
    public void TheAmountsTooltipFollowsTheAmount()
    {
        var r = new Rig(true);
        r.Model.Player.MeratWallet[0] = r.Model.Player.Merats = 1234;
        r.Model.Notify(StatusEvent.Merat, 0);
        r.H.Player.MouseMove(r.Entity.x + r.C.Native.MeratX + 10, r.Entity.y + 20);
        r.Frame();
        Assert.That(r.Tip, Does.Contain("1,234"));
        r.Model.Player.MeratWallet[0] = r.Model.Player.Merats = 5678;
        r.Model.Notify(StatusEvent.Merat, 0);
        r.Frame();
        Assert.That(r.Tip, Does.Contain("5,678"));
    }

    /// <summary>For a finger the version's text takes part in what goes below the amounts, and a button's tooltip stands by its larger place.</summary>
    [Test, GameData]
    public void AVersionBesideTheButtonsCountsForAFinger()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        (n.Finger, n.Widest) = (true, 5000);
        n.SetVersion(false, "");
        double row = n.End;
        n.Widest = row + 5;
        Assert.That(n.RowsH, Is.EqualTo(NativeUpperHud.FingerButton), "the buttons alone fit");
        n.SetVersion(true, "a long version of the client");
        Assert.That(n.RowsH, Is.EqualTo(2 * NativeUpperHud.FingerButton), "with the version they do not");
        Assert.That(n.VersionX, Is.LessThan(row));
        var maid = n[TopButton.MaidStatus];
        r.H.Player.MouseMove(r.Entity.x + maid.X + 30, r.Entity.y + maid.Y + 30);
        r.Frame();
        Assert.That(r.TipAt.W, Is.EqualTo(n.PlaceOf(maid).W));
    }

    /// <summary>Where not even the buttons have room side by side they take two rows, all in reach and inside the ground.</summary>
    [Test, GameData]
    public void OnASmallPhoneTheButtonsTakeTwoRows()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        (n.Finger, n.Widest) = (true, 5 * NativeUpperHud.FingerButton + 20);
        var row = n.Buttons.Where(b => b.Shown).ToArray();
        Assert.That(row.Length, Is.GreaterThan(5));
        Assert.That(row.Max(b => b.X) + NativeUpperHud.FingerButton, Is.LessThanOrEqualTo(n.Widest));
        Assert.That(row.Select(b => b.Y).Distinct(), Is.EqualTo(new[] { NativeUpperHud.FingerButton, 2 * NativeUpperHud.FingerButton }));
        Assert.That(n.RowsH, Is.EqualTo(3 * NativeUpperHud.FingerButton));
        Assert.That(n.End, Is.EqualTo(5 * NativeUpperHud.FingerButton));
        foreach (var b in row) Assert.That(n.At(b.X + 30, b.Y + 30), Is.SameAs(b));
        // a version with no room behind the amounts goes behind the last button
        n.SetVersion(true, "0123456789");
        n.Widest = Math.Max(5 * NativeUpperHud.FingerButton, n.MeratX + 40);
        Assert.That((n.VersionX, n.VersionY), Is.EqualTo((row[^1].X + NativeUpperHud.FingerButton, row[^1].Y)));
        Assert.That(n.GroundW, Is.LessThanOrEqualTo(n.Widest));
    }

    /// <summary>On a phone the notice's line ends where the room of the row does, with the mouse as on the picture; on a PC it is the movie's.</summary>
    [Test, GameData]
    public void TheNoticesLineEndsWithTheRoomOnAPhone()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        r.C.SetNotice("A notice");
        n.Widest = 440;
        Assert.That(n.NoticePlace.W, Is.EqualTo(NativeUpperHud.NoticeW));
        n.Finger = true;
        Assert.That(n.NoticePlace.W, Is.EqualTo(440));
        n.Widest = 900;
        Assert.That(n.NoticePlace.W, Is.EqualTo(NativeUpperHud.NoticeW));
    }

    /// <summary>Larger letters move the rest of the row along, and the notice is long enough for its line again.</summary>
    [Test, GameData]
    public void LargerLettersGetTheirRoom()
    {
        var r = new Rig(true);
        r.Notice("news       ");
        var n = r.C.Native;
        double meso = n.MesoX, first = n[TopButton.TokenPocket].X;
        int run = n.NoticeRun.Length;
        r.C.Letters(24, 24, 24, 24, 24);
        Assert.That(n.MesoX, Is.GreaterThan(meso + 10));
        Assert.That(n[TopButton.TokenPocket].X, Is.GreaterThan(first + 40));
        Assert.That(n.NoticeRun.Length, Is.LessThan(run));
    }

    /// <summary>For a finger the buttons are its size without a gap, and go below the amounts when the row would get too long.</summary>
    [Test, GameData]
    public void AFingerGetsLargerButtons()
    {
        var r = new Rig(true);
        r.PcBang(1, 0);
        var n = r.C.Native;
        n.Finger = true;
        n.Widest = 2000;
        var row = n.Buttons.Where(b => b.Shown).Select(b => n.PlaceOf(b)).ToArray();
        Assert.That(row.Select(p => p.Y).Distinct(), Is.EqualTo(new[] { 0.0 }));
        Assert.That(row.Zip(row.Skip(1), (a, b) => b.X - a.X), Is.All.EqualTo(NativeUpperHud.FingerButton).Within(1e-6));
        Assert.That(n.Room.H, Is.EqualTo(NativeUpperHud.FingerButton));
        n.Widest = 700;
        row = n.Buttons.Where(b => b.Shown).Select(b => n.PlaceOf(b)).ToArray();
        Assert.That(row.Select(p => p.Y).Distinct(), Is.EqualTo(new[] { NativeUpperHud.FingerButton }));
        Assert.That(row[0].X, Is.Zero);
        Assert.That(n.Room.H, Is.EqualTo(2 * NativeUpperHud.FingerButton));
        foreach (var b in n.Buttons.Where(b => b.Shown)) Assert.That(n.At(b.X + 60, b.Y + 60), Is.SameAs(b));
        // the version keeps to the amounts' row, and the ground is under both
        r.C.SetVersionText(1_700_000_000, 3);
        if (!n.HasVersion) r.C.ToggleVersionText();
        n.Letters(16, 16, 16, 16, 16);
        Assert.That(n.VersionX, Is.GreaterThan(n.MeratX));
        Assert.That(n.GroundW, Is.GreaterThan(n.VersionX + 40).And.GreaterThanOrEqualTo(row[^1].X + NativeUpperHud.FingerButton));
        r.Notice("news       ");
        Assert.That(n.Room.H, Is.GreaterThan(2 * NativeUpperHud.FingerButton + 20));
        n.Finger = false;
        Assert.That(n[TopButton.TokenPocket].Y, Is.EqualTo(2));
    }

    static RectD Stage(UiHost h, string name)
    {
        var d = (AsDisplayObject)h.FindNamed(name);
        double x = 0, y = 0;
        for (var a = d; a != null; a = a.parent as AsDisplayObject) { x += a.x; y += a.y; }
        return new RectD(x, y, d.width, d.height);
    }

    static bool Meet(RectD a, RectD b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>The frame rate line stands in the bar's row behind its last button, clear of the row, the announcement line, the search
    /// sign and a target's bar, also with a longer purse and with the version's text; the movie's own place is over the announcement.</summary>
    [Test, GameData]
    public void TheFrameRateStandsBesideTheBarNotOverItsAnnouncement([Values] bool native)
    {
        var rig = new Rig(native);
        var line = new PerformanceDialogController();
        var h = HudTests.Load(line, HudTests.Model());
        RectD notice = new(0, NativeUpperHud.NoticeY, NativeUpperHud.NoticeW, NativeUpperHud.NoticeH);
        RectD search = new(NativeUpperHud.SearchX, NativeUpperHud.SearchY, NativeUpperHud.SearchW, NativeUpperHud.SearchH);
        RectD target = new(545, 41, 744, 100);   // the widest target bar on the narrowest stage (1836)
        line.Update(144.04f, 9999, 1000);        // the widest line
        Assert.That(Meet(Stage(h, "m_text"), notice), Is.True, "the movie's place");
        foreach (bool version in new[] { false, true })
        {
            if (rig.C.VersionShown != version) rig.C.ToggleVersionText();
            foreach (long mesos in new[] { 0L, 16183, 9_999_999_999 })
            {
                rig.Model.Player.Mesos = mesos;
                rig.Model.Notify(StatusEvent.Meso, 5);
                rig.Arrange();
                line.StandBeside(rig.C.FreeX);
                var at = Stage(h, "m_text");
                TestContext.WriteLine($"{mesos}, version {version}: free from {rig.C.FreeX:0.#}, line {at.X:0.#},{at.Y:0.#} {at.W:0.#}x{at.H:0.#}");
                Assert.That(at.X, Is.GreaterThan(rig.C.FreeX).And.InRange(300, 1000));
                foreach (var other in new[] { notice, search, target }) Assert.That(Meet(at, other), Is.False, $"{at} over {other}");
                var last = native ? new RectD(rig.C.Native[TopButton.Search].X, 0, NativeUpperHud.Button, NativeUpperHud.GroundH) : Stage(rig.H, "m_searchButton");
                Assert.That(at.X, Is.GreaterThanOrEqualTo(last.X + last.W), "behind the last button");
                if (version && !native) { var v = Stage(rig.H, "m_version"); Assert.That(at.X, Is.GreaterThan(v.X + Rt.ToNumber(rig.H.Get(rig.H.FindNamed("m_version"), "textWidth")))); }
            }
        }
        line.StandBeside(double.NaN);
        Assert.That(Stage(h, "m_text").Y, Is.EqualTo(30), "without a bar the movie's place");
        if (!native) return;
        line.StandBeside(rig.C.FreeX);
        Assert.That(Alloc.LeastOfParts(5, _ => { for (int i = 0; i < 10; i++) line.StandBeside(rig.C.FreeX); }), Is.Zero);
        rig.C.Native.Finger = true;
        Assert.That(rig.C.FreeX, Is.NaN, "a phone's bar stands elsewhere");
    }
}

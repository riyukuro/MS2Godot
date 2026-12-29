using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The engine's Esc menu, with a mouse, a pad and on a phone, beside the movie's and over the same controller.</summary>
[DataFixture]
public class SystemMenuWindowTests
{
    enum Form { Movie, Window, Phone }

    sealed class Bench
    {
        static readonly PerDataSet<(PackSet Packs, MovieSource Movies, GameTables Tables)> data = new();
        public readonly SystemMenuController C;
        public readonly List<string> Asked = new();
        public readonly List<MessageBoxData> Boxes = new();
        public UiHost Host;
        public NativeWindowHost Stage;
        public SystemMenuWindow Pc => ((SystemMenuWindowHost)Stage).Window;
        public PhoneSystemMenuWindow Ph => ((PhoneSystemMenuHost)Stage).Window;
        public SystemMenuState State => (SystemMenuState)C.Native;
        public uint Now = 5000;
        public bool Refuses;
        double clock;

        public Bench(Form form, bool leave = false, int channels = 14, int current = 2, PhoneScreen? screen = null, string group = "", string leaveText = "Leave Dungeon", bool redCircle = false, ICharacterFolder folder = null)
        {
            if (data.Value.Packs == null)
            {
                var packs = TestData.Packs(DataSets.Dir());
                data.Value = (packs, TestData.Movies(packs), GameTables.Shared(packs, "en"));
            }
            C = new SystemMenuController
            {
                MapType = leave ? 5 : 0, LeaveText = leaveText, ChannelWord = "Ch.", CurrentChannel = current, ChannelGroupName = group, RedCircle = redCircle,
                Channels = [.. Enumerable.Range(1, channels).Select(i => new ChannelRow(i))],
                ChangeChannel = id => { Asked.Add("channel " + id); return !Refuses; },
                Now = () => Now, ShowBox = Boxes.Add, FieldId = () => 61000001,
            };
            C.SelectCharacter += () => Asked.Add("characters");
            C.GameExit += () => Asked.Add("exit");
            C.OpenGameOption += page => Asked.Add("options " + page);
            C.Unloaded += () => Asked.Add("closed");
            Player p;
            if (form == Form.Movie) (_, p) = data.Value.Movies.Open(C.Movie, r => r.Budget = 20_000_000);
            else
            {
                Stage = form == Form.Window ? new SystemMenuWindowHost(C)
                    : new PhoneSystemMenuHost(C, new PhoneSystemMenuWindow(new PhoneKit(new PhoneMetrics(screen ?? PhonePartsTests.Phone, PhoneSystemMenuWindow.LayoutWidth), new PhonePartsTests.Letters())) { Clock = () => clock });
                p = Stage.Player;
                State.Now = () => Now;
            }
            (p.StageW, p.StageH) = (1280, 720);
            if (form != Form.Movie) p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, new UiModel(data.Value.Tables)) { ClientStageW = 1280, ClientStageH = 720, Folder = folder };
            Assert.That(Host.Load(), Is.True);
            Wait();
            if (form == Form.Phone) Ph.Settle();
        }

        /// <summary>Long enough for the window to come in or to go.</summary>
        public void Wait() { for (int i = 0; i < 40; i++) { Host.Player.Tick(); Stage?.Advance(0.05); } }
        public void Later(uint ms) { Now += ms; clock += ms / 1000.0; }

        public string[] Take() { var s = Asked.ToArray(); Asked.Clear(); return s; }
        static (double X, double Y) Middle((double X, double Y, double Width, double Height) b) => (b.X + b.Width / 2, b.Y + b.Height / 2);
        public void ClickAt((double X, double Y) at) { Pc.MouseDown(at.X, at.Y); Pc.MouseUp(at.X, at.Y, false); }
        public (double X, double Y) Place(SystemMenuEntry e) => Middle(Pc.EntryBox(Pc.Entries.ToList().IndexOf(e)));
        public (double X, double Y) RowPlace(int row) => (Pc.List.X + 40, Pc.List.Y + 1 + (row - Pc.Scroll.First + 0.5) * SystemMenuWindow.RowHeight);
        public void Click(SystemMenuEntry e) => ClickAt(Place(e));
        public void ClickBox() => ClickAt(Middle(Pc.ChannelBox));
        public void OpenList() { if (!Pc.BoxOpen) Click(SystemMenuEntry.Channel); if (!Pc.ListOpen) ClickBox(); }

        public PhonePart Part(PhoneArea area, string name)
        {
            Ph.Settle();
            var p = area.Find(name);
            Assert.That(p, Is.Not.Null, name);
            return p;
        }
        public void Tap(PhoneArea area, string name)
        {
            var p = Part(area, name);
            var b = p.Box;
            if (!area.Parts.Contains(p)) { area.List.Show(p); b = b.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset); }
            Ph.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            Ph.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
            clock += 0.05;
            Ph.Settle();
        }
        public void Tap(SystemMenuEntry e) => Tap(Ph.Lines, e.ToString());
    }

    static readonly (SystemMenuEntry Entry, string Child)[] Children =
    {
        (SystemMenuEntry.Leave, "m_exitRoom"), (SystemMenuEntry.Channel, "m_selectChannel"), (SystemMenuEntry.Graphic, "m_graphic"), (SystemMenuEntry.Option, "m_systemOption"),
        (SystemMenuEntry.Character, "m_selectCharacter"), (SystemMenuEntry.Exit, "m_exitGame"), (SystemMenuEntry.Resume, "m_returnToGame"),
    };

    [Test, GameData]
    public void TheLinesStandWhereTheMoviesStand([Values] bool leave)
    {
        Bench movie = new(Form.Movie, leave), own = new(Form.Window, leave);
        Assert.That(own.Pc.Entries, Has.Count.EqualTo(leave ? 7 : 6));
        var from = (AsDisplayObject)movie.Host.Entity;
        var at = (AsDisplayObject)own.Host.Entity;
        // the movie counts its hidden way out too and leaves the shorter menu half a line high; ours has what shows in the middle
        Assert.That((at.Matrix.Tx, at.Matrix.Ty), Is.EqualTo((from.Matrix.Tx, from.Matrix.Ty + (leave ? 0 : SystemMenuWindow.Pitch / 2))).Within(0.5), "the window's place");
        for (int i = 0; i < own.Pc.Entries.Count; i++)
        {
            var child = (AsDisplayObject)movie.Host.Child(Children.First(c => c.Entry == own.Pc.Entries[i]).Child);
            var box = own.Pc.EntryBox(i);
            Assert.That((box.X, box.Y), Is.EqualTo((child.Matrix.Tx, child.Matrix.Ty)), own.Pc.Entries[i].ToString());
        }
    }

    /// <summary>What shows of the menu is in the middle of the stage, with the way out and without, and the open list of channels moves nothing.</summary>
    [Test, GameData]
    public void TheMenuIsInTheMiddle([Values] bool leave)
    {
        Bench own = new(Form.Window, leave);
        Check();
        own.OpenList();
        own.Wait();
        Assert.That(own.Pc.ListOpen);
        Check();

        void Check()
        {
            var e = (AsDisplayObject)own.Host.Entity;
            Assert.That(own.Pc.Height, Is.EqualTo(leave ? 372 : 330));
            Assert.That((e.x + SystemMenuWindow.Width / 2, e.y + own.Pc.Height / 2), Is.EqualTo((640d, 360d)));
        }
    }

    sealed class MemoryFolder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
    }

    /// <summary>The menu has no title bar, so nothing stored places it: not the middle of a 1024x768 window that a player's folder has
    /// from when the menu counted as a window with one, and not another dialog's file. What it stores itself has no share of the stage.</summary>
    [Test, GameData]
    public void NothingStoredPlacesTheMenu([Values("Dialog", "SystemMenuDialog")] string type)
    {
        var folder = new MemoryFolder();
        folder.Files[type + ".xml"] = $"<{type}><transform editAlign=\"0\" x=\"775\" y=\"501\" rateX=\"0.403646\" rateY=\"0.463889\"/></{type}>";
        Bench own = new(Form.Window, folder: folder);
        var e = (AsDisplayObject)own.Host.Entity;
        Assert.That((e.x + SystemMenuWindow.Width / 2, e.y + own.Pc.Height / 2), Is.EqualTo((640d, 360d)));
        own.C.SaveTransform();
        Assert.That(folder.Files["SystemMenuDialog.xml"], Does.Contain("transform").And.Not.Contain("rateX"));
    }

    [Test, GameData]
    public void EveryLineAsksWhatTheMoviesAsks()
    {
        foreach (var (entry, child) in Children)
        {
            if (entry is SystemMenuEntry.Channel) continue;
            Bench movie = new(Form.Movie, true), own = new(Form.Window, true), phone = new(Form.Phone, true);
            var b = ((AsDisplayObject)movie.Host.Child(child)).GetBounds(null);
            movie.Host.Player.Click(b.X + b.W / 2, b.Y + b.H / 2);
            own.Click(entry);
            phone.Tap(entry);
            foreach (var m in new[] { movie, own, phone }) m.Wait();
            Assert.That((own.Take(), own.Boxes.Count), Is.EqualTo((movie.Asked.ToArray(), movie.Boxes.Count)), entry + ": " + string.Join(" ", movie.Host.Calls));
            Assert.That((phone.Take(), phone.Boxes.Count), Is.EqualTo((movie.Asked.ToArray(), movie.Boxes.Count)), entry + " on a phone");
            Assert.That(movie.Asked.Count + movie.Boxes.Count, Is.InRange(1, 2), entry.ToString());
        }
    }

    [Test, GameData]
    public void AChannelIsAskedForOnce()
    {
        var b = new Bench(Form.Window);
        b.Click(SystemMenuEntry.Channel);
        Assert.That((b.Pc.BoxOpen, b.Pc.ListOpen, b.Pc.ChannelText), Is.EqualTo((true, false, "Ch. 2")));
        b.ClickBox();
        Assert.That(b.Pc.ListOpen);
        var row = b.RowPlace(4);
        b.ClickAt(row);
        Assert.That((b.Take(), b.Pc.ListOpen, b.Pc.BoxOpen, b.Pc.ChannelText), Is.EqualTo((new[] { "channel 5" }, false, true, "Ch. 5")));
        // the second half of a double click falls on the line under the list
        b.ClickAt(row);
        Assert.That((b.Take().Length, b.Boxes.Count), Is.EqualTo((0, 0)));
        b.Later(SystemMenuState.PickGraceMs);
        b.OpenList();
        b.ClickAt(b.RowPlace(4));
        Assert.That(b.Take(), Is.Empty, "it is the channel asked for");
    }

    [Test, GameData]
    public void ThePlayersOwnChannelIsNotAskedFor([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window);
        if (phone) b.Tap(b.Ph.Channels, "channel 2");
        else { b.OpenList(); b.ClickAt(b.RowPlace(1)); }
        Assert.That(b.Take(), Is.Empty);
        // the rest of a double tap on a channel is no press on a line
        if (phone) b.Tap(SystemMenuEntry.Option); else b.Click(SystemMenuEntry.Option);
        Assert.That(b.Take(), Is.Empty);
        b.Later(1000);
        if (phone) b.Tap(SystemMenuEntry.Option); else b.Click(SystemMenuEntry.Option);
        Assert.That(b.Take(), Has.Length.GreaterThan(0));
    }

    [Test, GameData]
    public void APressLetGoOnAnotherLineAsksForNothing()
    {
        var b = new Bench(Form.Window);
        var (from, to) = (b.Place(SystemMenuEntry.Option), b.Place(SystemMenuEntry.Exit));
        b.Pc.MouseDown(from.X, from.Y);
        b.Pc.MouseUp(to.X, to.Y, false);
        b.Wait();
        Assert.That((b.Take().Length, b.Boxes.Count), Is.EqualTo((0, 0)));
    }

    [Test, GameData]
    public void WithoutChannelsThereIsNoListToOpen()
    {
        var b = new Bench(Form.Window, channels: 0);
        b.Click(SystemMenuEntry.Channel);
        b.ClickBox();
        Assert.That((b.Pc.BoxOpen, b.Pc.ListOpen), Is.EqualTo((true, false)));
    }

    [Test, GameData]
    public void ARefusedChannelGoesBackToThePlayers([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window) { Refuses = true };
        if (phone) b.Tap(b.Ph.Channels, "channel 5");
        else { b.OpenList(); b.ClickAt(b.RowPlace(4)); }
        Assert.That((b.Take(), b.State.Chosen, b.State.ChannelText), Is.EqualTo((new[] { "channel 5" }, 1, "Ch. 2")));
    }

    /// <summary>Another channel picked while the first change is on its way would be a second change from the channel left: it waits for
    /// the answer, a refusal or none at all.</summary>
    [Test, GameData]
    public void OneChangeOfChannelAtATime([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window);
        void Pick(int id) { if (phone) b.Tap(b.Ph.Channels, "channel " + id); else { b.OpenList(); b.ClickAt(b.RowPlace(id - 1)); } }
        Pick(5);
        b.Later(SystemMenuState.PickGraceMs);
        Pick(6);
        Assert.That(b.Take(), Is.EqualTo(new[] { "channel 5" }));
        Assert.That(b.State.ChannelText, Is.EqualTo("Ch. 5"));
        b.C.SelectCurrentChannel();     // refused
        b.Later(SystemMenuState.PickGraceMs);
        Pick(6);
        Assert.That(b.Take(), Is.EqualTo(new[] { "channel 6" }));
        b.Later(SystemMenuState.ChannelWaitMs);
        Pick(7);
        Assert.That(b.Take(), Is.EqualTo(new[] { "channel 7" }), "no answer came");
    }

    /// <summary>Streamer mode takes the channel's number and the field's name away in the open menu, and the rows still ask for their channel.</summary>
    [Test, GameData]
    public void StreamerModeHidesTheChannels([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window, group: "Tria");
        bool on = false;
        b.Host.Model.StreamerMode = () => on;
        void Shows(string box, string row)
        {
            Assert.That(b.State.ChannelText, Is.EqualTo(box));
            Assert.That(b.State.Channels.Select(c => c.Loaded).Distinct().First(), Is.EqualTo(row));
            if (phone) Assert.That(b.Part(b.Ph.Channels, "channel 1").Label, Is.EqualTo(row));
        }
        Shows("Tria Ch. 2", "Ch. 1");
        on = true;
        b.C.OnStreamerModeChanged();
        const string hidden = Ms2.Formats.Options.StreamerMode.HiddenChannelLabel;
        Shows(hidden, hidden);
        Assert.That(b.State.Channels.All(c => c.Loaded == hidden && c.Label == hidden));
        if (phone) b.Tap(b.Ph.Channels, "channel 5"); else { b.OpenList(); b.ClickAt(b.RowPlace(4)); }
        Assert.That(b.Take(), Is.EqualTo(new[] { "channel 5" }));
        on = false;
        b.C.OnStreamerModeChanged();
        Shows("Tria Ch. 2", "Ch. 1");
    }

    [Test, GameData]
    public void ThePhonesListShowsThePlayersChannel()
    {
        var b = new Bench(Form.Phone, channels: 60, current: 57);
        var list = b.Ph.Channels.List;
        void InSight(string name)
        {
            var box = b.Part(b.Ph.Channels, name).Box;
            Assert.That((box.Y >= list.Scroll.Offset, box.Bottom <= list.Scroll.Offset + list.View.H), Is.EqualTo((true, true)), name);
        }
        InSight("channel 57");
        Assert.That(list.Bar.W > 0 && !list.Bar.Meets(list.View) && b.Ph.Channels.Box.Has(list.Bar), "a bar shows that there are more");
        Assert.That(new Bench(Form.Phone).Ph.Channels.List.Bar.W, Is.Zero, "all in sight");
        list.Scroll.Jump(0);
        b.C.Notify();       // how full the channels are, told again
        b.Ph.Settle();
        Assert.That(list.Scroll.Offset, Is.Zero, "the finger's place stays");
        b.C.CurrentChannel = 58;
        b.C.Notify();
        InSight("channel 58");
    }

    [Test, GameData]
    public void TheCharactersAreAskedForOnce([Values] bool phone)
    {
        var b = new Bench(phone ? Form.Phone : Form.Window);
        for (int i = 0; i < 3; i++) if (phone) b.Tap(SystemMenuEntry.Character); else b.Click(SystemMenuEntry.Character);
        Assert.That(b.Take(), Is.EqualTo(new[] { "characters" }));
        b.Later(SystemMenuController.CharacterGraceMs);
        if (phone) b.Tap(SystemMenuEntry.Character); else b.Click(SystemMenuEntry.Character);
        Assert.That(b.Take(), Is.EqualTo(new[] { "characters" }), "a refused one can be asked for again");
    }

    [Test, GameData]
    public void EscClosesTheInnermostFirst()
    {
        var b = new Bench(Form.Window);
        b.OpenList();
        Assert.That((b.C.StepBack(), b.Pc.ListOpen, b.Pc.BoxOpen), Is.EqualTo((true, false, true)));
        Assert.That((b.C.StepBack(), b.Pc.BoxOpen), Is.EqualTo((true, false)));
        Assert.That(b.C.StepBack(), Is.False, "the menu itself is next");
        Assert.That(b.Take(), Is.Empty);
    }

    [Test, GameData]
    public void APressBesideTheListOnlyClosesIt()
    {
        var b = new Bench(Form.Window, channels: 3);
        b.OpenList();
        b.Click(SystemMenuEntry.Resume);
        b.Wait();
        Assert.That((b.Pc.ListOpen, b.Pc.BoxOpen, b.Take().Length), Is.EqualTo((false, true, 0)));
        b.Click(SystemMenuEntry.Resume);
        b.Wait();
        Assert.That(b.Take(), Is.EqualTo(new[] { "closed" }));
    }

    [Test, GameData]
    public void TheListShowsThePlayersChannelAndScrolls()
    {
        var b = new Bench(Form.Window, channels: 40, current: 33);
        b.OpenList();
        Assert.That((b.Pc.HasBar, b.Pc.RowsShown), Is.EqualTo((true, SystemMenuWindow.MostRows)));
        Assert.That(32, Is.InRange(b.Pc.Scroll.First, b.Pc.Scroll.First + b.Pc.RowsShown - 1));
        var (x, y) = b.RowPlace(b.Pc.Scroll.First);
        Assert.That(b.Pc.Wheel(x, y, -100) && b.Pc.Wheel(x, y, 100));
        Assert.That(b.Pc.Scroll.First, Is.Zero);
        // as in the movie's list the thumb is half its track, however long the list
        Assert.That(b.Pc.Scroll.ThumbHeight, Is.EqualTo(b.Pc.Scroll.Track / 2).And.GreaterThan(0));
        // the channels changed under the mouse: the row pressed is not the row let go
        b.Pc.MouseDown(x, y);
        b.C.Channels = [.. Enumerable.Range(21, 12).Select(i => new ChannelRow(i))];
        b.C.Notify();
        b.Pc.MouseUp(x, y, false);
        Assert.That((b.Take().Length, b.Pc.ListOpen), Is.EqualTo((0, true)));
        (x, y) = b.RowPlace(b.Pc.Scroll.First + 1);
        b.Pc.MouseDown(x, y);
        b.C.Channels = [.. Enumerable.Range(31, 12).Select(i => new ChannelRow(i))];      // as many, but others
        b.C.Notify();
        b.Pc.MouseUp(x, y, false);
        Assert.That((b.Take().Length, b.Pc.ListOpen), Is.EqualTo((0, true)));
        b.C.Channels = [];
        b.C.Notify();
        Assert.That((b.Pc.ListOpen, b.Pc.ChannelText), Is.EqualTo((false, "")));
    }

    static PressGestures.Side Side(Bench b)
    {
        double now = 60000;
        var p = b.Host.Player;
        p.Clock = () => now;
        void Wait(int ticks) { for (int i = 0; i < ticks; i++) { now += 1000.0 / 60; p.Tick(); } }
        Wait(60);
        return new(p, (AsDisplayObject)b.Host.Entity, () => Wait(2), b.Host, Wait);
    }

    [Test, GameData]
    public void AFingerFindsInTheMenuWhatItFindsInTheMovies()
    {
        Bench movie = new(Form.Movie, true), own = new(Form.Window, true);
        var places = PressGestures.Places(own.Pc.HitTest, 0, 0, SystemMenuWindow.Width, own.Pc.Height)
            .Where(p => p.Hit.Part == SystemMenuSpot.Entry).Select(p => ($"{own.Pc.Entries[p.Hit.Index]}", p.X, p.Y)).ToList();
        FingerLooks.Compare(Side(movie), movie.C.Movie, Side(own), own.Stage, places, Own);
    }

    // a finger beside a line that leaves the field or the game does not press it
    static bool Own(string what, WindowLook movie, WindowLook native) => what.Split(' ')[0] is "Leave" or "Character" or "Exit" && movie with { Hit = FingerHit.Risky } == native;

    [Test, GameData]
    public void ThePadGoesThroughTheMenuAndAsksOnce()
    {
        var b = new Bench(Form.Window, true);
        var f = PadWalk.On(b.Stage);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(b.Take(), Is.Empty);
        f.StandOn((int)SystemMenuSpot.Entry, 1);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        Assert.That((b.Pc.ListOpen, (SystemMenuSpot)f.At.Kind, f.At.Index), Is.EqualTo((true, SystemMenuSpot.Row, 1)), "the player's channel");
        PadWalk.Rest(f);
        f.StandOn((int)SystemMenuSpot.Row, 3);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        f.Act(PadAct.Confirm);
        Assert.That((b.Take(), b.Pc.BoxOpen), Is.EqualTo((new[] { "channel 4" }, false)));
        b.Later(SystemMenuState.PickGraceMs);
        PadWalk.Rest(f);
        f.StandOn((int)SystemMenuSpot.Entry, 1);
        f.Act(PadAct.Confirm);
        PadWalk.Rest(f);
        f.Act(PadAct.Cancel);
        Assert.That((b.Pc.BoxOpen, b.Take().Length), Is.EqualTo((false, 0)), "back closes the choice first");
    }

    [Test, GameData]
    public void ThePhonesChannelIsOneTap()
    {
        var b = new Bench(Form.Phone, group: "Field");
        Assert.That(b.Part(b.Ph.Channels, "channel 2").Chosen);
        b.Tap(b.Ph.Channels, "channel 5");
        b.Tap(b.Ph.Channels, "channel 5");
        b.Tap(b.Ph.Channels, "channel 6");
        Assert.That(b.Take(), Is.EqualTo(new[] { "channel 5" }));
        Assert.That((b.Part(b.Ph.Channels, "channel 5").Chosen, b.Part(b.Ph.Channels, "channel 2").Chosen), Is.EqualTo((true, false)));
        b.Ph.Back();
        b.Wait();
        Assert.That(b.Take(), Is.EqualTo(new[] { "closed" }));
    }

    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 440), new(1280, 720, 267) };

    [Test, GameData]
    public void ThePhonesButtonsAreWideEnoughAndKeepApart([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 14, 60)] int channels, [Values] bool leave)
    {
        var b = new Bench(Form.Phone, leave, channels, 1, screen, "A field with a long name", "Leave the dungeon with a very long name for its button", true);
        double seven = 7 / 25.4 * screen.Dpi;
        foreach (var area in new[] { b.Ph.Lines, b.Ph.Channels })
        {
            var boxes = area.Parts.Where(p => p.Tap != null).Select(p => p.Box).ToList();
            var rows = area.List?.Parts.Where(p => p.Tap != null).ToList() ?? new();
            foreach (var box in boxes) Assert.That(b.Ph.Inside.Has(box), $"{box} in {b.Ph.Inside}");
            foreach (var row in rows) Assert.That(row.Box.X >= 0 && row.Box.Right <= area.List.View.W, $"{row.Name} {row.Box}");
            boxes.AddRange(rows.Select(r => r.Box.Moved(area.List.View.X, area.List.View.Y)));
            Assert.That(boxes, Is.Not.Empty);
            Assert.That(boxes.Min(x => Math.Min(x.W, x.H)), Is.GreaterThanOrEqualTo(Math.Floor(seven)));
            for (int i = 0; i < boxes.Count; i++) for (int j = 0; j < i; j++) Assert.That(boxes[i].Meets(boxes[j]), Is.False);
        }
        Assert.That(b.Part(b.Ph.Lines, "Option").Dot);
        Assert.That(b.Ph.Lines.Find("Leave") != null, Is.EqualTo(leave));
    }
}

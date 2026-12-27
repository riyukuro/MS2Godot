using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The system mail notify popup (uisystemmailnotifydialog, UISystemMailNotifyDialog 0x4edc), its UserConditionEvent packet and
/// Table/userConditionEvent.xml (CUserConditionEventData). The data tests need MS2_DATA / MS2_GMS2_DATA.
/// </summary>
[DataFixture]
public class SystemMailNotifyTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        return tables;
    }

    static UiHost Load(UiController c, UiModel m)
    {
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, m);
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return h;
    }

    const string Xml = """
        <ms2>
          <event id="1" gameEventID="900">
            <condition type="level" value="10" />
            <notify useNotify="1" preview="2" descKey="s_desc" descArg="attachment">
              <attachment job="0" itemID="20000001" itemRank="3" itemCount="5" />
              <attachment job="10" itemID="20000002" itemCount="1" />
              <attachment job="20" itemID="20000003" />
            </notify>
            <mail useMail="1" context="7" meso="1000" merat="20">
              <attachment itemID="20000004" itemCount="2" />
            </mail>
          </event>
          <event id="2" gameEventID="0" />
          <event id="3"><condition type="no_such_condition" /></event>
          <event id="2" gameEventID="901" />
        </ms2>
        """;

    static int FirstItem(GameTables tb) => new[] { 20300327, 11400001, 15000001 }.First(id => tb.Items.Get(id) != null);

    // ---- CUserConditionEventData --------------------------------------------------------------------------------------

    [Test]
    public void TheTableReadsRowsNotifyMailAndAttachments()
    {
        var t = UserConditionEventTable.Read(XDocument.Parse(Xml));
        Assert.That(t.Rows.Keys, Is.EquivalentTo(new[] { 1, 2 }), "an unknown condition type skips the row");
        var r = t.Get(1);
        Assert.That(r.GameEventId, Is.EqualTo(900));
        Assert.That((r.Notify.UseNotify, r.Notify.Preview, r.Notify.DescKey, r.Notify.DescArg), Is.EqualTo((1, 2, "s_desc", "attachment")));
        Assert.That(r.Notify.Attachments.Select(a => (a.Job, a.ItemId, a.Rank, a.Count)),
            Is.EqualTo(new[] { (0, 20000001u, 3, 5u), (10, 20000002u, 1, 1u), (20, 20000003u, 1, 0u) }), "rank 1 and count 0 until read");
        Assert.That((r.Mail.UseMail, r.Mail.Context, r.Mail.Meso, r.Mail.Merat), Is.EqualTo((1, 7, 1000L, 20L)));
        Assert.That(r.Mail.Attachments.Single().ItemId, Is.EqualTo(20000004u));
        Assert.That(t.Get(2).GameEventId, Is.EqualTo(901), "SetAt: a later row with the same id wins");
        Assert.That(t.Get(0), Is.Null);
        Assert.That(t.Get(3), Is.Null);
        // ShowMail: job 0 or the player's job group
        Assert.That(r.RewardsForJob(10).Select(a => a.ItemId), Is.EqualTo(new[] { 20000001u, 20000002u }));
        Assert.That(UserConditionEventTable.Read(XDocument.Parse("<root />")).Rows, Is.Empty);
        Assert.That(UserConditionEventTable.Read(null).Rows, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheDataSetsTableHoldsEveryEventOfTheFile()
    {
        var t = Tables().UserConditionEvents;
        var path = TablePath.Resolve(packs, "userConditionEvent.xml");
        if (path == null)
        {
            Assert.That(t.Rows, Is.Empty, DataSets.Name + ": no file, no rows");
            return;
        }
        var doc = Ms2.Formats.World.GameStrings.Parse(packs.Read("Xml", path));
        var ids = doc.Root!.Elements("event").Select(e => (int?)e.Attribute("id") ?? 0).Distinct().ToList();
        Assert.That(t.Rows.Keys, Is.EquivalentTo(ids), DataSets.Name + " " + path);
        foreach (var r in t.Rows.Values)
            foreach (var a in r.Notify.Attachments.Concat(r.Mail.Attachments))
                Assert.That(a.ItemId, Is.Not.EqualTo(0u), $"{DataSets.Name} event {r.Id}: an attachment without an item");
    }

    // ---- CGameRule user condition texts -------------------------------------------------------------------------------

    static GameEventMessage Events(byte kind, params UserConditionGameEvent[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { UserConditionEvents = e };

    [Test]
    public void TheTextsFollowAddRemoveAndUpdate()
    {
        var t = new UserConditionTexts();
        t.Apply(Events(0, new UserConditionGameEvent(1, 900, "a"), new UserConditionGameEvent(2, 0, "zero")));
        Assert.That(t.Get(900), Is.EqualTo("a"));
        Assert.That(t.Get(0), Is.Empty, "value 0 sets nothing");
        t.Apply(Events(1, new UserConditionGameEvent(1, 900, "again")));
        Assert.That(t.Get(900), Is.EqualTo("a"), "Add skips an id held");
        t.Apply(Events(3, new UserConditionGameEvent(1, 901, "b")));
        Assert.That(t.Get(900), Is.Empty, "Update stops the held event first");
        Assert.That(t.Get(901), Is.EqualTo("b"));
        t.Apply(new GameEventMessage(2, Array.Empty<ShutdownInteractObjectEvent>(), new[] { 1 }, false));
        Assert.That(t.Get(901), Is.Empty);
        t.Apply(Events(0, new UserConditionGameEvent(5, 7, "c")));
        t.Clear();
        Assert.That(t.Get(7), Is.Empty);
    }

    // ---- the packet flow ----------------------------------------------------------------------------------------------

    [Test]
    public void TypeZeroKeepsTheLoginMailAndTheOwnPcOpensIt()
    {
        int opens = 0, sub = SystemMailNotifyDialogController.GameSubScene;
        var c = new SystemMailNotifyDialogController
        {
            Table = UserConditionEventTable.Read(XDocument.Parse(Xml)), Open = () => opens++, SubScene = () => sub,
        };
        c.OnOwnPcCreated();
        Assert.That(opens, Is.EqualTo(0), "no pending mail");
        c.OnPacket(new UserConditionEventPacket(0, 1));
        Assert.That((c.Shown, c.Pending, c.HasPendingMail), Is.EqualTo((1, 1, true)));
        sub = 0;
        c.OnOwnPcCreated();
        Assert.That(opens, Is.EqualTo(0), "only in the game sub scene");
        sub = SystemMailNotifyDialogController.GameSubScene;
        c.OnOwnPcCreated();
        Assert.That(opens, Is.EqualTo(1));
    }

    [Test]
    public void TypeOneTakesAMailWithARowAndItsPreviewAsPending()
    {
        var c = new SystemMailNotifyDialogController { Table = UserConditionEventTable.Read(XDocument.Parse(Xml)) };
        c.OnPacket(new UserConditionEventPacket(1, 77));
        Assert.That((c.Shown, c.Pending), Is.EqualTo((0, 0)), "no row: nothing taken");
        Assert.That(c.Noticed, Is.True, "the noticed flag is id != 0 either way");
        c.OnPacket(new UserConditionEventPacket(1, 1));
        Assert.That((c.Shown, c.Pending), Is.EqualTo((1, 2)), "the notify preview becomes the pending mail");
        c.OnPacket(new UserConditionEventPacket(1, 0));
        Assert.That(c.Noticed, Is.False);
        c.OnPacket(new UserConditionEventPacket(2, 5));
        Assert.That((c.Shown, c.Pending), Is.EqualTo((1, 2)), "other types change nothing");
    }

    [Test]
    [GameData]
    public void TheOpenedPopupShowsTheMailsFirstRewardAndClosesBackToThePending()
    {
        var tb = Tables();
        var row = tb.UserConditionEvents.Rows.Values.FirstOrDefault(r => r.RewardsForJob(0).Any(a => Ms2.Ui.Items.Item.Create(tb.Items, (int)a.ItemId, 1) != null));
        var table = row != null ? tb.UserConditionEvents : UserConditionEventTable.Read(XDocument.Parse(
            $"<ms2><event id=\"1\" gameEventID=\"900\"><notify preview=\"0\" descArg=\"x\"><attachment itemID=\"{FirstItem(tb)}\" /></notify></event></ms2>"));
        row ??= table.Get(1);
        ulong now = 1000;
        var sounds = new List<string>();
        var m = new UiModel(tb);
        var c = new SystemMailNotifyDialogController
        {
            Table = table, JobGroup = () => 0, NowMs = () => now, PlaySound = sounds.Add,
            UserConditionText = v => v == row.GameEventId ? "https://example.invalid/" + v : "",
        };
        c.OnPacket(new UserConditionEventPacket(0, row.Id));
        var h = Load(c, m);
        Assert.That(c.First, Is.False, "the first load shows the mail");
        Assert.That(sounds, Does.Contain(SystemMailNotifyDialogController.PopUpSound));
        Assert.That(c.Url, Is.EqualTo("https://example.invalid/" + row.GameEventId));
        uint item = row.RewardsForJob(0)[0].ItemId;
        Assert.That(c.SlotKey, Is.EqualTo("SystemMailNotifyDialog_" + item));
        Assert.That(m.ItemSlots.ContainsKey(c.SlotKey), Is.True);
        Assert.That(c.HideAt, Is.EqualTo(now + SystemMailNotifyDialogController.HideMs));
        // the hide timer closes the popup: the shown mail back to the pending one (0 after a type 0 with a preview 0 row: closed)
        c.Update();                                   // the first frame starts the 500 ms update tick
        now += SystemMailNotifyDialogController.HideMs - 400;
        c.Update();
        Assert.That(c.HideAt, Is.Not.EqualTo(0UL), "not yet at the hide time");
        now += 600;
        c.Update();
        Assert.That(c.HideAt, Is.EqualTo(0UL));
        Assert.That(sounds, Does.Contain(SystemMailNotifyDialogController.PopDownSound));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    // ---- the note that is seen, in the movie and drawn by the engine ----------------------------------------------------

    sealed class Note
    {
        public ulong Now = 1000;
        public int Comings;
        public readonly List<string> Told = new();
        public readonly SystemMailNotifyDialogController C;
        public readonly MailNoteHost Native;
        public readonly UiHost H;

        public Note(bool native, bool onTime = false, MailNoteRoom? room = null, double width = 1920, double height = 1080)
        {
            var tb = Tables();
            var table = UserConditionEventTable.Read(XDocument.Parse(
                $"<ms2><event id=\"1\" gameEventID=\"900\"><notify preview=\"1\" descArg=\"x\"><attachment itemID=\"{FirstItem(tb)}\" /></notify></event></ms2>"));
            var m = new UiModel(tb) { OpenExternalWeb = u => Told.Add("web " + u) };
            C = new() { Table = table, JobGroup = () => 0, NowMs = () => Now, PlaySound = Told.Add, UserConditionText = _ => "https://example.invalid/", ChatCommand = Told.Add };
            if (onTime) { C.SetOnTime(true); C.SetHideTimer(60_000); }
            C.Coming = () => Comings++;
            C.OnPacket(new UserConditionEventPacket(0, 1));
            var p = native ? (Native = new MailNoteHost(C, room)).Player : src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries).Item2;
            (p.StageW, p.StageH) = (width, height);
            H = new UiHost(p, C, m);
            Assert.That(H.Load(), Is.True);
        }

        public void Frames(int n) { for (int i = 0; i < n; i++) { H.Player.Tick(); Native?.Advance(1 / 60.0); } }

        /// <summary>How much of the note is seen: the movie's own clip, or the frame of it the engine shows.</summary>
        public double Seen(string clip) => Native != null ? -1 : (H.FindNamed("content", H.Child(clip) as AsDisplayObject) as AsDisplayObject)?.alpha ?? -1;
        public int Frame(string clip) => Native != null ? (int)Native.Window.View.Frame : (int)Rt.ToNumber(H.Get(H.Child(clip), "currentFrame")) - 1;

        public void Click(string button) => H.Invoke(H.FindNamed(button), "dispatchEvent", H.RT.Construct(H.RT.GetClass("flash.events.Event"), new object[] { "click" }));

        public void Press(MailNoteSpot spot)
        {
            Assert.That(Native.Window.PlaceOf(new((int)spot)), Is.Not.Null, spot.ToString());
            var b = Native.Window.PlaceOf(new((int)spot)).Value;
            Native.Window.MouseDown(b.X + b.Width / 2, b.Y + b.Height / 2);
            Native.Window.MouseUp(b.X + b.Width / 2, b.Y + b.Height / 2, false);
        }
    }

    /// <summary>The controller plays the clip's two states (vfunc_13, asmovieclip.cpp:111): a jump to the label alone leaves the note
    /// at its first frame, which nobody can see.</summary>
    [Test, GameData]
    public void TheMoviesNoteComesInAndGoesAgain([Values] bool onTime)
    {
        string clip = onTime ? "m_onTimeEvent" : "m_event";
        var n = new Note(false, onTime);
        n.Frames(25);
        Assert.That(n.Seen(clip), Is.EqualTo(1).Within(0.01));
        if (onTime) return;
        n.C.CloseClick();
        n.Frames(25);
        Assert.That(n.Seen(clip), Is.EqualTo(0).Within(0.01));
        n.C.ShowClick();
        n.Frames(25);
        Assert.That(n.Seen(clip), Is.EqualTo(1).Within(0.01), "its button brings it back");
    }

    /// <summary>The note's parts lie in a clip below it, where GetChild (uisystemmailnotifydialog.cpp:195) searches for them.</summary>
    [Test, GameData]
    public void TheMoviesNoteHasItsItemAndItsButtons()
    {
        var n = new Note(false);
        n.Frames(25);
        Assert.That(n.H.Get(n.H.FindNamed("m_slot"), "binding"), Is.EqualTo(n.C.SlotKey));
        n.Click("m_detail");
        Assert.That(n.Told, Does.Contain("web https://example.invalid/"));
        n.Click("m_close");
        n.Frames(25);
        Assert.That(n.Seen("m_event"), Is.EqualTo(0).Within(0.01));
        var e = new Note(false, onTime: true);
        e.Frames(25);
        int told = e.Told.Count;
        e.Click("m_onTimeEventButton");
        Assert.That(e.Told, Has.Count.GreaterThan(told));
    }

    [Test, GameData]
    public void TheDrawnNoteIsWhereAndWhenTheMoviesIs([Values("1920x1080", "1922x1082", "1280x720", "2560x1440", "3840x2160")] string size)
    {
        var at = size.Split('x').Select(double.Parse).ToArray();
        var movie = new Note(false, width: at[0], height: at[1]);
        var own = new Note(true, width: at[0], height: at[1]);
        var (a, b) = ((AsDisplayObject)movie.H.Entity, (AsDisplayObject)own.H.Entity);
        Assert.That((b.x, b.y), Is.EqualTo((Math.Floor((double)a.x + 0.5), Math.Floor((double)a.y + 0.5))), "the movie's place, on whole units");
        for (int i = 0; i < 24; i += 3)
        {
            Assert.That(own.Frame("m_event"), Is.EqualTo(movie.Frame("m_event")).Within(1), "coming, frame " + i);
            movie.Frames(3); own.Frames(3);
        }
        Assert.That(own.Native.Window.View.Moves, Is.False);
        movie.C.CloseClick(); own.C.CloseClick();
        for (int i = 0; i < 24; i += 3)
        {
            Assert.That(own.Frame("m_event"), Is.EqualTo(movie.Frame("m_event")).Within(1), "going, frame " + i);
            movie.Frames(3); own.Frames(3);
        }
        Assert.That(own.Native.Window.View.Shows, Is.False);
        Assert.That(own.Told, Is.EqualTo(movie.Told));
    }

    [Test, GameData]
    public void TheDrawnNotesButtonsDoWhatTheMoviesDo()
    {
        var n = new Note(true);
        n.Frames(30);
        var view = n.Native.Window.View;
        Assert.That((view.Title.Length > 0, view.Item != null, n.C.EventOpen), Is.EqualTo((true, true, true)));
        Assert.That(n.Comings, Is.EqualTo(1), "its pictures are begun with the mail's packet");
        n.Told.Clear();
        n.Press(MailNoteSpot.Detail);
        n.Press(MailNoteSpot.Leave);
        n.Frames(30);
        Assert.That(n.Told, Is.EqualTo(new[] { "web https://example.invalid/", SystemMailNotifyDialogController.PopDownSound }));
        Assert.That(n.Native.Window.PlaceOf(new((int)MailNoteSpot.Leave)), Is.Null, "gone, it takes no mouse");
        n.Press(MailNoteSpot.Show);
        n.Frames(30);
        Assert.That(n.C.EventOpen, Is.True);

        // the mouse over the note keeps it
        var g = n.Native.Window.PlaceOf(new((int)MailNoteSpot.Ground)).Value;
        n.Native.Window.MouseMove(g.X + 5, g.Y + 5);
        n.C.Update();
        n.Now += 4000;
        n.C.Update();
        Assert.That((n.C.EventOpen, n.C.HideAt), Is.EqualTo((true, n.Now + SystemMailNotifyDialogController.HideMs)));
        n.Native.Window.MouseMove(-500, -500);
        n.Now += 4000;
        n.C.Update();
        Assert.That(n.C.EventOpen, Is.False);
        n.Frames(30);
        Assert.That(n.Native.Running, Is.False, "at rest nothing runs");
    }

    [Test, GameData]
    public void TheDrawnNoteOfAnEventCountsAndAsks()
    {
        var n = new Note(true, onTime: true);
        n.C.Update();
        n.Now += 10_000;
        n.C.Update();
        Assert.That(n.Native.Window.View.Remain, Is.EqualTo(Ms2.Quest.ClientFormat.Format(Tables().Common("s_systemmail_notify_remain_text") ?? "", 50)));
        n.Press(MailNoteSpot.Join);
        Assert.That(n.Told, Does.Contain("/AddOntimeEvent"));
    }

    /// <summary>On a phone every button is as high as a finger needs, and the whole of it lies in its room under the upper edge.</summary>
    [Test, GameData]
    public void OnAPhoneTheNoteFits([Values("3120x1440", "2400x1080", "1280x720")] string size, [Values] bool onTime)
    {
        var at = size.Split('x').Select(int.Parse).ToArray();
        var m = new Ms2.Ui.Phone.PhoneMetrics(new Ms2.Ui.Phone.PhoneScreen(at[0], at[1], at[1] / (68 / 25.4)), 0);
        double scale = m.Button / MailNoteWindow.ButtonTall;
        var n = new Note(true, onTime, new MailNoteRoom(scale, at[0] / 2.0, m.Gap, m.Foot), at[0], at[1]);
        n.Frames(30);
        var win = n.Native.Window;
        for (int i = 0; i < win.Places.Count; i++)
        {
            var p = win.Places[i];
            Assert.That(p.X >= 0 && p.Y >= 0 && p.X + p.Width <= win.Width + 0.01 && p.Y + p.Height <= win.Height + 0.01, Is.True, ((MailNoteSpot)p.Part).ToString());
            if (p.Part is (int)MailNoteSpot.Ground or (int)MailNoteSpot.Item) continue;
            Assert.That(p.Height * scale, Is.GreaterThanOrEqualTo(m.Tap - 0.01), ((MailNoteSpot)p.Part).ToString());
        }
        var (x, y) = win.On(at[0], at[1]);
        Assert.That(x >= 0 && y >= 0 && x + win.Width * scale <= at[0] && y + win.Height * scale <= at[1] / 2.0 + 1, Is.True, $"{x},{y} {win.Width * scale}x{win.Height * scale}");
    }

    // ---- the on-time event (GameEventOntimeCli, client/ms2/gameeventcli.cpp:189-240) -----------------------------------

    static GameEventMessage Started(params OntimeEvent[] e) =>
        new(0, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { EventContexts = e.Cast<object>().ToList() };

    static GameEventMessage Ended(params int[] ids) => new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void AnOnTimeEventOpensItsNoticeOnceThereIsAHudAndItsEndClosesIt()
    {
        ulong now = 5000;
        bool open = false, taken = false;
        int opens = 0;
        var c = new SystemMailNotifyDialogController { NowMs = () => now, DialogOpen = () => open };
        var n = new OntimeNotice(c, () => taken, () => 1_000);
        n.Apply(Started(new OntimeEvent(51, 1_060)));
        Assert.That((opens, c.IsOnTime), Is.EqualTo((0, false)), "no HUD yet: it waits");
        c.Open = () => { opens++; open = true; };
        n.Flush();
        Assert.That((opens, c.IsOnTime, c.HideAt), Is.EqualTo((1, true, now + 60_000UL)), "open until the event's end");
        n.Flush();
        Assert.That(opens, Is.EqualTo(1), "shown once");
        n.Clear();
        open = false; taken = true;
        n.Apply(Started(new OntimeEvent(52, 1_060)));
        Assert.That(opens, Is.EqualTo(1), "the user value 400 is there: already taken");
        n.Apply(Ended(52));
        n.Flush();
        Assert.That(opens, Is.EqualTo(1));
    }

    [Test, GameData]
    public void TheOnTimeNoticeCountsDownAndItsButtonAsksForTheReward()
    {
        var m = new UiModel(Tables());
        ulong now = 5000;
        bool open = false;
        var said = new List<string>();
        var c = new SystemMailNotifyDialogController { NowMs = () => now, DialogOpen = () => open, Open = () => open = true, ChatCommand = said.Add };
        var n = new OntimeNotice(c, () => false, () => 1_000);
        n.Apply(Started(new OntimeEvent(51, 1_060)));
        var h = Load(c, m);
        string Remain() => AsText(h, "m_onTimeEvent", "content", "m_remainTime");
        c.Update();
        now += 10_000;
        c.Update();
        string fifty = Remain();
        Assert.That(fifty, Is.EqualTo(Ms2.Quest.ClientFormat.Format(m.Tables.Common("s_systemmail_notify_remain_text") ?? "", 50)));
        now += 1_000;
        c.Update();
        Assert.That(Remain(), Is.Not.EqualTo(fifty));
        c.OnTimeClick();
        Assert.That(said, Is.EqualTo(new[] { "/AddOntimeEvent" }));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    static string AsText(UiHost h, string clip, string content, string name)
    {
        var at = h.FindNamed(content, h.Child(clip) as AsDisplayObject);
        return Rt.ToString(h.Get(h.Child(name, at), "text"));
    }
}

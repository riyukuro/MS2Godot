using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The event field entry: the GameEventEventFieldPopup list (<see cref="EventFieldPopups"/>, gameeventcli.cpp:273-295) and
/// UIEnterEventFieldDialog (0x4f00, uientereventfielddialog.cpp) run by its movie (the movie tests need MS2_DATA).</summary>
[DataFixture]
public class EnterEventFieldTests
{
    static GameEventMessage Popups(byte kind, params (int Id, int Field)[] events) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false)
        { EventFieldPopupEvents = events.Select(e => new EventFieldPopupEvent(e.Id, e.Field)).ToArray() };

    static GameEventMessage Removed(params int[] ids) => new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    sealed class Log
    {
        public readonly List<string> Calls = new();
        public Log(EventFieldPopups p)
        {
            p.Started += f => Calls.Add("start " + f);
            p.Ended += () => Calls.Add("end");
        }
    }

    [Test]
    public void AddStartsEachNewEventOnceAndRemoveEndsAHeldOne()
    {
        // Add (@0x140ceb730, :211-220): a held id is not added again; Packet2 (@0x140ceb2a0): a held id's vfunc_6
        var p = new EventFieldPopups();
        var log = new Log(p);
        p.Apply(Popups(0, (150017, 63000060)));
        p.Apply(Popups(1, (150017, 63000060)));
        Assert.That(log.Calls, Is.EqualTo(new[] { "start 63000060" }));
        Assert.That(p.FieldId, Is.EqualTo(63000060), "CUIService's event field");
        p.Apply(Removed(99));
        Assert.That(log.Calls, Has.Count.EqualTo(1), "an id not held ends nothing");
        p.Apply(Removed(150017));
        Assert.That(log.Calls, Is.EqualTo(new[] { "start 63000060", "end" }));
        Assert.That(p.FieldId, Is.Zero);
    }

    [Test]
    public void UpdateEndsTheHeldEventThenStartsIt()
    {
        // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart; a new id only OnStart
        var p = new EventFieldPopups();
        var log = new Log(p);
        p.Apply(Popups(3, (1, 63000060)));
        p.Apply(Popups(3, (1, 63000061)));
        Assert.That(log.Calls, Is.EqualTo(new[] { "start 63000060", "end", "start 63000061" }));
        Assert.That(p.FieldId, Is.EqualTo(63000061));
    }

    [Test]
    public void ClearEndsTheHeldEventsAndNothingWithoutOne()
    {
        // GameEventManagerCli::Clear (@0x140ceac00, :98-107)
        var p = new EventFieldPopups();
        var log = new Log(p);
        p.Clear();
        Assert.That(log.Calls, Is.Empty);
        p.Apply(Popups(0, (1, 63000060)));
        p.Clear();
        Assert.That(log.Calls, Is.EqualTo(new[] { "start 63000060", "end" }));
        Assert.That(p.FieldId, Is.Zero);
        p.Apply(Popups(0, (1, 63000060)));
        Assert.That(log.Calls, Has.Count.EqualTo(3), "a cleared id starts again");
    }

    [Test]
    public void OnlySixMapTypesHideTheButton()
    {
        // CFieldData::FUN_1403752c0 (fielddata.cpp:783-787)
        var hidden = Enumerable.Range(0, 32).Where(t => !EnterEventFieldDialogController.ShowsInMapType(t));
        Assert.That(hidden, Is.EqualTo(new[] { 5, 7, 8, 9, 14, 17 }));
    }

    // ---- the movie ----------------------------------------------------------------------------------------------------------

    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    sealed class Rig
    {
        public EnterEventFieldDialogController C;
        public UiHost H;
        public Runtime RT;
        public uint Ms = 50_000;
        public (int Id, bool Tutorial, int MapType)? Field = (2000001, false, 0);
        public (bool Loaded, double? X)? Minimap;
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<Ms2.Net.Wire.IOutPacket> Sent = new();
        public int Opens;
        public bool Shown => C.EntityShown;
        public double X => Rt.ToNumber(H.Get(H.Entity, "x"));
        public double Y => Rt.ToNumber(H.Get(H.Entity, "y"));
        public double Width => Math.Ceiling(Rt.ToNumber(H.Get(H.Entity, "width")));
        public void Step(int ms) { Ms += (uint)ms; C.Update(); }
    }

    static Rig Load(int eventField = 63000060)
    {
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var g = new Rig();
        g.C = new EnterEventFieldDialogController
        {
            NowMs = () => g.Ms,
            CurrentField = () => g.Field,
            Minimap = () => g.Minimap,
            ShowBox = g.Boxes.Add,
            Send = g.Sent.Add,
            OpenRequested = () => g.Opens++,
        };
        g.C.SetFieldId(eventField);
        var (rt, p) = src.Open(g.C.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1920; p.StageH = 1080;
        g.RT = rt;
        g.H = new UiHost(p, g.C, new UiModel(tables));
        Assert.That(g.H.Load(), Is.True, g.C.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return g;
    }

    [Test]
    [GameData]
    public void TheButtonAsksWithTheFieldsNameAndYesSendsEnterEventField()
    {
        var g = Load();
        // the boss event field of the data (63000060) when it has a name, else Tria
        int field = !string.IsNullOrEmpty(tables.MapName(63000060)) ? 63000060 : 2000001;
        g.C.SetFieldId(field);
        Assert.That(g.C.OnCallback("onEnterEventField", Array.Empty<object>()), Is.True);
        Assert.That(g.Boxes, Has.Count.EqualTo(1));
        Assert.That(g.Boxes[0].Type, Is.EqualTo(1), "a yes / no box");
        string name = tables.MapName(field);
        Assert.That(name, Is.Not.Null.And.Not.Empty);
        Assert.That(g.Boxes[0].Msg, Does.Contain(name), "s_gameevent_enterfield_confirm with the field's name");
        Assert.That(tables.Common(EnterEventFieldDialogController.ConfirmTextId), Is.Not.Empty);
        Assert.That(g.Sent, Is.Empty, "nothing goes out before the answer");
        g.Boxes[0].Callback(1, g.Boxes[0]);
        Assert.That(g.Sent, Is.Empty, "no sends nothing");
        g.Boxes[0].Callback(0, g.Boxes[0]);
        Assert.That(g.Sent, Is.EqualTo(new[] { new EnterEventFieldRequest() }));
        Assert.That(g.C.OnCallback("other", Array.Empty<object>()), Is.False);
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheButtonShowsOutsideTheEventFieldAndHidesInIt()
    {
        var g = Load();
        Assert.That(g.Shown, Is.True, "another field");
        g.Field = (63000060, false, 0);
        g.Step(999);
        Assert.That(g.Shown, Is.True, "checked once a second");
        g.Step(1);
        Assert.That(g.Shown, Is.False, "the event's own field");
        g.Field = null;
        g.Step(1000);
        Assert.That(g.Shown, Is.False, "no field data: unchanged");
        g.Field = (2000001, true, 0);
        g.Step(1000);
        Assert.That(g.Shown, Is.False, "a tutorial field");
        g.Field = (2000001, false, 0);
        g.Step(1000);
        Assert.That(g.Shown, Is.True);
    }

    [Test]
    [GameData]
    public void EveryFieldOfAHidingMapTypeHidesTheButton()
    {
        // the sweep: every field of the data, its map type and tutorial type as UpdateVisible reads them
        var g = Load(eventField: -1);   // no field of the data
        int hiddenCount = 0, shownCount = 0;
        var badHidden = new List<int>();
        foreach (var e in FieldData.Document(packs).Root!.Elements())
        {
            if (FieldData.FromEntry(packs, e) is not { } f) continue;
            g.Field = (f.Id, f.HasTutorialType, f.MapType);
            g.Step(1000);
            bool expect = !f.HasTutorialType && f.MapType is not (5 or 7 or 8 or 9 or 14 or 17);
            if (g.Shown != expect) badHidden.Add(f.Id);
            if (g.Shown) shownCount++; else hiddenCount++;
        }
        TestContext.WriteLine($"fields shown {shownCount}, hidden {hiddenCount}");
        Assert.That(badHidden, Is.Empty);
        Assert.That(hiddenCount, Is.GreaterThan(0));
        Assert.That(shownCount, Is.GreaterThan(0));
        Assert.That(FieldData.FindById(packs, 2000001) is { HasTutorialType: false } tria && EnterEventFieldDialogController.ShowsInMapType(tria.MapType),
                    Is.True, "Tria shows it");
    }

    [Test]
    [GameData]
    public void LayoutCentresItTenPixelsRightOfTheMinimap()
    {
        var g = Load();
        double x0 = g.X, y0 = g.Y;
        g.C.Layout(1920, 1080);
        Assert.That((g.X, g.Y), Is.EqualTo((x0, y0)), "no minimap: unmoved");
        g.Minimap = (false, null);
        g.C.Layout(1920, 1080);
        Assert.That((g.X, g.Y), Is.EqualTo((x0, y0)), "minimap not loaded: unmoved (re-aligned on its load)");
        g.Minimap = (true, 1700.0);
        g.C.Layout(1920, 1080);
        Assert.That(g.Width, Is.GreaterThan(0));
        Assert.That((g.X, g.Y), Is.EqualTo(((double)(int)(1700 - (int)(g.Width * 0.5) + 10), 0.0)));
        g.Minimap = (true, 5.0);
        g.C.Layout(1920, 1080);
        Assert.That((g.X, g.Y), Is.EqualTo((0.0, 0.0)), "not left of 0");
        g.Minimap = (true, null);
        g.C.Layout(1920, 1080);
        Assert.That((g.X, g.Y), Is.EqualTo((0.0, 0.0)), "no global x: 0");
    }

    [Test]
    [GameData]
    public void StartClosesAnOpenButtonAndAsksForItAgainAndEndClosesIt()
    {
        var g = Load();
        g.C.Start(63000061);
        Assert.That(g.C.FieldId, Is.EqualTo(63000061));
        Assert.That(g.Opens, Is.EqualTo(1));
        Assert.That(g.C.Closing || g.C.IsClosed, Is.True, "the open one was closed first (vfunc_67)");
        var h = Load();
        Assert.That(h.C.IsOpen, Is.True);
        h.C.End();
        Assert.That(h.C.Closing || h.C.IsClosed, Is.True, "vfunc_6 closes it");
        Assert.That(h.Opens, Is.Zero);
    }
}

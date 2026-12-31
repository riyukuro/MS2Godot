using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A chat window drawn by us and by its movie in turn, on one controller: what the player set up stays (needs MS2_DATA).</summary>
[NonParallelizable]     // the movies' link under the mouse is one for all players
[DataFixture]
public class ChatWindowHostTests
{
    static readonly PerDataSet<(PackSet Packs, MovieSource Movies, GameTables Tables, KeyTable Keys)> sets = new();

    sealed class Folder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
        public void Delete(string file) => Files.Remove(file);
    }

    readonly Folder folder = new();
    UiModel model;
    MessengerBrowser browser;
    MessengerController chat;
    ChatWindowHost drawn;

    [SetUp]
    public void Window()
    {
        if (sets.Value.Packs == null)
        {
            var packs = TestData.Packs(DataSets.Dir());
            sets.Value = (packs, TestData.Movies(packs), GameTables.Shared(packs, "en"), new KeyTable(packs, "en"));
        }
        folder.Files.Clear();
        model = new UiModel(sets.Value.Tables) { Keys = sets.Value.Keys };
        UiFixture.Apply(model);
        model.HasLocalPlayer = true;
        model.Player.Name = "Me";
        browser = new MessengerBrowser { Model = model, ServerTime = () => 0 };
        chat = new MessengerController(model.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, browser);
    }

    UiHost Open(bool ours)
    {
        Player player;
        if (ours)
        {
            drawn = new ChatWindowHost(chat);
            drawn.Window.Log.Lay = html => new LaidLine(html);
            player = drawn.Player;
        }
        else
        {
            player = sets.Value.Movies.Open(chat.Movie, r => r.Budget = 20_000_000).Item2;
        }
        player.StageW = 1920; player.StageH = 1080;
        var host = new UiHost(player, chat, model) { Folder = folder };
        Assert.That(host.Load(), Is.True);
        for (int i = 0; i < 30; i++) player.Tick();
        return host;
    }

    void Shut(UiHost host)
    {
        chat.SaveTransform();
        host.Unload();
        drawn?.Release();
        drawn = null;
    }

    [TestCase(true)]
    [TestCase(false)]
    [TestCase(null)]
    [GameData]
    public void TheEmoticonButtonIsThereWhenTheMovieHasIt(bool? feature)
    {
        model.FeatureEnabledByName = feature is { } on ? name => name == "ChatEmoticon" && on : null;
        var movie = Open(false);
        bool shown = ((AsDisplayObject)((AsMovieClip)chat.FindEntity()).getChildByName("m_chatEmoticonOpen")).visible;
        Assert.That(shown, Is.EqualTo(feature == true));
        Shut(movie);
        Open(true);
        Assert.That(drawn.Window.EmoticonOffered, Is.EqualTo(shown));
    }

    [TestCase(true)]
    [TestCase(false)]
    [GameData]
    public void AGuideFindsTheEmoticonButtons(bool offered)
    {
        model.FeatureEnabledByName = name => name == "ChatEmoticon" && offered;
        string[] names = { "m_chatEmoticonOpen", "m_emotion", "m_noSuchButton" };
        var movie = Open(false);
        var there = names.Select(n => GuidePlaces.Of(movie, n)).ToArray();
        Shut(movie);
        var ours = Open(true);
        Assert.That(there.Select(p => p != null), Is.EqualTo(new[] { offered, true, false }));
        for (int i = 0; i < names.Length; i++)
        {
            var at = GuidePlaces.Of(ours, names[i]);
            Assert.That(at.HasValue, Is.EqualTo(there[i].HasValue), names[i]);
            if (at is not { } p) continue;
            Assert.That(new[] { p.X, p.Y }, Is.EqualTo(new[] { there[i].Value.X, there[i].Value.Y }).Within(3), names[i]);
        }
    }

    /// <summary>What looks for the typed line from outside (the on-screen keyboard, the screen reader) finds it where it is drawn.</summary>
    [Test]
    [GameData]
    public void TheTypedLinesPlaceFollowsTheWindowsSize()
    {
        Open(true);
        foreach (var (w, h) in new[] { (0, 0), (560, 420), (380, 300) })
        {
            if (w > 0) drawn.Window.SetSize(w, h);
            var b = drawn.Window.Field.Field.GetBounds((AsDisplayObject)chat.FindEntity());
            var r = drawn.Window.FieldRect;
            Assert.That(new[] { b.X, b.Y, b.W, b.H }, Is.EqualTo(new[] { r.X + 2, r.Y, r.W - 4, r.H }).Within(0.06), $"{w}x{h}");
        }
    }

    static string[] Labels(IChatView v) => Enumerable.Range(0, v.TabCount).Select(v.TabLabel).ToArray();

    [Test]
    [GameData]
    public void OursTakesTheWindowsTabsTargetsAndLines()
    {
        browser.AddSystemLine("one", TalkKind.SystemNotice);
        Open(true);
        var w = drawn.Window;
        Assert.That(w.TabCount, Is.EqualTo(chat.Tabs.Count).And.GreaterThan(1));
        Assert.That(w.ShownTargets, Is.EqualTo(chat.SubjectRows().Count));
        Assert.That(w.Log.Count, Is.GreaterThan(0));
        browser.AddSystemLine("two", TalkKind.SystemNotice);
        browser.Process();
        chat.Process();
        Assert.That(w.Log[w.Log.Count - 1].Text, Does.Contain("two"));
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [GameData]
    public void TheNextDrawingShowsTheSameWindow(bool before, bool after)
    {
        browser.AddSystemLine("one", TalkKind.SystemNotice);
        var host = Open(before);
        IChatView View() => chat.Native ?? (IChatView)typeof(MessengerController).GetField("view", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(chat);
        Assert.That(chat.CreateTab("Trade", 1, 1, 0), Is.True);
        chat.SelectTabByName("Trade");
        View().SetSize(460, 310);
        var labels = Labels(View());
        Shut(host);
        string file = folder.Files["messengerdialog0.xml"];

        host = Open(after);
        Assert.That(Labels(View()), Is.EqualTo(labels));
        Assert.That(View().TabLabel(View().SelectedTab), Is.EqualTo("Trade"));
        Assert.That(chat.CurrentTab.Name, Is.EqualTo("Trade"));
        double Side(string name) => Rt.ToNumber(host.Get(host.Entity, name));
        Assert.That(Side("width"), Is.EqualTo(460).Within(after ? 0.5 : 3));
        Assert.That(Side("height"), Is.EqualTo(310).Within(after ? 0.5 : 3));
        if (after) Assert.That(drawn.Window.Log.Count, Is.GreaterThan(0));

        // the window's file goes on being written, and says the same
        chat.SaveTransform();
        Assert.That(folder.Files, Does.ContainKey("messengerdialog0.xml"));
        if (before == after) Assert.That(folder.Files["messengerdialog0.xml"], Is.EqualTo(file));
    }

    /// <summary>A window let go half below the screen by an earlier version shows whole. A stage that is too small for a place does not cost
    /// it, also when the window is saved there; one that is moved or made larger there has its new place.</summary>
    [TestCase(1300, 820)]
    [TestCase(200, 990)]
    [TestCase(1000, 300)]
    [GameData]
    public void ASmallStageShowsTheWindowAndDoesNotCostItsPlace(int x, int y)
    {
        var host = Open(true);
        var e = (AsDisplayObject)host.Entity;
        void Size(double w, double h)
        {
            var (ow, oh) = (host.Player.StageW, host.Player.StageH);
            (host.Player.StageW, host.Player.StageH) = (w, h);
            host.Controller.Resize(ow, oh, w, h);
        }
        void Whole(string when)
        {
            Assert.That(e.x, Is.InRange(0, host.Player.StageW - drawn.Window.Width), when);
            Assert.That(e.y, Is.InRange(0, host.Player.StageH - DockPolicy.Below(model) - drawn.Window.Height), when);
        }
        Size(1920, 1080);
        (e.x, e.y) = (x, y);
        chat.SaveTransform();
        host.Controller.LayoutAndClear(1920, 1080);
        Whole("on the same stage");
        var (px, py) = (e.x, e.y);
        chat.SaveTransform();
        Size(900, 640);
        Whole("on a small one");
        chat.SaveTransform();
        Size(1920, 1080);
        Assert.That((e.x, e.y), Is.EqualTo((px, py)), "the old size again");
        Size(900, 640);
        (e.x, e.y) = (40, 50);
        chat.SaveTransform();
        Size(1920, 1080);
        Assert.That((e.x, e.y), Is.EqualTo((40.0, 50.0)), "moved on the small one");
    }

    /// <summary>A window that is moved away, saved, and put back is saved where it stands.</summary>
    [Test]
    [GameData]
    public void AWindowPutBackIsSavedThere()
    {
        var host = Open(true);
        var e = (AsDisplayObject)host.Entity;
        host.Controller.LayoutAndClear(host.Player.StageW, host.Player.StageH);
        var first = (e.x, e.y);
        chat.SaveTransform();
        string file = folder.Files["messengerdialog0.xml"];
        (e.x, e.y) = (500, 300);
        chat.SaveTransform();
        Assert.That(folder.Files["messengerdialog0.xml"], Is.Not.EqualTo(file));
        (e.x, e.y) = first;
        chat.SaveTransform();
        Assert.That(folder.Files["messengerdialog0.xml"], Is.EqualTo(file));
        host.Controller.LayoutAndClear(host.Player.StageW, host.Player.StageH);
        Assert.That((e.x, e.y), Is.EqualTo(first));
    }

    /// <summary>A stored place on the screen is taken as the original takes it. One an earlier version let the window have, with its lower
    /// half below the screen, is moved until all of the window shows, above the exp bars.</summary>
    [TestCase(7, 700, 0, null)]
    [TestCase(8, 0, -300, null)]
    [TestCase(8, -3, -24, null)]
    [TestCase(5, 60, 40, null)]
    [TestCase(7, 4, 75, "4,892")]
    [TestCase(7, -30, -200, "0,730")]
    [TestCase(5, 60, -40, "60,0")]
    [GameData]
    public void AStoredPlaceShowsTheWholeWindow(int align, int x, int y, string put)
    {
        model.FeatureEnabledByName = name => name == "AdventureLevel";
        string At(bool ours)
        {
            var doc = new XDocument(model.Tables.DefaultMessengers[0]);
            foreach (var (name, value) in new[] { ("alignType", align), ("offsetX", x), ("offsetY", y), ("width", 408), ("height", 150) }) doc.Root.SetAttributeValue(name, value);
            chat = new MessengerController(doc, "messengerdialog0.xml", false, new MessengerBrowser { Model = model, ServerTime = () => 0 });
            var host = Open(ours);
            var e = (AsDisplayObject)host.Entity;
            string at = $"{e.x:0},{e.y:0}";
            Shut(host);
            return at;
        }
        string native = At(true);
        Assert.That(native, Is.EqualTo(put ?? At(false)));
    }

    [Test]
    [GameData]
    public void ReleaseGivesTheControllerBackToTheMovie()
    {
        var host = Open(true);
        Assert.That(chat.Native, Is.SameAs(drawn.Window));
        Shut(host);
        Assert.That(chat.Native, Is.Null);
    }

    /// <summary>The middle of the resize handle, on the stage.</summary>
    (double X, double Y) Handle(bool ours, Player p, AsMovieClip entity)
    {
        if (ours)
        {
            var r = drawn.Window.ResizeRect;
            return entity.LocalToGlobal(r.X + r.W / 2, r.Y + r.H / 2);
        }
        var b = ((AsDisplayObject)entity.getChildByName("m_resize")).GetBounds((AsDisplayObject)p.Root);
        return (b.X + b.W / 2, b.Y + b.H / 2);
    }

    /// <summary>The handle stands at the upper right corner: the window grows to the right and up, its lower left corner stays.</summary>
    [TestCase(false)]
    [TestCase(true)]
    [GameData]
    public void TheHandleKeepsTheLowerLeftCorner(bool ours)
    {
        var host = Open(ours);
        var entity = (AsMovieClip)chat.FindEntity();
        (entity.x, entity.y) = (300, 500);
        var p = host.Player;
        var (hx, hy) = Handle(ours, p, entity);
        double w = entity.width, h = entity.height, bottom = entity.y + h;
        p.MouseMove(hx, hy);
        p.MouseButton(true);
        for (int i = 1; i <= 5; i++) { p.MouseMove(hx + 10 * i, hy - 8 * i); p.Tick(); }
        p.MouseButton(false);
        for (int i = 0; i < 5; i++) p.Tick();
        Assert.That(new[] { entity.x, entity.width - w, entity.height - h, entity.y + entity.height }, Is.EqualTo(new[] { 300, 50, 40, bottom }).Within(2));

        p.MouseMove(hx + 50, hy - 40);
        p.MouseButton(true);
        for (int i = 1; i <= 5; i++) { p.MouseMove(hx + 50, hy - 40 + 100 * i); p.Tick(); }
        p.MouseButton(false);
        for (int i = 0; i < 5; i++) p.Tick();
        Assert.That(new[] { entity.x, entity.height, entity.y + entity.height }, Is.EqualTo(new[] { 300, ChatWindow.MinHeight, bottom }).Within(2), "no lower than it may be");
    }

    /// <summary>The window drawn by us shows the link cursor over a link of the log, as the movie's text field does, and the
    /// hand over the plain words beside it.</summary>
    [Test]
    [GameData]
    public void OursShowsTheLinkCursorOverALinkOfTheLog()
    {
        Open(true);
        Assert.That(chat.AppendLine("<font size='13'>Plain text <a href='event:itemTooltip,100'>[Link]</a> end</font>", MessengerController.Social), Is.True);
        chat.Process();
        var w = drawn.Window;
        var cursorAt = typeof(ChatWindowHost).GetMethod("CursorAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        uint CursorAt(double x, double y) => (uint)cursorAt.Invoke(drawn, [x, y]);
        var log = w.LogRect;
        double x = log.X + 10;
        var seen = new HashSet<uint>();
        for (double y = log.Y + 2; y < log.Y + log.H; y += 5) seen.Add(CursorAt(x, y));
        Assert.That(seen, Does.Contain(CursorDelegate.Interact), "over the line with the link");
        Assert.That(w.LinkAt(x, log.Y + log.H + 10), Is.Null, "below the log");
        Assert.That(CursorAt(log.X + 10, log.Y + log.H + 10), Is.Not.EqualTo(CursorDelegate.Interact), "beside the log");
    }

    /// <summary>The pointer over the handle, before and while it is dragged, is that of the movie: the arrow goes to the upper right.</summary>
    [Test]
    [GameData]
    public void TheHandleHasTheMoviesPointer()
    {
        string Of(bool ours)
        {
            var host = Open(ours);
            var e = (AsMovieClip)chat.FindEntity();
            var p = host.Player;
            var pointer = new MoviePointer(p);
            string said = "";
            void To(double x, double y) { p.MouseMove(e.x + x, e.y + y); p.Tick(); p.Tick(); said += pointer.Type; }
            var (x, y) = Handle(ours, p, e);
            (x, y) = (x - e.x, y - e.y);
            To(100, 100);
            To(x, y);
            p.MouseButton(true);
            To(x + 20, y - 20);
            p.MouseButton(false);
            To(100, 100);
            Shut(host);
            return said;
        }
        string movie = Of(false);
        Assert.That(movie, Is.EqualTo("0770"));
        Assert.That(Of(true), Is.EqualTo(movie));
    }

    /// <summary>The link under the mouse is underlined in both forms, until the mouse leaves it.</summary>
    [Test]
    [GameData]
    public void TheLinkUnderTheMouseIsUnderlined([Values] bool ours)
    {
        var h = Open(ours);
        try
        {
            Assert.That(chat.AppendLine("<font size='13'><a href='event:itemTooltip,100'>[A linked item with a long name]</a></font>", MessengerController.Social), Is.True);
            chat.Process();
            var (e, p) = ((AsDisplayObject)h.Entity, h.Player);
            bool Lined() => ours ? drawn.Window.Link.Any : CursorDelegate.HoveredLink.Field != null;
            void To(double x, double y) { var (gx, gy) = e.LocalToGlobal(x, y); p.MouseMove(gx, gy); p.Tick(); }
            for (int i = 0; i < 5; i++) p.Tick();
            To(-40, -40);
            Assert.That(Lined(), Is.False);
            bool found = false;
            for (double x = 20; x < 200 && !found; x += 40)
                for (double y = 28; y < e.height && !found; y += 3) { To(x, y); found = Lined(); }
            Assert.That(found, Is.True, "over the link");
            To(-40, -40);
            Assert.That(Lined(), Is.False, "beside the window");
        }
        finally { CursorDelegate.ClearLinkHover(onlyPlayer: h.Player); }
    }

    [Test]
    [GameData]
    public void TheMouseOverTranslatedWordsShowsTheOriginalAndAClickShowsNothingMore([Values] bool extended)
    {
        bool original = false;
        var features = new ExtendedFeatures { Connected = () => extended, LoggedIn = () => extended, Data = _ => true };
        var translated = TranslatedChat.Attach(browser, features, () => original, null);
        var h = Open(true);
        var tips = new List<string>();
        drawn.Window.Log.Lay = html => new LaidLine(html.Replace("event:userSelect", "plain:userSelect"));   // the fake line holds the first link only
        h.Player.External = (name, args) =>
        {
            if (name == "Tooltip" && args.Length > 0 && args[0] as string == "createTooltip" && args[2] is AsObject tip) tips.Add(Rt.ToString(tip.GetDynamic("text")));
            return null;
        };
        try
        {
            browser.OnUserChat(new Ms2.Net.Packets.ChatMessage(11, 22, "Alice", false, 0, "<a href='event:original,Hello%20there%21'>Hallo da</a>", 0, false, 0, "", 0, 0, 0));
            browser.Process();
            var (e, p) = ((AsDisplayObject)h.Entity, h.Player);
            for (int i = 0; i < 5; i++) p.Tick();
            void To(double x, double y) { var (gx, gy) = e.LocalToGlobal(x, y); p.MouseMove(gx, gy); p.Tick(); }
            To(-40, -40);
            // the name before the words is a link too: look for the point where the words' tooltip comes
            for (double x = 20; x < 330 && !tips.Contains("Hello there!"); x += 4)
                for (double y = 28; y < e.height && !tips.Contains("Hello there!"); y += 3) To(x, y);
            if (!extended) { Assert.That(tips, Does.Not.Contain("Hello there!"), "a server that does not translate shows no original"); return; }
            Assert.That(tips, Does.Contain("Hello there!"), "over the words");
            Assert.That(translated, Is.Not.Null);
        }
        finally { CursorDelegate.ClearLinkHover(onlyPlayer: h.Player); }
    }
}

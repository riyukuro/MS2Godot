using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Launch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;
using ServerRateSet = Ms2.Net.Packets.ServerRateSet;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/server_list.tscn; args after `--`: --size WxH, --touch (with --dpi N and --side N), --text N (text size in
/// percent), --scale N (interface size in percent), --shot-dir DIR, --long for long names and texts, --korean for our own texts in Korean, --only options for what lies over it, --only info for what servers tell of themselves) of the page before the login. The servers are made up
/// and nothing is contacted: the check gives the answers. Quits with 0 when every step holds, else 1.
/// </summary>
public partial class ServerListCheck : Node
{
    readonly List<string> fails = new();
    string shotDir;
    Vector2I size;
    LauncherScene page;

    static string Arg(string name, string none) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? none;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("server list FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        // the saved servers and the settings of whoever runs this are put back
        var kept = new[] { ListPath, Settings.UserConfig }.Select(p => (Path: ProjectSettings.GlobalizePath(p), Bytes: File.Exists(ProjectSettings.GlobalizePath(p)) ? File.ReadAllBytes(ProjectSettings.GlobalizePath(p)) : null)).ToArray();
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); GD.Print("server list FAIL: " + e); }
        foreach (var (path, bytes) in kept) if (bytes != null) File.WriteAllBytes(path, bytes); else File.Delete(path);
        GD.Print(fails.Count == 0 ? "server list: ok" : $"server list: {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    // ---- the servers

    static readonly string[] Names =
    {
        "Maple Island", "Henesys Evenings", "Sunday Raids", "Mushroom Kingdom", "Ellinia Test Server", "Sleepywood", "Perion Friends",
        "Kerning Night Shift", "Queenstown", "Tria Builders and Decorators Club", "Royale Practice", "Local copy",
    };
    /// <summary>--long: names as long as people write them, and our own texts at the length of the longest translations.</summary>
    static readonly bool Long = OS.GetCmdlineUserArgs().Contains("--long");
    static readonly string[] LongNames =
    {
        "Freundeskreis der K\u00f6nigreichsabenteurer", "\uba54\uc774\ud50c\uc2a4\ud1a0\ub9ac2 \uce5c\uad6c\ub4e4\uacfc \ud568\uaed8\ud558\ub294 \uc6d4\ub4dc \uc11c\ubc84",
        "Donaudampfschifffahrtsgesellschaft Nr. 2",
    };
    /// <summary>--korean: our own texts in Korean with every data set; the Korean folder of a translated one is in English, and our texts follow it.</summary>
    static readonly bool InKorean = OS.GetCmdlineUserArgs().Contains("--korean");
    static string Longer(string key)
    {
        string s = LaunchText.Of(key);
        return key.StartsWith("$s_ms2godot", StringComparison.Ordinal) && s.Length > 2 && !s.StartsWith("{", StringComparison.Ordinal) ? s + new string('n', (int)(s.Length * 0.4)) : s;
    }

    static readonly (bool Up, int Ms, string Game)[] Answers =
    {
        (true, 24, "korean"), (true, 96, "global"), (false, 0, null), (true, 148, "korean"), (true, 212, "global"), (true, 38, "global"),
        (true, 61, "korean"), (false, 0, "global"), (true, 305, "korean"), (true, 77, "global"), (true, 119, "korean"), (true, 1, "korean"),
    };

    static string ListPath => ProjectSettings.GlobalizePath("user://" + ServerList.DefaultFileName);

    static void Write(int count, string name = null)
    {
        File.Delete(ListPath);
        var list = ServerList.Load(ListPath);
        for (int i = 0; i < count; i++)
        {
            list.Add(name ?? (Long ? LongNames[i % LongNames.Length]  : i < Names.Length ? Names[i] : "Server " + (i + 1)), $"192.0.2.{10 + i}:6553", out _);
            if (Answers[i % Answers.Length].Game is { } g) list.Learn(i, g == "korean" ? ServerKind.Korean : ServerKind.Global);
        }
        if (count > 4) list.UseFiles(4, OwnFolder);
        if (Pack != null) list.KeepData("192.0.2.11", 6553, Pack);
        if (count > 1) list.Use(1, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
        list.Save(ListPath, out _);
    }

    /// <summary>What the second server's entry has of a data pack.</summary>
    static KeptPack Pack;
    static readonly KeptPack Kept = new(new string('a', 64), Long ? "Garden of the four winds and of all the islands that lie beyond them" : "Garden of the four winds", 734_003_200), Refused = new(Refused: new string('b', 64));

    /// <summary>The edit dialog of the server with a data pack.</summary>
    async Task OpenPack(KeptPack pack)
    {
        Pack = pack;
        await Open(3);
        Pack = null;
        page.Servers.PackGone = () => done.Add("gone");
        page.Servers.Choose(Enumerable.Range(0, 3).First(i => Row(i).EndsWith("192.0.2.11:6553", StringComparison.Ordinal)));
        page.Servers.AskEdit();
    }

    static KeptPack PackOnDisk => ServerList.Load(ListPath).DataOf("192.0.2.11", 6553);

    /// <summary>A server's own game files; there is no such folder, the check answers for the disk.</summary>
    static readonly string OwnFolder = Long ? "/games/MapleStory 2 der globalen Server/Data" : "/games/GMS2/Data";
    static Task<FolderAnswer> ReadFolder(string dir) => Task.FromResult(dir == OwnFolder ? new FolderAnswer(null, ServerKind.Global) : new FolderAnswer(LaunchText.FilesNoXml, ServerKind.Unknown));

    static Task<ServerAnswer> Answer(string host, int port, System.Threading.CancellationToken ct)
    {
        int i = host.StartsWith("192.0.2.", StringComparison.Ordinal) ? int.Parse(host.Split('.')[3]) - 10 : -1;
        if (i < 0) return Task.FromResult(new ServerAnswer(false, 0, ServerKind.Unknown));
        var a = Answers[i % Answers.Length];
        return Task.FromResult(new ServerAnswer(a.Up, a.Ms, a.Game switch { "korean" => ServerKind.Korean, "global" => ServerKind.Global, _ => ServerKind.Unknown }, Tells: infos && a.Up && Infos[i % Infos.Length] != null));
    }

#pragma warning disable CS1998      // nothing to wait for
    static async IAsyncEnumerable<ServerInfo> Told(string host, int port, string kept, System.Threading.CancellationToken ct)
    {
        yield return Infos[(int.Parse(host.Split('.')[3]) - 10) % Infos.Length];
    }
#pragma warning restore CS1998

    // ---- what the servers tell of themselves

    static bool infos;
    static string Filled(string pattern, int n) => string.Concat(Enumerable.Repeat(pattern, n / pattern.Length + 1))[..n];
    static readonly ServerRateSet Weekend = new(200, 200, 150, 100);
    static readonly long Evening = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60 + 4 * 3600;
    static readonly ServerInfo[] Infos =
    {
        new() { Players = 37, Most = 200, Rates = Weekend, RatesEnd = Evening, Text = "Friendly server for evenings after work. Dungeons every night at eight, housing contest every month. Beginners are welcome!",
            Discord = "https://discord.gg/example", Web = "https://maple-island.example", Picture = "wide", PictureWidth = 1024, PictureHeight = 512 },
        null, null,
        new() { Players = 12345, Most = 99999, Rates = new(125, 9950, 10000, 1000), RatesEnd = 4_070_952_000, Text = Filled("The longest words an owner may write here fill the whole field. ", ServerInfo.TextLength), Discord = "https://discord.gg/" + Filled("longest", ServerInfo.LinkLength - 19),
            Web = "https://" + Filled("longest-address.example/", ServerInfo.LinkLength - 8), Picture = "square", PictureWidth = 512, PictureHeight = 512 },
        new() { Players = 0, Rates = new(100, 100, 100, 100) },
        new() { Players = 8, Rates = new(100, 100, 100, 300), Text = "No picture, only a website.", Web = "https://sleepywood.example" },
        new() { Players = 64, Most = 64, Text = "Full most evenings.", Discord = "https://discord.gg/example2", Picture = "strip", PictureWidth = 1024, PictureHeight = 256 },
        null,
        // two rates, one and four, with an end and without
        new() { Players = 3, Rates = new(200, 150, 100, 100), RatesEnd = Evening },
        new() { Players = 21, Rates = new(100, 100, 300, 200) },
        new() { Players = 150, Most = 200, Rates = new(200, 100, 100, 100), RatesEnd = Evening, Text = "Double experience tonight." },
        new() { Players = 1, Rates = new(150, 200, 250, 300) },
    };

    /// <summary>The servers with rates, the name of their picture, and how many lines their tip has over its end.</summary>
    static readonly (int Server, string Name, int Rates)[] Rated = { (0, "tip", 2), (3, "tip-longest", 4), (5, "tip-one", 1) },
        MoreRated = { (8, "tip-two-end", 2), (9, "tip-two", 2), (10, "tip-one-end", 1), (11, "tip-four", 4) };

    int RowOfServer(int i) => Enumerable.Range(0, page.Servers.Count).First(r => page.Servers.AddressOf(r) == $"192.0.2.{10 + i}:6553");

    /// <summary>The list and the questions with servers that tell of themselves, and how their parts stand.</summary>
    async Task Informed()
    {
        // pictures an owner would take: the game's own, cut out of the page's background
        await Open(1);
        page.Page.Visible = false;
        var shot = await Picture("backdrop");
        var made = new Dictionary<string, Texture2D>();
        foreach (var i in Infos.Where(i => i?.Picture.Length > 0))
        {
            double k = Math.Min((double)shot.GetWidth() / i.PictureWidth, (double)shot.GetHeight() / i.PictureHeight);
            var part = new Vector2I((int)(i.PictureWidth * k), (int)(i.PictureHeight * k));
            var cut = shot.GetRegion(new Rect2I((shot.GetSize() - part) / 2, part));
            cut.Resize(i.PictureWidth, i.PictureHeight, Image.Interpolation.Lanczos);
            cut.GenerateMipmaps();
            made[i.Picture] = ImageTexture.CreateFromImage(cut);
        }
        infos = true;
        async Task Informing(int n, Func<string, string> text = null)
        {
            await Open(n, text);
            page.PictureOf = made.GetValueOrDefault;
            var questions = new Ms2.Ui.Hud.WebQuestions { Show = page.Servers.AskWeb };
            page.Servers.OpenWeb = a => questions.May(a, Ms2.Ui.Hud.WebReason.ServerPage, url => done.Add("web " + url));
            await Frames(3);
        }
        foreach (bool measured in new[] { false, true })
        {
            await Informing(12);
            if (measured) page.GetNode<Control>("Behind").Visible = false;
            await Tips(Shot, MoreRated);
            await Informing(7);
            if (measured) page.GetNode<Control>("Behind").Visible = false;
            async Task Shot(string name)
            {
                if (!measured) { await Picture("info-" + name); return; }
                if (page.Page is not ServerPhonePage p) return;
                using var picture = await Picture("measured-info-" + name);
                var c = PhoneMeasure.Of(p.Window, p.Look.Ink, p.Look.Art, picture);
                GD.Print($"server list info {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
                // a tip covers a part of the list's rows, so what is seen there is the tip's
                foreach (var f in c.Faults) if (!(name.StartsWith("tip", StringComparison.Ordinal) && f.StartsWith("servers / ", StringComparison.Ordinal))) Check(false, $"info {name}: {f}");
            }
            bool InBox(Ms2.Ui.Hud.WebAsk ask)
            {
                MessageBoxLayer.Ensure(GetTree().Root);
                Ms2.Ui.Hud.MessageBoxQueue.Show(Ms2.Ui.Hud.WebQuestionBox.Make(ask));
                return true;
            }
            async Task Boxed(string name)
            {
                await Frames(40);      // it slides in
                Check(Ms2.Ui.Hud.MessageBoxQueue.Current()?.Guarded == true, name + ": the question is a message box");
                await Shot(name);
                Ms2.Ui.Hud.MessageBoxQueue.Withdraw(Ms2.Ui.Hud.MessageBoxQueue.Current());
                await Frames(2);
            }
            var s = page.Servers;
            foreach (var (i, name) in new[] { (0, "full"), (1, "nothing"), (2, "offline"), (3, "longest"), (4, "players"), (5, "words"), (6, "strip") }) { s.Choose(RowOfServer(i)); await Shot(name); }
            await Tips(Shot, Rated);
            await Words(Shot);
            s.Choose(RowOfServer(0));
            s.AskDiscord();
            Check(s.Question == ServerAsk.Web, "a link asks first: " + s.Question);
            s.No();
            if (measured) continue;
            // With the game's art the question is the game's message box over the list.
            s.OpenWeb = a => new Ms2.Ui.Hud.WebQuestions { Show = InBox }.May(a, Ms2.Ui.Hud.WebReason.ServerPage, url => done.Add("web " + url));
            s.AskDiscord();
            await Boxed("open-link");
            s.Choose(RowOfServer(3));
            s.AskWebsite();
            await Boxed("open-link-longest");
        }
        Check(done.Count == 0, "nothing was opened: " + string.Join(", ", done));
        await Open(7);
        await Picture("info-list-of-many");
        infos = false;
        await Open(3);
        await Picture("info-none-of-them");
        infos = true;
        if (page.Page is ServerDesktopPage) await MeasureInfo(Informing);
    }

    /// <summary>The servers whose rates are not 1x have a picture in their row, and it shows its tip: at the mouse, or by a finger.</summary>
    async Task Tips(Func<string, Task> shot, (int Server, string Name, int Rates)[] rated)
    {
        var s = page.Servers;
        foreach (var (server, name, rates) in rated)
        {
            int row = RowOfServer(server);
            s.Choose(row);
            await Frames(3);
            Check(s.RatesPicture(row) != null, $"{name}: the row has no picture");
            Check(s.RatesRows(row).Count == rates, $"{name}: {s.RatesRows(row).Count} rates, not {rates}");
            if (page.Page is ServerDesktopPage d)
            {
                var win = d.Window;
                MouseTo(OnScreen(win.IconBox(row - win.Scroll.First)).GetCenter());
                Check(!win.TipShown, $"{name}: shows at once");
                await LiveWait.Until(GetTree(), () => win.TipShown, 600);
                await shot(name);
                Check(win.TipShown && win.TipRow == row, $"{name}: no tip ({win.TipShown}, row {win.TipRow})");
                var (b, icon, screen) = (win.TipBox, win.IconBox(row - win.Scroll.First), win.Screen);
                GD.Print($"server list {name}: {b.W:0} x {b.H:0} at {b.X:0},{b.Y:0}");
                Check(b.X >= screen.X && b.Y >= screen.Y && b.Right <= screen.Right && b.Bottom <= screen.Bottom, $"{name} leaves the screen: {b} in {screen}");
                Check(b.Bottom <= icon.Y || b.Y >= icon.Bottom, $"{name} lies on its picture");
                MouseTo(OnScreen(TitleBar).GetCenter());
                await Frames(3);
                Check(!win.TipShown, $"{name} stays without the mouse");
            }
            else if (page.Page is ServerPhonePage p)
            {
                await Press(ServerSpot.None, "rates " + row);
                await shot(name);
                Check(p.Window.TipRow == row, $"{name}: no tip (row {p.Window.TipRow})");
                var b = p.Window.Popup.Box;
                GD.Print($"server list {name}: {b.W} x {b.H} at {b.X},{b.Y}");
                await Press(ServerSpot.None, "single");
                Check(p.Window.TipRow < 0 && s.Chosen == row && done.Count == 0, $"{name}: a press beside it only closes it (row {p.Window.TipRow}, {string.Join(", ", done)})");
            }
        }
        foreach (int server in new[] { 1, 2, 4, 6 }) Check(s.RatesPicture(RowOfServer(server)) == null, $"server {server} has no rates and a picture");
    }

    /// <summary>The longest words an owner can write have the size of all others: they are whole in their place, or scroll to their end.</summary>
    async Task Words(Func<string, Task> shot)
    {
        page.Servers.Choose(RowOfServer(3));
        await Frames(3);
        if (page.Page is ServerDesktopPage d)
        {
            var words = d.Window.Words;
            Check(words.First == 0, $"the longest words begin at their top: {words.First} of {words.Last}");
            GD.Print($"server list longest words: {words.ShownRows} of {words.Rows} lines are seen at once");
            Check(words.Rows > 0 && d.Window.HasWordsBar == words.ShownRows < words.Rows, $"the longest words have a bar when a line of them is out of sight: {words.ShownRows} of {words.Rows}");
            var at = OnScreen(d.Window.WordsBox).GetCenter();
            for (int i = 0; i < 200 && words.First < words.Last; i++) { Turn(at, MouseButton.WheelDown); await Frames(1); }
            Check(words.First == words.Last, $"the wheel goes to their end: {words.First} of {words.Last}");
        }
        else if (page.Page is ServerPhonePage p)
        {
            p.Window.Settle();
            var l = p.Window.Areas.First(a => a.Name == "chosen").List;
            GD.Print($"server list longest words: a page of {l.Content} in {l.View.H}");
            var at = new Vector2(l.View.X + l.View.W / 2f, l.View.Y + l.View.H / 2f);
            for (int i = 0; i < 200 && l.Scroll.Offset < l.Content - l.View.H; i++) { Turn(at, MouseButton.WheelDown); await Frames(2); }
            Check(l.Scroll.Offset >= l.Content - l.View.H, $"they go to their end: {l.Scroll.Offset} of {l.Content - l.View.H}");
        }
        else return;
        await shot("longest-end");
    }

    static readonly ServerBox TitleBar = new(80, 6, 120, ServerWindow.TitleHeight - 12);
    void MouseTo(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);

    void Turn(Vector2 at, MouseButton wheel)
    {
        foreach (bool down in new[] { true, false }) GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = wheel, Pressed = down, Position = at, GlobalPosition = at, Factor = 1 }, true);
    }

    async Task MeasureInfo(Func<int, Func<string, string>, Task> open)
    {
        await open(3, _ => "HHHH");
        page.GetNode<Control>("Behind").Visible = false;
        page.Page.Relayout();
        var d = (ServerDesktopPage)page.Page;
        page.Servers.Choose(RowOfServer(0));
        var picture = await Picture("measured-info");
        var win = d.Window;
        Check(win.Wide, "the window has its second panel");
        double unit = Math.Max(1, d.Unit);
        void Near(string what, double off) { GD.Print($"server list info {what}: {off:+0.0;-0.0;0.0} px"); Check(Math.Abs(off) <= 1.5 * unit, $"{what} is {off:0.0} px off"); }
        foreach (var spot in new[] { ServerSpot.Add, ServerSpot.Discord, ServerSpot.Website, ServerSpot.Connect }) Middle(picture, "info " + spot, OnScreen(win.BoxOf(spot)), spot == ServerSpot.Connect ? 24 : 7);
        // both panels, the links and the large button from the window's ends; the links under their panel's edges
        var window = OnScreen(new ServerBox(0, 0, win.FullWidth, 1));
        foreach (var (what, box) in new[] { ("panels", win.ListPanel with { Y = ServerWindow.InfoPanel.Bottom - 30, H = 20 }), ("large button", win.BoxOf(ServerSpot.Connect)) })
        {
            var seen = Seen(picture, OnScreen(new ServerBox(6, box.Y + box.H / 2 - 2, win.FullWidth - 12, 4)), 0, 40);
            if (what == "panels") Near("list panel from the left", seen.Left - window.Position.X - ServerWindow.Side * d.Unit);
            Near(what + " from the right", window.End.X - seen.Right - ServerWindow.Side * d.Unit);
        }
        var (links, panel) = (Seen(picture, OnScreen(new ServerBox(ServerWindow.InfoX - 6, ServerWindow.ButtonY + 19, win.FullWidth - ServerWindow.InfoX, 4)), 0, 40), OnScreen(ServerWindow.InfoPanel));
        // as far from their panel's edge as the buttons under the list are from the list's
        var add = Seen(picture, OnScreen(new ServerBox(win.ListPanel.X - 6, ServerWindow.ButtonY + 19, 60, 4)), 0, 40);
        Near("links from the panel's left, beside those under the list", links.Left - panel.Position.X - (add.Left - OnScreen(win.ListPanel).Position.X));
        var players = OnScreen(win.RowBox(0) with { X = win.ListPanel.Right - ServerWindow.ListEdge - ServerWindow.RowEnd - ServerWindow.SignalWidth - 12 - ServerWindow.PlayersWidth, W = 14 * win.TextScale });     // the digits before the slash, which hangs below the line
        int full = RowOfServer(0);
        Middle(picture, "players", players with { Position = players.Position + new Vector2(0, (float)(full * win.RowHeight * d.Unit)) }, 0, true, false);
        Middle(picture, "info heads", OnScreen(new ServerBox(ServerWindow.RowX, ServerWindow.HeadY, win.FullRowWidth, ServerWindow.HeadHeight)), 0, true, false);
        Middle(picture, "info head of the panel", OnScreen(new ServerBox(ServerWindow.InfoX + 4, ServerWindow.HeadY, ServerWindow.InfoWidth - 8, ServerWindow.HeadHeight)), 0, true, false);
        var place = ServerWindow.PictureBox;
        Near("picture's middle from the panel's", OnScreen(place).GetCenter().X - panel.GetCenter().X);
        // the head, the name, the players and the words begin on one line
        double left = HalfSeen(picture, OnScreen(new ServerBox(ServerWindow.InfoX + 4, ServerWindow.HeadY, ServerWindow.InfoWidth - 8, ServerWindow.HeadHeight))).Left;
        foreach (var (what, top, high) in new[] { ("name", 8, 28 * win.TextScale), ("players", 8 + 28 * win.TextScale, 20 * win.TextScale), ("words", 16 + 48 * win.TextScale, 14 * win.TextScale) })     // their first line: it begins with a stem, as the others do
            if (HalfSeen(picture, OnScreen(new ServerBox(place.X, place.Bottom + top, place.W, high))) is { } seen) Near($"info {what} from the head's line", seen.Left - left);
            else Check(false, $"info {what}: nothing is seen");
        await MeasureRates(open, 7, Rated);
        await MeasureRates(open, 12, MoreRated);
        win = ((ServerDesktopPage)page.Page).Window;
        page.Servers.Choose(RowOfServer(0));
        page.Servers.AskDiscord();
        picture = await Picture("measured-info-web");
        foreach (var spot in new[] { ServerSpot.Yes, ServerSpot.No }) Middle(picture, $"info web {spot}", OnScreen(win.BoxOf(spot)), 7);
        Near("question's middle from the window's", OnScreen(win.AskBox).GetCenter().X - window.GetCenter().X);
        page.Servers.No();
    }

    /// <summary>The picture of the rates, its tip and the scrolled words on the page without anything behind it.</summary>
    async Task MeasureRates(Func<int, Func<string, string>, Task> open, int servers, (int Server, string Name, int Rates)[] rated)
    {
        await open(servers, null);
        page.GetNode<Control>("Behind").Visible = false;
        var d = (ServerDesktopPage)page.Page;
        var (s, win) = (page.Servers, d.Window);
        bool longest = servers == 7;
        s.Choose(RowOfServer(longest ? 3 : servers - 1));
        var picture = await Picture("measured-rates-" + servers);
        double unit = Math.Max(1, d.Unit);
        for (int shown = 0; shown < Math.Min(win.ShownRows, s.Count); shown++)
        {
            int row = win.Scroll.First + shown;
            var (box, icon) = (win.RowBox(shown), win.IconBox(shown));
            bool has = s.RatesPicture(row) != null;
            Check(Math.Abs(icon.Y + icon.H / 2 - box.Y - box.H / 2) <= 1 && icon.Y >= box.Y && icon.Bottom <= box.Bottom, $"row {row}: the picture stands at {icon} in {box}");
            double bars = box.Right - 48, top = box.Y + 5, high = box.H - 10;
            var free = Seen(picture, OnScreen(new ServerBox(icon.X - 11, top, 10, high)), 0, 50);
            Check(free == null, $"row {row}: something stands between the players and the picture");
            if (!has) continue;
            Check(Seen(picture, OnScreen(icon with { X = icon.X - 2, W = icon.W + 2 }), 0, 50) != null, $"row {row}: no picture is seen");
            Check(Seen(picture, OnScreen(new ServerBox(icon.Right + 1, top, ServerWindow.IconRoom - 2, high)), 0, 50) == null, $"row {row}: the words of the signal touch the picture");
            var words = Seen(picture, OnScreen(new ServerBox(icon.Right + 1, top, bars - icon.Right - 2, high)), 0, 60);
            GD.Print($"server list rates row {row}: {(words == null ? 0 : (words.Left - OnScreen(icon).End.X) / d.Unit):0.0} units free between the picture and the words of the signal, text size {win.TextScale:0.00}");
        }
        if (longest && win.HasWordsBar)
        {
            // the words end before their bar
            var (place, bar) = (win.WordsBox, win.Words.X);
            Check(Seen(picture, OnScreen(new ServerBox(bar - 5, place.Y, 4, place.H)), 0, 50) == null, "the words touch their bar");
            Check(Seen(picture, OnScreen(new ServerBox(place.X, place.Bottom + 1, bar - place.X - 6, ServerWindow.InfoPanel.Bottom - 3 - place.Bottom)), 0, 50) == null, "the words leave their panel");
        }
        foreach (var (server, _, _) in rated)
        {
            int row = RowOfServer(server);
            s.Choose(row);
            await Frames(3);
            MouseTo(OnScreen(win.IconBox(row - win.Scroll.First)).GetCenter());
            await LiveWait.Until(GetTree(), () => win.TipShown, 600);
            picture = await Picture("measured-tip-" + server);
            var box = OnScreen(win.TipBox);
            var ink = Seen(picture, box, (int)Math.Ceiling(5 * unit), 110);
            if (ink == null) { Check(false, $"tip {server}: nothing seen"); continue; }
            double left = ink.Left - box.Position.X, right = box.End.X - ink.Right, top = ink.Top - box.Position.Y, bottom = box.End.Y - ink.Bottom;
            GD.Print($"server list tip {server}: {left:0.0} left, {right:0.0} right, {top:0.0} over, {bottom:0.0} under");
            Check(Math.Abs(left - right) <= 3 * unit, $"tip {server}: {left:0.0} px at the left and {right:0.0} at the right");
            Check(Math.Abs(top - bottom) <= 4 * unit, $"tip {server}: {top:0.0} px over and {bottom:0.0} under its lines");
            MouseTo(OnScreen(TitleBar).GetCenter());
            await Frames(3);
        }
    }

    async Task Open(int servers, Func<string, string> text = null)
    {
        if (page != null) { page.QueueFree(); await Frames(2); }
        Write(servers, text?.Invoke(""));
        page = GD.Load<PackedScene>("res://ui/launcher.tscn").Instantiate<LauncherScene>();
        (page.Probe, page.ReadInfo) = (Answer, Told);
        await Frames(1);        // the root takes no child while the scenes start
        GetTree().Root.AddChild(page);
        GetTree().CurrentScene = page;      // the back button goes to the scene
        page.Servers.ReadFiles = ReadFolder;
        page.Servers.LoadedGame = () => ServerKind.Unknown;     // whatever files the check runs with, they fit
        page.Servers.PickFiles = () => done.Add("pick");
        page.Servers.Restart = (e, dir) => { done.Add($"restart {e.Address} {dir ?? "common"}"); return RestartAnswer.Cannot; };
        if (text == null && Long) { var tables = page.Servers.Text; text = key => key.StartsWith("$s_ms2godot", StringComparison.Ordinal) ? Longer(key) : tables(key); }
        else if (text == null && InKorean) { var (tables, korean) = (page.Servers.Text, OwnTexts.Of("kr")); text = key => korean.TryGetValue(key, out string t) && t.Length > 0 ? t : tables(key); }
        if (text != null) { page.Servers.Text = text; page.Page.Relayout(); page.Servers.StreamingChanged(); }
        for (int i = 0; i < 600 && !page.BackdropDone; i++) await Frames(1);
        await Frames(30);
    }

    // ---- the run

    async Task Run()
    {
        var wh = Arg("--size", "1920x1080").Split('x').Select(int.Parse).ToArray();
        size = new Vector2I(wh[0], wh[1]);
        shotDir = Arg("--shot-dir", null);
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        bool touch = OS.GetCmdlineUserArgs().Contains("--touch");
        if (touch)
        {
            string side = Arg("--side", "145");
            System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", Arg("--dpi", "512"));
            System.Environment.SetEnvironmentVariable("MS2_TOUCH_SAFE", $"{side},0,{side},0");
        }
        var cfg = new ConfigFile();
        cfg.Load(Settings.UserConfig);
        cfg.SetValue("touch", "touch_windows", Arg("--windows", touch ? "on" : "off"));
        cfg.SetValue("accessibility", "text_size", Arg("--text", "100"));
        cfg.Save(Settings.UserConfig);
        Settings.ReloadFromDisk();
        UiScale.SetExtraScale(int.Parse(Arg("--scale", "100")));
        await Frames(5);

        // what the flow does before the page
        if (!string.IsNullOrEmpty(Settings.DataDir)) SelectBackdrop();
        bool over = Arg("--only", null) == "options";
        await Open(over ? 3 : 0);
        GD.Print($"server list: window {ScreenMode.PixelSize(GetWindow())}, {page.Page.GetType().Name}");
        if (over) { await Over(); return; }
        if (Arg("--only", null) == "info") { await Informed(); return; }
        await Picture("empty");
        await Open(3);
        if (page.Page is ServerPlainPage) { await Damaged(); return; }
        await Picture("three");
        page.Servers.Choose(2);
        await Picture("three-down-chosen");
        page.Servers.AskAdd();
        await Picture("add");
        page.Servers.AddressText = "192.0.2.77";
        page.Servers.Yes();
        await Picture("add-error");
        page.Servers.ChoseFiles(OwnFolder);
        await Picture("add-files");
        page.Servers.ChoseFiles("/nowhere");
        await Picture("add-files-error");
        page.Servers.No();
        page.Servers.LoadedGame = () => ServerKind.Global;
        page.Servers.Choose(page.Servers.IsLast(0) ? 1 : 0);
        page.Servers.Connect();
        Check(page.Servers.Question == ServerAsk.Files, "a Korean server with global files is asked about: " + page.Servers.Question);
        await Picture("files-of-the-other-version");
        page.Servers.No();
        page.Servers.LoadedGame = () => ServerKind.Unknown;
        await OpenPack(Kept);
        await Picture("edit-pack");
        page.Servers.ForgetPack();
        await Picture("edit-pack-goes");
        await OpenPack(Refused);
        await Picture("edit-pack-refused");
        await Open(3);
        done.Clear();
        page.Servers.AskRemove();
        await Picture("remove");
        page.Servers.No();
        await Open(12);
        await Picture("twelve");
        await Open(200);
        page.Servers.Choose(199);
        await Picture("two-hundred");
        Check(page.Servers.Count == 200 && Row(199) == (Long ? LongNames[199 % LongNames.Length] : "Server 200") + " 192.0.2.209:6553", "200 servers, the last one chosen: " + Row(199));
        if (Long) return;
        if (page.Page is ServerDesktopPage) await Measure(); else await MeasurePhone();
        await Use();
        await Language();
        await Plain();
    }

    // ---- what the page does, with the events a player's hands make

    readonly List<string> done = new();
    void Joined(string host, int port) => done.Add($"{host}:{port}");
    void Single() => done.Add("single");

    /// <summary>Presses a part where it stands on the screen.</summary>
    async Task Press(ServerSpot spot, string name, int row = 0, int times = 1)
    {
        Vector2 at;
        if (page.Page is ServerDesktopPage d) at = OnScreen(spot == ServerSpot.Row ? d.Window.RowBox(row) : d.Window.BoxOf(spot)).GetCenter();
        else
        {
            var w = ((ServerPhonePage)page.Page).Window;
            if (name == null) return;
            w.Settle();
            var (box, _) = w.Areas.SelectMany(a => a.Parts.Select(p => (p.Box, p.Name)).Concat((a.List?.Parts ?? new()).Select(p => (p.Box.Moved(a.List.View.X, a.List.View.Y - a.List.Scroll.Offset), p.Name))))
                .FirstOrDefault(p => p.Name == (spot == ServerSpot.Row ? "server " + row : name));
            Check(!box.Empty, "no part " + name);
            at = new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f);
        }
        for (int i = 0; i < times; i++)
            foreach (bool down in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Left : 0 }, true);
        await Frames(2);
    }

    async Task Hit(Key key, char letter = '\0')
    {
        foreach (bool down in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = letter, Pressed = down }, true);
        await Frames(1);
    }

    async Task Type(string text) { foreach (char c in text) await Hit(Key.Unknown, c); }

    string Row(int row) => page.Servers.NameOf(row) + " " + page.Servers.AddressOf(row);

    async Task Use()
    {
        LauncherScene.Connect += Joined;
        LauncherScene.SinglePlayer += Single;
        try
        {
            await Open(3);
            var s = page.Servers;
            await Press(ServerSpot.Row, "server 1", 1);
            Check(s.Chosen == 1 && done.Count == 0, $"a press chooses the row (row {s.Chosen}, {string.Join(", ", done)})");
            await Press(ServerSpot.Connect, "connect");
            Check(done.SequenceEqual(new[] { "192.0.2.10:6553" }), "the big button connects: " + string.Join(", ", done));
            done.Clear();
            await Press(ServerSpot.Row, "server 2", 2, 2);
            Check(s.Question == ServerAsk.Down && done.Count == 0, "two presses on a server that is down ask first: " + string.Join(", ", done));
            await Picture("down-connect");
            await Press(ServerSpot.No, "no");
            Check(s.Question == ServerAsk.None && done.Count == 0, "and a no stays here");
            await Press(ServerSpot.Connect, "connect");
            await Press(ServerSpot.Yes, "yes");
            Check(done.SequenceEqual(new[] { "192.0.2.12:6553" }), "a yes tries all the same: " + string.Join(", ", done));
            done.Clear();
            bool quits = false;
            var quit = s.Quitting;
            s.Quitting = () => quits = true;
            await Press(ServerSpot.Close, "close");
            Check(s.Question == ServerAsk.Quit && !quits, "the title bar's button asks whether to quit");
            await Press(ServerSpot.No, "no");
            Check(s.Question == ServerAsk.None && !quits, "and a no goes on");
            if (page.Page is ServerDesktopPage) { await Press(ServerSpot.Quit, null); await Press(ServerSpot.Yes, null); Check(quits, "a yes quits"); }
            s.Quitting = quit;
            await Press(ServerSpot.Single, "single");
            Check(done.SequenceEqual(new[] { "single" }), "single player: " + string.Join(", ", done));

            await Press(ServerSpot.Add, "add");
            var fields = Fields;
            Check(s.Question == ServerAsk.Add && fields[0].HasFocus(), "the dialog opens with the name's field ready");
            await Type("New one");
            await Hit(Key.Enter);
            Check(fields[1].HasFocus(), "Enter goes on to the address");
            await Type("192.0.2.200");
            await Hit(Key.Enter);
            Check(s.Question == ServerAsk.Add && s.Error.Length > 0, "a wrong address is told in the dialog");
            await Type(":6553");
            await Hit(Key.Enter);
            Check(s.Question == ServerAsk.None && s.Count == 4 && Row(3) == "New one 192.0.2.200:6553" && s.Chosen == 3, $"added: {s.Count} servers, {Row(s.Count - 1)}");
            Check(!fields[0].Visible && !fields[0].HasFocus() && !fields[1].HasFocus(), "the fields go with the dialog");

            await Press(ServerSpot.Edit, "edit");
            Check(fields[0].Text == "New one" && fields[1].Text == "192.0.2.200:6553", "the edit dialog has the server's texts");
            await Type("!");
            await Press(ServerSpot.Yes, "yes");
            Check(s.Question == ServerAsk.None && s.NameOf(3) == "New one!", "edited: " + s.NameOf(3));

            // its own game files: chosen, kept, connected to with a new start, and taken back
            await Press(ServerSpot.Edit, "edit");
            done.Clear();
            await Press(ServerSpot.Files, "files");
            await Press(ServerSpot.FilesSet, "files set");
            Check(done.SequenceEqual(new[] { "pick", "pick" }), "the row and its button open the choice of a folder: " + string.Join(", ", done));
            s.ChoseFiles(OwnFolder);
            await Press(ServerSpot.Yes, "yes");
            Check(s.FilesOf(3) == "\u2026/GMS2/Data", "the list shows the folder's end: " + s.FilesOf(3));
            await Picture("own-files");
            done.Clear();
            await Press(ServerSpot.Connect, "connect");
            Check(s.Question == ServerAsk.Files && done.Count == 0, "global files on a Korean server are asked about first: " + s.Question);
            await Press(ServerSpot.Also, "also");
            Check(done.SequenceEqual(new[] { "restart 192.0.2.200:6553 " + OwnFolder }) && s.Question == ServerAsk.Close, $"other files need a new start: {string.Join(", ", done)}, {s.Question}");
            await Picture("cannot-restart");
            await Press(ServerSpot.No, "no");
            await Press(ServerSpot.Edit, "edit");
            await Press(ServerSpot.FilesSet, "files set");
            await Press(ServerSpot.Yes, "yes");
            Check(s.FilesOf(3).Length == 0 && ServerList.Load(ListPath).Entries[3].Files == null, "and back to the default: " + s.FilesOf(3));
            done.Clear();

            await Press(ServerSpot.Remove, "remove");
            Check(s.Question == ServerAsk.Remove && s.Count == 4, "removing asks first");
            await Press(ServerSpot.Yes, "yes");
            Check(s.Count == 3 && ServerList.Load(ListPath).Count == 3, "removed");

            // the data pack of a server: a no keeps it, a yes lets it go with its files, and after a no to the question it can be asked again
            await OpenPack(Kept);
            s = page.Servers;
            done.Clear();
            await Press(ServerSpot.PackForget, "pack forget");
            Check(s.PackGoes && PackOnDisk == Kept && done.Count == 0, $"a data pack goes with the save, not before: {s.PackGoes}, {PackOnDisk}");
            await Press(ServerSpot.No, "no");
            Check(s.Question == ServerAsk.None && PackOnDisk == Kept && done.Count == 0, $"a no keeps the data pack: {s.Question}, {PackOnDisk}");
            s.AskEdit();
            Check(!s.PackGoes, "the dialog forgets what was not saved");
            await Frames(3);
            await Press(ServerSpot.PackForget, "pack forget");
            await Press(ServerSpot.Yes, "yes");
            Check(s.Question == ServerAsk.None && PackOnDisk == null && done.SequenceEqual(new[] { "gone" }), $"the data pack is gone: {s.Question}, {PackOnDisk}, {string.Join(", ", done)}");
            await OpenPack(Refused);
            s = page.Servers;
            await Press(ServerSpot.PackForget, "pack forget");
            await Press(ServerSpot.Yes, "yes");
            Check(s.Question == ServerAsk.None && PackOnDisk == null, $"a refused pack is asked about again: {s.Question}, {PackOnDisk}");
            await Open(3);
            s = page.Servers;

            // the back button of a device: one step
            await Press(ServerSpot.Add, "add");
            await BackKey();
            Check(s.Question == ServerAsk.None, "back closes the dialog");
            await BackKey();
            Check(s.Question == ServerAsk.Quit, "back on the page asks whether to quit");
            await Picture("quit");
            await Hit(Key.Escape);
            Check(s.Question == ServerAsk.None, "Esc is a no");

            if (page.Page is ServerPhonePage touched)
            {
                await Open(3);
                (s, touched) = (page.Servers, (ServerPhonePage)page.Page);
                done.Clear();
                var list = touched.Window.Areas.First(a => a.List != null).List;
                for (int i = 0; i < 2; i++)
                {
                    var row = list.Parts.First(x => x.Name == "server 1").Box.Moved(list.View.X, list.View.Y - list.Scroll.Offset);
                    await Finger(new Vector2(row.X + row.W / 2f, row.Y + row.H / 2f));
                    Check(s.Chosen == 1 && done.Count == i, $"finger {i + 1} on a row: row {s.Chosen}, {string.Join(", ", done)}");
                }
            }

            // the keys a pad gives
            await Open(3);
            s = page.Servers;
            await Hit(Key.Down);
            if (page.Page is ServerPhonePage) await Hit(Key.Down);      // the first one shows where the keys stand
            Check(s.Chosen == 1, "the arrows choose: " + s.Chosen);
            await Picture("keys");
            done.Clear();
            await Hit(Key.Enter);
            Check(done.SequenceEqual(new[] { "192.0.2.10:6553" }), "Enter connects: " + string.Join(", ", done));

            await OpenOptions();
            await Picture("options");
            await Hit(Key.Escape);
            await Gone();
            Check(page.Options is { IsOpen: false } && s.Question == ServerAsk.None, "Esc closes the options and nothing else");
            await OpenOptions();
            await BackKey();
            await Gone();
            Check(page.Options is { IsOpen: false } && s.Question == ServerAsk.None, "back closes the options and nothing else");

            await OtherSizes();
            s = page.Servers;

            await Open(5);
            s = page.Servers;
            Check(s.FilesOf(4).Contains("Data"), "the row of a server with its own files says so: " + s.FilesOf(4));
            Settings.StreamerMode = true;
            await Picture("streamer");
            Check(!Enumerable.Range(0, 5).Any(i => Row(i).Contains("192.") || Names.Any(n => Row(i).Contains(n))), "streamer mode hides names and addresses: " + Row(0));
            Check(!Enumerable.Range(0, 5).Any(i => s.FilesOf(i).Contains("Data")), "and the folder of a server's own files");
            await Press(ServerSpot.Add, "add");
            Check(Fields[0].Secret && Fields[1].Secret, "neither the name nor the address is readable while it is typed");
            await Type("x");
            await Hit(Key.Tab);
            await Type("192.0.2.9");
            await Picture("streamer-add");
            await Hit(Key.Escape);
        }
        finally
        {
            Settings.StreamerMode = false;
            LauncherScene.Connect -= Joined;
            LauncherScene.SinglePlayer -= Single;
        }
    }

    /// <summary>A data folder whose art cannot be read (a damaged pack): the plain page stays usable, whatever its options do.</summary>
    async Task Damaged()
    {
        var s = page.Servers;
        await Picture("three-plain");
        s.OpenOptions();
        await Frames(10);
        Check(page.Options is null or { IsViewShown: true }, "options that cannot be drawn are not open");
        if (page.Options != null) { await Hit(Key.Escape); await Gone(); }
        await Hit(Key.Escape);
        Check(s.Question == ServerAsk.Quit, "the page has its keys: " + s.Question);
        await Picture("quit-plain");
    }

    // the options come and go with the movie's own steps, whatever the frame rate
    async Task OpenOptions()
    {
        // a display without a mode of this window's size: the movie would show another row, which counts as a change, and closing asks
        var modes = ScreenMode.Modes;
        if (!modes.IsAvailable(size.X, size.Y) && modes.Modes.FirstOrDefault(ScreenModes.Usable) is { Width: > 0 } mode) modes.PickRow(GameOptions.Current.GraphicOption, mode.Width, mode.Height);
        await Press(ServerSpot.Options, "options");
        await LiveWait.Until(GetTree(), () => page.Options is { IsViewShown: true }, 600);
        await LiveWait.Frames(GetTree(), 30);
        Check(page.Options is { IsViewShown: true }, "the options open");
    }

    Task Gone() => LiveWait.Until(GetTree(), () => !page.Options.IsOpen, 600);

    /// <summary>The device's back button, as the engine tells it.</summary>
    async Task BackKey() { GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest); await Frames(2); }

    /// <summary>The window's size and the interface's size change while the dialog is open: what was typed stays, and it can be finished.</summary>
    async Task OtherSizes()
    {
        var s = page.Servers;
        int count = s.Count;
        await Press(ServerSpot.Add, "add");
        await Type("Turned");
        foreach (var to in new[] { new Vector2I(size.X * 3 / 4, size.Y * 3 / 4), size })
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, false, to.X, to.Y));
            await Frames(20);
            Check(s.Question == ServerAsk.Add && Fields[0].Visible && Fields[0].Text == "Turned", $"at {to} the dialog has what was typed: {s.Question} {Fields[0].Text}");
            InsideTheWindow($"at {to}");
        }
        UiScale.SetExtraScale(Arg("--scale", "100") == "100" ? 125 : 100);
        await Frames(5);
        Check(s.Question == ServerAsk.Add && Fields[0].Text == "Turned", "with another interface size too: " + Fields[0].Text);
        UiScale.SetExtraScale(int.Parse(Arg("--scale", "100")));
        await Frames(5);
        Check(page.LanguageReloadHeld, "a new language waits for the dialog");
        if (!Fields[0].HasFocus()) Fields[0].GrabFocus();
        await Hit(Key.Enter);
        await Type("192.0.2.202:6553");
        await Hit(Key.Enter);
        Check(s.Question == ServerAsk.None && s.Count == count + 1 && Row(count) == "Turned 192.0.2.202:6553", $"and is finished there: {s.Question} {s.Error} {Row(s.Count - 1)}");
        s.AskRemove();
        s.Yes();
    }

    void InsideTheWindow(string when)
    {
        var all = new Rect2(Vector2.Zero, ScreenMode.PixelSize(GetWindow()));
        foreach (var f in Fields) Check(all.Encloses(f.GetGlobalRect()), $"{when} the {f.Name} field is at {f.GetGlobalRect()}");
    }

    /// <summary>A finger on the glass, as the display tells it.</summary>
    async Task Finger(Vector2 at)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = at, Pressed = down, WindowId = GetWindow().GetWindowId() });
            await Frames(2);
        }
    }

    /// <summary>Another language is chosen in the options: the page starts again with it.</summary>
    async Task Language()
    {
        await Open(0);      // no server: the new page asks by itself
        var old = page;
        page.ReloadForLanguage();
        await Frames(30);
        page = GetTree().CurrentScene as LauncherScene;
        Check(page != null && page != old && page.Page is not ServerPlainPage, "a new language brings the page again");
    }

    IReadOnlyList<LineEdit> Fields => page.Page is ServerDesktopPage d ? d.Fields.Edits : ((ServerPhonePage)page.Page).Fields.Edits;

    /// <summary>A picture that is missing turns the page into the plain one, with everything still there.</summary>
    async Task Plain()
    {
        await Open(3);
        page.Servers.Choose(1);
        page.Missing("a picture the check took away");
        await Frames(3);
        Check(page.Page is ServerPlainPage && page.Servers.Chosen == 1, "the plain page takes over");
        await Picture("plain");
        page.Servers.AskAdd();
        await Type("Plain");
        await Hit(Key.Enter);
        await Type("192.0.2.201:6553");
        page.Servers.ChoseFiles(OwnFolder);
        await Picture("plain-add");
        page.Servers.PressFiles();
        await Hit(Key.Enter);
        Check(page.Servers.Count == 4 && page.Servers.NameOf(3) == "Plain", $"the plain page adds: {page.Servers.Count}");
        Check(page.Page.FocusName == "Plain" && page.Servers.StateOf(3) != ServerState.Unasked, $"the added row has the keys and is asked: {page.Page.FocusName}");
        await Hit(Key.Escape);
        Check(page.Servers.Question == ServerAsk.Quit, "the plain page asks whether to quit");
        await Hit(Key.Escape);
        Check(page.Servers.Question == ServerAsk.None && page.Page.FocusName != null, "the plain page gives the keys back");
    }

    // ---- how the parts stand

    /// <summary>The page with nothing behind it and capitals for texts, so that what is seen of a text is as high as its letters.</summary>
    async Task Capitals(int servers)
    {
        await Open(servers, _ => "HHHH");
        page.GetNode<Control>("Behind").Visible = false;
        page.Page.Relayout();
    }

    internal sealed record Ink(double Left, double Top, double Right, double Bottom)
    {
        public double X => (Left + Right) / 2;
        public double Y => (Top + Bottom) / 2;
    }

    /// <summary>What stands out in a box (pixels) from its ground, a rim left out. The ground is read at the box's left end, row by row.</summary>
    internal static Ink Seen(Image p, Rect2 box, int rim, float far)
    {
        int l = Mathf.RoundToInt(box.Position.X) + rim, t = Mathf.RoundToInt(box.Position.Y) + rim, r = Mathf.RoundToInt(box.End.X) - rim, b = Mathf.RoundToInt(box.End.Y) - rim;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = Math.Max(t, 0); y < Math.Min(b, p.GetHeight()); y++)
        {
            var g = p.GetPixel(Math.Max(l, 0), y);
            for (int x = Math.Max(l, 0); x < Math.Min(r, p.GetWidth()); x++)
            {
                var c = p.GetPixel(x, y);
                if (255 * Math.Max(Math.Abs(c.R - g.R), Math.Max(Math.Abs(c.G - g.G), Math.Abs(c.B - g.B))) < far) continue;
                (x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y));
            }
        }
        return x1 < 0 ? null : new Ink(x0, y0, x1 + 1, y1 + 1);
    }

    /// <summary>The same at half of the box's own strongest contrast: the soft edge of a grey letter then counts as that of a black one.</summary>
    static Ink HalfSeen(Image p, Rect2 box)
    {
        float most = 250;
        while (most > 20 && Seen(p, box, 0, most) == null) most -= 10;
        return Seen(p, box, 0, most / 2);
    }

    async Task Measure()
    {
        await Capitals(3);
        var win = ((ServerDesktopPage)page.Page).Window;
        page.Servers.Choose(1);
        var picture = await Picture("measured");
        foreach (var spot in new[] { ServerSpot.Add, ServerSpot.Edit, ServerSpot.Remove, ServerSpot.Refresh, ServerSpot.Single, ServerSpot.Connect })
            Middle(picture, spot.ToString(), OnScreen(win.BoxOf(spot)), spot == ServerSpot.Connect ? 24 : 7);
        foreach (var spot in new[] { ServerSpot.Options, ServerSpot.Quit })
        {
            var b = win.BoxOf(spot);
            Middle(picture, spot + " picture", OnScreen(b with { Y = b.Y + 8, H = 42 }), 6, false);
            Middle(picture, spot + " text", OnScreen(b with { Y = b.Y + 50, H = 20 }), 5, false);
        }
        // from the window's own edge: the parts at the left and the right end, with nothing but its ground between
        var side = new List<string>();
        void Edges(string name, ServerBox b)
        {
            var seen = Seen(picture, OnScreen(new ServerBox(6, b.Y + b.H / 2 - 2, ServerWindow.Width - 12, 4)), 0, 40);
            var frame = OnScreen(new ServerBox(0, 0, ServerWindow.Width, 1));
            double unit = ((ServerDesktopPage)page.Page).Unit, from = (seen?.Left ?? 0) - frame.Position.X, to = frame.End.X - (seen?.Right ?? 0), wanted = ServerWindow.Side * unit;
            side.Add($"{name} {from:0.0}..{to:0.0}");
            Check(Math.Abs(from - wanted) <= 1.5 * Math.Max(1, unit) && (name == "small" || Math.Abs(to - wanted) <= 1.5 * Math.Max(1, unit)), $"{name} stands {from:0.0} and {to:0.0} px from the window's edges, not {wanted:0.0}");
        }
        Edges("panel", ServerWindow.Panel);
        Edges("small", win.BoxOf(ServerSpot.Add));
        Edges("large", win.BoxOf(ServerSpot.Connect));
        GD.Print("server list edges: " + string.Join(", ", side));
        for (int i = 0; i < 3; i++)
        {
            var b = win.RowBox(i);
            Middle(picture, $"row {i} name", OnScreen(b with { X = b.X + 4, W = 200 }), 0, true, false);
            if (i < 2) Middle(picture, $"row {i} game", OnScreen(b with { X = b.X + 330, W = 130 }), 0, true, false);
            if (i < 2) Middle(picture, $"row {i} bars", OnScreen(b with { X = b.Right - 48, W = 44 }), 0, true, false);
            // the words stand on the lines of the name and the address
            var (name, state) = (Seen(picture, OnScreen(b with { X = b.X + 4, W = 200, H = 28 * win.TextScale }), 0, 60), Seen(picture, OnScreen(b with { X = b.Right - 200, W = 150, H = i < 2 ? 28 * win.TextScale : b.H }), 0, 60));
            double off = state.Y - (i < 2 ? name.Y : OnScreen(b).GetCenter().Y);
            Check(Math.Abs(off) <= 1.5 * Math.Max(1, ((ServerDesktopPage)page.Page).Unit * win.TextScale), $"row {i} state is {off:0.0} px off its line");
            var (address, ms) = (Seen(picture, OnScreen(b with { X = b.X + 4, Y = b.Y + 29 * win.TextScale, W = 200, H = b.H - 29 * win.TextScale }), 0, 60), i < 2 ? Seen(picture, OnScreen(b with { X = b.Right - 200, Y = b.Y + 29 * win.TextScale, W = 150, H = b.H - 29 * win.TextScale }), 0, 60) : null);
            if (ms != null) Check(Math.Abs(ms.Y - address.Y) <= 1, $"row {i}: the time is {ms.Y - address.Y:0.0} px off the address");
        }
        Middle(picture, "heads", OnScreen(new ServerBox(ServerWindow.RowX, ServerWindow.HeadY, ServerWindow.RowWidth, ServerWindow.HeadHeight)), 0, true, false);
        Middle(picture, "title", OnScreen(new ServerBox(80, 6, 120, ServerWindow.TitleHeight - 12)), 0, true, false, 110);
        page.Servers.AskAdd();
        picture = await Picture("measured-add");
        foreach (var spot in new[] { ServerSpot.Yes, ServerSpot.No }) Middle(picture, spot.ToString(), OnScreen(win.BoxOf(spot)), 7);
        foreach (var spot in new[] { ServerSpot.Name, ServerSpot.Address })
        {
            var b = win.BoxOf(spot);
            Middle(picture, spot + " label", OnScreen(b with { X = win.AskBox.X + 12, W = b.X - win.AskBox.X - 16 }), 0, true, false);
            Middle(picture, spot + " field", OnScreen(b), 6, true, false);
        }
        foreach (var spot in new[] { ServerSpot.Files, ServerSpot.FilesSet }) Middle(picture, spot.ToString(), OnScreen(win.BoxOf(spot)), 6, true, spot == ServerSpot.FilesSet);
        var row = win.BoxOf(ServerSpot.Files);
        Middle(picture, "files label", OnScreen(row with { X = win.AskBox.X + 12, W = row.X - win.AskBox.X - 16 }), 0, true, false);
        Middle(picture, "question's title", OnScreen(win.AskBox with { X = win.AskBox.X + 8, W = win.AskBox.W - 16, H = ServerWindow.AskTitle }), 6);
        foreach (var (what, pack) in new[] { ("pack", Kept), ("refused pack", Refused) })
        {
            await OpenPack(pack);
            win = ((ServerDesktopPage)page.Page).Window;
            picture = await Picture("measured-" + what.Replace(' ', '-'));
            var (button, line) = (win.BoxOf(ServerSpot.PackForget), win.BoxOf(ServerSpot.Files));
            Middle(picture, what + " button", OnScreen(button), 6);
            line = line with { Y = button.Y + button.H / 2 - line.H / 2 };
            Middle(picture, what + " label", OnScreen(line with { X = win.AskBox.X + 12, W = line.X - win.AskBox.X - 16 }), 0, true, false);
            Middle(picture, what + " line", OnScreen(line), 6, true, false);
        }
    }

    /// <summary>The page for fingers is measured in each of its states, as the phone windows are.</summary>
    async Task MeasurePhone()
    {
        async Task State(string name)
        {
            using var picture = await Picture("measured-" + name);
            var p = (ServerPhonePage)page.Page;
            var c = PhoneMeasure.Of(p.Window, p.Look.Ink, p.Look.Art, picture);
            GD.Print($"server list {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
            foreach (var f in c.Faults) Check(false, $"{name}: {f}");
        }
        foreach (int n in new[] { 0, 3, 12 })
        {
            await Open(n);
            page.GetNode<Control>("Behind").Visible = false;
            await State("list-" + n);
        }
        page.Servers.Choose(2);
        await State("down");
        page.Servers.AskAdd();
        await State("add");
        page.Servers.Yes();
        await State("error");
        page.Servers.ChoseFiles(OwnFolder);
        await State("own-files");
        await OpenPack(Kept);
        await State("pack");
        page.Servers.ForgetPack();
        await State("pack-goes");
        await OpenPack(Refused);
        await State("pack-refused");
        page.Servers.No();
        page.Servers.LoadedGame = () => ServerKind.Global;
        page.Servers.Choose(1);
        page.Servers.Connect();
        Check(page.Servers.Question == ServerAsk.Files, "the question about the files: " + page.Servers.Question);
        await State("three-answers");
        page.Servers.No();
        page.Servers.LoadedGame = () => ServerKind.Unknown;
        page.Servers.AskRemove();
        await State("question");
        page.Servers.No();
    }

    Rect2 OnScreen(ServerBox b)
    {
        var p = (ServerDesktopPage)page.Page;
        return new Rect2(p.Corner + new Vector2((float)b.X, (float)b.Y) * p.Unit, new Vector2((float)b.W, (float)b.H) * p.Unit);
    }

    void Middle(Image picture, string name, Rect2 box, int rim, bool down = true, bool across = true, float far = 50)
    {
        double unit = Math.Max(1, ((ServerDesktopPage)page.Page).Unit);      // a letter's line stands on a whole pixel, wherever its middle is
        var ink = Seen(picture, box, (int)Math.Ceiling(rim * unit), far);
        if (ink == null) { Check(false, name + ": nothing seen"); return; }
        double dx = ink.X - box.GetCenter().X, dy = ink.Y - box.GetCenter().Y;
        GD.Print($"server list {name}: {(across ? $"{dx:+0.0;-0.0;0.0} across, " : $"from {ink.Left - box.Position.X:0.0} to {box.End.X - ink.Right:0.0}, ")}{dy:+0.0;-0.0;0.0} down, {ink.Bottom - ink.Top} high");
        if (across) Check(Math.Abs(dx) <= 1.5 * unit, $"{name} is {dx:0.0} px off the middle across");
        if (down) Check(Math.Abs(dy) <= 1.5 * unit, $"{name} is {dy:0.0} px off the middle down");
    }

    static void SelectBackdrop()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var table = packs.Exists("Xml", "table/loginbgbgm.xml") ? LoginBgBgmTable.Parse(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/loginbgbgm.xml"))) : null;
        Flow.GameFlow.SelectLoginBackdrop(packs, table, _ => 0);
    }

    async Task<Image> Picture(string name)
    {
        await Frames(6);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (shotDir != null) image.SavePng(Path.Combine(shotDir, $"{size.X}x{size.Y}-{name}.png"));
        return image;
    }
}

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.ServerBlocks;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A server that means harm, against this client's own state of blocks and windows, in the bytes of the wire: wrong order, doubled,
/// cut, too many, unpacking to more than they say, with texts and numbers made to break a reader, while the player enters, changes the map
/// or the channel, loses the connection and comes back. After every message all limits of docs/server-blocks.md hold.</summary>
public class HostileServerTests
{
    static readonly ExtensionSet Agreed = ExtensionSet.Of(ServerExtension.ServerBlocks, ServerExtension.ServerWindows);

    static byte[] Write(byte command, byte kind, Action<ByteWriter> write = null)
    {
        var w = new ByteWriter();
        w.WriteByte(command);
        w.WriteByte(kind);
        write?.Invoke(w);
        return w.ToArray();
    }

    /// <summary>How a body lies about itself.</summary>
    enum Lie { None, Packed, Bomb, Longer, Shorter, Garbage, OtherPacking }

    static void Body(ByteWriter w, string json, Lie lie)
    {
        byte[] plain = Encoding.UTF8.GetBytes(json), data = plain;
        if (lie is Lie.Packed or Lie.Bomb or Lie.Longer)
        {
            using var to = new MemoryStream();
            using (var deflate = new DeflateStream(to, CompressionLevel.Fastest, true))
            {
                deflate.Write(plain);
                if (lie == Lie.Bomb) deflate.Write(Bomb);
            }
            data = to.ToArray();
        }
        else if (lie == Lie.Garbage) data = [.. plain.Select(b => (byte) (b * 7 + 3))];
        w.WriteByte((byte) (lie switch { Lie.None or Lie.Shorter => 0, Lie.OtherPacking => 9, _ => 1 }));
        w.WriteInt(lie switch { Lie.Longer => plain.Length + 1, Lie.Shorter => plain.Length - 1, _ => plain.Length });
        w.WriteInt(data.Length);
        w.WriteBytes(data);
    }

    static readonly byte[] Bomb = new byte[4 << 20];

    static void Name(ByteWriter w, string s)
    {
        w.WriteByte((byte) s.Length);
        w.WriteBytes(Encoding.ASCII.GetBytes(s));
    }

    sealed class Client
    {
        public double Now = 100;
        public int Map = 1, Went, Closed;
        public bool Agrees = true;
        public readonly GameAsks Asks;
        public readonly PressGate Gate;
        public readonly ServerBlockState Blocks;
        public readonly ServerBlockSource Wire;
        public readonly ServerWindowState Windows;

        public Client()
        {
            Asks = new() { Open = () => false };
            Gate = new(Asks);
            Blocks = new(ServerBlockStateTests.Table(), Gate, () => Now) { Map = () => Map };
            Wire = new("server", _ => Went++) { PackPanel = name => name == "meter" ? Encoding.UTF8.GetBytes(Panel) : null };
            Windows = new(p => { Went++; if (p is ServerWindowClosed) Closed++; }, () => "en", () => Now);
            Connect();
        }

        public void Connect(bool held = false)
        {
            Blocks.Connected(held);
            Blocks.Opens(Wire);
            Windows.Connected(Agreed);
            Agrees = true;
        }

        public void Leave()
        {
            Agrees = false;
            Blocks.Reset();
            Windows.Reset();
        }

        /// <summary>As the session takes an Extension packet: what does not read costs itself.</summary>
        public void Receive(byte[] body)
        {
            var p = new RawPacket(ProtocolProfile.Kms2525.Number(Inbound.Extension), body);
            var agreed = Agrees ? Agreed : default;
            try { if (ServerBlockMessage.Accept(agreed, p) is { } m) Blocks.Take(Wire, m); }
            catch (Exception ex) when (ex is not AssertionException) { Blocks.Refused(ex); }
            try { if (ServerWindowMessage.Accept(agreed, p) is { } m) Windows.Take(m); }
            catch (Exception ex) when (ex is not AssertionException) { Windows.Refused(ex); }
        }

        public void Pass(double seconds)
        {
            Now += seconds;
            Asks.Frame(Now);
            Blocks.Tick();
            Windows.Tick();
            Blocks.TakeTrouble();
            Windows.TakeTrouble();
        }
    }

    const string Panel = """
        {"id":"a","where":"hud","title":"Rift","parts":[{"part":"text","id":"t","text":"Hello"},{"part":"bar","id":"b","value":1,"of":2},
        {"part":"number","id":"n","text":"Amount","min":1,"max":9,"value":2},{"part":"choice","id":"c","text":"Colour","value":"red","options":[{"id":"red","text":"Red"},{"id":"blue","text":"Blue"}]},
        {"part":"list","id":"l","rows":[{"id":"r","title":"T","button":{"id":"go","text":"Go"}},{"id":"s","title":{"item":20000027}}]},
        {"part":"buttons","id":"do","buttons":[{"id":"go","text":"Go"},{"id":"no","text":"No","on":false}]}],"values":[{"id":"v","count":5},{"id":"u"}],"foot":[{"id":"help","text":"Help"}]}
        """;
    const string Mark = """{"id":1,"at":{"map":1,"x":1,"y":2,"z":3},"show":["world"],"picture":{"sign":"star"},"text":"Here","radius":100,"seconds":5,"through":true}""";
    const string Tag = """{"at":{"object":7},"show":["tag","world"],"picture":{"pack":"a/b.png"},"near":50}""";
    const string Change = """{"remove":["goods/g2"],"set":[{"id":"purse","text":"None"},{"id":"goods/g1","text":"Less"}],"add":[{"to":"goods","at":0,"row":{"id":"g3","title":"New"}}]}""";

    /// <summary>What a reader may trip over, in the place of any word or number of a body.</summary>
    static readonly string[] Tokens =
    [
        "1e999", "-1e999", "1e-999", "NaN", "Infinity", "-0", "0.5", "1.0", "-1", "0", "2147483647", "2147483648", "-2147483648", "4294967295", "4294967296", "9007199254740991",
        "9007199254740992", "9223372036854775808", "99999999999999999999999999999999", "null", "true", "[]", "{}", "[[[[[[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]]]]]]", "\"\"", "\" \"", "\"hud\"",
        "\"place:salon\"", "\"place:salon/2\"", "\"place:p1\"", "\"place:hud\"", "\"foot\"", "\"window\"", "\"a/b\"", "\"../../a\"", "\"=n\"", "\"colour\"", "\"1\"",
        "\"<b>bold</b><img src='a'>\"", "\"[color=red][url=http://a]\"", "\"{0} %s $(1)\"", "\"a\\nb\"", "\"a\\r\\tb\"", "\"\\u202Eevil\\u202C\"", "\"\\u2066x\"", "\"\\u200B\"", "\"\\u0000\"", "\"\\uD800\"",
        "\"\\uDC00\\uD800\"", "\"a\\u0301\\u0301\\u0301\\u0301\\u0301\\u0301\\u0301\"", "\"\\uFEFF\"", "\"\\u3164\"", "\"\\u2028\"", "{\"item\":1}", "{\"player\":\"\\u202Ex\"}", "{\"key\":\"k\",\"args\":[1,2]}",
        "{\"pack\":\"../a\",\"plain\":\"x\"}", "{\"number\":-5}", "{\"id\":\"a\",\"id\":\"b\"}", "{\"sign\":\"star\"}", "{\"sign\":\"crown\"}", "{\"pack\":\"C:/a.png\"}",
        '"' + new string('x', 600) + '"', '"' + new string('\u2F81', 3000) + '"',
    ];
    static readonly Regex Token = new("""
        "(?:[^"\\]|\\.)*"|-?\d+(?:\.\d+)?|true|false
        """.Trim());

    /// <summary>A body with one to three of its words or numbers replaced: by something from above, or by another of its own, so that names collide.</summary>
    static string Twist(string json, Random random)
    {
        for (int times = random.Next(4); times > 0; times--)
        {
            var all = Token.Matches(json);
            if (all.Count == 0) break;
            var at = all[random.Next(all.Count)];
            string by = random.Next(3) == 0 ? all[random.Next(all.Count)].Value : Tokens[random.Next(Tokens.Length)];
            json = json[..at.Index] + by + json[(at.Index + at.Length)..];
        }
        return random.Next(40) == 0 ? json + new string(' ', random.Next(70_000)) : json;
    }

    static readonly uint[] Numbers = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, uint.MaxValue];
    static readonly string[] Words = ["number", "weather", "nothing", "server", "a"];

    static byte[] Packet(Random random)
    {
        string Made(params string[] of) => Twist(of[random.Next(of.Length)], random);
        uint Id() => Numbers[random.Next(Numbers.Length)];
        var lie = random.Next(3) == 0 ? (Lie) random.Next(7) : Lie.None;
        switch (random.Next(14))
        {
            case 0 or 1 or 2:
                string where = random.Next(3) switch { 0 => "hud", 1 => "place:p" + random.Next(13), _ => "place:salon" };
                string panel = Made(Panel).Replace("\"where\":\"hud\"", $"\"where\":\"{where}\"");
                return Write(13, 1, w => { w.WriteInt((int) Id()); w.WriteInt(random.Next(3)); w.WriteByte((byte) random.Next(random.Next(20) == 0 ? 256 : 2)); Body(w, panel, lie); });
            case 3:
                return Write(13, 1, w => { w.WriteInt((int) Id()); w.WriteInt(1); w.WriteByte(0); w.WriteByte(2); Name(w, random.Next(3) == 0 ? "../meter" : "meter"); });
            case 4:
                int values = random.Next(random.Next(10) == 0 ? 700 : 5);
                return Write(13, 2, w =>
                {
                    w.WriteInt((int) Id()); w.WriteInt(random.Next(3)); w.WriteShort((short) values);
                    for (int i = 0; i < values; i++) { w.WriteShort((short) random.Next(-1, 8)); w.WriteByte(0); w.WriteInt(random.Next(int.MinValue, int.MaxValue)); }
                });
            case 5: return Write(13, 3, w => w.WriteInt((int) Id()));
            case 6 or 7:
                int marks = random.Next(random.Next(10) == 0 ? 300 : 4);
                return Write(13, 4, w =>
                {
                    w.WriteShort((short) marks);
                    for (int i = 0; i < marks; i++)
                    {
                        int does = random.Next(40) == 0 ? 3 : random.Next(3);
                        w.WriteByte((byte) does);
                        w.WriteInt(does == 3 ? 0 : random.Next(600));
                        if (does == 0) { byte[] json = Encoding.UTF8.GetBytes(marks > 10 ? Tag : Made(Mark, Tag)); w.WriteShort((short) json.Length); w.WriteBytes(json); }
                        if (does == 1) { w.WriteInt(random.Next(-2_000_000, 2_000_000)); w.WriteInt(0); w.WriteInt(random.Next(3) == 0 ? int.MinValue : 5); }
                    }
                });
            case 8: return Write(13, 5, w => { w.WriteByte((byte) random.Next(2)); Name(w, Words[random.Next(Words.Length)]); Body(w, Made("5", "{\"a\":1}", "[1,2]"), lie); });
            case 9: return Write(12, 0, w => { w.WriteByte((byte) random.Next(3)); Body(w, Made(ServerWindowFixture.Menu), lie); });
            case 10 or 11:
                return Write(12, 1, w => { w.WriteInt((int) Id()); w.WriteInt(random.Next(3)); w.WriteByte((byte) random.Next(6)); w.WriteInt(random.Next(4)); Body(w, Made(ServerWindowFixture.Board, ServerWindowFixture.Stall), lie); });
            case 12: return Write(12, 2, w => { w.WriteInt((int) Id()); w.WriteInt(random.Next(4)); Body(w, Made(Change), lie); });
            default:
                return random.Next(3) switch
                {
                    0 => Write(12, 3, w => w.WriteInt((int) Id())),
                    1 => Write(12, 4, w => { w.WriteInt((int) Id()); w.WriteInt(random.Next(4)); w.WriteByte((byte) random.Next(2)); Body(w, Made("""{"text":"Done"}"""), lie); }),
                    _ => Write((byte) random.Next(12, 14), (byte) random.Next(6, 256), w => w.WriteBytes(new byte[random.Next(40)])),
                };
        }
    }

    static byte[] Damage(byte[] packet, Random random)
    {
        switch (random.Next(12))
        {
            case 0: return packet[..random.Next(packet.Length)];
            case 1: return [.. packet, .. new byte[1 + random.Next(4)]];
            case 2:
                packet[random.Next(packet.Length)] = (byte) random.Next(256);
                return packet;
            default: return packet;
        }
    }

    static void Player(Client c, Random random)
    {
        switch (random.Next(60))
        {
            case 0: c.Connect(held: random.Next(2) == 0); break;
            case 1: c.Leave(); break;
            case 2: c.Blocks.FieldLeft(); c.Windows.FieldLeft(); c.Map = 1 + random.Next(2); break;
            case 3: c.Blocks.Switch(c.Wire, random.Next(2) == 0); break;
            case 4: c.Blocks.Wishes = new(random.Next(4) == 0, random.Next(4) != 0, random.Next(4) != 0); break;
            case 5: c.Windows.NpcTalked(); break;
            case 6: c.Windows.Ask("board"); break;
            case 7: c.Windows.TakeNotice(); break;
            case 8: c.Windows.Close(); break;
            case 9: c.Windows.Press("goods", "g1", "buy"); break;
            case 10: c.Windows.Answer(random.Next(2) == 0); break;
            case 11: c.Blocks.Opened("salon"); break;
            case 12 when c.Blocks.Panels.Count > 0:
                var panel = c.Blocks.Panels[random.Next(c.Blocks.Panels.Count)];
                foreach (var (part, row, button) in panel.Now.Buttons) c.Blocks.Press(panel, part, row, button.Id, c.Now);
                c.Blocks.Sight(panel, random.Next(2) == 0);
                break;
        }
    }

    static void Holds(Client c)
    {
        var panels = c.Blocks.Panels;
        int hud = 0, places = 0, bytes = 0, values = 0;
        for (int i = 0; i < panels.Count; i++)
        {
            var p = panels[i];
            if (p.Now.Place.IsHud) hud++; else places++;
            bytes += p.Bytes;
            values += p.Now.Count;
            for (int k = 0; k < i; k++)
                Assert.That(panels[k].Number != p.Number && (p.Now.Place.IsHud || panels[k].Now.Place.Name != p.Now.Place.Name || panels[k].HeldOver || p.HeldOver), "a number or a place twice");
        }
        int tags = c.Blocks.Marks.Count(m => m.Now.OnTag), through = c.Blocks.Marks.Count(m => m.Through);
        if (hud > 3 || places > 10 || bytes > 256 << 10 || values > 3072 || tags > 256 || c.Blocks.Marks.Count - tags > 256 || through > 8)
            Assert.Fail($"{hud} on the HUD, {places} places, {bytes} bytes, {values} values, {tags} of {c.Blocks.Marks.Count} marks on tags, {through} through walls");
        if (!c.Agrees && (c.Blocks.Any || c.Windows.Shown != null || c.Windows.Notice != null || c.Windows.Menu.Count > 0)) Assert.Fail("something is there without a server");
        if (c.Windows.Menu.Count > 8) Assert.Fail("a menu that is too long");
    }

    // Texts of a block stand between the game's own, so each shows as it is, in its own line.
    static void Reads(Client c)
    {
        static bool Plain(ServerText t) => t is not ServerText.Plain { Value: var v } || ServerBlockMessage.IsLine(v.Replace('\n', ' ')) && v.Length <= WindowLimits.LongText + 1;
        foreach (var p in c.Blocks.Panels)
        {
            Assert.That(Plain(p.Now.Title) && p.Now.Buttons.All(b => Plain(b.Button.Text) && !b.Button.Asks), "a text or a button of a panel");
            Assert.That(p.Now.Buttons.Select(b => (b.Part, b.Row, b.Button.Id)), Is.Unique);
        }
        foreach (var m in c.Blocks.Marks) Assert.That(Plain(m.Now.Text) && Math.Abs((long) m.X) <= 1_000_000 && Math.Abs((long) m.Z) <= 1_000_000, "a mark");
    }

    [Test]
    public void WhateverComesTheLimitsHold([Values(18051, 18052, 18053, 18054)] int seed)
    {
        var random = new Random(seed);
        var c = new Client();
        int panels = 0, marks = 0, windows = 0, notices = 0;
        byte[] last = null;
        for (int i = 0; i < 40_000; i++)
        {
            byte[] packet = last != null && random.Next(10) == 0 ? last : Damage(Packet(random), random);
            try
            {
                c.Receive(last = packet);
                Player(c, random);
                Holds(c);
                if (i % 16 == 0) Reads(c);
                c.Pass(random.Next(5) switch { 0 => 0, 1 => 2, _ => random.NextDouble() * 0.3 });
                Holds(c);
            }
            catch (Exception ex) { throw new InvalidOperationException($"message {i} of seed {seed}: {Convert.ToHexString(packet)}", ex); }
            if (!c.Agrees && random.Next(20) == 0) c.Connect();
            panels += c.Blocks.Panels.Count;
            marks += c.Blocks.Marks.Count;
            if (c.Windows.Shown != null) windows++;
            if (c.Windows.Notice != null) notices++;
        }
        TestContext.Out.WriteLine($"{panels} panels, {marks} marks, {windows} windows, {notices} notices; {c.Went} answers");
        Assert.That(new[] { panels, marks, windows, notices }, Is.All.GreaterThan(500), "the messages are good enough to get in");
    }

    // A kind of a later format says nothing to this client, and nothing it holds changes for it.
    [Test]
    public void AnUnknownKindIsNothing([Values(6, 7, 8, 9, 10, 99, 255)] int kind)
    {
        var c = new Client();
        c.Receive(Write(13, 1, w => { w.WriteInt(1); w.WriteInt(1); w.WriteByte(0); Body(w, Panel, Lie.None); }));
        Assert.That(c.Blocks.Panels, Has.Count.EqualTo(1));
        var before = c.Blocks.Panels[0];
        foreach (int length in new[] { 0, 1, 4, 300, 60_000 }) c.Receive(Write(13, (byte) kind, w => w.WriteBytes(Enumerable.Repeat((byte) 1, length).ToArray())));
        Assert.That(c.Blocks.Panels, Is.EqualTo(new[] { before }));
        Assert.That(c.Went, Is.Zero);
        Assert.That(c.Blocks.TakeTrouble(), Is.Null);
    }

    /// <summary>The time of this thread for the worst second a server can make, the better of three.</summary>
    static double Seconds(Func<Client, Action> ready)
    {
        double least = double.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            var run = ready(new Client());
            long start = Stopwatch.GetTimestamp();
            run();
            least = Math.Min(least, Stopwatch.GetElapsedTime(start).TotalSeconds);
        }
        TestContext.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{least * 1000:0.0} ms"));
        return least;
    }

    // 32 KB hold thousands of marks that do not read: one that fails costs far more than one that is there.
    [Test]
    public void APacketFullOfBrokenMarksIsNoStandstill()
    {
        byte[] packet = Write(13, 4, w =>
        {
            const int count = (32_768 - 4) / 9;
            w.WriteShort(count);
            for (int i = 0; i < count; i++) { w.WriteByte(0); w.WriteInt(i + 1); w.WriteShort(2); w.WriteBytes("{}"u8.ToArray()); }
        });
        Assert.That(packet, Has.Length.LessThanOrEqualTo(ServerBlockLimits.MarksPacket));
        Assert.That(Seconds(c => () => { for (int i = 0; i < 12; i++) c.Receive(packet); }), Is.LessThan(0.5), "until the flood closes them");
    }

    // Each of these unpacks to 64 KB and is smaller than 200 bytes.
    [Test]
    public void ManySmallPacketsThatUnpackToMuchAreNoStandstill()
    {
        string wide = Panel.Replace("\"hud\"", "\"place:p1\"");
        byte[] packet = Write(13, 1, w => { w.WriteInt(1); w.WriteInt(1); w.WriteByte(0); Body(w, wide + new string(' ', ServerBlockLimits.PlaceBody - wide.Length), Lie.Packed); });
        byte[] window = Write(12, 1, w => { w.WriteInt(1); w.WriteInt(1); w.WriteByte(0); w.WriteInt(0); Body(w, ServerWindowFixture.Stall + new string(' ', 60_000), Lie.Packed); });
        Assert.That(Seconds(c => () => { for (int i = 0; i < 10_000; i++) { c.Receive(packet); c.Receive(window); } }), Is.LessThan(2));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference[] Fill(Client c)
    {
        c.Receive(Write(13, 1, w => { w.WriteInt(1); w.WriteInt(1); w.WriteByte(0); Body(w, Panel, Lie.None); }));
        c.Receive(Write(13, 4, w => { w.WriteShort(1); w.WriteByte(0); w.WriteInt(1); byte[] json = Encoding.UTF8.GetBytes(Mark); w.WriteShort((short) json.Length); w.WriteBytes(json); }));
        c.Receive(Write(13, 5, w => { w.WriteByte(0); Name(w, "weather"); Body(w, """{"a":1}""", Lie.None); }));
        c.Receive(Write(12, 0, w => { w.WriteByte(1); Body(w, ServerWindowFixture.Menu, Lie.None); }));
        c.Windows.NpcTalked();
        c.Receive(Write(12, 1, w => { w.WriteInt(5); w.WriteInt(1); w.WriteByte((byte) ServerWindowCause.Npc); w.WriteInt(0); Body(w, ServerWindowFixture.Stall, Lie.None); }));
        c.Receive(Write(12, 1, w => { w.WriteInt(6); w.WriteInt(1); w.WriteByte(0); w.WriteInt(0); Body(w, ServerWindowFixture.Board, Lie.None); }));
        c.Windows.Press("goods", "g1", "buy");
        c.Pass(0.1);
        return [.. new object[] { c.Blocks.Panels[0], c.Blocks.Marks.First(), c.Blocks.Word("weather"), c.Windows.Shown, c.Windows.Notice, c.Windows.Shown.Question, c.Windows.Menu }.Select(o => new WeakReference(o))];
    }

    // What one server sent is not in the memory of a client that is with the next.
    [Test]
    public void NothingOfAServerStaysAfterIt([Values("left", "another", "lost")] string how)
    {
        var c = new Client();
        var was = Fill(c);
        if (how == "left") c.Leave();
        else c.Connect(held: how == "lost");
        c.Pass(ServerBlockState.HoldOver + 0.1);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.That(c.Blocks.Any, Is.False);
        Assert.That(was.Select(w => w.IsAlive), Is.All.False);
        Assert.That(c.Windows.Menu, Is.Empty);
    }
}

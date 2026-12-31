using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The load of a server's pack, from a small web server that may be a hostile one (docs/server-data.md, "Address").</summary>
[TestFixture]
public class PackDownloadTests
{
    /// <summary>Serves a pack's folder; <see cref="Answer"/> may write something else to the line and say so.</summary>
    sealed class FileServer : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource end = new();
        public readonly ConcurrentQueue<string> Asked = new();
        public readonly ConcurrentQueue<string> Heads = new();
        public Func<string, NetworkStream, Task<bool>> Answer = (_, _) => Task.FromResult(false);
        readonly string folder;

        public FileServer(string folder)
        {
            this.folder = folder;
            listener.Start();
            _ = Task.Run(async () =>
            {
                try { while (true) _ = Serve(await listener.AcceptTcpClientAsync(end.Token)); }
                catch (Exception) { }
            });
        }

        public string Url => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/pack";

        async Task Serve(TcpClient client)
        {
            using var _ = client;
            try
            {
                var s = client.GetStream();
                using var read = new StreamReader(s, Encoding.ASCII, false, 1024, true);
                while (await read.ReadLineAsync(end.Token) is { Length: > 0 } line)
                {
                    string path = line.Split(' ')[1], head = line;
                    while (await read.ReadLineAsync(end.Token) is { Length: > 0 } more) head += "\n" + more;
                    Heads.Enqueue(head);
                    path = path["/pack/".Length..];
                    Asked.Enqueue(path);
                    if (await Answer(path, s)) return;
                    string file = Path.Combine(folder, path);
                    if (File.Exists(file)) await Send(s, File.ReadAllBytes(file));
                    else await s.WriteAsync("HTTP/1.1 404 No\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
                }
            }
            catch (Exception) { }     // the client has closed the line
        }

        public static async Task Send(NetworkStream s, byte[] body, int? told = null)
        {
            await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {told ?? body.Length}\r\n\r\n"));
            await s.WriteAsync(body);
        }

        public void Dispose() { end.Cancel(); listener.Stop(); }
    }

    string root;
    PackFolder folder;
    FileServer server;
    ServerPackStore store;
    string hash;

    [SetUp]
    public void Make()
    {
        store = new(root = Path.Combine(Path.GetTempPath(), "ms2-load-" + Guid.NewGuid().ToString("N")));
        folder = new PackFolder();
        for (int i = 0; i < 12; i++) folder.Add("Xml", $"table/{i}.xml", $"<table n=\"{i}\"/>");
        hash = folder.Open().Hash;
        server = new(folder.Dir);
    }

    [TearDown]
    public void Remove()
    {
        server.Dispose();
        folder.Dispose();
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    long Size => ServerPack.OfList(File.ReadAllBytes(Path.Combine(folder.Dir, "list.json"))).Size;
    ServerDataOffer Offer(long? size = null, string url = null) => new(hash, true, size ?? Size, "Garden", url ?? server.Url);

    PackDownload Load(ServerDataOffer offer = null, long free = long.MaxValue, double silence = 5, double window = 60)
    {
        offer ??= Offer();
        return new PackDownload(store, offer, ServerDataPlace.Of(offer.Address, "127.0.0.1", IPAddress.Loopback))
        {
            Pause = TimeSpan.FromMilliseconds(5), Silence = TimeSpan.FromSeconds(silence), Window = TimeSpan.FromSeconds(window), Free = _ => free,
        };
    }

    PackFault Fails(PackDownload load, Func<ServerPack, string> fits = null)
    {
        using (load) return Assert.ThrowsAsync<PackLoadException>(() => load.LoadAsync(fits, null, default).WaitAsync(TimeSpan.FromSeconds(60))).Fault;
    }

    string[] Kept => Directory.Exists(Path.Combine(root, "files")) ? Directory.GetFiles(Path.Combine(root, "files")) : [];

    [Test]
    public async Task A_pack_comes_whole_and_only_once()
    {
        using (var load = Load())
        {
            Assert.That(await load.ListAsync(default), Is.EqualTo(Size));
            Assert.That(server.Asked, Is.EqualTo(new[] { "list.json" }));
            var pack = await load.LoadAsync(null, null, default);
            Assert.That((pack.Hash, load.Got, load.Of), Is.EqualTo((hash, Size, Size)));
        }
        Assert.That(server.Asked, Has.Count.EqualTo(13));
        Assert.That((store.WasChecked(hash), Kept.Length), Is.EqualTo((true, 12)));
        Assert.That(server.Heads, Has.All.Match(@"^GET /pack/\S+ HTTP/1\.1\nHost: 127\.0\.0\.1:\d+\nUser-Agent: MS2Godot$"), "nothing about the player");
        using (var again = Load())
        {
            Assert.That(await again.ListAsync(default), Is.Zero);
            await again.LoadAsync(null, null, default);
        }
        Assert.That(server.Asked, Has.Count.EqualTo(13));
    }

    [Test]
    public async Task A_new_state_loads_what_has_changed_only()
    {
        using (var load = Load()) await load.LoadAsync(null, null, default);
        folder.Add("Xml", "table/new.xml", "<new/>");
        hash = folder.Open().Hash;
        server.Asked.Clear();
        using (var load = Load()) await load.LoadAsync(null, null, default);
        Assert.That(server.Asked, Has.Count.EqualTo(2));
        Assert.That(server.Asked.First(), Is.EqualTo("list.json"));
    }

    [Test]
    public async Task A_stopped_load_goes_on_where_it_was()
    {
        using var stop = new CancellationTokenSource();
        int n = 0;
        server.Answer = async (path, s) =>
        {
            if (path == "list.json" || Interlocked.Increment(ref n) <= 5) return false;
            await Task.Delay(100);
            stop.Cancel();
            await Task.Delay(2000);
            return true;
        };
        using (var load = Load()) Assert.CatchAsync<OperationCanceledException>(() => load.LoadAsync(null, null, stop.Token));
        int kept = Kept.Length;
        Assert.That(kept, Is.InRange(1, 5));
        Assert.That(Kept, Has.None.EndsWith(".part"));
        server.Answer = (_, _) => Task.FromResult(false);
        server.Asked.Clear();
        using (var load = Load()) await load.LoadAsync(null, null, default);
        Assert.That(server.Asked, Has.Count.EqualTo(12 - kept));
    }

    [Test]
    public async Task A_line_that_breaks_once_is_tried_again()
    {
        var seen = new ConcurrentDictionary<string, bool>();
        server.Answer = async (path, s) =>
        {
            if (!seen.TryAdd(path, true)) return false;
            if (path == "list.json") return true;       // closed without a word
            await FileServer.Send(s, [1, 2, 3], new FileInfo(Path.Combine(folder.Dir, path)).Length is var l ? (int)l : 0);
            return true;
        };
        using var load = Load();
        await load.LoadAsync(null, null, default);
        Assert.That(load.Got, Is.EqualTo(load.Of));
    }

    [Test]
    public void A_file_with_another_content_is_not_taken()
    {
        server.Answer = async (path, s) =>
        {
            if (path == "list.json") return false;
            var b = File.ReadAllBytes(Path.Combine(folder.Dir, path));
            b[^1] ^= 1;
            await FileServer.Send(s, b);
            return true;
        };
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Changed));
        Assert.That(Kept, Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Wrong_sizes_are_told_at_once(bool told)
    {
        long sent = 0;
        server.Answer = async (path, s) =>
        {
            if (path == "list.json") return false;
            if (told) await FileServer.Send(s, [], 2_000_000_000);
            else
            {
                await s.WriteAsync("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n"u8.ToArray());
                for (var b = new byte[1 << 16]; ; Interlocked.Add(ref sent, b.Length)) await s.WriteAsync(b);      // without an end
            }
            return true;
        };
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Changed));
        Assert.That(Kept, Is.Empty);
        Assert.That(sent, Is.LessThan(100 << 20));
    }

    [Test]
    public void An_endless_list_ends_at_its_cap()
    {
        server.Answer = async (path, s) =>
        {
            await s.WriteAsync("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n"u8.ToArray());
            var chunk = Encoding.ASCII.GetBytes("10000\r\n" + new string(' ', 1 << 16) + "\r\n");
            while (true) await s.WriteAsync(chunk);
        };
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Changed));
    }

    [Test]
    public void A_silent_server_is_given_up([Values] bool afterTheHead)
    {
        server.Answer = async (path, s) =>
        {
            if (afterTheHead) await FileServer.Send(s, [32], 500);
            await Task.Delay(Timeout.Infinite);
            return true;
        };
        Assert.That(Fails(Load(silence: 0.2)), Is.EqualTo(PackFault.Unreachable));
        Assert.That(server.Asked, Has.Count.EqualTo(3));
    }

    [Test]
    public void A_line_that_drips_is_given_up()
    {
        server.Answer = async (path, s) =>
        {
            await FileServer.Send(s, [], 100_000);
            while (true) { await s.WriteAsync(new byte[] { 32 }); await Task.Delay(20); }
        };
        Assert.That(Fails(Load(window: 0.3)), Is.EqualTo(PackFault.Unreachable));
    }

    [Test]
    public void A_redirect_and_an_error_are_no_answer([Values("302 Found\r\nLocation: http://127.0.0.1/", "500 No", "206 Partial Content", "204 No Content")] string status)
    {
        server.Answer = async (path, s) =>
        {
            await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            return true;
        };
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Unreachable));
    }

    [Test]
    public void A_pack_that_changes_meanwhile_is_told()
    {
        server.Answer = (path, s) =>
        {
            if (path != "list.json") return Task.FromResult(false);
            var answer = FileServer.Send(s, File.ReadAllBytes(Path.Combine(folder.Dir, path)));
            foreach (string f in Directory.GetFiles(Path.Combine(folder.Dir, "files"))) File.Delete(f);
            return answer.ContinueWith(_ => true);
        };
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Changed));
        folder.List["revision"] = 2;
        folder.List["files"].AsArray().Clear();
        folder.Open();
        Assert.That(Fails(Load(Offer() with { List = new string('a', 64) })), Is.EqualTo(PackFault.Changed), "another list than the offered one");
    }

    [Test]
    public void Nothing_is_loaded_for_an_offer_that_is_not_right()
    {
        Assert.That(Fails(Load(Offer(Size - 1))), Is.EqualTo(PackFault.Larger));
        Assert.That(server.Asked, Has.Count.EqualTo(1));
        Assert.That(Fails(Load(Offer(url: "http://files.example.org/"))), Is.EqualTo(PackFault.Address));
        Assert.That(Kept, Is.Empty);
    }

    [Test]
    public void The_disk_keeps_its_spare_room()
    {
        var load = Load(free: Size + PackDownload.Spare - 1);
        Assert.That(Fails(load), Is.EqualTo(PackFault.NoSpace));
        Assert.That(load.Needs, Is.EqualTo(Size + PackDownload.Spare));
        Assert.That(server.Asked, Has.Count.EqualTo(1));
        Assert.DoesNotThrowAsync(async () => { using var enough = Load(free: Size + PackDownload.Spare); await enough.LoadAsync(null, null, default); });
    }

    [Test]
    public void A_disk_that_takes_nothing_is_told()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "files"), "in the way");
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Disk));
    }

    [Test]
    public void A_pack_that_breaks_a_rule_or_does_not_fit_is_not_kept_as_good()
    {
        Assert.That(Fails(Load(), _ => "made for other data"), Is.EqualTo(PackFault.Broken));
        folder.Rows("{`file`:`../x`,`set`:`a`,`to`:{}}");
        Assert.Throws<ServerPackException>(() => folder.Open());
        hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(folder.Dir, "list.json")))).ToLowerInvariant();
        Assert.That(Fails(Load()), Is.EqualTo(PackFault.Broken));
        Assert.That(store.WasChecked(hash), Is.False);
    }

    [TestCase("format", "2")]
    [TestCase("requires", "[\"later\"]")]
    public void A_pack_for_a_later_client_is_told_before_its_files_come(string field, string value)
    {
        folder.List[field] = System.Text.Json.Nodes.JsonNode.Parse(value);
        Assert.Throws<ServerPackException>(() => folder.Open());
        hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(folder.Dir, "list.json")))).ToLowerInvariant();
        Assert.That(Fails(Load(Offer(5000))), Is.EqualTo(PackFault.Newer));
        Assert.That(server.Asked, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_kept_file_that_is_damaged_is_loaded_again()
    {
        using (var load = Load()) await load.LoadAsync(null, null, default);
        foreach (string path in Kept.Take(2)) File.WriteAllBytes(path, new byte[new FileInfo(path).Length]);
        File.Delete(Path.Combine(root, "lists", hash + ".ok"));
        server.Asked.Clear();
        using (var load = Load()) await load.LoadAsync(null, null, default);
        Assert.That(server.Asked.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task Two_clients_load_into_one_store()
    {
        using Task<ServerPack> one = Task.Run(async () => { using var load = Load(); return await load.LoadAsync(null, null, default); }),
            two = Task.Run(async () => { using var load = Load(); return await load.LoadAsync(null, null, default); });
        var packs = await Task.WhenAll(one, two).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.That(packs.Select(p => p.Hash), Is.All.EqualTo(hash));
        Assert.That((Kept.Length, store.WasChecked(hash)), Is.EqualTo((12, true)));
    }

    [Test]
    public async Task The_store_is_held_while_it_loads()
    {
        using (var load = Load())
        {
            await load.LoadAsync(null, null, default);
            Assert.That(store.Clean(new HashSet<string>()), Is.False);
        }
        Assert.That(store.Clean(new HashSet<string>()), Is.True);
        Assert.That(Kept, Is.Empty);
    }
}

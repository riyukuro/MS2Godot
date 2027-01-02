using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The launcher's saved server list and address rules, with no Godot: the store the launcher screen edits
/// (user://servers.json in the game).
/// The addresses in these tests are from the reserved documentation ranges, so nothing here can reach a real server.
/// </summary>
public class ServerListTests
{
    static readonly ServerEntry Reserved = new("Reserved", "192.0.2.1", 6553);

    string dir;

    [SetUp]
    public void SetUp() => dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "launcher-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void TearDown()
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { }
    }

    string StorePath => Path.Combine(dir, ServerList.DefaultFileName);

    [Test]
    public void SavedListComesBackInOrder()
    {
        var list = new ServerList();
        Assert.That(list.Add("Reserved A", "192.0.2.1:6553", out string problem), Is.True, problem);
        Assert.That(list.Add("Reserved B", "198.51.100.7:1", out problem), Is.True, problem);
        Assert.That(list.Save(StorePath, out problem), Is.True, problem);

        var loaded = ServerList.Load(StorePath);
        Assert.That(loaded.Count, Is.EqualTo(2));
        Assert.That(loaded.Entries[0].Name, Is.EqualTo("Reserved A"));
        Assert.That(loaded.Entries[0].Address, Is.EqualTo("192.0.2.1:6553"));
        Assert.That(loaded.Entries[1].Host, Is.EqualTo("198.51.100.7"));
        Assert.That(loaded.Entries[1].Port, Is.EqualTo(1));
    }

    /// <summary>That the player was told about a server's sign is kept with every entry of its address, also when another client wrote the file since.</summary>
    [Test]
    public void TheSignOfAServerIsToldOnce()
    {
        var list = new ServerList();
        list.Add("A", "example.test:6553", out _);
        list.Add("B", "Example.Test:6553", out _);
        list.Add("C", "example.test:6554", out _);
        Assert.That((list.SignSeenAt("example.test", 6553), list.SeeSign("EXAMPLE.test", 6553), list.SeeSign("example.test", 6553), list.SeeSign("not.listed", 1)), Is.EqualTo((false, true, false, false)));
        Assert.That(list.Save(StorePath, out string problem), Is.True, problem);
        var (loaded, other) = (ServerList.Load(StorePath), ServerList.Load(StorePath));
        Assert.That(loaded.Entries.Select(e => e.SignSeen), Is.EqualTo(new[] { true, true, false }));
        Assert.That(File.ReadAllText(StorePath).Split("sign_seen"), Has.Length.EqualTo(3), "only the two");
        // two clients, each with news of its own
        Assert.That(other.SeeSign("example.test", 6554), Is.True);
        Assert.That(other.Save(StorePath, out problem), Is.True, problem);
        Assert.That(loaded.Edit(0, "A again", "example.test:6553", out _) && loaded.Edit(1, "B", "other.test:6553", out _) && loaded.Add("D", "example.test:6553", out _), Is.True);
        Assert.That(loaded.Save(StorePath, out problem), Is.True, problem);
        Assert.That(ServerList.Load(StorePath).Entries.Select(e => (e.Name, e.SignSeen)), Is.EquivalentTo(new[] { ("A again", true), ("B", false), ("C", true), ("D", true) }), "a new name keeps it, another address does not");
        // a form of it this client does not know stays as it is
        File.WriteAllText(StorePath, File.ReadAllText(StorePath).Replace("\"sign_seen\": true", "\"sign_seen\": 7"));
        loaded = ServerList.Load(StorePath);
        Assert.That(loaded.SignSeenAt("example.test", 6553), Is.False);
        loaded.Add("E", "e.test:1", out _);
        Assert.That(loaded.Save(StorePath, out problem), Is.True, problem);
        Assert.That(File.ReadAllText(StorePath).Split("\"sign_seen\": 7"), Has.Length.EqualTo(4));
    }

    /// <summary>That the player wants none of what a server adds is kept with every entry of its address and no other, and can be taken back,
    /// also when another client wrote the file since.</summary>
    [Test]
    public void WhatAServerAddsIsHiddenForThatServerOnly()
    {
        var list = new ServerList();
        list.Add("A", "example.test:6553", out _);
        list.Add("B", "Example.Test:6553", out _);
        list.Add("C", "example.test:6554", out _);
        Assert.That((list.HideAdds("EXAMPLE.test", 6553, true), list.HideAdds("example.test", 6553, true), list.HideAdds("not.listed", 1, true)), Is.EqualTo((true, false, false)));
        Assert.That((list.AddsHiddenAt("example.test", 6553), list.AddsHiddenAt("example.test", 6554)), Is.EqualTo((true, false)));
        Assert.That(list.Save(StorePath, out string problem), Is.True, problem);
        var (loaded, other) = (ServerList.Load(StorePath), ServerList.Load(StorePath));
        Assert.That(loaded.Entries.Select(e => e.AddsHidden), Is.EqualTo(new[] { true, true, false }));
        // two clients: one shows the first again, the other hides the third
        Assert.That(other.HideAdds("example.test", 6553, false), Is.True);
        Assert.That(other.Save(StorePath, out problem), Is.True, problem);
        Assert.That(loaded.HideAdds("example.test", 6554, true) && loaded.Edit(1, "B", "other.test:6553", out _) && loaded.Edit(0, "A again", "example.test:6553", out _), Is.True);
        Assert.That(loaded.Save(StorePath, out problem), Is.True, problem);
        Assert.That(ServerList.Load(StorePath).Entries.Select(e => (e.Name, e.AddsHidden)), Is.EquivalentTo(new[] { ("A again", false), ("B", false), ("C", true) }));
        // a form of it this client does not know stays as it is
        File.WriteAllText(StorePath, File.ReadAllText(StorePath).Replace("\"adds_hidden\": true", "\"adds_hidden\": 7"));
        loaded = ServerList.Load(StorePath);
        Assert.That(loaded.AddsHiddenAt("example.test", 6554), Is.False);
        loaded.Add("E", "e.test:1", out _);
        Assert.That(loaded.Save(StorePath, out problem), Is.True, problem);
        Assert.That(File.ReadAllText(StorePath), Does.Contain("\"adds_hidden\": 7"));
    }

    /// <summary>Every entry of the address knows that the server took passwords over https; the file keeps it, another address drops it.</summary>
    [Test]
    public void TheWebLoginIsKeptByAddress()
    {
        var list = new ServerList();
        list.Add("A", "example.test:6553", out _);
        list.Add("B", "Example.Test:6553", out _);
        list.Add("C", "example.test:6554", out _);
        Assert.That((list.WebLoginOf("example.test", 6553), list.LearnWebLogin("EXAMPLE.test", 6553), list.LearnWebLogin("example.test", 6553)), Is.EqualTo(((string)null, true, false)), "the second time is no news");
        Assert.That(list.Save(StorePath, out string problem), Is.True, problem);
        var loaded = ServerList.Load(StorePath);
        Assert.That(loaded.Entries.Select(e => e.WebLogin), Is.EqualTo(new[] { true, true, false }));
        Assert.That(File.ReadAllText(StorePath).Split("web_login"), Has.Length.EqualTo(3), "only the two");
        Assert.That(loaded.Edit(0, "A again", "example.test:6553", out _), Is.True);
        Assert.That(loaded.Edit(1, "B", "other.test:6553", out _), Is.True);
        Assert.That(loaded.Entries.Select(e => e.WebLogin), Is.EqualTo(new[] { true, false, false }), "a new name keeps it");
        Assert.That((loaded.ForgetWebLogin("example.test", 6553), loaded.ForgetWebLogin("example.test", 6553)), Is.EqualTo((true, false)));
        Assert.That(loaded.Save(StorePath, out problem), Is.True, problem);
        Assert.That(ServerList.Load(StorePath).Entries.Any(e => e.WebLogin), Is.False);
    }

    /// <summary>A second client that learned it meanwhile is not undone, and a word of a newer version in its place stays.</summary>
    [Test]
    public void TheWebLoginOfAnotherClientStays()
    {
        var first = new ServerList();
        first.Add("A", "192.0.2.1:6553", out _);
        first.Save(StorePath, out _);
        var second = ServerList.Load(StorePath);
        second.LearnWebLogin("192.0.2.1", 6553);
        Assert.That(second.Save(StorePath, out _), Is.True);
        first.Add("B", "192.0.2.2:6553", out _);
        Assert.That(first.Save(StorePath, out _), Is.True);
        Assert.That(ServerList.Load(StorePath).WebLoginOf("192.0.2.1", 6553), Is.EqualTo(""));
        File.WriteAllText(StorePath, File.ReadAllText(StorePath).Replace("true", "\"later\""));
        var third = ServerList.Load(StorePath);
        Assert.That(third.Count, Is.EqualTo(2));
        third.Add("C", "192.0.2.3:6553", out _);
        third.Save(StorePath, out _);
        Assert.That(File.ReadAllText(StorePath), Does.Contain("\"later\""));
    }

    /// <summary>The same address in other letters is the same server, and an entry that comes to a known address knows what the others there do.</summary>
    [Test]
    public void AnEntryAtAKnownAddressKeepsTheWebLogin()
    {
        var list = new ServerList();
        list.Add("A", "example.test:6553", out _);
        list.LearnWebLogin("example.test", 6553, "one.test");
        list.Learn(0, ServerKind.Global);
        list.Edit(0, "A", "Example.Test:6553", out _);
        Assert.That((list.Entries[0].Address, list.Entries[0].WebHost, list.Entries[0].Kind), Is.EqualTo(("Example.Test:6553", "one.test", ServerKind.Global)));
        list.Add("B", "EXAMPLE.test:6553", out _);
        list.Add("C", "other.test:6553", out _);
        Assert.That(list.Entries.Select(e => e.WebHost), Is.EqualTo(new[] { "one.test", "one.test", null }));
        list.Edit(2, "C", "example.test:6553", out _);
        list.RemoveAt(0);
        list.RemoveAt(0);
        Assert.That(list.WebLoginOf("example.test", 6553), Is.EqualTo("one.test"), "the entry that was moved there");
    }

    static readonly string A = new('a', 64), B = new('b', 64), C = new('c', 64);

    /// <summary>What is kept of a server's data goes with its address, is in the file for each entry and says which files stay.</summary>
    [Test]
    public void TheDataPackIsKeptByAddress()
    {
        var list = new ServerList();
        list.Add("A", "example.test:6553", out _);
        list.Add("B", "Example.Test:6553", out _);
        list.Add("C", "example.test:6554", out _);
        var pack = new KeptPack(A, "Garden \u201cx\u201d", 77, null, B);
        Assert.That((list.DataOf("example.test", 6553), list.KeepData("EXAMPLE.test", 6553, pack), list.KeepData("example.test", 6553, pack)), Is.EqualTo(((KeptPack)null, true, false)));
        list.KeepData("example.test", 6554, new KeptPack(Refused: C));
        Assert.That(list.Save(StorePath, out string problem), Is.True, problem);
        var loaded = ServerList.Load(StorePath);
        Assert.That(loaded.Entries.Select(e => e.Data), Is.EqualTo(new[] { pack, pack, new KeptPack(Refused: C) }));
        Assert.That(loaded.Packs(), Is.EquivalentTo(new[] { A, B }), "a refused one has no files");
        loaded.Edit(0, "A again", "example.test:6553", out _);
        loaded.Edit(1, "B", "other.test:6553", out _);
        loaded.Add("D", "example.test:6554", out _);
        Assert.That(loaded.Entries.Select(e => e.Data), Is.EqualTo(new[] { pack, null, new KeptPack(Refused: C), new KeptPack(Refused: C) }));
        Assert.That((loaded.KeepData("example.test", 6553, new KeptPack()), loaded.DataOf("example.test", 6553), loaded.Packs().Count), Is.EqualTo((true, (KeptPack)null, 0)), "nothing in it is nothing");
    }

    [Test]
    public void TheDataPackOfAServerThatIsNotInTheListStays()
    {
        var first = new ServerList();
        first.Add("A", "192.0.2.1:6553", out _);
        first.KeepData("one.test", 6553, new KeptPack(A, "One", 1));
        first.Save(StorePath, out _);
        ServerList mine = ServerList.Load(StorePath), theirs = ServerList.Load(StorePath);
        theirs.KeepData("two.test", 6553, new KeptPack(B, "Two", 2));
        theirs.KeepData("192.0.2.1", 6553, new KeptPack(C, "Three", 3));
        theirs.Save(StorePath, out _);
        mine.KeepData("one.test", 6553, null);
        mine.Edit(0, "A again", "192.0.2.1:6553", out _);
        mine.Save(StorePath, out _);
        mine = ServerList.Load(StorePath);
        Assert.That(new[] { "one.test", "two.test", "192.0.2.1" }.Select(h => mine.DataOf(h, 6553)?.List), Is.EqualTo(new[] { null, B, C }), "two clients at once");
        Assert.That(mine.Packs(), Is.EquivalentTo(new[] { B, C }));
        mine.Add("T", "Two.test:6553", out _);
        Assert.That(mine.Entries[1].Data?.List, Is.EqualTo(B), "an entry takes it over");
        mine.RemoveAt(1);
        mine.Save(StorePath, out _);
        Assert.That(ServerList.Load(StorePath).Packs(), Is.EquivalentTo(new[] { C }), "and it goes with that");
    }

    /// <summary>A form of a later version is written back as it was, and no text of the file is a hash that is none.</summary>
    [Test]
    public void AStrangeWordOnADataPackIsNone()
    {
        Directory.CreateDirectory(dir);
        string Row(string data) => "{\"servers\":[{\"name\":\"A\",\"address\":\"192.0.2.1:6553\",\"data\":" + data + "}]}";
        foreach (string bad in new[] { "7", "\"x\"", "[]", "{}", "{\"list\":\"../../x\"}", "{\"list\":\"" + A.ToUpperInvariant() + "\"}", "{\"later\":1}" })
        {
            File.WriteAllText(StorePath, Row(bad));
            var list = ServerList.Load(StorePath);
            Assert.That((list.Count, list.Entries[0].Data, list.Packs().Count), Is.EqualTo((1, (KeptPack)null, 0)), bad);
            list.Add("B", "192.0.2.2:6553", out _);
            list.Save(StorePath, out _);
            Assert.That(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(StorePath))["servers"][0]["data"]?.ToJsonString(), Is.EqualTo(bad));
        }
        File.WriteAllText(StorePath, Row("{\"list\":\"" + A + "\",\"name\":7,\"size\":-5}"));
        Assert.That(ServerList.Load(StorePath).Entries[0].Data, Is.EqualTo(new KeptPack(A, "", 0)));
    }

    /// <summary>A server that a launcher of its own named has no entry: the file keeps its web login too, beside the others.</summary>
    [Test]
    public void AServerThatIsNotInTheListKeepsItsWebLogin()
    {
        var first = new ServerList();
        first.Add("A", "192.0.2.1:6553", out _);
        Assert.That((first.LearnWebLogin("Example.test", 6553), first.LearnWebLogin("example.test", 6553, "one.test"), first.LearnWebLogin("example.test", 6553, "two.test"), first.LearnWebLogin("example.test", 6553)),
            Is.EqualTo((true, true, false, false)));
        first.Save(StorePath, out _);
        var loaded = ServerList.Load(StorePath);
        Assert.That((loaded.WebLoginOf("EXAMPLE.test", 6553), loaded.WebLoginOf("example.test", 6554), loaded.Count), Is.EqualTo(("one.test", (string)null, 1)));

        // another client writes at the same time
        var second = ServerList.Load(StorePath);
        second.LearnWebLogin("other.test", 6553, "o.test");
        second.Save(StorePath, out _);
        loaded.ForgetWebLogin("example.test", 6553);
        loaded.LearnWebLogin("third.test", 6553);
        loaded.Save(StorePath, out _);
        loaded = ServerList.Load(StorePath);
        Assert.That(new[] { "example.test", "other.test", "third.test" }.Select(h => loaded.WebLoginOf(h, 6553)), Is.EqualTo(new[] { null, "o.test", "" }));

        // an entry takes it over, and it goes with that
        loaded.Add("O", "Other.test:6553", out _);
        loaded.Edit(0, "T", "third.test:6553", out _);
        Assert.That(loaded.Entries.Select(e => (e.WebLogin, e.WebHost)), Is.EqualTo(new[] { (true, (string)null), (true, "o.test") }));
        loaded.RemoveAt(1);
        loaded.ForgetWebLogin("third.test", 6553);
        Assert.That((loaded.WebLoginOf("other.test", 6553), loaded.WebLoginOf("third.test", 6553)), Is.EqualTo(((string)null, (string)null)));
        loaded.Save(StorePath, out _);
        Assert.That(File.ReadAllText(StorePath), Does.Not.Contain("web_"));

        File.WriteAllText(StorePath, """{"servers":[],"web_logins":{"a":1}}""");
        loaded = ServerList.Load(StorePath);
        loaded.Add("A", "192.0.2.1:6553", out _);
        loaded.Save(StorePath, out _);
        Assert.That(File.ReadAllText(StorePath), Does.Contain("web_logins").And.Contain("\"a\": 1"), "another version's form of it stays");
    }

    /// <summary>The https host is kept with it: the first one stays until it is forgotten, also when two clients write the file.</summary>
    [Test]
    public void TheHttpsHostIsKeptByAddress()
    {
        var first = new ServerList();
        first.Add("A", "192.0.2.1:6553", out _);
        first.Add("B", "192.0.2.2:6553", out _);
        first.Save(StorePath, out _);
        var second = ServerList.Load(StorePath);
        Assert.That((second.LearnWebLogin("192.0.2.1", 6553, "one.test"), second.LearnWebLogin("192.0.2.1", 6553, "two.test"), second.LearnWebLogin("192.0.2.1", 6553)), Is.EqualTo((true, false, false)));
        second.Save(StorePath, out _);
        first.LearnWebLogin("192.0.2.1", 6553);       // this one heard the offer only
        Assert.That(first.Save(StorePath, out _), Is.True);
        var loaded = ServerList.Load(StorePath);
        Assert.That((loaded.WebLoginOf("192.0.2.1", 6553), loaded.WebLoginOf("192.0.2.2", 6553)), Is.EqualTo(("one.test", (string)null)));
        loaded.ForgetWebLogin("192.0.2.1", 6553);
        loaded.Save(StorePath, out _);
        Assert.That(File.ReadAllText(StorePath), Does.Not.Contain("one.test").And.Not.Contain("web_"));
        File.WriteAllText(StorePath, """{"servers":[{"name":"A","address":"192.0.2.1:6553","web_login":true,"web_host":["x"]},{"name":"B","address":"192.0.2.2:6553","web_host":"lost.test"}]}""");
        loaded = ServerList.Load(StorePath);
        Assert.That((loaded.WebLoginOf("192.0.2.1", 6553), loaded.WebLoginOf("192.0.2.2", 6553)), Is.EqualTo(("", (string)null)), "another version's form of it");
        loaded.Add("C", "192.0.2.3:6553", out _);
        loaded.Save(StorePath, out _);
        Assert.That(File.ReadAllText(StorePath), Does.Contain("\"x\""));
    }

    [Test]
    public void EditAndRemoveChangeTheSavedFile()
    {
        var list = new ServerList();
        Assert.That(list.Add("Old", "192.0.2.1:1", out _), Is.True);
        Assert.That(list.Edit(0, "New", "192.0.2.9:65535", out string problem), Is.True, problem);
        Assert.That(list.Save(StorePath, out problem), Is.True, problem);
        var loaded = ServerList.Load(StorePath);
        Assert.That(loaded.Count, Is.EqualTo(1));
        Assert.That(loaded.Entries[0].Name, Is.EqualTo("New"));
        Assert.That(loaded.Entries[0].Port, Is.EqualTo(65535));

        Assert.That(loaded.RemoveAt(0), Is.True);
        Assert.That(loaded.Save(StorePath, out problem), Is.True, problem);
        Assert.That(ServerList.Load(StorePath).Count, Is.EqualTo(0));
    }

    /// <summary>A newer version may keep more in the file: this one gives it back, also after a name or an address was changed.</summary>
    [Test]
    public void WhatTheFileHoldsBesideIsWrittenBack()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(StorePath, """{"later":[1,2],"servers":[{"name":"A","address":"192.0.2.1:6553","files":{"path":"x"}},{"name":"B","address":"192.0.2.2:6553"}]}""");
        var list = ServerList.Load(StorePath);
        Assert.That(list.Edit(0, "A2", "192.0.2.9:6553", out string problem), Is.True, problem);
        Assert.That(list.Add("C", "192.0.2.3:6553", out problem), Is.True, problem);
        list.Use(0, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        Assert.That(list.Save(StorePath, out problem), Is.True, problem);
        Assert.That(ServerList.Load(StorePath).Save(StorePath, out problem), Is.True, problem);

        var file = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(StorePath));
        Assert.That(file["later"].ToJsonString(), Is.EqualTo("[1,2]"));
        Assert.That((string)file["servers"][0]["name"], Is.EqualTo("A2"));
        Assert.That((string)file["servers"][0]["address"], Is.EqualTo("192.0.2.9:6553"));
        Assert.That((string)file["servers"][0]["files"]["path"], Is.EqualTo("x"));
        Assert.That(file["servers"][1].AsObject(), Has.Count.EqualTo(2));
        Assert.That(file["servers"].AsArray(), Has.Count.EqualTo(3));
    }

    /// <summary>A row a newer version wrote in another form is not shown, and is still in the file after this one saved.</summary>
    [Test]
    public void RowsAndValuesOfANewerVersionStayInTheFile()
    {
        Directory.CreateDirectory(dir);
        string[] strange =
        {
            "{\"name\":\"six\",\"address\":\"[2001:db8::1]:6553\"}", "{\"name\":7,\"address\":\"192.0.2.7:6553\"}", "{\"group\":\"friends\",\"servers\":[]}", "\"text\"", "null",
        };
        File.WriteAllText(StorePath, "{\"servers\":[" + strange[0] + ",{\"name\":\"A\",\"address\":\"192.0.2.1:6553\",\"game\":\"third\",\"last_used\":\"week 3\"}," + string.Join(',', strange.Skip(1)) + "]}");
        var list = ServerList.Load(StorePath);
        Assert.That(list.Entries.Select(e => e.Name), Is.EqualTo(new[] { "A" }));
        Assert.That(list.Add("B", "192.0.2.2:6553", out _), Is.True);
        Assert.That(list.Edit(0, "A2", "192.0.2.1:6553", out _), Is.True);
        for (int i = 0; i < 2; i++) Assert.That(list.Save(StorePath, out _), Is.True);

        var rows = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(StorePath))["servers"].AsArray();
        Assert.That(rows.Skip(2).Select(r => r?.ToJsonString() ?? "null"), Is.EqualTo(strange));
        Assert.That(((string)rows[0]["name"], (string)rows[0]["game"], (string)rows[0]["last_used"]), Is.EqualTo(("A2", "third", "week 3")));
    }

    static ServerList Three(string path)
    {
        var list = new ServerList();
        foreach (int i in new[] { 1, 2, 3 }) list.Add("S" + i, $"192.0.2.{i}:6553", out _);
        list.Save(path, out _);
        return list;
    }

    static string All(string path) => string.Join(", ", ServerList.Load(path).Entries.Select(e => e.Name + "=" + e.Address[8..^5]));

    /// <summary>Two clients on one machine: each keeps what the other one wrote.</summary>
    [Test]
    public void TwoClientsDoNotUndoEachOthersChanges()
    {
        Three(StorePath);
        var (a, b) = (ServerList.Load(StorePath), ServerList.Load(StorePath));
        a.Add("of a", "192.0.2.11:6553", out _);
        a.Edit(0, "S1 by a", "192.0.2.1:6553", out _);
        a.RemoveAt(2);
        a.Save(StorePath, out _);
        b.Add("of b", "192.0.2.12:6553", out _);
        b.Edit(1, "S2", "192.0.2.22:6553", out _);
        b.Save(StorePath, out _);
        Assert.That(All(StorePath), Is.EqualTo("S1 by a=1, S2=22, of b=12, of a=11"));
        a.Save(StorePath, out _);
        Assert.That(All(StorePath), Is.EqualTo("S1 by a=1, S2=22, of a=11, of b=12"), "the other way too: nothing is lost, each has its own new ones first");
    }

    [Test]
    public void TheLastConnectionOfEitherClientCounts()
    {
        Three(StorePath);
        var (a, b) = (ServerList.Load(StorePath), ServerList.Load(StorePath));
        var noon = new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc);
        a.Use(1, noon.AddHours(1));
        a.Learn(1, ServerKind.Korean);
        a.Save(StorePath, out _);
        b.Use(0, noon);
        b.Learn(0, ServerKind.Global);
        b.Save(StorePath, out _);
        var now = ServerList.Load(StorePath);
        Assert.That((now.LastUsed, now.Entries[0].LastUsed, now.Entries[0].Kind, now.Entries[1].Kind), Is.EqualTo((1, noon, ServerKind.Global, ServerKind.Korean)));
    }

    /// <summary>The same address twice, once with another name: a change of one row leaves the other.</summary>
    [Test]
    public void TheSameAddressTwiceIsTwoRows()
    {
        var list = Three(StorePath);
        list.Add("S1 again", "192.0.2.1:6553", out _);
        list.Save(StorePath, out _);
        var other = ServerList.Load(StorePath);
        other.Edit(3, "renamed", "192.0.2.1:6553", out _);
        other.Save(StorePath, out _);
        list.RemoveAt(0);
        list.Save(StorePath, out _);
        Assert.That(All(StorePath), Is.EqualTo("S2=2, S3=3, renamed=1"));
    }

    /// <summary>The other client's file is broken when this one saves: this list goes in, and a copy of the broken one stays.</summary>
    [Test]
    public void AFileThatBrokeMeanwhileIsKeptAside()
    {
        var list = Three(StorePath);
        File.WriteAllText(StorePath, "{ \"servers\": [");
        list.RemoveAt(0);
        Assert.That(list.Save(StorePath, out _), Is.True);
        Assert.That(All(StorePath), Is.EqualTo("S2=2, S3=3"));
        Assert.That(Directory.GetFiles(dir).Select(File.ReadAllText), Has.Some.EqualTo("{ \"servers\": ["));
    }

    [Test]
    public void ANameIsOneLine()
    {
        Assert.That(ServerAddress.TryName(" a\nb\tc\u2028d\u202ee ", out string name, out _), Is.True);
        Assert.That(name, Is.EqualTo("a b c d e"));
        Assert.That(ServerAddress.TryName("\n\u202e", out _, out string problem), Is.False);
        Assert.That(problem, Is.EqualTo(LaunchText.NoName));
    }

    [Test]
    public void MissingFileIsAnEmptyList()
    {
        var list = ServerList.Load(StorePath);
        Assert.That(list.Count, Is.EqualTo(0));
        Assert.That(list.Save(StorePath, out string problem), Is.True, problem);
        Assert.That(ServerList.Load(StorePath).Count, Is.EqualTo(0));
    }

    [Test]
    public void BrokenFileIsAnEmptyListAndNeverThrows()
    {
        Directory.CreateDirectory(dir);
        foreach (string text in new[] { "", "{", "{ \"servers\": 4 }", "[1,2,3]", "{\"servers\":[{\"name\":\"x\"}]}" })
        {
            File.WriteAllText(StorePath, text);
            var list = ServerList.Load(StorePath);
            Assert.That(list.Count, Is.EqualTo(0), text);
        }
        // a list with one good row and one whose address no longer parses keeps only the good row
        File.WriteAllText(StorePath, "{\"servers\":[{\"name\":\"Good\",\"address\":\"192.0.2.1:2\"},{\"name\":\"Bad\",\"address\":\"nope\"}]}");
        var mixed = ServerList.Load(StorePath);
        Assert.That(mixed.Count, Is.EqualTo(1));
        Assert.That(mixed.Entries[0].Name, Is.EqualTo("Good"));
    }

    [Test]
    public void AddRejectsAnUnusableEntryAndKeepsTheList()
    {
        var list = new ServerList();
        Assert.That(list.Add("", "192.0.2.1:1", out string problem), Is.False);
        Assert.That(problem, Is.Not.Empty);
        Assert.That(list.Add("Name", "nope", out problem), Is.False);
        Assert.That(problem, Is.Not.Empty);
        Assert.That(list.Count, Is.EqualTo(0));

        Assert.That(list.Add("Name", "192.0.2.1:1", out _), Is.True);
        Assert.That(list.Edit(0, "Name", "192.0.2.1:0", out problem), Is.False);
        Assert.That(problem, Is.Not.Empty);
        Assert.That(list.Entries[0].Address, Is.EqualTo("192.0.2.1:1"), "the rejected edit changes nothing");
    }

    [TestCase("", false)]
    [TestCase("   ", false)]
    [TestCase("hostonly", false)]
    [TestCase("hostonly:", false)]
    [TestCase(":80", false)]
    [TestCase("192.0.2.1:0", false)]
    [TestCase("192.0.2.1:65536", false)]
    [TestCase("192.0.2.1:-1", false)]
    [TestCase("192.0.2.1:8x", false)]
    [TestCase("192.0.2.1:1:2", false)]
    [TestCase("ho st:80", false)]
    [TestCase("192.0.2.1:1", true)]
    [TestCase(" 192.0.2.1:65535 ", true)]
    [TestCase("name.example:80", true)]
    public void AddressValidation(string text, bool ok)
    {
        bool parsed = ServerAddress.TryParse(text, out string host, out int port, out string problem);
        Assert.That(parsed, Is.EqualTo(ok), text);
        if (ok)
        {
            Assert.That(problem, Is.Null);
            Assert.That(host, Is.Not.Empty);
            Assert.That(port, Is.InRange(1, 65535));
        }
        else
        {
            Assert.That(problem, Is.Not.Empty, "a rejected address says what is wrong");
            Assert.That(host, Is.Empty);
            Assert.That(port, Is.Zero);
        }
    }
}

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What only an extended server has: each feature is on by the server and by the data, and shared code asks for none by its name.</summary>
[DataFixture]
public class ExtendedFeaturesTests
{
    static readonly ExtendedFeature[] all = Enum.GetValues<ExtendedFeature>();

    static ExtendedFeatures Of(bool? connected, bool login, Func<ExtendedFeature, bool> data = null) =>
        new() { Connected = () => connected, LoggedIn = () => login, Data = data ?? (_ => true) };

    [Test]
    public void OnAStockServerNoFeatureIsOnWhateverTheDataHas()
    {
        var f = Of(false, false);
        Assert.That(all.Where(f.On), Is.Empty);
    }

    [Test]
    public void OnAnExtendedServerEachFeatureGoesByItsOwnData()
    {
        var f = Of(true, true);
        Assert.That(all.Where(f.On), Is.EqualTo(all));
        foreach (var one in all) Assert.That(all.Where(Of(true, true, d => d == one).On), Is.EqualTo(new[] { one }));
    }

    [Test]
    public void WithoutAServerOnlyWhatCanBeLookedAtIsThere()
    {
        var f = Of(null, false);
        Assert.That(all.Where(f.On), Is.EqualTo(new[] { ExtendedFeature.FieldRewards, ExtendedFeature.WantedBoard, ExtendedFeature.SnapshotMeter }));
    }

    /// <summary>Every answer follows the server at once: from an extended one to a stock one, no feature stays.</summary>
    [Test]
    public void LeavingTheServerForAnotherTurnsAllOff()
    {
        bool? connected = true;
        bool login = true;
        var f = new ExtendedFeatures { Connected = () => connected, LoggedIn = () => login, Data = _ => true };
        Assert.That(all.Where(f.On), Is.EqualTo(all));
        (connected, login) = (false, false);
        Assert.That(all.Where(f.On), Is.Empty);
    }

    /// <summary>The fishing book's window is every client's own, so its entry follows the data alone, on every server.</summary>
    [Test]
    public void TheMenusHideTheServersEntriesOnAStockServer()
    {
        foreach (var e in ExtendedMenu.Entries)
        {
            bool ofTheData = e.Def.Id == ExtendedMenu.FishingBookId;
            Assert.That(ExtendedMenu.Shown(e, Of(false, false)), Is.EqualTo(ofTheData), e.XmlName);
            Assert.That(ExtendedMenu.Shown(e, Of(true, true)), Is.True, e.XmlName);
            Assert.That(e.Def.EnabledBy, Is.EqualTo(ofTheData ? null : ExtendedMenu.EnabledBy), "every menu asks for it");
            Assert.That((ExtendedMenu.Find(e.Def.Id), ExtendedMenu.Find(e.XmlName)), Is.EqualTo((e, e)));
        }
        Assert.That(ExtendedMenu.Shown(ExtendedMenu.Find("Guild"), Of(false, false)), Is.True, "an entry every client has");
    }

    // ---- the session

    static byte[] Rewards() => [0, 1, 0, 0, 0, 60, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0x81, 0x84, 0x1E, 0, 5, 0, 0, 0, 0];
    static byte[] Refund() => [0x69, 0xA3, 0x9B, 0, 2, 0, 0, 0, 0, 0, 0, 0];

    [Test]
    public void AStockServersPacketsOfTheSameNumbersChangeNothing()
    {
        int given = 0;
        var s = new ExtendedSession { GiveBack = _ => given++ };
        foreach (var p in new[] { ProtocolProfile.Gms2, ProtocolProfile.Kms2525, null })
            for (int op = DialectExtension.First; op <= DialectExtension.Last; op++)
                foreach (var body in new[] { Rewards(), Refund(), [] })
                    Assert.That(s.Handle(p, (ushort)op, body), Is.False);
        Assert.That((given, s.FieldRewards.Fields.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public void AnExtendedServersPacketsAreTakenAndGoWithIt()
    {
        var given = new List<RechargeRefund>();
        var s = new ExtendedSession { GiveBack = given.Add };
        Assert.That(s.Handle(ProtocolProfile.Gms2Extended, DialectExtension.FieldRewardsOp, Rewards()), Is.True);
        Assert.That(s.Handle(ProtocolProfile.Gms2Extended, DialectExtension.RechargeRefundOp, Refund()), Is.True);
        Assert.That(given, Is.EqualTo(new[] { new RechargeRefund(0x9BA369, 2, 0) }));
        Assert.That(s.FieldRewards.Fields, Has.Count.EqualTo(1));
        s.Clear();
        Assert.That(s.FieldRewards.Fields, Is.Empty);
    }

    /// <summary>Every opcode of the range and one past it, with every length up to a full body: nothing throws, a malformed one is told once.</summary>
    [Test]
    public void AnUnknownOrShortPacketBreaksNothing()
    {
        var log = new List<string>();
        var s = new ExtendedSession { Log = log.Add };
        for (int op = DialectExtension.First; op <= DialectExtension.Last + 1; op++)
            foreach (var body in new[] { Rewards(), Refund(), new byte[80], Enumerable.Repeat((byte)0xFF, 80).ToArray() })
                for (int n = 0; n <= body.Length; n++)
                    Assert.DoesNotThrow(() => s.Handle(ProtocolProfile.Gms2Extended, (ushort)op, body.AsSpan(0, n)), $"0x{op:X4} {n}");
        Assert.That(log, Is.Unique.And.Not.Empty);
    }

    // ---- the ghost tag

    static byte[] Ghost(int id, short channel) => [.. BitConverter.GetBytes(id), .. BitConverter.GetBytes(channel)];

    [Test]
    public void AStockServerGetsNoChannelOnAnyTag()
    {
        var s = new ExtendedSession();
        foreach (var p in new[] { ProtocolProfile.Gms2, ProtocolProfile.Kms2525, null })
            Assert.That(s.Handle(p, GhostTagMessage.Op, Ghost(9, 5)), Is.False);
        Assert.That((s.Ghosts.ChannelOf(9), s.Ghosts.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public void AnExtendedServersChannelIsKeptAndChanged()
    {
        var s = new ExtendedSession();
        var told = new List<int>();
        s.Ghosts.Changed += told.Add;
        Assert.That(s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(9, 5)), Is.True);
        Assert.That(s.Ghosts.ChannelOf(9), Is.EqualTo(5));
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(9, 5));   // the same again says nothing new
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(9, 12));
        Assert.That((s.Ghosts.ChannelOf(9), s.Ghosts.ChannelOf(10), told), Is.EqualTo((12, 0, new[] { 9, 9 })));
    }

    [Test]
    public void AMalformedChannelChangesNothingAndIsToldOnce()
    {
        var log = new List<string>();
        var s = new ExtendedSession { Log = log.Add };
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(9, 5));
        foreach (var bad in new[] { Ghost(9, 0), Ghost(9, 100), Ghost(0, 5), Ghost(-1, 5), Ghost(9, 5)[..5], [.. Ghost(9, 5), 0] })
            Assert.That(s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, bad), Is.True, "taken, not passed on");
        Assert.That((s.Ghosts.ChannelOf(9), s.Ghosts.Count, log.Count), Is.EqualTo((5, 1, 1)));
    }

    [Test]
    public void TheChannelsGoWhenThePlayerLeavesAndWhenTheFieldChanges()
    {
        var s = new ExtendedSession();
        var told = new List<int>();
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(9, 5));
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(10, 6));
        s.Ghosts.Changed += told.Add;
        s.Ghosts.Forget(9);
        s.Ghosts.Forget(9);   // a player that has none: nothing
        Assert.That((s.Ghosts.ChannelOf(9), s.Ghosts.ChannelOf(10), told), Is.EqualTo((0, 6, new[] { 9 })));
        s.NewField();
        Assert.That((s.Ghosts.ChannelOf(10), s.Ghosts.Count), Is.EqualTo((0, 0)));
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(11, 7));
        s.Clear();
        Assert.That(s.Ghosts.Count, Is.EqualTo(0));
    }

    [Test]
    public void AServerCannotFillTheBookWithoutEnd()
    {
        var s = new ExtendedSession();
        for (int id = 1; id <= GhostTagBook.Most + 50; id++) s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(id, 3));
        Assert.That(s.Ghosts.Count, Is.EqualTo(GhostTagBook.Most));
        s.Handle(ProtocolProfile.Gms2Extended, GhostTagMessage.Op, Ghost(1, 8));   // one already in the book still changes
        Assert.That(s.Ghosts.ChannelOf(1), Is.EqualTo(8));
    }

    [TestCase("LiveSession.cs", "OnRequestFieldEnter(", "NewFieldPortals(")]
    public void ANewFieldDropsTheChannels(string file, string from, string to)
    {
        string s = File.ReadAllText(Path.Combine(Root(), "game", "net", file)).Replace("\r\n", "\n");
        int a = s.IndexOf(from, StringComparison.Ordinal);
        Assert.That(a, Is.GreaterThan(0));
        Assert.That(s[a..s.IndexOf(to, a + from.Length, StringComparison.Ordinal)], Does.Contain("Extended.NewField()"));
    }

    [TestCase("LiveSession.Migration.cs", "void OnGameToGame(", "Migrating = true;")]
    [TestCase("LiveSession.SessionReset.cs", "r.Register(nameof(extended)", "\n")]
    [TestCase("LiveSession.cs", "if (game.IsDrained)", "\n")]
    public void TheSessionLetsGoOfTheServersThings(string file, string from, string to)
    {
        string s = File.ReadAllText(Path.Combine(Root(), "game", "net", file)).Replace("\r\n", "\n");
        int a = s.IndexOf(from, StringComparison.Ordinal);
        Assert.That(a, Is.GreaterThan(0));
        Assert.That(s[a..s.IndexOf(to, a + from.Length, StringComparison.Ordinal)], Does.Contain("Extended.Clear()"));
    }

    // ---- the data

    /// <summary>The data sets in use: what they have of the features, and that no stock data has a menu entry of an extended server.</summary>
    [Test]
    [GameData]
    public void StockDataHasNoneOfTheServersWindows()
    {
        var packs = TestData.Packs(DataSets.Dir());
        bool movie = packs.Exists("Resource/Gfx", RewardDashboardDialogController.MovieName + ".gfx");
        Assert.That(ExtendedData.Has(packs, ExtendedFeature.FieldRewards), Is.EqualTo(movie));
        var named = XDocument.Load(new MemoryStream(packs.Read("Xml", "table/gamemenu.xml"))).Descendants()
            .Select(e => (string)e.Attribute("id")).Where(n => n != null && ExtendedMenu.Find(n) != null).ToList();
        var table = GameMenuTable.Load(packs, _ => true);
        foreach (var e in ExtendedMenu.Entries) if (!named.Contains(e.XmlName)) Assert.That(table.Find(e.Def.Id), Is.Null, e.XmlName);
    }

    // ---- the scan

    /// <summary>What shared code may name of the Extended folders: the hooks.</summary>
    static readonly HashSet<string> hooks =
        [nameof(ExtendedMenu), nameof(ExtendedBag), nameof(ExtendedSession), nameof(ExtendedTabs), nameof(ExtendedWire), nameof(ExtendedFeatures), "ExtendedHost", "HudScene"];

    static readonly Regex declared = new(@"^(?:public |internal |static |sealed |abstract |partial |readonly )*(?:class|record struct|record|struct|enum|interface) (\w+)", RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>The words that name a feature: each feature, and every type of the folders that is no hook (a type within a type is told by its outer one).</summary>
    static List<string> FeatureWords(IEnumerable<string> section) =>
        all.Select(f => f.ToString()).Append(nameof(ExtendedFeature) + ".").Append(nameof(ExtendedData)).Append("ExtendedValues")
            .Concat(section.SelectMany(t => declared.Matches(t).Select(m => m.Groups[1].Value)).Where(n => !hooks.Contains(n) && n != nameof(ExtendedFeature)))
            .Distinct().ToList();

    static List<string> Named(string text, IEnumerable<string> words) =>
        words.Where(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// Shared code (all of src and game but the Extended folders and the checks) never names a feature of an extended server, not even in a
    /// comment: a new one gets a hook, or registers itself with one. <see cref="ProtocolProfile"/> alone knows the dialect's flag.
    /// </summary>
    [Test]
    public void SharedCodeNamesNoFeatureOfAnExtendedServer()
    {
        var (shared, section) = Sources();
        var words = FeatureWords(section.Select(File.ReadAllText));
        Assert.That(words, Does.Contain(nameof(FieldRewardMessage)).And.Contain("FieldRewardsCanvas").And.Contain(nameof(DialectExtension)), "the scan sees all three folders");
        var bad = new List<string>();
        foreach (var path in shared)
        {
            string rel = Path.GetRelativePath(Root(), path).Replace('\\', '/');
            var found = Named(File.ReadAllText(path), words);
            if (rel == "src/Ms2.Net/ProtocolProfile.cs") found.Remove("ExtendedValues");
            if (found.Count > 0) bad.Add($"{rel}: {string.Join(", ", found)}");
        }
        Assert.That(bad, Is.Empty);
    }

    [Test]
    public void TheScanFindsAFeatureByNameAndByType()
    {
        var words = FeatureWords(["public sealed class RewardThing(int x)\n{", "public static class ExtendedMenu"]);
        Assert.That(Named("if (live.FieldRewards.Any) return;", words), Is.EqualTo(new[] { "FieldRewards" }));
        Assert.That(Named("bool fieldRewardsOpen;", words), Is.EqualTo(new[] { "FieldRewards" }));
        Assert.That(Named("new RewardThing(1)", words), Is.EqualTo(new[] { "RewardThing" }));
        Assert.That(Named("ExtendedHost.MenuShows(id) && ExtendedMenu.Find(id) == null", words), Is.Empty);
    }

    static (List<string> Shared, List<string> Section) Sources()
    {
        var (shared, section) = (new List<string>(), new List<string>());
        foreach (var top in new[] { "src", "game" })
            foreach (var path in Directory.EnumerateFiles(Path.Combine(Root(), top), "*.cs", SearchOption.AllDirectories))
            {
                var parts = Path.GetRelativePath(Root(), path).Split(Path.DirectorySeparatorChar);
                if (parts.Any(p => p is "obj" or "bin" or ".godot") || parts[0] == "game" && parts[1] == "tests") continue;
                (parts.Contains("Extended") ? section : shared).Add(path);
            }
        Assert.That(shared, Has.Count.GreaterThan(500));
        return (shared, section);
    }

    static string Root()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "MS2Godot.sln"))) return d.FullName;
        throw new DirectoryNotFoundException("the source tree");
    }
}

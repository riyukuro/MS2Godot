using Ms2.Formats.Options;
using Ms2.Formats.Update;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The names of the client's releases: by number, and by commit as before.</summary>
public class ReleaseNameTests
{
    [TestCase("version-0.826", "0.826", null, "0.826")]
    [TestCase("v0.827", "0.827", null, "0.827")]
    [TestCase("version-1.0", "1.0", null, "1.0")]
    [TestCase("v1.0.3", "1.0.3", null, "1.0.3")]
    [TestCase("client-0123abcde", null, "0123abcde", "client-0123abcde")]
    public void ATagOfTheClientIsRead(string tag, string number, string commit, string shown)
    {
        Assert.That(ReleaseName.IsClient(tag), Is.True);
        Assert.That((ReleaseName.NumberOf(tag), ReleaseName.CommitOf(tag), ReleaseName.InFiles(tag), ReleaseName.Shown(tag)), Is.EqualTo((number, commit, number ?? commit, shown)));
    }

    [TestCase("engine-4.8-stable-ms19")]
    [TestCase("satori-10.0")]
    [TestCase("version-0.0826")]
    [TestCase("version-826")]
    [TestCase("version-0.8.2.6")]
    [TestCase("version-0.826\n")]
    [TestCase("version-0.826-x")]
    [TestCase("version-0.٨")]
    [TestCase("version-0.9999999999")]
    [TestCase("version-v0.826")]
    [TestCase("Version-0.826")]
    [TestCase("client-../../x")]
    [TestCase("client-0.826")]
    [TestCase("")]
    [TestCase(null)]
    public void AnotherTagIsNone(string tag)
    {
        Assert.That(ReleaseName.IsClient(tag), Is.False);
        Assert.That(ReleaseName.InFiles(tag), Is.Null);
    }

    [Test]
    public void NumbersAreComparedAsNumbers()
    {
        string[] order = ["0.99", "0.826", "0.827", "0.999", "0.1000", "1.0", "1.0.1", "1.2", "1.10", "10.0"];
        for (int a = 0; a < order.Length; a++)
            for (int b = 0; b < order.Length; b++)
                Assert.That(Math.Sign(ReleaseName.Compare(order[a], order[b])), Is.EqualTo(Math.Sign(a - b)), order[a] + " " + order[b]);
        Assert.That(ReleaseName.Compare("1.0", "1.0.0"), Is.Zero);
    }

    [TestCase("0.826+0123abcdef01", true, "0.826")]
    [TestCase("0.826+0123abcdef01", false, "0.826 source build")]
    [TestCase("0.826+0123abcdef01-dirty", false, "0.826 source build")]
    [TestCase("1.0.0+0123abcdef01", true, "")]
    [TestCase("1.0.0+0123abcdef01", false, "source build")]
    [TestCase(null, false, "source build")]
    public void TheGameSaysWhichItIs(string built, bool release, string shown) => Assert.That(ReleaseName.Own(built, release), Is.EqualTo(shown));

    /// <summary>The options name the running version on the button of the version notes, and all of it in the button's tooltip.</summary>
    [TestCase("0.826", "What's new (0.826)", "MS2Godot 0.826\n\n")]
    [TestCase("0.826 source build", "What's new (0.826)", "MS2Godot 0.826 source build\n\n")]
    [TestCase("source build", "What's new", "MS2Godot source build\n\n")]
    [TestCase("", "What's new", "")]
    [TestCase(null, "What's new", "")]
    public void TheOptionsNameTheVersion(string version, string label, string tip)
    {
        static OwnRow Row(string version) => new OwnOptionSlice(OwnOptionTab.Backup, new Store { Version = version }).Rows.Single(r => r.Name == ExperimentalOptionPage.WhatsNewButton);
        var row = Row(version);
        Assert.That(row.Text, Is.EqualTo(label));
        Assert.That(row.Tip, Is.EqualTo(tip + Row(null).Tip));
    }

    /// <summary>The switch for what a server shows names the server: one that is long in full in the tooltip only, and never as a tag.</summary>
    [TestCase("Blue Meadow", "Show what this server adds (Blue Meadow)", "Blue Meadow\n\n")]
    [TestCase("The Server At The End Of The World", "Show what this server adds (The Server At The\u2026)", "The Server At The End Of The World\n\n")]
    [TestCase("<b>A & B</b>", "Show what this server adds (bA  B/b)", "bA  B/b\n\n")]
    [TestCase("<>", "Show what this server adds", "")]
    [TestCase("", "Show what this server adds", "")]
    [TestCase(null, "Show what this server adds", "")]
    public void TheOptionsNameTheServer(string server, string label, string tip)
    {
        static OwnRow Row(string server) => new OwnOptionSlice(OwnOptionTab.Server, new Store { ServerName = server }).Rows.Single(r => r.Name == ExperimentalOptionPage.ServerSourceRow);
        var row = Row(server);
        Assert.That(row.Text, Is.EqualTo(label));
        Assert.That(row.Tip, Is.EqualTo(tip + Row(null).Tip));
    }

    sealed class Store : IExperimentalStore
    {
        public string ServerName { get; init; }
        public string Version { get; init; }
        public bool Get(string key) => ExperimentalOptionPage.DefaultOf(key);
        public string Lock(string key) => null;
        public void Save(IReadOnlyList<KeyValuePair<string, bool>> values) { }
    }
}

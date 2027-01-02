using System.Security.Cryptography;
using System.Text;
using Ms2.Formats.Update;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>What a release has to bring before the game downloads its archive (docs/client-builds.md, "The signature").</summary>
public class SignedUpdateTests
{
    const string Repo = "someone/game", Tag = "client-0123abcde", Commit = "0123abcde0123456789012345678901234567890", Name = "MS2Godot-0123abcde-linux-x86_64.tar.xz";
    const long Time = 1790000000;
    static readonly string Sha = new('a', 64);
    static readonly ECDsa Right = ECDsa.Create(ECCurve.NamedCurves.nistP256), Spare = ECDsa.Create(ECCurve.NamedCurves.nistP256), Foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    static readonly string[] Keys = [Right.ExportSubjectPublicKeyInfoPem(), Spare.ExportSubjectPublicKeyInfoPem()];

    static string Body(string repository = Repo, string tag = Tag, string commit = Commit, long time = Time, string sha = null, long size = 11, string name = Name) =>
        $"{SignedUpdate.Head}\nrepository {repository}\ntag {tag}\ncommit {commit}\ntime {time}\nfile {sha ?? Sha} {size} {name}\n";
    internal static byte[] Sign(string body, ECDsa key, DSASignatureFormat form = DSASignatureFormat.Rfc3279DerSequence) =>
        Encoding.ASCII.GetBytes(body + "signature " + Convert.ToBase64String(key.SignData(Encoding.ASCII.GetBytes(body), HashAlgorithmName.SHA256, form)) + "\n");
    static SignedUpdate Check(byte[] text, string repository = Repo, string tag = Tag, long running = Time - 1, string number = ReleaseName.None) => SignedUpdate.Check(text, Keys, repository, tag, running, number);
    static void Refused(byte[] text, string why, string repository = Repo, string tag = Tag, long running = Time - 1) =>
        Assert.That(Assert.Throws<UnsignedUpdateException>(() => Check(text, repository, tag, running)).Message, Does.Contain(why));

    [Test]
    public void EitherOfTheTwoKeysCounts()
    {
        foreach (var key in new[] { Right, Spare })
        {
            var s = Check(Sign(Body(), key));
            Assert.That((s.Repository, s.Tag, s.Commit, s.Time), Is.EqualTo((Repo, Tag, Commit, Time)));
            Assert.That(s.TryGet(Name, out string sha, out long size), Is.True);
            Assert.That((sha, size), Is.EqualTo((Sha, 11L)));
            Assert.That(s.TryGet("other", out _, out _), Is.False);
        }
    }

    [Test]
    public void AForeignKeyDoesNot() => Refused(Sign(Body(), Foreign), "not signed by a key");

    /// <summary>The two in the program are keys of the curve we sign with, and two different ones.</summary>
    [Test]
    public void TheGamesOwnKeysAreTwo()
    {
        Assert.That(UpdateKeys.Ours, Has.Count.EqualTo(2).And.Unique);
        foreach (string pem in UpdateKeys.Ours)
        {
            using var k = ECDsa.Create();
            k.ImportFromPem(pem);
            Assert.That(k.ExportParameters(false).Curve.Oid.Value, Is.EqualTo("1.2.840.10045.3.1.7"));
        }
        Assert.Throws<UnsignedUpdateException>(() => SignedUpdate.Check(Sign(Body(), Right), UpdateKeys.Ours, Repo, Tag, 1, ReleaseName.None));
    }

    /// <summary>Made with "openssl dgst -sha256 -sign", as sign-update.sh does; that key was thrown away.</summary>
    [Test]
    public void ASignatureOfOpensslIsRead()
    {
        const string key = """
            -----BEGIN PUBLIC KEY-----
            MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEmpATVhFal0IDc4TFj8raBJXFV1L3
            TkHm2C8AuLpVgRCrCPctp1lSJ3dJPiw3MyE18C4pD8A1bMB7OKBOF6Ktug==
            -----END PUBLIC KEY-----
            """;
        const string signature = "MEUCIDQbjXDMDjJzpEGXfKqxiX56Learj6b456HA07Y7ADgSAiEA+V5S/o/Ts1Ku4nyyztxyzksM1xpGSA8zIH/sucgWGE8=";
        var text = Encoding.ASCII.GetBytes(Body(sha: new string('0', 64)) + "signature " + signature + "\n");
        Assert.That(SignedUpdate.Check(text, [key], Repo, Tag, 1, ReleaseName.None).Commit, Is.EqualTo(Commit));
        // the library's other form is none of ours
        Refused(Sign(Body(), Right, DSASignatureFormat.IeeeP1363FixedFieldConcatenation), "not signed by a key");
    }

    /// <summary>Every byte of the text, and with that every field; also each of the signature's.</summary>
    [Test]
    public void AChangedByteAnywhereIsRefused()
    {
        var text = Sign(Body(), Right);
        for (int i = 0; i < text.Length; i++)
        {
            var other = (byte[])text.Clone();
            other[i] = (byte)(other[i] == '1' ? '2' : '1');
            Assert.Throws<UnsignedUpdateException>(() => Check(other), "byte " + i);
        }
    }

    /// <summary>The same signature in other letters, and signatures of no numbers.</summary>
    [Test]
    public void ASignatureHasOneSpelling()
    {
        string text = Encoding.ASCII.GetString(Sign(Body(), Right));
        int at = text.LastIndexOf("signature ", StringComparison.Ordinal) + 10;
        string body = text[..(at - 10)], letters = text[at..^1];
        foreach (string other in new[] { " " + letters, letters + " ", letters[..8] + " " + letters[8..], letters + "\n", "MAYCAQACAQA=", "MAYCAQECAQE=", "MAA=", "" })
            Assert.Throws<UnsignedUpdateException>(() => Check(Encoding.ASCII.GetBytes(body + "signature " + other + "\n")), "'" + other + "'");
    }

    [TestCase("repository someone/game", "repository someone/gamf"), TestCase("tag client-0123abcde", "tag client-0123abcdf"), TestCase("commit 0123abcde0", "commit 0123abcde1"),
     TestCase("time 1790000000", "time 1790000001"), TestCase("file aa", "file ab"), TestCase(" 11 ", " 12 "), TestCase("linux", "linuy"), TestCase("update 1", "update 2")]
    public void AChangedFieldIsRefused(string field, string other)
    {
        string text = Encoding.ASCII.GetString(Sign(Body(), Right));
        Assert.That(text, Does.Contain(field));
        Refused(Encoding.ASCII.GetBytes(text.Replace(field, other)), "not signed by a key");
    }

    [Test]
    public void AnotherRepositorysReleaseIsRefused()
    {
        Refused(Sign(Body(), Right), "another repository", repository: "someone/fork");
        Assert.That(Check(Sign(Body(), Right), repository: "Someone/Game").Tag, Is.EqualTo(Tag));       // GitHub's names know no capitals
    }

    /// <summary>The signed text of an old release put into a new one: its tag is another, and an old tag offered again is not newer.</summary>
    [Test]
    public void AnOldReleaseIsRefused()
    {
        var old = Sign(Body(), Right);
        Refused(old, "another release", tag: "client-fedcba987");
        Refused(old, "another release", tag: "client-0123abcd");
        foreach (long running in new[] { Time, Time + 1 })
            Assert.That(Assert.Throws<UpdateRefusedException>(() => Check(old, running: running)).InTheWay, Is.Null);
        Refused(old, "its own age", running: 0);
    }

    [Test]
    public void ACutAnEmptyAndAnOversizedTextAreRefused()
    {
        var text = Sign(Body(), Right);
        for (int n = 0; n < text.Length; n++) Assert.Throws<UnsignedUpdateException>(() => Check(text[..n]), n + " bytes");
        Refused(Encoding.ASCII.GetBytes(Body()), "no signature");
        Refused([.. text, .. "x\n"u8], "no signature");
        Refused([.. text, .. text], "not signed by a key");
        Refused([.. "\uFEFF"u8, .. text], "a letter");
        Refused(null, "too large");
        // rightly signed, but more than anybody would sign
        string more = string.Concat(Enumerable.Range(0, 200).Select(i => $"file {Sha} 1 more-{i}.zip\n"));
        Refused(Sign(Body() + more, Right), "too large");
        Assert.That(Check(Sign(Body() + $"file {Sha} 1 more.zip\n", Right)).TryGet("more.zip", out _, out _), Is.True);
    }

    static readonly string[] WrongForms =
    [
        Body().Replace("update 1", "update 2"), Body().Replace("time", "date"), Body(time: 0), Body().Replace("time 17", "time -17"), Body().Replace("time 1", "time  1"),
        Body(commit: Commit[..39]), Body(commit: Commit.ToUpperInvariant()), Body(commit: "f" + Commit[1..]), Body(tag: "version-0.0826"), Body(repository: "someone"),
        Body(sha: Sha[1..]), Body(sha: Sha.ToUpperInvariant()), Body(size: 0), Body(size: UpdateDownload.MostArchiveBytes + 1), Body(name: "../x.zip"), Body(name: "a/x.zip"), Body(name: "a b.zip"),
        Body() + $"file {new string('b', 64)} 1 {Name}\n", Body() + "note x\n", Body() + "\n", Body() + $"tag {Tag}\n", Body()[(SignedUpdate.Head.Length + 1)..],
        Body()[..Body().IndexOf("file", StringComparison.Ordinal)],
    ];

    /// <summary>A text of our key that is not exactly of this form is not guessed at.</summary>
    [TestCaseSource(nameof(WrongForms))]
    public void ASignedTextOfAnotherFormIsRefused(string body) => Refused(Sign(body, Right), "not of the form", tag: body.Contains("0.0826") ? "version-0.0826" : Tag);

    /// <summary>The name of a release by number says nothing of its commit: the signed text does, and it is for that one number.</summary>
    [Test]
    public void AReleaseByNumberIsBoundToItsTag()
    {
        const string tag = "version-0.827", name = "MS2Godot-0.827-linux-x86_64.tar.xz";
        var text = Sign(Body(tag: tag, commit: "f" + Commit[1..], name: name), Right);
        var s = Check(text, tag: tag);
        Assert.That((s.Tag, s.Commit), Is.EqualTo((tag, "f" + Commit[1..])));
        Assert.That(s.TryGet(UpdateDownload.ArchiveName(tag, false), out _, out _), Is.True);
        foreach (string other in new[] { "version-0.828", "v0.827", "version-0.8270", Tag })
            Assert.Throws<UnsignedUpdateException>(() => Check(text, tag: other), other);
        Assert.Throws<UpdateRefusedException>(() => Check(text, tag: tag, running: Time), "not after the running game");
    }

    /// <summary>The download goes by the same rule as the notice: signed by us and committed later is not enough for a game with a number.</summary>
    [TestCase("version-0.829", "0.828", true)]
    [TestCase("version-0.829", "0.829", true)]
    [TestCase("version-0.829", "0.830", false)]
    [TestCase("version-0.829", ReleaseName.None, true)]
    [TestCase(Tag, "0.828", false)]
    [TestCase(Tag, ReleaseName.None, true)]
    public void ASignedReleaseThatMayNotFollowTheNumberIsRefused(string tag, string number, bool taken)
    {
        var text = Sign(Body(tag: tag), Right);
        if (taken) Assert.That(Check(text, tag: tag, number: number).Tag, Is.EqualTo(tag));
        else Assert.That(Assert.Throws<UpdateRefusedException>(() => Check(text, tag: tag, number: number)).InTheWay, Is.Null);
    }
}

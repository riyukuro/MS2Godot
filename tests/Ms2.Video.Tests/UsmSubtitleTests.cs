using System.Buffers.Binary;
using System.Text;
using Ms2.Formats.Pack;
using Ms2.Video.Usm;
using NUnit.Framework;

namespace Ms2.Video.Tests;

/// <summary>
/// The subtitle stream (@SBT) of a usm: the client's CRI player reads its cues and hands the active one's text (a key of the usm subtitle
/// table) to the movie's onSubtitle (CriMvEasyPlayer::GetSubtitleOnTime @0x140022610, VideoProviderNetStream::SendSubtitle @0x140025990).
/// </summary>
public class UsmSubtitleStreamTests
{
    static byte[] Cue(int unit, int start, int duration, string text, bool nulTerminated = true)
    {
        var t = Encoding.ASCII.GetBytes(text + (nulTerminated ? "\0\0" : ""));
        var p = new byte[20 + t.Length];
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(4), unit);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(8), start);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(12), duration);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(16), t.Length);
        t.CopyTo(p, 20);
        return p;
    }

    static byte[] Usm(params byte[][] chunks)
    {
        var o = new MemoryStream();
        foreach (var c in chunks) o.Write(c);
        return o.ToArray();
    }

    [Test]
    public void TheCuesAreReadWithTheirTimes()
    {
        var usm = UsmFile.Read(Usm(
            Synthetic.Chunk("@SBT", 1, 0, Encoding.ASCII.GetBytes("@UTF header table")),
            Synthetic.Chunk("@SBT", 2, 0, Encoding.ASCII.GetBytes("#HEADER END     ===============\0")),
            Synthetic.Chunk("@SBT", 0, 0, Cue(1000, 1000, 4500, "first")),
            Synthetic.Chunk("@SBT", 0, 0, Cue(1000, 6500, 5000, "second", nulTerminated: false), padding: 3),
            Synthetic.Chunk("@SBT", 0, 1, Cue(1000, 0, 2000, "other channel")),
            Synthetic.Chunk("@SBT", 0, 0, new byte[8]),      // too short for a cue
            Synthetic.Chunk("@SBT", 2, 0, Encoding.ASCII.GetBytes("#CONTENTS END   ===============\0"))));
        Assert.That(usm.Subtitles, Is.EqualTo(new[]
        {
            new UsmFile.Cue(0, 1.0, 5.5, "first"),
            new UsmFile.Cue(0, 6.5, 11.5, "second"),
            new UsmFile.Cue(1, 0.0, 2.0, "other channel"),
        }));
        Assert.That(usm.UnknownChunks, Is.EqualTo(0), "the subtitle stream is a known stream");
    }

    /// <summary>The text is the cue's from its start to its end, "" between cues and after the last (the client sends the changed text, an
    /// empty one when a cue ends); a channel shows only its own cues; a later started cue replaces an earlier one still running.</summary>
    [Test]
    public void TheActiveCueIsTheOneRunningAtTheTime()
    {
        var usm = UsmFile.Read(Usm(
            Synthetic.Chunk("@SBT", 0, 0, Cue(1000, 1000, 4500, "a")),
            Synthetic.Chunk("@SBT", 0, 0, Cue(1000, 6500, 5000, "b")),
            Synthetic.Chunk("@SBT", 0, 0, Cue(1000, 8000, 1000, "c")),
            Synthetic.Chunk("@SBT", 0, 1, Cue(1000, 0, 100000, "x"))));
        string At(double t, int channel = 0) => usm.SubtitleAt(channel, t);
        Assert.That(At(0.5), Is.EqualTo(""), "before the first cue");
        Assert.That(At(1.0), Is.EqualTo("a"), "a cue starts on its time");
        Assert.That(At(5.49), Is.EqualTo("a"));
        Assert.That(At(5.5), Is.EqualTo(""), "a cue ends on its end time");
        Assert.That(At(6.4), Is.EqualTo(""), "between cues");
        Assert.That(At(7.0), Is.EqualTo("b"));
        Assert.That(At(8.5), Is.EqualTo("c"), "the later cue replaces the running one");
        Assert.That(At(9.5), Is.EqualTo("b"), "and the earlier one shows again when it ends");
        Assert.That(At(12.0), Is.EqualTo(""), "after the last cue");
        Assert.That(At(12.0, 1), Is.EqualTo("x"), "the other channel's cue");
        Assert.That(At(3.0, 2), Is.EqualTo(""), "a channel without cues");
    }

    [Test]
    public void AMovieWithoutSubtitlesHasNone()
    {
        var usm = UsmFile.Read(Usm(Synthetic.Chunk("@SFV", 1, 0, Synthetic.VideoHeader(16, 16, 30, 1, 1, 8))));
        Assert.That(usm.Subtitles, Is.Empty);
        Assert.That(usm.SubtitleAt(0, 1.0), Is.EqualTo(""));
    }

}

[DataFixture]
public class UsmSubtitleDataTests
{
    static readonly string[] Archives = { "Resource/Movie/Common", "Resource/Movie/Item", "Resource/Movie/Emotion" };

    /// <summary>The opening cut scene movie: the KMS2 data carries its captions in the picture (no subtitle stream), the GMS2 data has a clean picture
    /// and the 28 captions as a subtitle stream whose keys the usm subtitle table translates.</summary>
    [DataCase("MS2_DATA", 0, null, 0.0, null, 0.0)]
    [DataCase("MS2_GMS2_DATA", 28, "Common_Opening_caption1", 1.0, "Common_Opening_caption28", 184.5)]
    [GameData]
    public void TheOpeningMovieSubtitles(string variable, int cues, string first, double firstStart, string last, double lastStart)
    {
        var data = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(data) || !File.Exists(Path.Combine(data, "Resource/Movie/Common.m2d"))) Assert.Ignore($"{variable}: no movie archives");
        using var packs = new PackSet(data);
        byte[] bytes = null;
        foreach (var archive in Archives)
            if (packs.FindByFileName(archive, "Common_Opening.usm") is { } entry) { bytes = packs.Read(archive, entry); break; }
        Assert.That(bytes, Is.Not.Null, variable);
        var video = UsmVideo.Open(bytes);
        Assert.That(video, Is.Not.Null, variable);
        var subs = video.File.Subtitles;
        Assert.That(subs.Count, Is.EqualTo(cues), variable);
        if (cues == 0) return;
        Assert.That((subs[0].Text, subs[0].Start, subs[0].End), Is.EqualTo((first, firstStart, 5.5)), variable);
        Assert.That((subs[^1].Text, subs[^1].Start), Is.EqualTo((last, lastStart)), variable);
        Assert.That(subs.All(c => c.Channel == 0 && c.End > c.Start && c.Text.StartsWith("Common_Opening_caption")), Is.True, variable);
        Assert.That(video.File.SubtitleAt(0, 2.0), Is.EqualTo(first), variable);
        Assert.That(video.File.SubtitleAt(0, 0.5), Is.EqualTo(""), variable);
    }
}

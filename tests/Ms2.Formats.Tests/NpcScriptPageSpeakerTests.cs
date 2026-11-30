using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The page's speaker fields (CCinematicContent::vfunc_2, scriptcontent.cpp:259-265): leftIllust, rightIllust, speakerIllust,
/// speakerNpc, myTalk, otherNpcTalk and imagePlate of every &lt;content&gt; of every npc and quest script file read as written.
/// </summary>
[DataFixture]
public class NpcScriptPageSpeakerTests
{
    [Test, GameData]
    public void EveryScriptPageReadsItsSpeakerFields()
    {
        using var packs = new PackSet(RcGap.Data(DataSets.Var));
        var files = packs.List("Xml").Where(e => e.StartsWith("script/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.That(files, Is.Not.Empty);
        int pages = 0, left = 0, right = 0, speakerIllust = 0, speakerNpc = 0, myTalk = 0, other = 0, plate = 0;
        var bad = new List<string>();
        foreach (var f in files)
            foreach (var c in GameStrings.Parse(packs.Read("Xml", f)).Descendants("content"))
            {
                pages++;
                var ct = NpcScriptTable.Content.Parse(c);
                string Text(string a) => (string)c.Attribute(a);
                int Num(string a) => int.TryParse(Text(a), out int v) ? v : 0;
                if (ct.LeftIllust != Text("leftIllust") || ct.RightIllust != Text("rightIllust") || ct.SpeakerIllust != Text("speakerIllust")
                    || ct.ImagePlate != Text("imagePlate")) bad.Add($"{f}: an illust field differs");
                if (ct.SpeakerNpc != Num("speakerNpc") || ct.MyTalk != Num("myTalk") || ct.OtherNpcTalk != Num("otherNpcTalk")) bad.Add($"{f}: a speaker number differs");
                if (!string.IsNullOrEmpty(ct.LeftIllust)) left++;
                if (!string.IsNullOrEmpty(ct.RightIllust)) right++;
                if (!string.IsNullOrEmpty(ct.SpeakerIllust)) speakerIllust++;
                if (!string.IsNullOrEmpty(ct.ImagePlate)) plate++;
                if (ct.SpeakerNpc != 0) speakerNpc++;
                if (ct.MyTalk != 0) myTalk++;
                if (ct.OtherNpcTalk != 0) other++;
            }
        TestContext.WriteLine($"{DataSets.Var}: {files.Count} script files, {pages} pages: leftIllust {left}, rightIllust {right}, speakerIllust {speakerIllust}, " +
                              $"speakerNpc {speakerNpc}, myTalk {myTalk}, otherNpcTalk {other}, imagePlate {plate}");
        Assert.That(left, Is.GreaterThan(0));
        Assert.That(myTalk, Is.GreaterThan(0), "the data has myTalk pages");
        Assert.That(bad, Is.Empty);
    }
}

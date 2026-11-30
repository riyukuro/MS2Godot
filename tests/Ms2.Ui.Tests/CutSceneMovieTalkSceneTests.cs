using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The talk's movie page (NpcTalk mode 3 sub 10, UITalkManager::PlayCutSceneMovie @0x141b1f840 -> UICutSceneMovie::PlayScene
/// @0x14190f110, uicutscenemovie.cpp:166-172): the scene plays at once in its own field, else it waits for that field's entry
/// (PlayCurrentScene :175-181 -> PlayPendingScene :458-466) in place of the field's transition movie, and while it waits the
/// loading screen shows no picture (HasSceneVideo :184-193).
/// </summary>
[NonParallelizable]
public class CutSceneMovieTalkSceneTests
{
    static CutSceneMovie Movie(List<IOutPacket> sent) => new(sent.Add);

    [Test]
    public void TheSceneOfTheFieldThePlayerIsInPlaysAtOnce()
    {
        var sent = new List<IOutPacket>();
        var m = Movie(sent);
        m.PlayScene(52000035, "Common/loading_blackmoon_abyss.usm", 52000035);
        Assert.That(m.Path, Is.EqualTo("Common/loading_blackmoon_abyss.usm"));
        Assert.That(m.CutSceneId, Is.Zero);
        Assert.That(m.ScenePath, Is.Empty, "played, so forgotten");
        m.Exit();
        Assert.That((m.IsPlaying, sent.Count), Is.EqualTo((false, 0)), "its skip stops it and sends nothing");
    }

    [Test]
    public void TheSceneOfAnotherFieldWaitsForThatFieldsEntry()
    {
        var m = Movie(new List<IOutPacket>());
        m.PlayScene(2010043, "Common/Loading_Karkar.usm", 2000062);
        Assert.That(m.IsPlaying, Is.False);
        Assert.That(m.HasSceneVideo(() => false), Is.True, "the move's loading screen keeps the field on screen");
        int asked = 0;
        m.PlayCurrentScene(2000183, () => { asked++; return ""; });
        Assert.That(m.IsPlaying, Is.False, "a third field: the scene keeps waiting");
        Assert.That(asked, Is.Zero, "and the field's own movie is not looked up");
        m.PlayCurrentScene(2010043, () => { asked++; return "Common/other.usm"; });
        Assert.That(m.Path, Is.EqualTo("Common/Loading_Karkar.usm"));
        Assert.That(asked, Is.Zero);
        Assert.That(m.HasSceneVideo(() => false), Is.False);
    }

    [Test]
    public void TheTalkSceneDoesNotPauseTheAutoFind()
    {
        int pauses = 0;
        var m = new CutSceneMovie(_ => { }) { AutoFindPause = () => pauses++ };
        m.PlayScene(52000087, "Common/Karkar_Epilogue.usm", 52000087);
        Assert.That(m.IsPlaying, Is.True);
        Assert.That(pauses, Is.Zero, "only PlayDefaultScene pauses it (:451)");
    }
}

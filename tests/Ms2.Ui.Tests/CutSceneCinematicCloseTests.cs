using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The Cinematic packet's Close (FUN_1419080b0 leaves the mode at 0) and the key handler's end (vfunc_13 -> SendTrigger gates on
/// the skip state, uicutscenecinematic.cpp:495-503).</summary>
public class CutSceneCinematicCloseTests
{
    static ByteReader R(Action<ByteWriter> f)
    {
        var w = new ByteWriter();
        f(w);
        return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    sealed class Pane : ICinematicPane
    {
        public bool Loaded => true;
        public readonly List<string> Calls = new();
        public void SetCinematic(int id, string text) => Calls.Add($"setCinematic:{id}");
        public void SetOpening(string text, bool isOpening) => Calls.Add("setOpening");
        public void SetIntro(string text) => Calls.Add("setIntro");
        public void SetScript(string name, string text, string illust, int align) => Calls.Add("setScript");
        public void HideScript() => Calls.Add("hideScript");
        public void Close() => Calls.Add("close");
        public void SetSkip(bool on, string key, string label, bool skipVisible) => Calls.Add($"setSkip:{on}");
        public void SetSkipVisible(bool visible) => Calls.Add($"setSkipVis:{visible}");
        public void SetCaption(CinematicPacket.Caption c, string text1, string text2) => Calls.Add("setCaption");
    }

    static void Packet(CutSceneCinematic c, Action<ByteWriter> f) => c.Apply(CinematicPacket.Read(R(f)));

    [Test]
    public void ACloseBeforeThePaneLoadsLeavesNothingToReplay()
    {
        var c = new CutSceneCinematic();
        Packet(c, w => { w.WriteByte(1); w.WriteBool(true); });
        Packet(c, w => { w.WriteByte(3); w.WriteInt(7); w.WriteUnicodeString("hello"); w.WriteUnicodeString("x"); });
        Packet(c, w => w.WriteByte(2));
        var pane = new Pane();
        c.Pane = pane;
        c.Replay();
        Assert.That(pane.Calls, Does.Not.Contain("setCinematic:7"), "the closed cinematic is not shown again when the movie loads");
    }

    [Test]
    public void TheEndKeySendsTheTriggerOnlyWithASkipPrompt()
    {
        var c = new CutSceneCinematic();
        int sent = 0;
        c.SendTrigger = () => sent++;
        Packet(c, w => { w.WriteByte(1); w.WriteBool(true); });
        c.ForceEnd();
        Assert.That(sent, Is.EqualTo(0), "no skip state: no trigger");
        Packet(c, w => { w.WriteByte(1); w.WriteBool(true); });
        c.SetSkip(2, "k", "l");
        c.ForceEnd();
        Assert.That(sent, Is.EqualTo(1), "skip state 2: the trigger goes");
    }
}

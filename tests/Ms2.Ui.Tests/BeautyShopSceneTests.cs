using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public sealed class BeautyShopSceneTests
{
    /// <summary>OnMessage (@0x141ac84a0, uiscenegame.cpp:516-535): moveMyPC keeps the two ids, openDialog the UI id, setCubeID the cube.</summary>
    [Test]
    public void MessagesKeepWhatTheTalkAndTheCubeSend()
    {
        var s = new BeautyShopScene();
        Assert.That(s.OnMessage("moveMyPC", 77, 11000123u), Is.True);
        Assert.That(s.OnMessage("openDialog", 0x4eee), Is.True);
        Assert.That(s.OnMessage("setCubeID", "cube-1"), Is.True);
        Assert.That(s.OnMessage("other"), Is.False);
        Assert.That((s.NpcObjectId, s.NpcId, s.DialogId, s.CubeId), Is.EqualTo((77, 11000123u, 0x4eee, "cube-1")));
        Assert.That(s.OpensDialog, Is.EqualTo(0x4eee));
        s.SetDialogMode(1);
        Assert.That(s.OpensDialog, Is.EqualTo(0x4e79), "the dialog mode wins");
    }

    /// <summary>vfunc_28 OnExit (:497-513): an open dialog answers, with none the scene goes back to the field.</summary>
    [Test]
    public void ExitGoesToTheDialogOrTheField()
    {
        var s = new BeautyShopScene();
        var log = new List<string>();
        s.DialogExit = () => log.Add("dialog");
        s.LeaveToField = () => log.Add("field");
        s.OnExit();
        s.OnMessage("openDialog", 0x4eee);
        s.OnExit();
        Assert.That(log, Is.EqualTo(new[] { "field", "dialog" }));
    }

    /// <summary>vfunc_49 (:442-465): the state clears; a cube id sends FunctionCube mode 7 with it once, none sends nothing.</summary>
    [Test]
    public void LeaveClearsAndSendsTheCubeCloseOnce()
    {
        var s = new BeautyShopScene();
        var sent = new List<FunctionCubeStoreCloseRequest>();
        s.Send = sent.Add;
        s.Leave();
        Assert.That(sent, Is.Empty);
        s.OnMessage("openDialog", 5);
        s.OnMessage("setCubeID", "cube-1");
        s.Leave();
        s.Leave();
        Assert.That(sent, Is.EqualTo(new[] { new FunctionCubeStoreCloseRequest("cube-1") }));
        Assert.That((s.DialogId, s.CubeId), Is.EqualTo((0, "")));
    }
}

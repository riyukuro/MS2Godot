using System.Numerics;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public sealed class BeautyShopSceneTests
{
    /// <summary>FUN_141901390 (uibeautyshopscene.cpp Enter/Leave): the scene takes the own pc's move channel while it runs and gives it
    /// back at the leave.</summary>
    [Test]
    public void TheSceneHoldsTheMoveKeyBetweenEnterAndLeave()
    {
        var s = new BeautyShopScene();
        Assert.That(KeyInput.Shared.MoveHeld, Is.False);
        s.Enter();
        Assert.That((s.KeysHeld, KeyInput.Shared.MoveHeld), Is.EqualTo((true, true)));
        s.Leave();
        s.Leave();
        Assert.That((s.KeysHeld, KeyInput.Shared.MoveHeld), Is.EqualTo((false, false)));
    }

    /// <summary>vfunc_48 (uiscenegame.cpp:419-436) takes the channel on every enter, the cube route (OpenCubeSubScene,
    /// functioncubeobject.cpp:1059-1070) included: a cube's sub scene holds the pc until the leave.</summary>
    [Test]
    public void TheCubeRouteHoldsTheMoveKeyBetweenEnterAndLeave()
    {
        var s = new BeautyShopScene();
        Assert.That(KeyInput.Shared.MoveHeld, Is.False);
        s.EnterFromCube("x");
        Assert.That((s.CubeId, s.KeysHeld, KeyInput.Shared.MoveHeld), Is.EqualTo(("x", true, true)));
        s.Leave();
        Assert.That((s.KeysHeld, KeyInput.Shared.MoveHeld), Is.EqualTo((false, false)));
    }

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

    /// <summary>FUN_141ac8b00 (@0x141ac8b00, uiscenegame.cpp:611-639) and FUN_141ac9310 (:700-709): eye is 350 units in
    /// front of player at +80 Z, look-at shifts -50 along right at +80 Z, and rotation aims eye at look-at.</summary>
    [Test]
    public void ComputeCameraPosePlacesEyeInFrontAndOffsetsLookAt()
    {
        // Rotation (90, 0, 0) looks along +X with +Z up (CameraMath.FromEuler col0 = (1,0,0)), so kA = (-1,0,0), kB = (0,1,0).
        var player = new Vector3(1000f, 2000f, 300f);
        var (eye, rot, lookAt) = BeautyShopScene.ComputeCameraPose(player, new Vector3(90f, 0f, 0f));
        Assert.That(eye.X, Is.EqualTo(650f).Within(1e-3f));
        Assert.That(eye.Y, Is.EqualTo(2000f).Within(1e-3f));
        Assert.That(eye.Z, Is.EqualTo(380f).Within(1e-3f));
        Assert.That(lookAt.X, Is.EqualTo(1000f).Within(1e-3f));
        Assert.That(lookAt.Y, Is.EqualTo(1950f).Within(1e-3f));
        Assert.That(lookAt.Z, Is.EqualTo(380f).Within(1e-3f));
        var expectedRot = CameraMath.Euler(eye.X, eye.Y, eye.Z, lookAt.X, lookAt.Y, lookAt.Z);
        Assert.That((rot.X, rot.Y, rot.Z), Is.EqualTo(expectedRot));

        // Top-down home camera applies the -90 deg X rotation before projecting onto XY.
        var (homeEye, _, _) = BeautyShopScene.ComputeCameraPose(player, new Vector3(90f, 45f, -40f), homeTopDown: true);
        Assert.That(Vector3.Distance(new Vector3(homeEye.X, homeEye.Y, 0), new Vector3(player.X, player.Y, 0)),
            Is.EqualTo(350f).Within(1e-2f));
        Assert.That(homeEye.Z, Is.EqualTo(380f).Within(1e-3f));
    }

    /// <summary>FUN_141ac8e90 (@0x141ac8e90, uiscenegame.cpp:650-679): portal takes priority over NPC; NPC offsets 100 units
    /// along horizontal player-minus-camera direction; ground hit lifts Z by +1; Enter/Leave fire camera hooks once.</summary>
    [Test]
    public void ComputePlayerPositionAndEnterLeaveCameraHooks()
    {
        var player = new Vector3(100f, 0f, 50f);
        var cam = new Vector3(0f, 0f, 50f);
        var portal = new Vector3(500f, 600f, 200f);
        var npc = new Vector3(300f, 400f, 100f);

        // Portal hit wins over NPC
        var pPos = BeautyShopScene.ComputePlayerPosition(player, cam, portal, npc, v => new Vector3(v.X, v.Y, 10f));
        Assert.That(pPos, Is.EqualTo(new Vector3(500f, 600f, 11f)));

        // Without portal (or portal ray miss), NPC offset is npc - Normalize(player - cam) with Z=0 * 100
        var nPos = BeautyShopScene.ComputePlayerPosition(player, cam, null, npc, v => new Vector3(v.X, v.Y, 20f));
        Assert.That(nPos, Is.EqualTo(new Vector3(200f, 400f, 21f)));

        // Ray miss returns null
        Assert.That(BeautyShopScene.ComputePlayerPosition(player, cam, portal, npc, _ => null), Is.Null);

        // Enter / Leave hooks fire symmetrically once per session
        var s = new BeautyShopScene();
        var log = new List<string>();
        s.OnEnterPositionAndCamera = (p, n) => log.Add($"enter:{p}:{n}");
        s.OnLeavePositionAndCamera = () => log.Add("leave");
        s.OnMessage("moveMyPC", 12, 34u);
        s.Enter();
        s.Enter();
        s.Leave();
        s.Leave();
        Assert.That(log, Is.EqualTo(new[] { "enter:12:34", "leave" }));
    }

    /// <summary>FUN_141ac8900 (@0x141ac8900, uiscenegame.cpp:593-606): leaving in a home restores mode 0x11 (keep=false),
    /// while leaving in a regular field restores target mode 2 (keep=true).</summary>
    [Test]
    public void LeaveCameraTargetSelectsHomeModeInHomeAndTargetModeInField()
    {
        Assert.That(BeautyShopScene.LeaveCameraTarget(inHome: false), Is.EqualTo((2, true)));
        Assert.That(BeautyShopScene.LeaveCameraTarget(inHome: true), Is.EqualTo((0x11, false)));

        var s = new BeautyShopScene();
        var modes = new List<(int Mode, bool Keep)>();
        s.OnLeaveCameraMode = (m, k) => modes.Add((m, k));

        s.IsInHome = () => false;
        s.Enter();
        s.Leave();

        s.IsInHome = () => true;
        s.Enter();
        s.Leave();

        Assert.That(modes, Is.EqualTo(new[] { (2, true), (0x11, false) }));
    }
}

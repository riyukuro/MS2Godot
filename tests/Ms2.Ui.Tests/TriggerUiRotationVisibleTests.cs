using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Trigger Ui sub 10 immediate rotation (CTriggerService::FUN_1418642e0, triggerservice.cpp:1072-1083;
/// PCBase::vfunc_21, gameobject.cpp:417), Ui sub 11 LookAtPoint (CTriggerService::FUN_1418643c0, :1086-1097;
/// PCBase::LookAtPoint, pcbase.cpp:1352-1388), and Trigger type 0x14 SetVisibleUI including GroupMessengerBrowser
/// (triggerservice.cpp:707-722, uigroupmessenger.cpp:1449-1452).
/// </summary>
public class TriggerUiRotationVisibleTests
{
    static byte[] UiPointBody(byte type, byte sub, short x, short y, short z, bool flag)
    {
        var w = new ByteWriter();
        w.WriteByte(type);
        w.WriteByte(sub);
        w.WriteShort(x);
        w.WriteShort(y);
        w.WriteShort(z);
        w.WriteBool(flag);
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }

    [Test]
    public void Sub10WithImmediateFlagCallsSnapRotZAndLeavesNothingUnapplied()
    {
        float? turned = null, snapped = null;
        var left = new List<TriggerUiCommand>();

        Assert.That(TriggerGuide.Apply(
            UiPointBody(9, TriggerObjects.UiTurn, 0, 0, 135, true),
            ProtocolProfile.Kms2525, null, null, null,
            z => turned = z, left.Add, null, null,
            snapRotZ: z => snapped = z), Is.True);

        Assert.That(turned, Is.EqualTo(135f));
        Assert.That(snapped, Is.EqualTo(135f));
        Assert.That(left, Is.Empty);
    }

    [Test]
    public void Sub11LookAtDispatchesPointAndFlagAndComputesClientYaw()
    {
        Vector3? target = null;
        bool? immediate = null;
        var left = new List<TriggerUiCommand>();

        Assert.That(TriggerGuide.Apply(
            UiPointBody(9, TriggerObjects.UiLookAt, 300, -450, 150, true),
            ProtocolProfile.Kms2525, null, null, null,
            null, left.Add, null, null, null,
            lookAt: (pt, imm) => { target = pt; immediate = imm; }), Is.True);

        Assert.That(target, Is.EqualTo(new Vector3(300f, -450f, 150f)));
        Assert.That(immediate, Is.True);
        Assert.That(left, Is.Empty);

        // GMS2 type byte 8 maps to client type 9
        target = null; immediate = null;
        Assert.That(TriggerGuide.Apply(
            UiPointBody(8, TriggerObjects.UiLookAt, -150, 0, 0, false),
            ProtocolProfile.Gms2, null, null, null,
            null, left.Add, null, null, null,
            lookAt: (pt, imm) => { target = pt; immediate = imm; }), Is.True);
        Assert.That(target, Is.EqualTo(new Vector3(-150f, 0f, 0f)));
        Assert.That(immediate, Is.False);

        // Forward = (sin z, -cos z) in MS2 XY
        Assert.That(TriggerGuide.LookAtYawDeg(Vector3.Zero, new Vector3(0, -100, 0)), Is.EqualTo(0f).Within(1e-3f));
        Assert.That(TriggerGuide.LookAtYawDeg(Vector3.Zero, new Vector3(100, 0, 0)), Is.EqualTo(90f).Within(1e-3f));
        Assert.That(TriggerGuide.LookAtYawDeg(Vector3.Zero, new Vector3(0, 100, 0)), Is.EqualTo(180f).Within(1e-3f));
        Assert.That(TriggerGuide.LookAtYawDeg(Vector3.Zero, new Vector3(-100, 0, 0)), Is.EqualTo(270f).Within(1e-3f));
        Assert.That(TriggerGuide.LookAtYawDeg(new Vector3(50, 50, 0), new Vector3(50, 50, 200)), Is.Null);
    }

    [Test]
    public void SetVisibleUiFindsBothMessengerBrowserAndGroupMessengerBrowser()
    {
        var groupBrowser = new GroupMessengerBrowserController();
        var messenger = new MessengerBrowser();
        var found = TriggerVisibleUi.Apply(1, "MessengerBrowser,GroupMessengerBrowser", new UiController[] { groupBrowser }, messenger);
        Assert.That(found, Is.EqualTo(new[] { "MessengerBrowser", "GroupMessengerBrowser" }));
    }
}

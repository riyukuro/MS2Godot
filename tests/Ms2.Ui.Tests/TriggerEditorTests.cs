using System.Numerics;
using System.Xml.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// <see cref="TriggerEditor"/> over the use replies both servers send for a trigger tool (a FunctionUI cube of
/// UseUiFunction TriggerTool, sub-kind 1): the server toggles the cube between its default state and the taken one, so the
/// first use answers flag 1 (the editor opens, CFunctionCubeObject::OpenTriggerEditor, functioncubeobject.cpp:1029-1040),
/// the second flag 0. The editor's close sends FunctionCube mode 7 and the cube id (uitriggereditordialog.cpp:191-199).
/// </summary>
public class TriggerEditorTests
{
    static readonly ObjectData Tool = ObjectData.Parse(XDocument.Parse(
        "<ms2><FunctionCube UseKfm=\"1\" ControlType=\"FunctionUI\" UseUiFunction=\"TriggerTool\" StateChangeAction=\"ActionKey\" DefaultState=\"0\"/></ms2>"), 1);

    const long Own = 7, Other = 8;
    static readonly Vector3 At = new(450, 300, 150);

    sealed class Harness
    {
        public readonly FunctionCubes Table = new();
        public readonly TriggerEditor Editor = new();
        public readonly List<string> Closed = new();
        public int Changes;

        public Harness()
        {
            Editor.SendClose = Closed.Add;
            Editor.Changed += () => Changes++;
        }

        public FunctionCubes.Cube Place(int key) => Table.Place(key, 5, Tool, 50100001, 0, At);

        /// <summary>The server's InteractCube update (both servers: mode 3, id, state, u8 update), then its use reply (KMS
        /// mode 6 / GMS2 mode 5: owner, id, flag), applied as the session applies them.</summary>
        public void Use(long owner, string id, bool taken, ProtocolProfile profile = null)
        {
            profile ??= ProtocolProfile.Kms2525;
            Table.Apply(Read(profile, w => { w.WriteByte(3); w.WriteUnicodeString(id); w.WriteInt(taken ? 2 : 1); w.WriteByte(1); }), 0);
            var m = Read(profile, w =>
            {
                w.WriteByte((byte)(profile.IsGms2 ? 5 : 6)); w.WriteLong(owner); w.WriteUnicodeString(id); w.WriteBool(taken);
            });
            Editor.OnUse(m, Table.Apply(m, Own), Own, Table);
        }

        FunctionCubeReply Read(ProtocolProfile profile, Action<ByteWriter> write)
        {
            var w = new ByteWriter();
            write(w);
            return FunctionCubeReply.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()), profile, Table.IsNurturing, Table.Has);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TheSecondUseOfTheEditedCubeClosesItAndTheThirdOpensItAgain(bool gms2)
    {
        var h = new Harness();
        var profile = gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        var c = h.Place(0x010203);
        Assert.That(c.SubKind, Is.EqualTo(TriggerEditor.DialogSubKind));

        h.Use(Own, c.Id, taken: true, profile);
        Assert.That((h.Editor.IsOpen, h.Editor.CubeId), Is.EqualTo((true, c.Id)), "use 1: flag 1 opens the editor");

        // use 2: the server's toggle back (flag 0); the client ignores it, the stand-in closes (no dialog to close here)
        h.Use(Own, c.Id, taken: false, profile);
        Assert.That(h.Editor.IsOpen, Is.False, "use 2: the edited cube's flag 0 closes it");
        Assert.That(h.Closed, Is.Empty, "the server released the cube already: no close packet");

        h.Use(Own, c.Id, taken: true, profile);
        Assert.That((h.Editor.IsOpen, h.Editor.CubeId), Is.EqualTo((true, c.Id)), "use 3: flag 1 opens it again, it does not toggle");
    }

    [Test]
    public void AnotherPcsUseAndAnotherCubesFlagZeroLeaveTheEditorAlone()
    {
        var h = new Harness();
        var a = h.Place(0x010203);
        var b = h.Place(0x010204);
        h.Use(Own, a.Id, taken: true);

        h.Use(Other, b.Id, taken: true);
        h.Use(Other, a.Id, taken: false);
        h.Use(Own, b.Id, taken: false);
        Assert.That((h.Editor.IsOpen, h.Editor.CubeId), Is.EqualTo((true, a.Id)));
        Assert.That(h.Closed, Is.Empty);
    }

    [Test]
    public void OpeningOnAnotherCubeClosesTheFirstWithItsModeSeven()
    {
        var h = new Harness();
        var a = h.Place(0x010203);
        var b = h.Place(0x010204);
        h.Use(Own, a.Id, taken: true);

        // OpenTriggerEditor (:1031-1032): an open editor is closed (vfunc_67 sends mode 7 of its cube) before the new one opens
        h.Use(Own, b.Id, taken: true);
        Assert.That((h.Editor.IsOpen, h.Editor.CubeId), Is.EqualTo((true, b.Id)));
        Assert.That(h.Closed, Is.EqualTo(new[] { a.Id }));
    }

    [Test]
    public void RemovingTheEditedCubeClosesItAndOtherRemovalsDoNot()
    {
        var h = new Harness();
        var a = h.Place(0x010203);
        var b = h.Place(0x010204);
        h.Use(Own, a.Id, taken: true);

        // FUN_141230df0 (:2682-2689): another cube's removal only refreshes the install list
        Assert.That(h.Table.Remove(b.Id), Is.True);
        Assert.That(h.Editor.IsOpen, Is.True);
        Assert.That(h.Closed, Is.Empty);

        // the edited cube's removal closes the dialog, whose close sends mode 7
        Assert.That(h.Table.Remove(a.Id), Is.True);
        Assert.That(h.Editor.IsOpen, Is.False);
        Assert.That(h.Closed, Is.EqualTo(new[] { a.Id }));

        // a closed editor no longer follows the old table
        var c = h.Place(0x010203);
        h.Table.Remove(c.Id);
        Assert.That(h.Closed, Is.EqualTo(new[] { a.Id }));
    }

    [Test]
    public void TheFieldOrCharacterLeaveDropsTheEditorWithoutAPacket()
    {
        var h = new Harness();
        var a = h.Place(0x010203);
        h.Use(Own, a.Id, taken: true);
        int changes = h.Changes;

        h.Editor.Reset();
        Assert.That(h.Editor.IsOpen, Is.False);
        Assert.That(h.Closed, Is.Empty);
        Assert.That(h.Changes, Is.EqualTo(changes + 1), "the labels hear the close");

        // the old field's table is no longer watched
        h.Table.Remove(a.Id);
        Assert.That(h.Closed, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TheCloseIsFunctionCubeModeSevenWithTheCubeId(bool gms2)
    {
        var profile = gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        var w = new ByteWriter();
        new FunctionCubeTriggerEditorCloseRequest("1_66051").Write(w, profile);
        var r = new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
        Assert.That(r.ReadByte(), Is.EqualTo(gms2 ? 6 : 7));
        Assert.That(r.ReadUnicodeString(), Is.EqualTo("1_66051"));
        Assert.That(r.Available, Is.EqualTo(0));
    }
}

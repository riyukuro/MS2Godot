using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Maple2.PacketLib.Tools;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Net.Wire;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_face_trigger.tscn, game data) of the trigger's Ui sub 9 (face emotion) on another player,
/// through the session's own Trigger read: CTriggerService::FUN_1418641e0 (triggerservice.cpp:1052-1068) takes the object of the
/// id from WorldService::FUN_141bd1200 (worldservice_1.cpp:6153), which casts any field object to PCBase, so another player's
/// face plays the name with its text keys off, and an empty name rests it.
/// - a Trigger 0x9/9 with another player's object id plays that face on the player (not logged as not applied);
/// - the empty name rests it; a name with no entry in the face group changes nothing (FUN_14166ef10 returns, pcbase.cpp:3696-3698);
/// - an id with no object does nothing and is not a fault.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteFaceTriggerCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const int Other = 5;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var layer = new RemoteLayer(field, builder, 1);
        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, new FieldAddUser { ObjectId = Other, User = new UserBlock { Name = "r", CharacterId = 105, Gender = 1 } }, false));
        layer._Process(0);
        var face = layer.UserFace(Other);
        Check(face?.Group != null, "the other player has no face emotion group");

        var ls = new LiveSession();
        var game = new TcpTransport();
        typeof(LiveSession).GetField("game", Private)!.SetValue(ls, game);
        typeof(LiveSession).GetField("remote", Private)!.SetValue(ls, layer);
        var drain = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), ls, typeof(LiveSession).GetMethod("DrainGame", Private)!);
        var trigNot = (HashSet<int>)typeof(LiveSession).GetField("triggersNotApplied", Private)!.GetValue(ls)!;
        ushort trigger = game.Profile.Number(Inbound.Trigger);
        void Send(int id, string name)
        {
            var w = new ByteWriter();
            w.WriteByte(TriggerObjects.Ui); w.WriteByte(TriggerObjects.UiFaceEmotion); w.WriteInt(id); w.WriteString(name);
            game.Incoming.Enqueue(new RawPacket(trigger, w.Buffer.AsSpan(0, w.Length).ToArray()));
            drain();
        }

        string name = face?.Group?.Names.FirstOrDefault(n => n.StartsWith("Trigger_", System.StringComparison.Ordinal)) ?? "";
        Check(name.Length > 0, "the face group has no Trigger_ entry to play");
        string rest = face?.Current;
        int faults = ls.PacketFaults;
        Send(Other, name);
        Check(face != null && face.Current == name, $"sub 9 on another player: face '{face?.Current}', want '{name}'");
        Check(face != null && !face.TextKeys, "sub 9 left the other player's text keys on");
        Check(!trigNot.Contains(TriggerObjects.Ui << 8 | TriggerObjects.UiFaceEmotion), "sub 9 on another player was logged as not applied");
        Send(Other, "NoSuchEmotion_Check");
        Check(face != null && face.Current == name, $"a name with no entry changed the face to '{face?.Current}'");
        Send(Other, "");
        Check(face != null && face.Current == face.Rest, $"the empty name: face '{face?.Current}', want the rest face '{face?.Rest}'");
        Send(999, name);
        Check(ls.PacketFaults == faults, $"the packets faulted: {ls.LastPacketFault}");

        GD.Print($"remote face trigger: group {face?.Group?.ItemCode ?? "none"}, rest '{rest}', played '{name}', faults {ls.PacketFaults - faults}");
        game.Dispose();
        ls.Free();
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "remote face trigger: ok" : $"remote face trigger: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

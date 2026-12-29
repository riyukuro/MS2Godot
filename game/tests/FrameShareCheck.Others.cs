using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Net.Wire;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// frame_share's --recording FILE (.msb, the player's own): the longest stay of the recording that has other players is played on the
/// loaded field from the moment it stands, at the recorded times, into a remote layer as a live session's: the other players and the
/// npcs the server sent, their moves, skills, buffs and stats. --field must name the map the stay was on. The own player stands where
/// the recorder came in. Not played: what the live session's windows do with a packet (chat, shops, quests).
/// The entry "packets" is the reading of the packets; the layer's own work is under its nodes' types. Nodes that players bring get
/// their markers when the next round begins, so several short rounds (--rounds 4 --seconds 20) show them.
/// </summary>
public partial class FrameShareCheck
{
    string recording;
    Net.RemoteLayer others;
    readonly List<(double At, RawPacket Packet)> play = new();
    int played, refused, packetsEntry, joined, left;
    long playFrom;

    void AddOthers()
    {
        var file = MsbFile.Read(recording);
        var profile = ProtocolProfile.ForVersion(file.Build) ?? ProtocolProfile.Kms2525;
        int self = 0, bestSelf = 0, bestUsers = 0, users = 0, begin = -1, bestBegin = -1, bestEnd = -1;
        void Close(int end) { if (begin >= 0 && users > bestUsers) (bestUsers, bestSelf, bestBegin, bestEnd) = (users, self, begin, end); }
        for (int i = 0; i < file.Packets.Count; i++)
        {
            var p = file.Packets[i];
            if (!p.ServerToClient || !profile.TryInbound(p.Opcode, out var op)) continue;
            if (op == Inbound.ServerEnter) self = ServerEnter.Read(new Maple2.PacketLib.Tools.ByteReader(p.Data), profile).ObjectId;
            else if (op == Inbound.RequestFieldEnter) { Close(i); begin = i; users = 0; }
            else if (op == Inbound.FieldAddUser) users++;
        }
        Close(file.Packets.Count);
        var f = Under<Field>(GetTree().Root);
        if (bestBegin < 0 || f == null) { GD.Print("frame share: FAIL the recording has no stay with other players"); GetTree().Quit(2); return; }
        var enter = RequestFieldEnter.Read(new Maple2.PacketLib.Tools.ByteReader(file.Packets[bestBegin].Data));
        for (int i = bestBegin + 1; i < bestEnd; i++)
        {
            var p = file.Packets[i];
            if (p.ServerToClient) play.Add(((p.Ticks - file.Packets[bestBegin].Ticks) / 1e7, new RawPacket(p.Opcode, p.Data)));
        }
        var own = Under<Player>(f);
        if (own != null) own.GlobalPosition = new Vector3(enter.Position.X, enter.Position.Z + 25, -enter.Position.Y);
        others = new Net.RemoteLayer(f, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs), -1)
        {
            ItemExists = static _ => true,
            InPlay = true,
            Viewer = () => own != null && IsInstanceValid(own) ? own.GlobalPosition : null,
            OwnPlayer = () => own != null && IsInstanceValid(own) ? own : null,
        };
        others.Tracker.Profile = profile;
        others.Tracker.Entered(bestSelf);
        packetsEntry = Entry("packets");
        Net.PlayShaders.Finish();   // as a live session's load does
#if MS2_TESTHOOKS
        ShaderStore.MainMade.Clear();
        Movement.ActionAnims.MainRead.Clear();
#endif
        playFrom = Stopwatch.GetTimestamp();
        if (longMs > 0) GD.Print($"frame share: play from {playFrom}");
        GD.Print($"frame share: map {enter.MapId}, {bestUsers} players enter, {play.Count} packets in {(play.Count > 0 ? play[^1].At : 0):0} s");
    }

    /// <summary>The packets that are due, before the other nodes' callbacks, as the live session takes them.</summary>
    void PlayOthers()
    {
        if (others == null) return;
        double at = Stopwatch.GetElapsedTime(playFrom).TotalSeconds;
        Looks(at);
        if (played == play.Count) return;
        while (played < play.Count && play[played].At <= at)
        {
            var p = play[played++].Packet;
            others.Tracker.Time = play[played - 1].At;
            if (p.Opcode == others.Tracker.Profile.Number(Inbound.FieldAddUser)) { joined++; Came(BitConverter.ToInt32(p.Body, 0)); }
            else if (p.Opcode == others.Tracker.Profile.Number(Inbound.FieldRemoveUser)) { left++; Went(BitConverter.ToInt32(p.Body, 0)); }
            try { others.Tracker.Inbound(p); }
            catch (Exception e) { if (refused++ < 5) GD.Print($"frame share: packet {p.Opcode:X} did not read: {e.Message}"); }
        }
        Mark(packetsEntry);
    }

    void SayOthers()
    {
        if (others == null) return;
        SayLooks();
        GD.Print($"frame share: {played} of {play.Count} packets played, {refused} did not read, {joined} players came, {left} left, "
            + $"{others.Tracker.Snapshot().Count()} actors at the end");
#if MS2_TESTHOOKS
        GD.Print($"frame share: the main thread put {ShaderStore.MainMade.Count} shader forms together: {string.Join("; ", ShaderStore.MainMade).Replace("#define ", "").Replace("\n", " ")}");
        GD.Print($"frame share: the main thread read {Movement.ActionAnims.MainRead.Count} body kfs: {string.Join(' ', Movement.ActionAnims.MainRead)}");
#endif
    }

    static T Under<T>(Node n) where T : Node
    {
        foreach (var c in n.GetChildren()) if ((c as T ?? Under<T>(c)) is { } found) return found;
        return null;
    }
}

using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace Ms2Godot.Net;

/// <summary>The bodies of players who left: a crowd leaves in one packet burst, and deleting ten bodies with all their meshes and
/// bones in its frame stopped the picture for some ms.</summary>
public sealed partial class RemoteLayer
{
    readonly Queue<CharacterBody3D> leavers = new();

    /// <summary>Bodies of players who left that are still to be deleted (checks).</summary>
    public int Leavers => leavers.Count;

    /// <summary>The body goes: at once it is not seen, heard, met or moved any more; its nodes are deleted in the frame's shared
    /// time (<see cref="FreeLeavers"/>).</summary>
    void FreeBody(RemotePc pc)
    {
        if (!Spreads) { pc.Free(); return; }
        pc.Release();
        var body = pc.Body;
        body.Visible = false;
        body.ProcessMode = ProcessModeEnum.Disabled;   // its players and sounds stop
        body.CollisionLayer = body.CollisionMask = 0;
        leavers.Enqueue(body);
    }

    /// <summary>Deletes the bodies of players who left, after what comes into play took its time of the frame; one a frame at least,
    /// all of them behind a loading cover.</summary>
    void FreeLeavers()
    {
        for (int n = 0; leavers.Count > 0 && (n == 0 || !Seen || ArrivalTime.Ms < DressMs / 2); n++)
        {
            long t0 = Stopwatch.GetTimestamp();
            var body = leavers.Dequeue();
            if (IsInstanceValid(body)) body.Free();
            ArrivalTime.Add(t0);
        }
    }

    /// <summary>The layer goes: a field that stays keeps none of them.</summary>
    void DropLeavers()
    {
        while (leavers.TryDequeue(out var body)) if (IsInstanceValid(body)) body.QueueFree();
    }
}

using System;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>
/// The FittingDoll packets (in 0x7B / GMS2 0x7D, out 0x42 / GMS2 0x43). CSceneStateGame::OnFittingDoll (@0x14172b350,
/// scenestategame.cpp:12100-12250) updates <see cref="FittingDolls"/> and notifies the HUD and <see cref="FittingDollLayer"/>.
/// </summary>
public partial class LiveSession
{
    /// <summary>Field-scoped registry of spawned FittingDollPC entities (modes 0, 1, 6, 7, 8).</summary>
    public readonly FittingDollStore FittingDolls = new();

    /// <summary>Each read FittingDoll message (null for a mode the client's switch skips). The pose messages (mode 8) are read
    /// as with the feature on; the HUD ignores them when feature 0xd4 is off.</summary>
    public event Action<FittingDollMessage> FittingDollReceived;

    /// <summary>FittingDollAction::vfunc_2 (@0x14095b940, actionkeyobject.cpp:2155): action key pressed on a fitting doll.</summary>
    public event Action<long> FittingDollActionRequested;

    /// <summary>The doll currently polled by FittingDollAction (vfunc_1 @0x14095b7d0), 0 when none is in reach.</summary>
    public long PolledFittingDollUid { get; private set; }
    /// <summary>FittingDollAction::vfunc_10 (@0x14095bbf0): set when the polled doll changed since the previous poll.</summary>
    public bool FittingDollRefresh { get; private set; }

    FittingDollLayer fittingDollLayer;

    void EnsureFittingDollResolver()
    {
        if (FittingDolls.ResolveDollItem != null) return;
        FittingDolls.ResolveDollItem = itemId =>
        {
            var tables = Ms2.Ui.GameTables.Shared(PackSet.Shared(Settings.DataDir), GameOptions.StringLanguage);
            return FittingDollStore.ResolveFromTables(tables, itemId);
        };
    }

    /// <summary>A FittingDoll send (FUN_140710590). False offline.</summary>
    public bool SendFittingDoll(IOutPacket packet)
    {
        if (game == null) return false;
        Send(packet);
        if (LogPackets) GD.Print($"live: FittingDoll sent, {packet}");
        return true;
    }

    /// <summary>FittingDollAction::vfunc_1 (@0x14095b7d0, actionkeyobject.cpp:2133): true when a fitting doll is within reach, the
    /// table's FunctionCubeDistance (FunctionCubeDistance2 reads that key, unit_1402ab440_constantsblocks.cpp:775-776).</summary>
    public bool PollFittingDoll(Vec3 playerMs2)
    {
        var doll = FittingDolls.FindNearest(new System.Numerics.Vector3((float)playerMs2.X, (float)playerMs2.Y, (float)playerMs2.Z), FunctionCubeDistance);
        long uid = doll?.InstanceId ?? 0;
        FittingDollRefresh = uid != 0 && uid != PolledFittingDollUid;
        PolledFittingDollUid = uid;
        return uid != 0;
    }

    /// <summary>FittingDollAction::vfunc_2 (@0x14095b940, actionkeyobject.cpp:2155): opens UIFittingDollDialog for the polled doll.</summary>
    public void UseFittingDoll()
    {
        if (PolledFittingDollUid != 0) FittingDollActionRequested?.Invoke(PolledFittingDollUid);
    }

    void OnFittingDoll(FittingDollMessage m)
    {
        if (LogPackets || LiveCheck) GD.Print($"live: FittingDoll received, {m}");
        if (m == null) return;
        EnsureFittingDollResolver();
        FittingDolls.Apply(m);
        FittingDollReceived?.Invoke(m);
    }
}

using System.Collections.Generic;

namespace Ms2Godot.Tests;

/// <summary>The trigger actions this port drops or only partly applies, with what is missing: the trigger sweep's known list
/// (tests/TriggerSweepCheck.cs fails on a dropped action not listed here and on a listed one no longer dropped). Written by
/// the sweep's generator from its table; the reasons cite the client's handler where the client has one.</summary>
public static class TriggerSweepGaps
{
    public static readonly Dictionary<string, string> Known = new()
    {
        ["create_field_game"] = "MapleSurvival's start, survivors and own kills (Survival 0x119 modes 0x13, 0x1B, 0x1A) are read but not applied: the client has no handler for the opcode (no case in CSceneStateGame::OnPacket @0x14170c5b0 or CNetworkService::DispatchPacket @0x1415397d0, and no dialog's packet hook (UIDialog vfunc_79) checks it) and the survival UI is not ported",
        ["give_exp"] = "the Maple2 server only logs it: a server gap",
        ["set_breakable"] = "the moving platforms' move cycle is not ported (another lane's work); the packet reads clean",
        ["wedding_broken"] = "the Maple2 server only logs it: a server gap",
        ["widget_action"] = "the SurvivalContents widget's zone packets (SurvivalEvent 0x116) are unhandled: the client has no handler for the opcode (no case in CSceneStateGame::OnPacket @0x14170c5b0 or CNetworkService::DispatchPacket @0x1415397d0, and no dialog's packet hook (UIDialog vfunc_79) checks it) and the survival UI is not ported; the widget's other packets apply",
    };

    /// <summary>Listed actions whose packets are taken but whose effect is not complete; the sweep cannot see that, so they
    /// stay listed while their packets read clean.</summary>
    public static readonly HashSet<string> Semantic = new()
    {
        "set_breakable",
    };
}

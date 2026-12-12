using System.Collections.Generic;

namespace Ms2Godot.Tests;

/// <summary>The trigger actions this port drops or only partly applies, with what is missing: the trigger sweep's known list
/// (tests/TriggerSweepCheck.cs fails on a dropped action not listed here and on a listed one no longer dropped). Written by
/// the sweep's generator from its table; the reasons cite the client's handler where the client has one.</summary>
public static class TriggerSweepGaps
{
    public static readonly Dictionary<string, string> Known = new()
    {
        ["give_exp"] = "the Maple2 server only logs it: a server gap",
        ["wedding_broken"] = "the Maple2 server only logs it: a server gap",
        ["widget_action"] = "the SurvivalContents widget's zone packets (SurvivalEvent 0x116) are read into the storm zones and drive the storm bar (CSurvivalStormManager, maplesurvival.cpp:687-760; UIStormBar, stormbar.cpp); the storm wall and minimap markers (survivalstormfx.cpp) are not ported: a graphics port that needs a client capture",
    };

    /// <summary>Listed actions whose packets are taken but whose effect is not complete; the sweep cannot see that, so they
    /// stay listed while their packets read clean.</summary>
    public static readonly HashSet<string> Semantic = new() { "widget_action" };
}

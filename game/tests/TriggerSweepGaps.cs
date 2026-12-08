using System.Collections.Generic;

namespace Ms2Godot.Tests;

/// <summary>The trigger actions this port drops or only partly applies, with what is missing: the trigger sweep's known list
/// (tests/TriggerSweepCheck.cs fails on a dropped action not listed here and on a listed one no longer dropped). Written by
/// the sweep's generator from its table; the reasons cite the client's handler where the client has one.</summary>
public static class TriggerSweepGaps
{
    public static readonly Dictionary<string, string> Known = new()
    {
        ["create_field_game"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["create_widget"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["field_game_constant"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["field_war_end"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["give_exp"] = "the Maple2 server only logs it: a server gap",
        ["give_guild_exp"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["give_reward_content"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_end_game"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_give_contribution"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_give_reward"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_log_result"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_log_won_by_default"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_result"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["guild_vs_game_score_by_user"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["room_expire"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
        ["set_breakable"] = "the moving platforms' move cycle is not ported (another lane's work); the packet reads clean",
        ["wedding_broken"] = "the Maple2 server only logs it: a server gap",
        ["widget_action"] = "STILL-OPEN: the server route was not traced to its end (see the route's note)",
    };

    /// <summary>Listed actions whose packets are taken but whose effect is not complete; the sweep cannot see that, so they
    /// stay listed while their packets read clean.</summary>
    public static readonly HashSet<string> Semantic = new()
    {
        "set_breakable",
    };
}

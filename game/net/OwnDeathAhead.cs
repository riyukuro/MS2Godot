using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

/// <summary>
/// The files an own death and the revival after it read in the frame that shows them: the tombstone (the worn tomb gem's, the plain and the
/// dark one) with its sequences, and the penalty's and the invincible time's buffs with their icons. Each is read once on a worker while the
/// field loads, and again when another tomb gem is put on: a first read waits for the drive, up to some 10 ms, a later one does not. The tombs' models and sequences are kept as parsed
/// (<see cref="TombModels"/>), so the death does not parse them again. The tomb's textures and effects are handed to the
/// field's own preload (<see cref="EffectPreload"/>). Nothing here fails the load: a file that is missing is met again, and told, by its user.
/// </summary>
public sealed class OwnDeathAhead
{
    /// <summary>The files read.</summary>
    public readonly List<(string Archive, string Entry)> Read = new();
    /// <summary>The tombs' textures.</summary>
    public readonly List<(string Archive, string Entry)> Textures = new();
    /// <summary>The effects the tomb's states start.</summary>
    public readonly List<string> Effects = new();

    /// <summary>The buffs a revival puts on the own PC's row.</summary>
    static readonly int[] Buffs = [MainPlayerInfoController.RevivalPenaltyBuffId, InvincibleBlink.RevivalTimer];

    static int turns;

    /// <summary>Reads them on a worker; <paramref name="tomb"/> is the worn tomb gem's row (null without one). Of two under way the later
    /// one's tombs are the own ones, whichever ends last.</summary>
    public static Task<OwnDeathAhead> Start(PackSet packs, ModelBuilder builder, TombGems.Gem tomb, string language)
    {
        int turn = Interlocked.Increment(ref turns);
        return Task.Run(() => Run(packs, builder, tomb, language, turn));
    }

    /// <summary>Reads them on the calling thread.</summary>
    public static OwnDeathAhead Run(PackSet packs, ModelBuilder builder, TombGems.Gem tomb, string language) =>
        Run(packs, builder, tomb, language, Interlocked.Increment(ref turns));

    static OwnDeathAhead Run(PackSet packs, ModelBuilder builder, TombGems.Gem tomb, string language, int turn)
    {
        var ahead = new OwnDeathAhead();
        TombModel normal = null, dark = null;
        ahead.Try(() => normal = PlayerTombstone.ReadAhead(packs, builder, PlayerTombstone.Flat, tomb?.Normal, ahead.Read, ahead.Textures, ahead.Effects));
        ahead.Try(() => dark = PlayerTombstone.ReadAhead(packs, builder, PlayerTombstone.FlatDark, tomb?.Dark, ahead.Read, ahead.Textures, ahead.Effects));
        TombModels.For(packs).Own([normal, dark], turn);
        ahead.Try(() =>
        {
            var table = GameTables.Shared(packs, language).Additional;
            foreach (int id in Buffs)
                if (table.GetLevel((uint)id, 1) is { Icon.Length: > 0 } level && Ui.UiAssets.TouchImage(packs, level.Icon, language) is { } icon)
                    ahead.Read.Add(("Resource/Image", icon));
        });
        return ahead;
    }

    void Try(Action read)
    {
        try { read(); }
        catch (Exception) { }
    }
}

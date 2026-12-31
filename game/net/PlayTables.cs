using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ms2.Audio;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Skills;

namespace Ms2Godot.Net;

/// <summary>
/// The tables the bodies of a field ask in play, one of each per pack set: they outlive the field, and a worker reads them behind
/// its loading screen (<see cref="Warm"/>), so that no arrival's frame does. Any thread.
/// </summary>
public sealed class PlayTables
{
    static readonly PackCache<PlayTables> all = new();
    public static PlayTables Of(PackSet packs) => all.GetValue(packs, static p => new PlayTables(p));

    readonly PackSet packs;
    readonly Lazy<StateEffectPcTable> stateEffects;
    readonly Lazy<TailEffectTable> tails;
    readonly Lazy<IReadOnlyDictionary<string, string>> mountActions;
    int warmed;

    PlayTables(PackSet packs)
    {
        this.packs = packs;
        stateEffects = new(() => StateEffectPcTable.Load(packs));
        tails = new(() => TailEffectTable.Load(packs));
        mountActions = new(() => Mount.ReadActions(packs));
        NpcEmotions = new EmotionTable(packs, EmotionTable.Npc);
        Grounds = new GroundEffectTable(p => { try { return System.Text.Encoding.UTF8.GetString(packs.Read("Xml", p)); } catch { return null; } });
    }

    /// <summary>StateEffectMgr's table (Table/StateEffectPC.xml).</summary>
    public StateEffectPcTable StateEffects => stateEffects.Value;
    /// <summary>Table/tailEffect.xml.</summary>
    public TailEffectTable Tails => tails.Value;
    /// <summary>table/pcactiondata.xml: the sequence of each action type a mount plays.</summary>
    public IReadOnlyDictionary<string, string> MountActions => mountActions.Value;
    /// <summary>CEmotionManager::GetNpcTable: a group is read on its first use, by the worker that reads an npc's model.</summary>
    public EmotionTable NpcEmotions { get; }
    /// <summary>The grounds' effects of the steps, each ground read on its first use.</summary>
    public GroundEffectTable Grounds { get; }

    /// <summary>The worker on them (checks wait for it), null before the first <see cref="Warm"/>.</summary>
    internal Task Warming { get; private set; }

    /// <summary>Reads the tables on a worker, once per pack set.</summary>
    public void Warm(GameTables shared)
    {
        if (System.Threading.Interlocked.Exchange(ref warmed, 1) != 0) return;
        var npcs = World.FieldContents.Npcs(packs);
        Warming = Task.Run(() =>
        {
            Try(() => _ = StateEffects);
            Try(() => _ = Tails);
            Try(() => _ = MountActions);
            Try(() => CastPrefetch.Actions(packs));
            Try(() => _ = shared.Instruments);
            Try(() => shared.StringTableText(Ms2.Ui.Items.PetActor.PetNameTable, 0));
            Try(() => _ = shared.SetItems);                    // a worn set's name, at each player's add
            Try(() => _ = shared.MagicPaths);                  // another player's first missile
            Try(() => shared.Pets.Find(0));                    // a player's pet, for its speeds
            Try(() =>                                          // and its npc's row, for its add
            {
                var ids = shared.Pets.Ids.Select(shared.Pets.NpcIdOf).Where(npc => npc != null).Select(npc => (int)npc).ToList();
                npcs.Ahead(ids);
                foreach (int id in ids) npcs.Find(id);         // Ahead makes no row of data with a file per npc
            });
            Try(() => LiveSession.PerMilleAbility(0));         // the first glide in view
        });
        // a table that does not read is left to its first use, which says so
        static void Try(Action read) { try { read(); } catch (Exception) { } }
    }
}

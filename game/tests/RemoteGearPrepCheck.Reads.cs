using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// No file is opened on the main thread by an arrival, from its packet until it has stood, walked, jumped and stood bored: a
/// player of another job in a set whose name its sequences carry, with makeup, buffs and a mount, and one in battle. What an
/// arrival may still read is listed in <see cref="ReadsAllowed"/>, each with its reason.
/// </summary>
public partial class RemoteGearPrepCheck
{
    static readonly string[] ReadsAllowed =
    {
    };

    /// <summary>The items of a set the body has sequences for (its name in front of Idle_A), one per slot; none when the data has none.</summary>
    List<EquipItem> SetWithSequences(int gender, int uid, out string name)
    {
        string dir = gender == 0 ? "male" : "female";
        foreach (var set in Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).SetItems.All)
        {
            var items = new List<EquipItem>();
            foreach (int item in set.ItemIds)
                if (SlotOfKind.TryGetValue(item / 100000, out var slot) && !items.Exists(i => i.Slot == slot))
                    items.Add(new EquipItem { Id = item, Slot = slot, Uid = uid + items.Count });
            name = set.Parts.Where(p => p.Key <= items.Count).Select(p => p.Value.AnimationPrefix).LastOrDefault(p => !string.IsNullOrEmpty(p));
            if (name != null && packs.Exists(ModelBuilder.ModelArchive, Ms2.Formats.Model.BodySequences.Entry(dir, name.ToLowerInvariant() + "idle_a"))) return items;
        }
        name = null;
        return null;
    }

    static readonly Dictionary<int, EquipSlot> SlotOfKind = new() { [112] = EquipSlot.FH, [113] = EquipSlot.CP, [114] = EquipSlot.CL, [115] = EquipSlot.PA,
        [116] = EquipSlot.GL, [117] = EquipSlot.SH, [118] = EquipSlot.MT, [122] = EquipSlot.CL };

    /// <summary>A mount with a model of its own, and a makeup item, of this data.</summary>
    int AnyMount() => Enumerable.Range(1, 400).Select(static i => 50600000 + i).FirstOrDefault(id => packs.Exists("Xml", $"riding/{id:D8}.xml") && Movement.RideData.Load(packs, id).KfmFor(1) is { Length: > 0 });

    async System.Threading.Tasks.Task Reads()
    {
        Settings.NativePlayerPoses = true;
        // what a field's load reads (Field.LoadField)
        PlayTables.Of(packs).Warm(Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage));
        await (PlayTables.Of(packs).Warming ?? System.Threading.Tasks.Task.CompletedTask);
        var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
        using (var petReads = new MainThreadReads())
        {
            int rows = 0;
            foreach (uint pet in tables.Pets.Ids) if (World.FieldContents.Npcs(packs).Find((int)tables.Pets.NpcIdOf(pet)) != null) rows++;
            Check(rows > 0 && petReads.Except(ReadsAllowed).Count == 0, $"the npc rows of {rows} pets: {petReads.Except(ReadsAllowed).Count} files read on the main thread (0 expected)");
        }
        Ms2.Formats.World.FieldData.FindById(packs, 2000001);
        var l = Layer(out _, out _);
        for (int g = 0; g < 2; g++) l.Tracker.AddUser(new UserAddedEvent(0, User(200 + g, g, 10, false), false));
        await Settle(l);
        for (int i = 0; i < 60; i++) await Frame();   // the bodies' own first sequences
        int mount = AnyMount();
        Check(mount != 0, "no mount in this data");
        foreach (bool prep in new[] { true, false })
        {
            // the control's players wear other models: the first ones' are kept
            int id = prep ? 210 : 220, g = prep ? 1 : 0;
            var set = SetWithSequences(g, id * 10000, out string name);
            Check(set != null, "no set with sequences of its own in this data");
            FieldAddUser InSet() { var u = User(id, g, 20, false); if (set != null) u.Equips.AddRange(set); u.Buffs.Add(new Buff(id, 1, id, 0, int.MaxValue, SpeedUp, 1, 1, 1, 0)); return u; }
            FieldAddUser Rider() { var u = User(id + 1, g, prep ? 30 : 40); u.Equips.Add(new EquipItem { Id = 10400002, Uid = id * 100 + 99, Slot = EquipSlot.FD, Appearance = new float[] { 0, 0, 0.1f, 0 } }); u.Ride = new RideOnAction(0, mount, id + 5000, false, 0, 0, 0, 0); return u; }
            FieldAddUser InBattle() { var u = User(id + 2, 1 - g, prep ? 50 : 60); u.InBattle = true; return u; }
            RemoteLayer.GearPrepOff = !prep;
            var users = new[] { InSet(), Rider(), InBattle() };
            using var reads = new MainThreadReads();
            foreach (var u in users)
            {
                l.Tracker.AddUser(new UserAddedEvent(0, u, false));
                await Settle(l);
                if (!l.HasUser(u.ObjectId)) { Check(false, $"player {u.ObjectId} was not shown"); continue; }
                if (u.Ride != null) continue;   // it stays on its mount
                foreach (var act in RemoteLayer.ArrivalActs) { l.PcOf(u.ObjectId).PlayAction((int)act, 1f, true, true); await Frame(); }
            }
            for (int i = 0; i < 20; i++) await Frame();
            var bad = reads.Except(ReadsAllowed);
            GD.Print($"remote gear prep: arrivals {(prep ? "with" : "without")} the prep read {bad.Count} files on the main thread (set {name}, mount {mount})");
            if (prep) Check(bad.Count == 0, $"{bad.Count} files read on the main thread by arrivals: " + string.Join("; ", bad.Take(6)));
            else Check(bad.Count > 0, "the control without the prep read no file: the check sees none");
        }
        RemoteLayer.GearPrepOff = false;
    }
    const int SpeedUp = 70000112;
}

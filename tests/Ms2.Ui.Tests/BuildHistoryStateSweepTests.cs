using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Every furnishing of the data that has a function of its own, by whether a building step may take it away and place it again
/// (<see cref="BuildHistory.KeepsState"/>).</summary>
[DataFixture]
public class BuildHistoryStateSweepTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void OnlyFurnishingsWithoutContentsAreSteps(string variable)
    {
        var tables = GameTables.Shared(TestData.Packs(RcGap.Data(variable)), "en");
        var c = new CubeBuildContext { ItemDataOf = tables.Items.Get, ObjectDataOf = tables.ObjectDataOf };
        SortedSet<string> kept = new(StringComparer.Ordinal), steps = new(StringComparer.Ordinal);
        for (int id = 50000000; id < 60000000; id++)
        {
            if (tables.Items.Get(id) is not { InstallObjCode: not 0 } d) continue;
            var f = tables.ObjectDataOf(d.InstallObjCode)?.Cube is { Enabled: true } x ? x : null;
            string kind = f == null ? "none" : f.UiFunction == 0 ? f.ControlTypeName : $"{f.ControlTypeName} ui {f.UiFunction}";
            // a hired maid stands on the same kind of piece as a figure that only stands there
            if (d.HasMaidId) kind += " maid";
            (BuildHistory.KeepsState(c, id) ? kept : steps).Add(kind);
        }
        Assert.Multiple(() =>
        {
            Assert.That(kept, Is.EquivalentTo(new[] { "Breeding", "Farming", "FunctionUI ui 1", "FunctionUI ui 2", "FunctionUI ui 4", "InstallNPC", "Notice", "Nurturing", "Portal", "SpawnNPC maid" }), "closed: contents, settings or a state");
            // switches, sensors, skill and match pieces, figures: as new after they are placed again
            Assert.That(steps.Where(k => k != "none"), Is.EquivalentTo(new[] { "PVP", "Sensor", "Skill", "SpawnNPC", "SpawnPoint", "Switch" }), "steps");
        });
    }
}

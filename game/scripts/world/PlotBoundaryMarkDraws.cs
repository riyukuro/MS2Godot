using System.Globalization;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;

namespace Ms2Godot.World;

/// <summary>
/// The own plot boundary marks of a field (<see cref="PlotBoundaryMarks"/>): the cube map service's 200 ms tick
/// (CubeMapInformationService OnTick's t250, cubemapinformationservice_3.cpp:4846-4849, FUN_1410ca170 :4996-5062) and the
/// mark entities, Eff_Own_Ground_Mark_01 MS2PhysXProps at the marks' places, drawn as animated props (its controllers move
/// and fade the mark on a loop). They go with the field.
/// </summary>
public sealed class PlotBoundaryMarkDraws
{
    readonly FieldBuilder fb;
    readonly FieldProps props;
    readonly PackSet packs;
    public readonly PlotBoundaryMarks Marks = new();
    double scanMs;
    int inner = -1, outer = -1;
    FieldBuilder.ModelEntry model;
    bool resolved, warned;
    int made;

    public PlotBoundaryMarkDraws(FieldBuilder fb, FieldProps props, PackSet packs)
    {
        this.fb = fb;
        this.props = props;
        this.packs = packs;
        Marks.Spawn = Spawn;
        Marks.Destroy = h => { if (h is Node n && GodotObject.IsInstanceValid(n)) n.QueueFree(); };
    }

    /// <summary>The tick every 200 ms: nothing without a local pc or in cube mode 1 (:4996-5000), else
    /// <see cref="PlotBoundaryMarks.Tick"/> with UgcBoundaryStartDistance / UgcBoundaryEndDistance.</summary>
    public void Tick(double deltaMs)
    {
        scanMs += deltaMs;
        if (scanMs < 200) return;
        scanMs = 0;
        var live = Net.LiveSession.Instance;
        if (live == null || live.SelfObjectId < 0 || live.CubeCraft.Owner is not { IsLocal: true } own) return;
        if (live.CubeCraft.CubeMode == 1 || live.FieldCubeCells() is not { } cells || live.FieldId is not int field) return;
        if (inner < 0)
        {
            var k = FieldContents.Constants(packs);
            inner = k.Int("UgcBoundaryStartDistance", 0);
            outer = k.Int("UgcBoundaryEndDistance", 0);
        }
        Marks.Tick(cells, own.Point, own.RotZ, live.OwnAccountId, live.CubeMap?.MapId ?? field, inner, outer);
    }

    /// <summary>FUN_1410c44b0's mark hide (ResponseCube 5, :2570-2574): before the owner goes, a plot (group, block) the
    /// account owns loses its marks.</summary>
    public void Released(CubeCellMap cells, int plot, int block, long accountId)
    {
        if (cells?.Plots.FindOwner(plot, block) is { } o && o.OwnerId == accountId) Marks.Hide(plot);
    }

    object Spawn(PlotBoundaryMarks.Mark m)
    {
        if (!resolved)
        {
            resolved = true;
            model = fb.ScenegraphModel(PlotBoundaryMarks.Asset);
        }
        if (model == null || !model.Elsewhere)
        {
            if (!warned) GD.PushWarning($"plot marks: {PlotBoundaryMarks.Asset} {(model == null ? "not found" : "has no controllers")}");
            warned = true;
            return null;
        }
        var raw = new XEntity { Id = "PlotMark", ModelName = "MS2PhysXProp", Name = $"PlotMark{made++}" };
        raw.Props["NifAsset"] = PlotBoundaryMarks.Asset;
        raw.Props["Position"] = string.Create(CultureInfo.InvariantCulture, $"{m.Position.X:R}, {m.Position.Y:R}, {m.Position.Z:R}");
        raw.Props["Rotation"] = string.Create(CultureInfo.InvariantCulture, $"0, 0, {m.RotZ:R}");
        raw.Props["Scale"] = "1";
        return props.BuildSpawned(ScenegraphKey, new FieldEntity { Raw = raw });
    }

    /// <summary>The key FieldBuilder.ScenegraphModel keeps the mark's model under ("sg:" and the lower-case stem).</summary>
    static readonly string ScenegraphKey = "sg:" + PlotBoundaryMarks.Asset["urn:gamebryo-scenegraph:".Length..].ToLowerInvariant();
}

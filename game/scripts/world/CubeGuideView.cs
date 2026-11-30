using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2Godot.Net;
using Num = System.Numerics.Vector3;

namespace Ms2Godot.World;

/// <summary>
/// The cube craft's placement guide as the client draws it (m_spGuide, a CNifCubeGuide, cubecraft_2.cpp:419-464 and
/// cubecraft_3.cpp:117-247): while the pc carries a liftable (craft mode 2) a translucent cube stands on the cell the object will
/// land on, turned to the pc's facing in 90 degree steps, hidden while the pc is in state 0x10 and shown again on a cell change
/// (<see cref="CubeCraftState.Update"/>); on a cell change it slides there in 200 ms (Update, :1576-1618,
/// <see cref="CubeGuide.Slide"/>). The rules are in <see cref="CubeGuide"/>; this node plays the asset (commonResource
/// cubeMarkEnable) through the effect scene runtime and follows the craft once per frame without allocating.
/// STILL-OPEN: the forced alpha 0.5 and depth write off (vfunc_8, :458), the guide's pulse and the rotate tween.
/// </summary>
public partial class CubeGuideView : Node3D
{
    readonly PackSet packs;
    readonly ModelBuilder builder;
    readonly GameTables tables;
    EffectInstance fx;
    bool loadTried, shown;
    Num cell, slideFrom, at;
    float elapsedMs;
    bool placed;

    public CubeGuideView(PackSet packs, ModelBuilder builder, GameTables tables)
    {
        Name = "CubeGuide";
        this.packs = packs; this.builder = builder; this.tables = tables;
        Visible = false;
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Whether the guide is drawn now.</summary>
    public bool Shown => shown;
    /// <summary>The guide's translation now, in MS2 space (mid-slide between two cells).</summary>
    public Num Translation => at;

    EffectInstance Load()
    {
        loadTried = true;
        try
        {
            string entry = CubeGuide.EffectEntry(tables.CommonResource(CubeGuide.EnableKey));
            if (entry == null || !packs.Exists(CubeGuide.Archive, entry)) return null;
            var scene = EffectScene.Load(NifFile.Load(builder.Spec, packs.Read(CubeGuide.Archive, entry)));
            var e = new EffectInstance(scene, builder, 1e7f, 1) { Name = "GuideMark", FileSpace = Transform3D.Identity };
            AddChild(e);
            return e;
        }
        catch (System.Exception ex) { GD.PushWarning("cube guide: " + ex.Message); return null; }
    }

    public override void _Process(double delta)
    {
        var live = LiveSession.Instance;
        var craft = live?.CubeCraft.Active(live.Me.Dead);
        if (!CubeGuide.Draws(craft))
        {
            if (shown) { shown = false; placed = false; Visible = false; }
            return;
        }
        if (fx == null)
        {
            if (loadTried) return;
            fx = Load();
            if (fx == null) return;
        }
        if (!placed || craft.Cell != cell)
        {
            // a cell change: the slide starts from where the guide is (m_ptLast); the first cell is taken at once
            slideFrom = placed ? at : craft.Cell;
            cell = craft.Cell;
            elapsedMs = 0f;
            placed = true;
        }
        else elapsedMs += (float)(delta * 1000.0);
        at = CubeGuide.Slide(slideFrom, cell, elapsedMs);
        Position = FieldBuilder.ToGodotPoint(new Vec3(at.X, at.Y, at.Z));
        Rotation = new Vector3(0f, Mathf.DegToRad(craft.GuideYaw), 0f);
        if (!shown) { shown = true; Visible = true; }
    }
}

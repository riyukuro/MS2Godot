using System;
using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>The field side of the storm: nif nodes on the effect root (CEffectService::GetLeastLoadedRoot). Null from a load
/// that fails; the HUD's implementation makes Godot effect instances on the field.</summary>
public interface IStormFxField
{
    /// <summary>CNifLoadingService::Load(path, false, 5, 0, 0) and UpdateEffects, then AttachChild on the effect root.</summary>
    object Attach(string nifPath, bool shrink);
    /// <summary>SetTranslate(pos) and, when <paramref name="scale"/> is not null, SetScale (the rotation is kept).</summary>
    void Place(object node, Vec3 pos, float? scale);
    /// <summary>The node's parent DetachChild (CEffectService::DetachChildFromRoots).</summary>
    void Detach(object node);
    /// <summary>GetParent() != 0: false once a field change dropped the effect root's children.</summary>
    bool IsAttached(object node);
}

/// <summary>The minimap side of the storm: the UIMinimapEntityStorm markers, by name (MinimapController's storm markers).</summary>
public interface IStormMarkers
{
    void AddStormMarker(string name, int radius, Vec3 pos);
    void UpdateStormMarker(string name, int radius, Vec3 pos);
    void RefreshStormMarker(string name);
    void RemoveStormMarker(string name);
}

/// <summary>
/// MushkingUI::StormFx_* (the restored client's survivalstormfx.cpp, after the GMS 2019 client's CStormManager 0x74b1f0-0x74baa0):
/// the storm zone nifs on the effect root and the two minimap storm markers. <see cref="SurvivalStormManager"/> calls these at the
/// restore's points (maplesurvival.cpp:738-795, 0x13 at :522). <see cref="Field"/> and <see cref="Markers"/> are what is open now;
/// null skips that side, as the restore does with no effect root or no minimap dialog.
/// </summary>
public sealed class SurvivalStormFx
{
    /// <summary>GMS CStormManager +4: the base radius a scale of 1 stands for.</summary>
    public const float BaseRadius = 5000f;
    public const string MarkerStorm = "storm", MarkerPreview = "storm_preview";
    const string Dir = "Data/Resource/Model/Effect/BG/Common/";
    public const string SmallNif = Dir + "Eff_Survival_Storm_A01.nif", LargeNif = Dir + "Eff_Survival_Storm_A02.nif", ShrinkNif = Dir + "Eff_Survival_Storm_B01.nif";

    readonly SortedDictionary<short, object> nodes = new();   // GMS +0x14
    object shrink;                                            // GMS +0x10 (B01)

    public IStormFxField Field { get; set; }
    public IStormMarkers Markers { get; set; }

    /// <summary>The zone nodes by id, for checks.</summary>
    public IReadOnlyDictionary<short, object> Nodes => nodes;
    /// <summary>The B01 node, for checks.</summary>
    public object Shrink => shrink;

    /// <summary>GMS 0x74b1f0 / 0x74b220 test the id unsigned: above 2 is the large storm (A02, half the base radius). Their A03
    /// branch ("> 4" after "<= 2") can never be taken.</summary>
    public static bool IsLarge(short id) => (ushort)id > 2;
    public static float ScaleDivisor(short id) => IsLarge(id) ? BaseRadius * 0.5f : BaseRadius;
    public static string NifPath(short id) => IsLarge(id) ? LargeNif : SmallNif;
    /// <summary>GMS 0x74b290: |radius / divisor|.</summary>
    public static float Scale(short id, int radius) => MathF.Abs(radius / ScaleDivisor(id));

    static Vec3 Pos(float x, float y, float z) => new(x, y, z);

    /// <summary>GMS 0x74b290: translate and scale the node; the B01 node follows the position.</summary>
    void Place(short id, object node, int radius, Vec3 pos)
    {
        if (node != null) Field?.Place(node, pos, Scale(id, radius));
        if (shrink != null) Field?.Place(shrink, pos, null);
    }

    /// <summary>GMS 0x74baa0 (storm mode 0): the zone's nif (a node already under the id is detached), placed, then both markers.</summary>
    public void OnAdd(SurvivalStormZone zone)
    {
        if (Field is not { } f) return;
        var node = f.Attach(NifPath(zone.Id), false);
        if (node == null) return;
        if (nodes.TryGetValue(zone.Id, out var old)) f.Detach(old);   // GMS SetAt overwrote (and leaked) it
        nodes[zone.Id] = node;
        Place(zone.Id, node, zone.Radius, Pos(zone.X, zone.Y, zone.Z));
        Markers?.AddStormMarker(MarkerStorm, zone.Radius, Pos(zone.X, zone.Y, zone.Z));
        Markers?.AddStormMarker(MarkerPreview, zone.PreviewRadius, Pos(zone.PreviewX, zone.PreviewY, zone.PreviewZ));
    }

    /// <summary>GMS 0x74b8d0 (storm mode 1), with the zone after its update (the rounded radius, the new centre).</summary>
    public void OnUpdate(SurvivalStormZone zone)
    {
        var pos = Pos(zone.X, zone.Y, zone.Z);
        if (nodes.TryGetValue(zone.Id, out var node)) Place(zone.Id, node, zone.Radius, pos);
        Markers?.UpdateStormMarker(MarkerStorm, zone.Radius, pos);
        Markers?.RefreshStormMarker(MarkerPreview);
    }

    /// <summary>GMS 0x74b660 (storm mode 2): that zone's node and both markers; the B01 node stays.</summary>
    public void OnRemove(short id)
    {
        if (nodes.Remove(id, out var node)) Field?.Detach(node);
        Markers?.RemoveStormMarker(MarkerStorm);
        Markers?.RemoveStormMarker(MarkerPreview);
    }

    /// <summary>GMS 0x74b730 (storm mode 3, and the restore's game start 0x13): B01, every zone node and both markers.</summary>
    public void OnClear()
    {
        if (shrink != null) Field?.Detach(shrink);
        shrink = null;
        foreach (var n in nodes.Values) Field?.Detach(n);
        nodes.Clear();
        Markers?.RemoveStormMarker(MarkerStorm);
        Markers?.RemoveStormMarker(MarkerPreview);
    }

    /// <summary>GMS 0x74b3c0 (storm mode 5): once, while zone 7 exists, B01 goes on the effect root, its animations started at 0.
    /// It is placed by the next 0x74b290 (zone update). A B01 a field change detached is forgotten first.</summary>
    public void OnShrinkStart()
    {
        if (shrink != null && Field?.IsAttached(shrink) != true) shrink = null;
        if (shrink != null || !nodes.ContainsKey(7)) return;
        if (Field is not { } f) return;
        shrink = f.Attach(ShrinkNif, true);
    }
}

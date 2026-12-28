using System;
using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// What the live session keeps of a built map: the entities its attach steps take, in file order, and the place of each entity
/// by name. A channel change that keeps the field attaches again from it. The full list of a town is over ten MB held for the
/// field's life, nearly all of it plain props and cubes no attach step reads.
/// </summary>
public sealed class FieldAttachEntities
{
    /// <summary>The entities an attach step takes (<see cref="Kept"/>).</summary>
    public IReadOnlyList<FieldEntity> Entities { get; }

    // FindEntityByName: the first entity of a name, by the name's 64-bit hash
    readonly ulong[] names;
    readonly Vec3[] places;

    public FieldAttachEntities(IReadOnlyList<FieldEntity> all)
    {
        var kept = new List<FieldEntity>();
        int n = all?.Count ?? 0;
        names = new ulong[n];
        places = new Vec3[n];
        for (int i = 0; i < n; i++)
        {
            var e = all[i];
            if (Kept(e)) kept.Add(e);
            names[i] = Key(e.Name);
            places[i] = e.Position;
        }
        Entities = kept;
    }

    /// <summary>
    /// The attach steps' own tests: portals (<see cref="LivePortals"/>), interact objects and telescopes, breakables, liftables,
    /// vibrate objects (nearly every map model has the mixin; <see cref="FieldVibrates.Registers"/> takes the switched on ones), the lift target boxes and guides, taxi stations and the player-made banners. A step whose model is
    /// missing here finds none.
    /// </summary>
    public static bool Kept(FieldEntity e) =>
        IsPortal(e) || LiveInteractObjects.IsInteractEntity(e) || e.HasMixin(LiveInteractObjects.TelescopeModel)
        || e.HasMixin(BreakableObjects.Model) || e.HasMixin(LiftableObjects.Model) || FieldVibrates.Registers(e)
        || e.HasMixin(LiftableTargetBoxes.Model) || e.HasMixin(LiftableTargetBoxes.GuideModel)
        || e.HasMixin(TaxiStationAction.StationModel) || e.HasMixin(MouseInteract.UgcBannerMixin);

    /// <summary>The Portal mixin (0x12cd8b5), which RegisterPortal binds a portal to.</summary>
    public static bool IsPortal(FieldEntity e) => e.HasMixin("Portal");

    /// <summary>FindEntityByName: the first map entity of that name and its Position.</summary>
    public bool FindByName(string name, out Vec3 at)
    {
        at = default;
        if (string.IsNullOrEmpty(name)) return false;
        int i = Array.IndexOf(names, Key(name));
        if (i < 0) return false;
        at = places[i];
        return true;
    }

    /// <summary>FNV-1a over the name's characters; 0 for no name.</summary>
    static ulong Key(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        ulong h = 14695981039346656037;
        foreach (char c in name) h = (h ^ c) * 1099511628211;
        return h;
    }
}

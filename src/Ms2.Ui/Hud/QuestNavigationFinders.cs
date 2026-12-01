using System.Collections.Generic;
using Ms2.Formats.Model;

namespace Ms2.Ui.Hud;

/// <summary>The quest navigator's nearest-object searches that need no scene (WorldService, worldservice_1.cpp).</summary>
public static class QuestNavigationFinders
{
    /// <summary>
    /// WorldService::FindNearestInteractObject (@0x141bd4ed0, worldservice_1.cpp:7469-7499): over the field's interact
    /// objects whose row id is in <paramref name="ids"/>, the one nearest the player in the xy plane (GetPlanarDistance
    /// @0x140966ea0, actionkeyobject.cpp:3249), with its position. The first of equal distances keeps. Null without an id or a
    /// hit. STILL-OPEN: the client skips an inactive object (vfunc_7, m_nState == 1); every listed object counts here.
    /// (The npc search, FindNearestNpcById, is not planar: it reads GameObject +0xbc, the 3D distance to the player or its
    /// mount set each frame by FUN_14123daa0, gameobject.cpp:960-963, worldservice_1.cpp:9679-9696.)
    /// </summary>
    public static (double X, double Y, double Z, float Dist)? NearestInteract<TKey>(
        Dictionary<TKey, (int RowId, Vec3 Position)> props, HashSet<int> ids, double px, double py) where TKey : notnull
    {
        if (ids.Count == 0) return null;
        (double, double, double, float)? best = null;
        float bestDist = float.MaxValue;
        foreach (var e in props.Values)
        {
            if (!ids.Contains(e.RowId)) continue;
            float dx = (float)e.Position.X - (float)px, dy = (float)e.Position.Y - (float)py;
            float d = System.MathF.Sqrt(dx * dx + dy * dy);
            if (d < bestDist) { bestDist = d; best = (e.Position.X, e.Position.Y, e.Position.Z, d); }
        }
        return best;
    }
}

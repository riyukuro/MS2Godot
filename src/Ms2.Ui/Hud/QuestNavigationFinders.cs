using System;
using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>The quest navigator's nearest-object searches and beam gate that need no scene (WorldService, CQuestNavigator).</summary>
public static class QuestNavigationFinders
{
    /// <summary>
    /// CInteractObject::vfunc_1 (@0x1413fd350, interactobject.cpp:365-366; FUN_141b70dd0, util.cpp:1068-1075):
    /// lowercase entity data-file GUID matching LiveInteractObjects.ByName (CQuestNavigator::TraceQuestTarget ->
    /// WorldService::FindNearestInteractObject, questnavigator.cpp:346, worldservice_1.cpp:7479-7482;
    /// InteractNavigationEntity, uiquestnavigation.cpp:317-364). Falls back to editor name offline when Raw.Id is absent.
    /// </summary>
    public static string InteractKey(FieldEntity e) =>
        !string.IsNullOrEmpty(e?.Raw?.Id) ? e.Raw.Id.ToLowerInvariant() : e?.Name;
    /// <summary>
    /// WorldService::FindNearestInteractObject (@0x141bd4ed0, worldservice_1.cpp:7469-7499): over the field's interact
    /// objects whose row id is in <paramref name="ids"/>, skipping inactive objects (CInteractObject::vfunc_7 @0x141404070,
    /// interactobject.cpp:1806: m_nState == 1; CInteractGatheringObject::vfunc_7 @0x141402940, :1512), the one nearest the
    /// player in the xy plane (GetPlanarDistance @0x140966ea0, actionkeyobject.cpp:3249), with its position. The first of
    /// equal distances keeps. Null without an id or a hit.
    /// (The npc search, FindNearestNpcById, is not planar: it reads GameObject +0xbc, the 3D distance to the player or its
    /// mount set each frame by FUN_14123daa0, gameobject.cpp:960-963, worldservice_1.cpp:9679-9696.)
    /// </summary>
    public static (double X, double Y, double Z, float Dist)? NearestInteract<TKey>(
        Dictionary<TKey, (int RowId, Vec3 Position)> props, HashSet<int> ids, double px, double py,
        Func<TKey, bool> isActive = null) where TKey : notnull
    {
        if (ids.Count == 0) return null;
        (double, double, double, float)? best = null;
        float bestDist = float.MaxValue;
        foreach (var kv in props)
        {
            var e = kv.Value;
            if (!ids.Contains(e.RowId)) continue;
            if (isActive != null && !isActive(kv.Key)) continue;
            float dx = (float)e.Position.X - (float)px, dy = (float)e.Position.Y - (float)py;
            float d = System.MathF.Sqrt(dx * dx + dy * dy);
            if (d < bestDist) { bestDist = d; best = (e.Position.X, e.Position.Y, e.Position.Z, d); }
        }
        return best;
    }

    /// <summary>
    /// CQuestNavigator::CanShowBeam (@0x140c9af60, questnavigator.cpp:467-482): the beam and player distance tag show only in
    /// the play sub-scene (GFxSceneService::GetSubSceneId == 0x620001d), with a local player; while riding, only when the
    /// mount's default rider sets useRidingNavi (<see cref="RidingUi.RidingBeam"/>); otherwise only when the player is not
    /// hidden (GameObject::FUN_14123c660 == 0, gameobject.cpp:549).
    /// </summary>
    public static bool CanShowBeam(bool inFieldSubScene, bool hasPlayer, bool riding, RideeRow ridee, bool playerHidden)
    {
        if (!inFieldSubScene || !hasPlayer) return false;
        if (riding) return RidingUi.RidingBeam(ridee);
        return !playerHidden;
    }
}

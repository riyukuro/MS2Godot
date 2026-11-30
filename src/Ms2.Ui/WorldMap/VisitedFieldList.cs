using System;
using System.Collections.Generic;

namespace Ms2.Ui.WorldMap;

/// <summary>
/// DAT_143ab3058, the visited fields: the game entry's list (scenestategame.cpp:2108-2114), then each field entered, folded in here.
/// The client adds a field at its entry (WorldService::FUN_141bd7bf0 @0x141bd7bf0, worldservice_1.cpp:8161-8168, right after
/// PlayCurrentCutScene, :6942-6943): its parent field, then the field, each through FUN_141bd7c60 (:8184-8194), which keeps it only
/// when its world map tile is loaded (MapTile m_21, the tile's "public"). The port notes the fields entered (<paramref name="loaded"/>)
/// and folds them in when the tiles are read, so every reader of the set asks through <see cref="Contains"/>, which folds first.
/// </summary>
public static class VisitedFieldList
{
    /// <summary>
    /// Folds the entered fields into <paramref name="visited"/> in entry order, each one's parent (<paramref name="parent"/>) then the
    /// field, kept when <paramref name="tileLoaded"/>; the list is emptied. <paramref name="exceptField"/> when it is the last entry
    /// (this entry's own field, which the client adds only after the entry's movie) stays out of the set and in the list.
    /// </summary>
    public static void Fold(HashSet<int> visited, List<int> loaded, Func<int, int?> parent, Func<int, bool> tileLoaded, int? exceptField = null)
    {
        if (loaded.Count == 0) return;
        bool keepLast = exceptField is { } own && loaded[^1] == own;
        int count = keepLast ? loaded.Count - 1 : loaded.Count;
        for (int i = 0; i < count; i++)
        {
            int id = loaded[i];
            if (parent(id) is { } p) Add(p);
            Add(id);
        }
        loaded.RemoveRange(0, count);

        void Add(int id)
        {
            if (!visited.Contains(id) && tileLoaded(id)) visited.Add(id);
        }
    }

    /// <summary>Unk_ArrayFind(DAT_143ab3058, id) != -1 as the client sees it now: <see cref="Fold"/> first, then the set.</summary>
    public static bool Contains(int id, HashSet<int> visited, List<int> loaded, Func<int, int?> parent, Func<int, bool> tileLoaded,
        int? exceptField = null)
    {
        if (visited.Contains(id)) return true;
        Fold(visited, loaded, parent, tileLoaded, exceptField);
        return visited.Contains(id);
    }
}

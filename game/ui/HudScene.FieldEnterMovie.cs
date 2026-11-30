using System;
using Godot;
using Ms2.Formats.World;
using Ms2.Quest;

namespace Ms2Godot.Ui;

/// <summary>
/// The field enter's movie: at the end of a field's load WorldService calls CUIService::PlayCurrentCutScene (worldservice_1.cpp:6942,
/// after the load-complete callbacks of :6919, so after <see cref="WorldLoadComplete"/>), which runs
/// UICutSceneMovie::PlayCurrentScene (uiservice.cpp:1232-1237, uicutscenemovie.cpp:175-181): the talk's scene movie that waits for
/// this field (NpcTalk mode 3 sub 10), else PlayDefaultScene (:442-454), the transition movie of table/loadingimage.xml for this
/// field and the map the loading screen last stopped for (<see cref="World.Travel.LoadingMap"/>, the field the player came from),
/// which pauses the taxi auto-find. The movie plays in the cut scene pane as a trigger's does, with no cut scene id, so its skip
/// stops it at once and sends nothing (<see cref="Ms2.Ui.Hud.CutSceneMovie.Exit"/>).
/// </summary>
public partial class HudScene
{
    bool fieldEnterMoviePending = true;     // the first field, then each move's (SwapField)
    LoadingImageTable loadingImages;

    /// <summary>Harness: the field enter's last movie check, "field F from M: path" or "field F from M: none".</summary>
    public string LastFieldEnterMovie { get; private set; } = "";

    LoadingImageTable LoadingImages => loadingImages ??= new LoadingImageTable(assets.Packs, Ms2.Ui.LobbyFeatures.LocaleOf(assets.Packs));

    void FieldEnterMovie()
    {
        fieldEnterMoviePending = false;
        var movie = Ms2Godot.Net.LiveSession.Instance?.Movie ?? OfflineCutSceneMovie;
        int field = Ms2Godot.Net.LiveSession.Instance?.FieldId ?? xblockFieldId;
        int from = World.Travel.LoadingMap;
        string played = null;
        if (movie != null && assets != null)
        {
            string before = movie.Path;
            movie.PlayCurrentScene(field, () =>
            {
                try { return LoadingImages.MovieFile(field, from, VisitedBeforeThisEntry); }
                catch (Exception e) { GD.PushWarning("loadingimage: " + e.Message); return ""; }
            });
            if (movie.IsPlaying && movie.Path != before) played = movie.Path;
        }
        LastFieldEnterMovie = $"field {field} from {from}: {played ?? "none"}";
        if (played != null) GD.Print("field enter movie: " + LastFieldEnterMovie);
        // HideLoadingProgress -> StopProgress on the next UI tick (uiservice.cpp:1916-1919): m_70 = GetTargetMapId (:117)
        World.Travel.LoadingMap = World.Travel.ProgressMap != 0 ? World.Travel.ProgressMap : field;
    }

    /// <summary>
    /// DAT_143ab3058 as PlayDefaultScene sees it (a playOneTime row, CLoadingImageTable::GetMovieFile :271): the login's list and the
    /// fields of the entries before this one; this entry's own field joins it only after the movie (FUN_141bd7bf0 follows
    /// PlayCurrentCutScene, worldservice_1.cpp:6943). The fields loaded since the world map last read its tiles are folded in
    /// first (<see cref="FoldLoadedFields"/>), which needs the world map's tiles.
    /// </summary>
    bool VisitedBeforeThisEntry(int id)
    {
        var d = StubHudData.Instance;
        if (d.VisitedFields.Contains(id)) return true;
        bool own = d.LoadedFields.Count > 0 && d.LoadedFields[^1] == xblockFieldId;
        if (own) d.LoadedFields.RemoveAt(d.LoadedFields.Count - 1);
        try
        {
            if (worldMapTable == null && assets != null && hudModel != null)
            {
                fieldMeta ??= QuestMapGraph.SharedMeta(assets.Packs);
                var meta = fieldMeta;
                worldMapTable = Ms2.Ui.WorldMap.WorldMapTable.Load(assets.Packs, i => hudModel.Tables.MapName(i),
                    i => meta.ParentFields.TryGetValue(i, out int p) ? p : null);
            }
            FoldLoadedFields();
        }
        catch (Exception e) { GD.PushWarning("world map: " + e.Message); }
        finally { if (own) d.LoadedFields.Add(xblockFieldId); }
        return d.VisitedFields.Contains(id);
    }
}

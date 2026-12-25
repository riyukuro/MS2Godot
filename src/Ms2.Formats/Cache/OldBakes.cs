namespace Ms2.Formats.Cache;

/// <summary>
/// What earlier versions baked beside every client folder's UI code: of the npcs' and players' animation an "animbake-" file for
/// each model (about 2,290, 340 MB), a few for the players' bodies, and the npcs' stamp; and one "lampheads-" list of the lamp
/// models' heads. The engine reads the client's keyframe files itself now, and a lamp's head is read with its model, so nothing
/// writes them any more.
/// </summary>
public static class OldBakes
{
    const string Stamp = "npcbakes.stamp", Bake = "animbake-", Lamps = "lampheads-";

    /// <summary>Removes them from the per-install folders under <paramref name="root"/>; a start after that finds none. What
    /// a linked folder holds stays: that is somewhere else, and may be another's. The stamp goes
    /// first: with it an earlier version would take a half emptied folder for whole. What cannot be removed now (another client has
    /// it open) is left for the next start. The files removed.</summary>
    public static int Remove(string root)
    {
        if (!Directory.Exists(root)) return 0;
        int gone = 0;
        foreach (var dir in new DirectoryInfo(root).GetDirectories())
        {
            if (dir.LinkTarget != null) continue;
            foreach (var f in Directory.GetFiles(dir.FullName, Lamps + "*"))
                if (Deleted(f)) gone++;
            if (!Deleted(Path.Combine(dir.FullName, Stamp))) continue;
            foreach (var f in Directory.GetFiles(dir.FullName, Bake + "*"))
                if (Deleted(f)) gone++;
        }
        return gone;
    }

    static bool Deleted(string file)
    {
        try { File.Delete(file); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

namespace Ms2.Ui.Hud;

/// <summary>What <see cref="TalkReload.Decide"/> asks the talk host to do on NpcTalk modes 8 and 9.</summary>
public enum TalkReloadAction
{
    Ignore,
    UpdateInPlace,
    TeardownAndOpen,
    Open,
}

/// <summary>
/// UITalkManager::ReloadScript (@0x141b20700, uitalkcinematic.cpp:983-1002, :1570-1575): modes 8 and 9 find the script
/// again and, when found, call SetSubScene(0x6200031) (a no-op while the talk scene is current, gfxsceneservice.cpp:125-143);
/// missing scripts do nothing and never send NpcTalk 0. Unloading the old UITalkCinematic dialog (vfunc_3) does not clear
/// UITalkManager::m_spScript or m_nSpecialNpc, so tearing down a hidden/pending-teardown window before reopening preserves
/// both for the new window.
/// </summary>
public static class TalkReload
{
    public static TalkReloadAction Decide(bool hasScript, int page, int pageCount, bool hasWindow, bool loaded, bool talking)
    {
        if (!hasScript || page < 0 || page >= pageCount) return TalkReloadAction.Ignore;
        if (hasWindow && loaded && talking) return TalkReloadAction.UpdateInPlace;
        return hasWindow ? TalkReloadAction.TeardownAndOpen : TalkReloadAction.Open;
    }

    public static TalkReloadAction Apply<TScript>(
        ref TScript script, ref int specialNpc, int page, int pageCount,
        bool hasWindow, bool loaded, bool talking,
        Action updateInPlace, Action teardown, Action open) where TScript : class
    {
        var action = Decide(script != null, page, pageCount, hasWindow, loaded, talking);
        switch (action)
        {
            case TalkReloadAction.UpdateInPlace:
                updateInPlace?.Invoke();
                break;
            case TalkReloadAction.TeardownAndOpen:
            {
                var reloadScript = script;
                int reloadSpecial = specialNpc;
                teardown?.Invoke();
                script = reloadScript;
                specialNpc = reloadSpecial;
                open?.Invoke();
                break;
            }
            case TalkReloadAction.Open:
                open?.Invoke();
                break;
        }
        return action;
    }
}

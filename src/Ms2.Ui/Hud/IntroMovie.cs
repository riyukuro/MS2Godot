using System.Globalization;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// The intro movie's playlist and its steps (UIIntroMovie, client/ms2/uiintromovie.cpp, UI id 0x4e33 "IntroMovie"): the movies of
/// table/introMovie.xml, each with a url, the seek times Esc jumps to and the end time of its part. LoadIntroMovie (@0x141995880)
/// keeps every row whose feature and locale are available; its date test (<c>start &gt; now &amp;&amp; end &lt; now</c>) cannot hold,
/// so no row is dated out. The scene the intro leaves for (GetNextSceneId @0x141995eb0) is the login scene 0x6200009, or 0x6200085
/// while client feature 0xd8 is on.
/// </summary>
public sealed class IntroMovie
{
    /// <summary>The login scene id (CStateService scene 0x6200009).</summary>
    public const int LoginScene = 0x6200009;
    /// <summary>The scene id the intro leaves for while feature 0xd8 is on.</summary>
    public const int FeatureScene = 0x6200085;
    /// <summary>The feature GetNextSceneId asks.</summary>
    public const int NextSceneFeature = 0xd8;

    /// <summary>One playlist row (MovieInfo @0x141996070: m_strUrl, m_fEndTime, m_seekTimes).</summary>
    public sealed class Entry
    {
        public string Url = "";
        public float EndTime;
        public readonly List<float> SeekTimes = new();
    }

    readonly List<Entry> playlist = new();
    public IReadOnlyList<Entry> Playlist => playlist;

    /// <summary>CFeatureManager::IsFeatureEnabled; GetNextSceneId's feature test.</summary>
    public Func<int, bool> IsFeatureEnabled = _ => false;

    /// <summary>GoToNextScene (@0x141995e70): the scene the host switches to; the argument of the call is ignored.</summary>
    public Action<int> GoToScene = _ => { };

    /// <summary>The scene ids GoToNextScene went to, for the tests.</summary>
    public int NextSceneCalls { get; private set; }

    /// <summary>The path vfunc_52 played (m_strPath), or null.</summary>
    public string Path { get; private set; }

    /// <summary>GetNextSceneId (@0x141995eb0).</summary>
    public int NextSceneId => IsFeatureEnabled(NextSceneFeature) ? FeatureScene : LoginScene;

    /// <summary>GoToNextScene (@0x141995e70): the state manager's switch to <see cref="NextSceneId"/>.</summary>
    public void GoToNextScene()
    {
        NextSceneCalls++;
        GoToScene(NextSceneId);
    }

    /// <summary>LoadIntroMovie (@0x141995880): the rows of table/introMovie.xml in file order. A table that is missing or has no
    /// ms2 root leaves the playlist empty.</summary>
    public static IntroMovie Load(PackSet packs)
    {
        var m = new IntroMovie();
        const string path = "table/intromovie.xml";
        if (packs == null || !packs.Exists("Xml", path)) return m;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", path)).Root;
        if (root == null || root.Name.LocalName != "ms2") return m;
        foreach (var e in root.Elements("introMovie"))
        {
            if (!FeatureElements.IsAvailable(packs, e)) continue;
            var entry = new Entry { Url = (string)e.Attribute("url") ?? "", EndTime = Float((string)e.Attribute("endTime")) };
            foreach (var s in ((string)e.Attribute("seekTime") ?? "").Split(','))
                if (s.Trim().Length != 0) entry.SeekTimes.Add(Float(s));
            m.playlist.Add(entry);
        }
        return m;
    }

    /// <summary>A playlist made from rows (the tests).</summary>
    public static IntroMovie Of(params Entry[] rows)
    {
        var m = new IntroMovie();
        m.playlist.AddRange(rows);
        return m;
    }

    /// <summary>The attribute as the client's float read takes it: the leading number, a trailing "f" is dropped (endTime="10.7f").</summary>
    static float Float(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        s = s.Trim().TrimEnd('f', 'F');
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
    }

    /// <summary>vfunc_52 (@0x141995190): the movie to play, the head of the playlist; the path is kept for the status check.</summary>
    public string Start()
    {
        Path = playlist.Count == 0 ? null : playlist[0].Url;
        return Path;
    }

    /// <summary>The Esc key (vfunc_13 @0x141995450 then FUN_141995cd0 @0x141995cd0): with no playlist the next scene; else the head's first
    /// seek time is the target when it is not behind the player's time (the player seeks there), a seek time already passed is dropped
    /// and nothing else happens that press. Returns the seek target, or null.</summary>
    public float? Escape(float time)
    {
        if (playlist.Count == 0) { GoToNextScene(); return null; }
        var head = playlist[0];
        if (head.SeekTimes.Count == 0) return null;
        float seek = head.SeekTimes[0];
        if (seek >= time) return seek;
        head.SeekTimes.RemoveAt(0);
        return null;
    }

    /// <summary>The per-frame step (vfunc_15 @0x1419954b0): an empty playlist goes to the next scene; the head whose end time has come
    /// is dropped and the movie that follows is the one to play (returned, the player stops and plays it); otherwise null.</summary>
    public string Tick(float time)
    {
        if (playlist.Count == 0) { GoToNextScene(); return null; }
        var head = playlist[0];
        if (head.EndTime > time) return null;
        playlist.RemoveAt(0);
        if (playlist.Count == 0) return null;
        Path = playlist[0].Url;
        return Path;
    }

    /// <summary>The status of the movie's player (vfunc_30 @0x1419956b0): an error of the playing path, or the stream's stop, goes to
    /// the next scene. True when the window must be shown first (the error case: ShowGameWindow).</summary>
    public bool Status(string url, string code, string level)
    {
        if (level == "error" && url == Path) { GoToNextScene(); return true; }
        if (code == "NetStream.Play.Stop") GoToNextScene();
        return false;
    }
}

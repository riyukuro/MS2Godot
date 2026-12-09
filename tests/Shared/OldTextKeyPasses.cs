namespace Ms2.Tests.TextKeyReferences;

// The text-key passes as the three actors had them before the shared pass (TextKeyPass), kept as references for the equivalence
// tests (TextKeyPassTests, and the replay over real npc sequences in Ms2.Ui.Tests, which both link this file).

/// <summary>The own pc's PlayerFace.BodyTextKeys and the avatar's FaceKeys before the shared pass: -2 = from the start; any
/// move back wrapped.</summary>
internal sealed class OldOwn
{
    const double FromStart = -2;
    double mark = FromStart;
    public void Restart() => mark = FromStart;
    public IEnumerable<string> Pass(List<(double time, string text)> keys, double pos)
    {
        double from = mark;
        mark = pos;
        foreach (var (t, key) in keys)
            if (from == FromStart ? t <= pos : pos >= from ? from < t && t <= pos : t > from || t <= pos) yield return key;
    }
}

/// <summary>RemotePc.TextKeys before the shared pass: the first frame after a play (lastPos -1) only records the position.</summary>
internal sealed class OldRemote
{
    const double FromStart = -1e-9;
    double lastPos = -1;
    public bool Seeked;
    public void PlayAction() => lastPos = -1;
    public void PlaySkill() => lastPos = FromStart;
    public void Seek() => Seeked = true;
    public IEnumerable<string> Pass(List<(double time, string text)> keys, double pos)
    {
        if (lastPos < 0 && lastPos != FromStart) { lastPos = pos; yield break; }
        Seeked = false;
        foreach (var (t, key) in keys)
            if (lastPos < pos ? lastPos < t && t <= pos : t > lastPos || t <= pos) yield return key;
        if (Seeked) { lastPos = FromStart; Seeked = false; } else lastPos = pos;
    }
}

/// <summary>NpcCastLoop's cursor walk before the shared pass.</summary>
internal sealed class OldNpc
{
    const double FromStart = -1e-9;
    double thrown;
    int next;
    List<(double time, string text)> keys;
    double duration;
    public void Begin(List<(double time, string text)> k, double dur, double position)
    {
        keys = k; duration = dur; thrown = position > 0 ? position : FromStart; next = 0;
        while (next < keys.Count && keys[next].time <= thrown) next++;
    }
    public void Restart() { thrown = FromStart; next = 0; }
    public IEnumerable<string> Pass(double pos)
    {
        while (next < keys.Count)
        {
            var (time, text) = keys[next];
            if (time > pos || time > duration) break;
            next++;
            yield return text;
        }
        thrown = pos;
    }
}


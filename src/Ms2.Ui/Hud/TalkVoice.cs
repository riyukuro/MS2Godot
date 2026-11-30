using System;

namespace Ms2.Ui.Hud;

/// <summary>
/// The talk dialog's voice, one page at a time. A DELIBERATE DEPARTURE from the client: UITalkManager / UITalkCinematic play a
/// page's voice with CEffectService::PlayVoiceAt (uitalkcinematic.cpp:356, :461, :467, :1599), which drops the effect id,
/// and nothing there stops it, so a quick skip leaves the old voice talking over the next page. Here the voice a page started
/// stops (a short fade) when the player moves on: the next or choice press, the next page showing, the talk's end. Voices
/// started on the same page (the page voice and a content voice) do not cut each other. Only the talk dialog's voices:
/// balloon, monologue, side popup, cut scene and guide voices stay as the client has them.
/// </summary>
public sealed class TalkVoice
{
    readonly Func<string, int> start;
    readonly Action<int> stop;
    readonly System.Collections.Generic.List<int> playing = new();

    /// <param name="start">Starts the voice event at the talk npc and returns its voice (0 when nothing plays).</param>
    /// <param name="stop">Stops (fades out) a voice <paramref name="start"/> returned.</param>
    public TalkVoice(TalkCinematicController talk, Func<string, int> start, Action<int> stop)
    {
        this.start = start;
        this.stop = stop;
        talk.PlayVoice += Play;
        talk.SendNext += _ => StopAll();      // the press: the voice stops now, not when the answer's page shows
        talk.PageStarted += StopAll;
        talk.TalkReset += StopAll;
    }

    /// <summary>The voices of the current page still held.</summary>
    public int Count => playing.Count;

    void Play(string voice)
    {
        int id = start(voice);
        if (id != 0) playing.Add(id);
    }

    /// <summary>Stops every voice of the page (also for a field change: the talk's owner calls it as it leaves).</summary>
    public void StopAll()
    {
        if (playing.Count == 0) return;
        foreach (int id in playing) stop(id);
        playing.Clear();
    }
}

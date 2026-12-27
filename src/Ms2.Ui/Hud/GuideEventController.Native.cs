using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The guide drawn by the engine instead of its movie: the same lines, tips and arrows, laid out by <see cref="NativeGuide"/>.</summary>
public sealed partial class GuideEventController
{
    /// <summary>The guide's panes and arrows when the engine draws them; null while the movie does.</summary>
    public NativeGuide Native { get; private set; }

    (int Text, bool Tutorial) shownLine;
    bool skipping;
    uint skippedAt;

    void MakeNative()
    {
        Native?.Remove();
        Native = new NativeGuide(Host, (AsDisplayObject)Host.Entity, NowMs);
        Native.Closed = () => AdvanceTextTip(0);
        Native.Skipped = () => (skipping, skippedAt) = (true, NowMs());
    }

    void DropNative()
    {
        Native?.Remove();
        Native = null;
        skipping = false;
    }

    /// <summary>
    /// Ours, for a phone, which has no key to skip a tutorial's line with: its button was pressed. The guide looks at the key every
    /// 250 ms, so the press holds until the next line comes, or for as long as two looks take; one press is one line.
    /// </summary>
    public bool Skipping => skipping && NowMs() - skippedAt < 600;

    /// <summary>What was up before the guide went over to its movie or to the engine's drawing comes again, without its voice.</summary>
    public void ShowAgain()
    {
        if (!Loaded) return;
        foreach (var a in arrows.Values)
        {
            a.Flipped = false;
            (a.TargetX, a.TargetY) = (-1, -1);
            DrawArrow(a);
        }
        if (LineUp && shownLine.Text != 0)
        {
            var (voices, until, id) = (PlayVoiceAt, expiry, guide);
            PlayVoiceAt = null;
            if (shownLine.Tutorial) ShowTutorial(id, shownLine.Text, true); else ShowSummary(id, shownLine.Text);
            (PlayVoiceAt, expiry) = (voices, until);
        }
        if (tip != 0) ShowTip(TipText(GetGuideText((uint)tipText)));
        Native?.Stand();
    }
}

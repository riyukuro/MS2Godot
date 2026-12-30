using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The marks of the quest guide.</summary>
public sealed class QuestArrowSigns : GaugeSigns
{
    readonly QuestArrowSignArt art;

    public QuestArrowSigns(Node layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = QuestArrowSignArt.Of(assets);
        Begin();
    }

    internal QuestArrowSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt()
    {
        art.Opened();
        art.Came += LookAgain;
    }

    protected override void CloseArt()
    {
        art.Came -= LookAgain;
        art.Closed();
    }

    /// <param name="kind">"pc", "target" or "portal".</param>
    public QuestArrowSign New(string kind) => Take(new QuestArrowSign(this, kind));
}

/// <summary>One mark: UIQuestNavigation_pc_hud, _target_hud or _portal_hud. Every npc of the field has one, so it is drawn when it is
/// shown for the first time.</summary>
public sealed class QuestArrowSign : GaugeSign, INavigationSign
{
    readonly QuestArrowSigns on;
    readonly string kind;
    PopupInk ink;
    DrawLayer words;
    bool shown, waits;
    string distance;

    internal QuestArrowSign(QuestArrowSigns on, string kind) : base(on)
    {
        (this.on, this.kind) = (on, kind);
        distance = kind == "pc" ? on.Art.Initial : null;
    }

    protected override bool Seen => shown;
    protected override bool Running => false;
    protected override void Step() { }

    protected override void ShowFrame()
    {
        if (ink != null || words != null) return;
        if (distance != null)
        {
            words = on.Art.Words(Tree);
            PaintWords();
        }
        else if (!(waits = !on.Art.Ready(kind == "portal")))
            on.Art.Paint(ink = new PopupInk(Tree.Root, on.Art.Fps, Time.GetTicksMsec() / 1000.0), kind == "portal");
    }

    internal override void LookAgain()
    {
        if (waits) Refresh();
    }

    void PaintWords() => on.Art.Paint(words, on.Host, on.Scale, distance);

    public void SetShown(bool shown)
    {
        if (this.shown == shown) return;
        this.shown = shown;
        if (shown) SetUpper(false);
        Refresh();
    }

    public void SetAlpha(float alpha)
    {
        if (!Gone) RenderingServer.CanvasItemSetModulate(Tree.Root.Id, new Color(1, 1, 1, alpha));
    }

    public void SetDistance(string text)
    {
        if (distance == null || distance == text) return;
        distance = text;
        if (words != null && !Gone) PaintWords();
    }

    internal override void Rescaled()
    {
        base.Rescaled();
        if (words != null && !Gone) PaintWords();
    }

    protected override void Dropped()
    {
        ink?.Free();
        ink = null;
        words = null;
    }
}

using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIArcadeTextEffectDialog (client/ms2/uiarcadetexteffectdialog.cpp, UI id 0x4f82, type name "ArcadeTextEffectDialog", movie
/// uiarcadetexteffectdialog): the arcade minigame's centre text. A PlayArcade mode 8 packet carries a flag and a combo count
/// (<see cref="PlayArcadeMessage"/>); the dialog keeps the text of that count (the string "s_arcade_text_effect_consecutive_win" with
/// the count) and asks the movie to show it ("showText"), or clears it. The dialog is not opened by a packet of its own: a text that
/// arrives while the movie is not loaded opens it (FUN_141924680, <see cref="OpenRequested"/>) and OnLoadComplete shows the kept text.
/// The movie makes no call of its own to the host besides the dialog ones UIDialog::vfunc_28 takes.
/// </summary>
public sealed class ArcadeTextEffectDialogController : UiController
{
    public const int UiId = 0x4f82;
    /// <summary>The y of vfunc_43 (@0x140ba7ed0): 0xd2 = 210.</summary>
    public const int TextY = 0xd2;
    public const string ConsecutiveWinKey = "s_arcade_text_effect_consecutive_win";

    public override string Movie => "uiarcadetexteffectdialog";
    protected override string EntityMethod => "showText";
    /// <summary>GetTypeName (@0x140ba7e80).</summary>
    public override string TypeName => "ArcadeTextEffectDialog";
    /// <summary>The ctor (@0x140ba7d90): SetTweenEnabled(0) and SetFlag(1, 1).</summary>
    protected override bool TweenEnabled => false;
    public override bool NotClosable => true;

    string text = "";   // m_strText

    /// <summary>FUN_14028dfa0&lt;int&gt;(key, count): the localised string of a key with one int argument.</summary>
    public Func<string, int, string> Format = (key, n) => key + " " + n;
    /// <summary>FUN_141924680: opens this dialog (the host loads its movie).</summary>
    public Action OpenRequested = () => { };

    public string PendingText => text;
    /// <summary>The texts sent to the movie ("showText" arguments), kept only when a check sets the list.</summary>
    public List<string> Shown { get; set; }

    bool Loaded => Host?.Entity != null && !IsClosed;

    /// <summary>FUN_140ba7fe0 (@0x140ba7fe0), mode 8 only: flag 0 takes the combo count (0 or less clears the text); the text is
    /// shown when the dialog is up (FUN_141924630), otherwise the dialog is opened and OnLoadComplete shows it.</summary>
    public void OnPlayArcade(PlayArcadeMessage m)
    {
        if (m.Mode != PlayArcadeMessage.TextEffect) return;
        text = "";
        if (m.Flag == 0)
            text = m.Count <= 0 ? "" : Format(ConsecutiveWinKey, m.Count);
        if (Loaded) ShowText();
        else OpenRequested();
    }

    /// <summary>ShowText (@0x140ba8160): "showText"(text) when the movie is there, then the text cleared.</summary>
    public void ShowText()
    {
        if (Host?.Entity == null) return;
        Host.Invoke(Host.Entity, "showText", text);
        Shown?.Add(text);
        text = "";
    }

    /// <summary>OnLoadComplete (@0x140ba7fa0): UIDialog's, then the kept text.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (text.Length > 0) ShowText();
    }

    /// <summary>vfunc_43 (@0x140ba7ed0): UIDialog's, then the entity at (half the width, 0xd2).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity == null) return;
        SetPositionInt((int)((float)stageW * 0.5f), TextY);
    }
}

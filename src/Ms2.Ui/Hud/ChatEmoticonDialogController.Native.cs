using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The chat's emoticons in the window drawn by the engine: the same tabs and lists as the movie gets.</summary>
public partial class ChatEmoticonDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public EmoticonView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Tip = id => GetTooltip([id]);
        }
    }
    EmoticonView native;

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>Another window takes the place of the open one: it shows the same tab and what was new in it, and the list is not asked for again.</summary>
    public void ShowAgain() => kept = (selTab, [.. newGroups]);
    (int Tab, uint[] New)? kept;

    /// <summary>Takes up what <see cref="ShowAgain"/> kept; whether it did.</summary>
    bool TakeKept()
    {
        if (kept is not { } was) return false;
        kept = null;
        selTab = was.Tab;
        newGroups.UnionWith(was.New);
        return true;
    }

    static List<EmoticonTab> TabsOf(List<object> data)
    {
        var list = new List<EmoticonTab>(data.Count);
        foreach (var o in data) if (o is Dictionary<string, object> d) list.Add(new((int)d["id"], (string)d["imgPath"], d["newIcon"] is true));
        return list;
    }

    static List<Emoticon> EmoticonsOf(List<object> items)
    {
        var list = new List<Emoticon>(items.Count);
        foreach (var o in items) if (o is Dictionary<string, object> d) list.Add(new((uint)d["id"], (string)d["imgPath"], d["enable"] is true, d["newIcon"] is true));
        return list;
    }
}

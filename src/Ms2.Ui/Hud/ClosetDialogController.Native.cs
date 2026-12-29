using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The wardrobe in the window drawn by the engine: the same tabs, looks and key as the movie gets, and the same answers.</summary>
public sealed partial class ClosetDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the wardrobe.</summary>
    public ClosetView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Model = Host?.Model;
            value.SlotTip = g => GetTooltip(["slot", g]);
            value.TabPicked = SelectTab;
            value.LayerPicked = OnEquipLayer;
            value.AddAsked = OnTabAdd;
            value.RenameAsked = OnTabMenu;
            value.ClearAsked = OnClear;
            value.PutOnAsked = OnPutOn;
            value.SaveAsked = OnSave;
            value.KeyAsked = OnInputKey;
            value.KeyLeft = OnInputEnd;
        }
    }
    ClosetView native;

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>Another window takes the place of the open one: it opens on the same tab, and a key that was asked for is asked no more.</summary>
    public void ShowAgain()
    {
        again = Selected;
        ClearPendingKey();
    }
    int again;

    /// <summary>The window can take what it shows.</summary>
    bool Shows => Host?.Entity != null && !IsClosed && (Native != null || tabBar != null);

    /// <summary>The tabs, and with <paramref name="first"/> the kinds of clothes, which do not change.</summary>
    void PushTabs(bool first)
    {
        if (Native is { } own)
        {
            if (first) { own.Model = Model; own.SetLayers(Model.IsFeatureEnabled(CostumeFeature) ? ClosetView.NoLayer : ClosetView.NoLayer - 1); }
            own.SetTabs(Store.All.Where(static t => t.HasInfo).Select(static t => t.Name), MaxTabs);
            return;
        }
        Host.Invoke("initData", first ? Host.Obj(("dpTab", TabRows()), ("dpEquipLayer", LayerRows()), ("maxTabCount", MaxTabs)) : Host.Obj(("dpTab", TabRows()), ("maxTabCount", MaxTabs)));
    }

    void MarkTab(int row) { if (Native == null) Host.Set(tabBar, "selectedIndex", row); }

    void PushTab(int row, ClosetTab tab)
    {
        if (Native is { } own)
        {
            own.Show(tab == null ? -1 : row, cells, tab == null ? ClosetView.NoLayer : Layer, tab?.ItemsEmpty == true, tab == null ? "" : KeyName(KeyOf(tab)));
            return;
        }
        if (tab == null) { Host.Invoke("updateData", Host.Obj()); return; }
        var list = new List<object>();
        for (int g = 0; g < cells.Length; g++) list.Add(SlotObject(g, cells[g]));
        Host.Invoke("updateData", Host.Obj(
            ("dataSlot", Host.Obj(("list", list))),
            ("selectedEquipLayerTabIndex", Layer),
            ("enableEquipLayer", tab.ItemsEmpty),
            ("enableClear", !tab.ItemsEmpty),
            ("shortCutKeyName", KeyName(KeyOf(tab)))));
    }

    void PushChanged()
    {
        if (Native is { } own) { own.SetCells(cells); return; }
        var list = new List<object>();
        foreach (int g in changed.OrderBy(static x => x)) list.Add(SlotObject(g, cells[g]));
        Host.Invoke("updateSlotItems", list);
    }
}

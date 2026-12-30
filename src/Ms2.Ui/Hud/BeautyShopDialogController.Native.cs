using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The salon in the window drawn by the engine: the same looks, colours, texts and packets as the movie gets.</summary>
public sealed partial class BeautyShopDialogController
{
    BeautyView native;
    /// <summary>Whether the list can be searched and the face can rest in the fighting pose; null where neither is offered.</summary>
    public Func<bool> Extras;
    /// <summary>The own figure's face rests in the fighting pose (true) or as it does otherwise (false).</summary>
    public Action<bool> FaceBattle;
    /// <summary>The window drawn by the engine; null while the movie shows the salon.</summary>
    public BeautyView Native
    {
        get => native;
        set
        {
            if (native != value) native?.EndFight();    // the face goes back with the window that turned it
            native = value;
            if (value == null) return;
            value.Extras = () => Extras?.Invoke() == true;
            value.Fought = on => FaceBattle?.Invoke(on);
            value.Takes = () => BillIsOpen?.Invoke() != true && !InputOff;
            value.TakeColor = c => PickColor(c.Palette, c.Serial);
            value.Mix = (color, channel, tone) => MixColor((int)color, channel == 0 ? 0 : 2, tone) ?? "";
            value.Bill = () => Customize == null ? null : BuildBill();
            value.LookTip = index => Customize == null ? null : RowTooltip([index]);
            value.ColorTip = index => Customize != null && value.Colors.Colors[index] is var c
                ? ColorTooltip([c.First >> 16 & 0xff, c.First >> 8 & 0xff, c.First & 0xff, index, Host.Obj(("colorSN", c.Serial), ("paletteID", c.Palette))]) : null;
        }
    }

    /// <summary>Another drawing can take over: not while the old hair or the new one is chosen, nor while an answer is waited for. The new
    /// window begins with the worn look, as an opened one does.</summary>
    public bool CanShowAgain => Shop != null && !Closing && !StyleSelectOpen && !InputOff;

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };

    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native is not { } n) return base.AlignEntity(stageW, stageH);
        if (n.CoversStage) return true;
        PlaceNative(stageW, stageH);
        return true;
    }

    (double Width, double Height) stage;
    /// <summary>The window covers the stage; how large it is drawn follows from the page it shows.</summary>
    void PlaceNative(double stageW, double stageH)
    {
        stage = (stageW, stageH);
        if (Native is not { CoversStage: false } n || stageW <= 0 || stageH <= 0 || Host?.Entity == null) return;
        double r = BeautyWindow.Scale(BeautyWindow.HeightOf(n), stageW, stageH);
        Host.Set(Host.Entity, "scaleX", r);
        Host.Set(Host.Entity, "scaleY", r);
        Host.Set(Host.Entity, "x", 0.0);
        Host.Set(Host.Entity, "y", 0.0);
        double pixels = n.Pixels() * r;
        n.SetStage(stageW / r, stageH / r, Math.Abs(pixels - Math.Round(pixels)) < 1e-3);
    }

    void BuildNative(bool sale)
    {
        bool longColors = IsFeatureEnabled?.Invoke(0xb7) == true;
        string film = "";
        foreach (var (name, value) in GuideInfo()) if (name == "guideMoviePath") film = value as string ?? "";
        Native.Build(Page, ShopKind, ShopKind == KindHair && (IsEquipCap?.Invoke() ?? false), sale, longColors, film);
        PlaceNative(stage.Width, stage.Height);
    }

    static BeautyLook LookOf(IReadOnlyList<(string Name, object Value)> row, int index)
    {
        object Of(string name) { foreach (var (n, v) in row) if (n == name) return v; return null; }
        bool Is(string name) => Of(name) is { } v && Rt.ToBoolean(v);
        return new(Of("itemid") is string id && int.TryParse(id, out int n) ? n : 0, Of("itemname") as string ?? "", Of("iconpath") as string ?? "", Is("editable"), Is("isSkinBg"),
            Of("saleTag") is { } tag ? Rt.ToInt32(tag) : 0, index, Is("my"), Is("saleLock"));
    }
}

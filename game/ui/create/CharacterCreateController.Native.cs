using System.Collections.Generic;
using System.Linq;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Create;

/// <summary>The look page drawn by the engine, or as the phone's page, in place of the movie: the same data, given to its view.</summary>
public sealed partial class CharacterCreateController
{
    CreateView native;
    public CreateView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Takes = () => Host?.Entity != null && state == 1 && customize;
        }
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };

    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native is not { } n) return base.AlignEntity(stageW, stageH);
        if (n.CoversStage) return true;
        double r = CreateWindow.Scale(stageW, stageH);
        Host.Set(Host.Entity, "scaleX", r);
        Host.Set(Host.Entity, "scaleY", r);
        Host.Set(Host.Entity, "x", 0.0);
        Host.Set(Host.Entity, "y", 0.0);
        n.SetStage(stageW / r, stageH / r);
        return true;
    }

    void FillPage() => Native.Fill(Look.Gender, Server?.Name ?? "", Server?.IconPath ?? "");

    /// <summary>The page shows itself with the category it was last at; one whose request is out shows it and waits.</summary>
    void StartPage()
    {
        int at = category is >= 0 and < Categories ? category : 0;
        bool sent = state == 3;
        ResetLoaded();
        state = 1;
        Native.Start(at);
        if (sent)
        {
            state = 3;
            Native.SetBusy(true);
        }
        Host.Invoke(Host.Entity, "startOpen");
    }

    void FillItems(int c) => Native.SetItems(c, rows.Select(r => new CreationItem(r.Id, Look.ItemName(r.Id), Look.IconPath(r.Id), Look.Customize(r.Id).Editable, r.SaleTag,
        Look.ModelSlot(r.Id) is EquipSlot.FA or EquipSlot.FD)).ToList());

    /// <summary>What is worn in every category, and its colour: an overall is the top and the bottom.</summary>
    void FillLines()
    {
        var lines = new CreateLine[Categories];
        foreach (var (slot, id) in Look.Items.OrderBy(kv => (int)kv.Key))
        {
            int c = CategoryOf(id);
            if (c == -1) continue;
            lines[c] = new CreateLine(id, Look.ItemName(id), Look.Palette(id).Palette > 0 ? VisibleColor(id, Look.RowOf(slot)) & 0xffffff : null);
            if (Look.IsOverall(id)) lines[5] = lines[c];
        }
        lines[CreateView.Skin] = new CreateLine(CreateLook.SkinItem, "", VisibleColor(CreateLook.SkinItem, Look.SkinRow) & 0xffffff);
        for (int c = 0; c < Categories; c++) Native.SetLine(c, lines[c]);
    }

    void FillCustom(int id)
    {
        var c = id is 0 or CreateLook.SkinItem ? null : Look.Customize(id);
        if (!customize || c is not { HasController: true } || c.EditFlags <= 0) { Native.SetCustom(null); return; }
        var v = Look.ValuesOf(id);
        var sizes = new List<CreateSize>();
        if ((c.EditFlags & 3) != 0)
            for (int i = c.SliderCount - 1; i >= 0; i--)
            {
                var r = c.RangeAt(i);
                sizes.Add(new CreateSize(i, r.Display(v.GetSize(c, i)), r.Min, r.Max, SizeWord(c, i)));
            }
        bool places = (c.EditFlags & 8) != 0;
        Native.SetCustom(new CreateCustom
        {
            Name = Look.ItemName(id), Movie = Look.MovieOf(id), Sizes = sizes,
            Degree = (c.EditFlags & 4) != 0 ? (int)v.Degree : null,
            Positions = places ? c.Positions.Select(p => p.Icon).ToList() : [],
            Picked = places ? v.Pick : -1,
        });
    }

    /// <summary>Hair that only grows as a whole has a size like any other item; hair with parts of its own has their lengths.</summary>
    static string SizeWord(ItemCustomize c, int size) => c.Type != ItemCustomize.Kind.Hair || !c.Morph ? "$s_charcreate_size"
        : c.SliderCount < 2 ? "$s_charcreate_length" : size == 0 ? "$s_charcreate_back_hair" : "$s_charcreate_front_hair";
}

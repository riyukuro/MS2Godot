using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: an item gives its look once for each yes, and what the window shows when the engine draws it.</summary>
public sealed partial class ItemExtractionScrollDialogController
{
    public override ScrollPlan Plan => ScrollPlan.Extract;
    protected override long Used => ScrollUid;
    protected override Item Inside => Target;
    protected override Item InBag(long uid) => FindItem(uid);
    protected override void Offer(long uid) => Drop(uid);
    protected override (int Slot, int Tooltip) ItemFlags => (IconType, Flags);
    protected override Item ItemIn(string binding) => !slots.Contains(binding) ? null : binding == slots[0] ? Target : Made;
    protected override bool Fits(Item item) => Tries(item) >= 1 && Model?.Tables.Extraction.ScrollCount(item.ItemId) != null;

    protected override void Empty()
    {
        DropBox();
        TargetUid = 0;
        ShowNone();
        Refresh();
    }

    void ShowNone()
    {
        SetBag(null, null);
        if (Native == null) Host?.Invoke("setData", Host.Obj(("array", new object[] { Host.Obj(("binding", Bag)), Host.Obj(("binding", Bag)) })));
    }

    public override bool AsksFirst => true;
    public override void Press() => OnOk();

    protected override ScrollBoard Board()
    {
        string from = Target == null ? "" : Colored(Tip.Name(Target), Target.Rarity);
        return new ScrollBoard
        {
            Title = "$s_item_extraction_title", Item = TargetUid, ItemName = from,
            Slots = [new(slots[0], from), new(slots[1], Made == null ? "" : Colored(Tip.Name(Made), Made.Rarity))],
            Texts =
            [
                ("m_tfRequire", "$s_item_extraction_warnning"),
                ("m_tfRequire2", Target == null ? "$s_item_extraction_puton_item" : Fmt("s_itemextraction_consume", Model.Tables.Extraction.ScrollCount(Target.ItemId) ?? 0)),
            ],
            Label = "$s_item_extraction_btn", On = Target != null, Waiting = Holding,
        };
    }
}

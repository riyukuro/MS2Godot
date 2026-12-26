using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: a pet gives its look once for each yes, and what the window shows when the engine draws it.</summary>
public sealed partial class PetExtractionScrollDialogController
{
    public override string GiveHint => "s_msg_rclick_pet_extraction";
    public override ScrollPlan Plan => ScrollPlan.PetExtract;
    protected override long Used => ScrollUid;
    protected override Item Inside => Pet;
    protected override Item InBag(long uid) => Find(uid);
    protected override void Offer(long uid) => DropPet(uid);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TooltipFlags);
    protected override Item ItemIn(string binding) => ItemOf(binding);
    protected override bool Fits(Item item) => item.Data is { IsPetItem: true } d && Model?.Tables.Pets.Find((uint)d.PetId) is { EnablePetExtraction: true };

    protected override void Empty()
    {
        DropBox();
        TargetUid = 0;
        ShowNone();
        Refresh();
    }

    void ShowNone()
    {
        Pet = Badge = null;
        if (Native != null) return;
        PushSlots();
        Host.Invoke(Host.Entity, "setData", Host.Obj(("array", new object[] { Host.Obj(("binding", TypeName)), Host.Obj(("binding", TypeName)) })));
    }

    public override bool AsksFirst => true;
    public override void Press() => OnOk();

    protected override ScrollBoard Board()
    {
        string from = Pet == null ? "" : Colored(NameOf(Pet), Pet.Rarity);
        return new ScrollBoard
        {
            Title = "$s_pet_extraction_title", Item = TargetUid, ItemName = from,
            Slots = [new(SlotName(0), from), new(SlotName(1), Badge == null ? "" : Colored(NameOf(Badge), Badge.Rarity))],
            Texts = [("m_tfRequire", "$s_pet_extraction_warnning"), ("m_tfRequire2", "$s_pet_extraction_puton_pet")],
            Label = "$s_pet_extraction_btn", On = Pet != null, Waiting = Holding,
        };
    }
}

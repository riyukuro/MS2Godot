using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: a training card is used once for each yes, and what the window shows when the engine draws it.</summary>
public sealed partial class ItemPetTrainingDialogController
{
    /// <summary>What a window that is drawn the other way takes over beside the pet: the card it had, the exp shown, the end.</summary>
    sealed record Trained(Item Box, Item Pet, (int Level, long Cur, long Need)? Preview, bool Done);

    public override ScrollPlan Plan => ScrollPlan.PetTraining;
    protected override long Used => Owner;
    protected override Item Inside => Pet;
    protected override object More => new Trained(Box, Pet, Preview, Done);
    protected override Item InBag(long uid) => Find(uid);
    protected override void Offer(long uid) => DropPet(uid);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TipFlags);
    protected override Item ItemIn(string binding) => IsDragSlot(binding) ? Pet : null;
    protected override bool Fits(Item item) => Model != null && !Done && CheckPet(item, false);
    protected override void Empty() { if (!Done) RemovePet(); }

    void TakeUp(Trained held)
    {
        if (held is { Pet: not null } && (held.Done || TakeOver.Asked != 0))
        {
            // its level may be the last one by now: it stays as it was shown
            (Pet, Preview, Done) = (InBag(held.Pet.Uid) ?? held.Pet, held.Preview, held.Done);
            ShowPet();
            if (Done && Native == null) Host.Invoke(Host.Entity, "complete");
        }
        Resume();
    }

    /// <summary>The card goes with the training: a trained pet stays shown until the window is closed.</summary>
    public override void BagChanged()
    {
        if (!Done) { base.BagChanged(); return; }
        if (closing || IsClosed || Pet == null || InBag(Pet.Uid) is not { } now || now == Pet) return;
        Pet = now;
        Refresh();
    }

    public override bool AsksFirst => !Done;

    public override void Press()
    {
        if (Done) Close();
        else OnClickConfirm();
    }

    MessageBoxData UseBox(Item pet)
    {
        var box = MessageBoxQueue.Create(1, OwnWords.Of("Use {0} now?", Colored(Box)), null, "");
        box.ItemUid = pet.Uid;
        box.Callback = (button, _) => { if (button == 0 && Pet?.Uid == pet.Uid) SendTrainingRequest(); return true; };
        return box;
    }

    protected override ScrollBoard Board()
    {
        string name = Pet == null ? "" : Colored(Pet);
        return new ScrollBoard
        {
            Page = Done ? ScrollPlan.TrainedPage : InFlight ? ScrollPlan.TrainingPage : Pet != null ? ScrollPlan.ChosenPage : 0,
            Title = "$s_item_pet_training_title", Item = Pet?.Uid ?? 0, ItemName = name, Slots = [new(slot, name)],
            Texts =
            [
                ("m_petName", name), ("m_trainingItemName", Box == null ? "" : ItemName(Box)), ("m_trainingExpDesc", ExpGiven),
                (ScrollPlan.ChooseText, "$s_item_pet_training_select_item"), (ScrollPlan.TrainedText, Done ? "$s_item_pet_training_complete_item" : null),
            ],
            Gauge = Preview is { } t ? new(t.Need > 0 ? Math.Clamp((double)t.Cur / t.Need, 0, 1) : 0, ExpText(t)) : null,
            Label = Done ? "$s_item_pet_training_confirm_complete" : "$s_item_pet_training_confirm_ready", On = Pet != null, Waiting = Holding,
        };
    }
}

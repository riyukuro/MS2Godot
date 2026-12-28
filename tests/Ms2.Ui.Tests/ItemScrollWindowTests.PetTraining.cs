using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The card that trains a pet: it is gone with the training, the pet is not, and the server never says no.</summary>
public partial class ItemScrollWindowTests
{
    internal sealed class Training : Rig
    {
        internal ItemPetTrainingDialogController W;
        internal override void Fill()
        {
            var items = Model.Tables.Items;
            var card = ItemFunctionSweepTests.ItemIds(packs).Select(items.Get).FirstOrDefault(d => d is { FunctionName: "PetTraining" } && d.FunctionXmlInt("offsetExp") != 0);
            var pets = Model.Tables.Pets;
            var pet = pets.Ids.Select(pets.Find).FirstOrDefault(p => p.Type == 1 && items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id);
            if (card == null || pet == null) Assert.Ignore("no training card or no battle pet in this data");
            Put(Scroll, Item.Create(card, 1));
            for (int i = 1; i <= 2; i++) Pet(i, (int)pet.GetItemId(), 1);
            Put(3, Item.Create(new ItemData { Id = 11200001, Type = 1 }, 1));
        }
        internal Item Pet(long uid, int id, int level) => Put(uid, Item.Create(Model.Tables.Items, id, 1), new EquipItem { Id = id, Uid = uid, PetLevel = level, Transfer = new ItemTransfer() });
        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new ItemPetTrainingDialogController
            {
                TakeOver = held, UseItem = (u, a) => Sent.Add($"{u} {a}"), Find = Inv.GetValueOrDefault, Notice = Said.Add, ShowBox = Shown.Add, Text = k => k,
            };
            W.SetOwner(held.Scroll);
            return W;
        }
        internal override void Done(long uid) => W.OnTrainingComplete();
        internal override void Refuse() => throw new NotSupportedException();
        internal override string Request(long uid) => $"{Scroll} {uid}";
        internal override void Spoil(Item item) => item.Record.PetLevel = (int)Model.Tables.PetMaxLevel;
        internal override bool Asks => Hand != null;
        internal override bool Refuses => false;
        internal override bool TellsDone => false;
        /// <summary>The training done: the card is gone and the pet is higher.</summary>
        internal void Train(int level)
        {
            Inv.Remove(Scroll);
            Pet(1, Inv[1].ItemId, level);
            C.BagChanged();
            W.OnTrainingComplete();
            C.BagChanged();
        }
    }

    /// <summary>The trained pet stays shown, whatever happens to the bag; the button closes then, and a second press sends nothing.</summary>
    [GameData]
    [Test]
    public void ATrainedPetStaysShownUntilTheWindowIsClosed([ValueSource(nameof(Drawn))] BoardLook look, [Values(5, 0)] int level)
    {
        var r = new Training();
        r.Start(look);
        r.Pick(1);
        var gauge = r.Hand.State.Board.Gauge;
        r.Press();
        Assert.That((r.Hand.State.Board.Page, r.Hand.State.Board.Waiting), Is.EqualTo((ScrollPlan.TrainingPage, true)));
        r.Train(level == 0 ? (int)r.Model.Tables.PetMaxLevel : level);
        r.Hand.Run(1);
        var board = r.Hand.State.Board;
        Assert.That((board.Page, board.Item, board.Gauge, r.Hand.Lit), Is.EqualTo((ScrollPlan.TrainedPage, 1L, gauge, true)));
        r.C.Pick(2);
        r.C.TakeOut("ItemPetTrainingDialog.slot");
        r.C.Pick(1);
        Assert.That(r.In, Is.EqualTo(1));
        r.Inv.Remove(1);
        r.C.BagChanged();
        Assert.That((r.Leaving, r.In), Is.EqualTo((false, 1L)));
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That((r.Leaving, r.Sent, r.Shown.Count), Is.EqualTo((true, Once(r), 0)));
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheTrainingAndItsEnd([ValueSource(nameof(Drawn))] BoardLook from, [Values] BoardLook to)
    {
        var r = new Training();
        r.Start(from);
        r.Pick(1);
        r.Press();
        r.Inv.Remove(Scroll);
        r.C.BagChanged();
        r.Switch(to);
        Assert.That((r.In, r.C.InFlight, r.W.Box != null), Is.EqualTo((1L, true, true)), "under way, and its card gone");
        r.C.Press();
        r.Train(9);
        Assert.That((r.W.Done, r.Sent), Is.EqualTo((true, Once(r))));
        r.Switch(from);
        r.Hand.Run(1);
        Assert.That((r.W.Done, r.In, r.Hand.State.Board.Page), Is.EqualTo((true, 1L, ScrollPlan.TrainedPage)));
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That((r.Leaving, r.Sent), Is.EqualTo((true, Once(r))));
    }

    /// <summary>The server says only that a training is done: the end of one an earlier window asked for is not this one's.</summary>
    [GameData]
    [Test]
    public void TheEndOfAnotherTrainingChangesNothing([Values] BoardLook look)
    {
        var r = new Training();
        r.Start(look);
        r.C.Pick(1);
        r.W.OnTrainingComplete();
        Assert.That((r.W.Done, r.In), Is.EqualTo((false, 1L)));
        PressIt(r);
        if (r.Asks) r.Answer(0);
        Assert.That(r.Sent, Is.EqualTo(Once(r)));
    }

    /// <summary>The question names the card, and a pet that will be bound by it is asked about that alone.</summary>
    [GameData]
    [Test]
    public void OneQuestionBeforeTheCardIsUsed([ValueSource(nameof(Drawn))] BoardLook look, [Values] bool binds)
    {
        var r = new Training();
        r.Start(look);
        if (binds) r.Inv[1].Record.Transfer.Rule = 8;
        r.Pick(1);
        r.Hand.Press();
        var box = r.Shown.Single();
        Assert.That(box.ItemUid, Is.EqualTo(1));
        if (binds) Assert.That(box.Extra, Is.EqualTo(ItemPetTrainingDialogController.BindPetTag));
        else Assert.That(box.Msg, Does.Contain(new ItemTooltip(r.Model, 0).Name(r.Inv[Scroll])));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The own pets' window: a pet that is out, 34 pets, sweets and lock stones in the bag. The pages by their tabs: the pet, the
/// fusion, the evolution, the talents, the album.</summary>
public class PetBehaviour : PlacedBehaviour
{
    private protected PetStock stock;
    Dictionary<long, Item> all;
    protected PetSystemDialogController C => Field<PetSystemDialogController>(Controller);
    protected virtual string Controller => "petSystem";
    public override MovieDialog Dialog => Field<MovieDialog>("petSystemMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded", "PreviewDropped", "Store", "Debug", "Diag" };
    protected override Type Spots => typeof(PetSpot);
    protected override bool Turns(string part) => part is "pet" or "target" or "result";      // the figure breathes, an arrow beats

    protected override IEnumerable<Godot.Rect2> Holders()
    {
        bool any = false;
        foreach (var (name, _, box) in Shown())
            if (name is "target" or "result") { any = true; yield return box; }
        if (!any && C.Current is PetComposePage or PetEvolutionPage or PetRemakeOptionPage)
            yield return new((float)PetSystemWindow.AloneX, (float)PetSystemWindow.AloneY, (float)PetSystemWindow.SlotSize, (float)PetSystemWindow.SlotSize);
        // sparks fly around the end of what is filled of a bar
        if (C.Current is PetComposePage or PetEvolutionPage && Native is PetSystemWindow { View.Work: { Target: not null, Full: false } work }) yield return new(98 + 369 * (float)work.Part, 325, 12, 30);
    }

    public override async Task Prepare()
    {
        await base.Prepare();
        stock = new PetStock(Tables);
        all = new(stock.Bag);
    }

    public override void Fresh()
    {
        stock.Bag.Clear();
        foreach (var (uid, item) in all) stock.Bag[uid] = item;
        stock.Out = PetStock.First;
    }

    public override void Open()
    {
        var c = new PetSystemDialogController { Pet = () => stock.Bag.GetValueOrDefault(stock.Out) };
        stock.Give(c, static _ => { });
        Call("ShowPetSystem", c);
    }

    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("page", C.Current?.GetType().Name ?? "none");
        yield return ("chosen", C.Current switch
        {
            PetComposePage p => $"{p.UidPet} with {string.Join(' ', p.Selected)}",
            PetEvolutionPage p => $"{p.UidPet} with {string.Join(' ', p.Selected)}",
            PetRemakeOptionPage p => $"{p.UidPet}",
            _ => "",
        });
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "put away": stock.Out = 0; C.NotifyPage(2); break;
            case "called": stock.Out = PetStock.First; C.NotifyPage(1); break;
            case "called the carrier": stock.Out = PetStock.Carrier; C.NotifyPage(1); break;
            case "level": C.NotifyPage(9); break;
            case "fused": C.NotifyPage(PetComposePage.FusionCount); break;
            case "point": C.NotifyPage(PetEvolutionPage.PointUp); break;
            case "nothing waits": if (C.Current is PetRemakeOptionPage p) p.OnPacket(new ChangeAttributesPacket(6), null); break;
            case "talents": if (C.Current is PetRemakeOptionPage r) r.OnPacket(new ChangeAttributesPacket(1) { ApplyUid = r.UidPet, HasBody = true }, e => e); break;
            case "takes a pet":
                var gone = stock.Bag[PetStock.First + 3];
                stock.Bag.Remove(gone.Uid);
                C.OnItemRemoved(gone);
                break;
            default: base.Server(what); break;
        }
    }

    bool Locks => Field<UiModel>("hudModel").IsFeatureEnabled(PetRemakeOptionPage.LockFeature);

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over rename; over slot 0; over talenticon 0; over some talent 0; over close; out; click tab 1; click tab 0; reopen",
        "server called the carrier; over cell 0; over cell 1; wheel cell 0 1; wheel some cell 0 -1; right cell 0; double cell 1; drag cell 0 -> outside; out; server put away; server called; server level; key Escape",
        "click tab 1; over card 1; click card 1; click card 1; click card 2; click food 0; click food 0; click food 1; click put 0; right card 1; out",
        "click tab 1; wheel card 0 1; wheel some card 0 9; wheel some card 0 -9; click card 1; click food 0; server takes a pet; server put away; server called; click tab 0; click tab 1",
        "click tab 1; click submit; click card 1; click submit; press card 0; over card 1; release; press tab 0; out; release; server fused; key Escape",
        "click tab 2; over card 1; click card 1; click food 0; click food 1; click put 0; click food 0; server point; wheel food 0 1; click submit; out",
        "click tab 4; over group 1; click group 1; click group 0; over some kind 0; click some kind 0; click some kind 1; wheel some kind 0 1; wheel some kind 0 -1; wheel some group 0 1; wheel some group 0 -1; out; click tab 0",
        "click tab 3; server nothing waits; over card 1; click card 1; click card 2; click card 2; " + (Locks ? "click food 0; click lock 0; click lock 0; " : "") + "server takes a pet; out",
        "click tab 3; server nothing waits; click card 1; server talents; over choice 1; click choice 1; click choice 0; out",
        "pull title by 60,40; pull title by -900,0; click tab 1; press close; out; release; click close; reopen; click tab 2; key Escape",
    };

    public override string Wander(Random r)
    {
        string card = "any card " + r.Next(16), food = "any food " + r.Next(6);
        return r.Next(16) switch
        {
            0 or 1 => "click tab " + Pick(r, "0", "1", "2", "4"),
            2 or 3 or 4 => "click " + card,
            5 or 6 => "click " + food,
            7 => "click any put " + r.Next(3),
            8 => $"wheel {card} {Pick(r, "1", "2", "-1")}",
            9 => "over " + Pick(r, card, food, "any submit 0", "close", "any slot 0", "any cell 3"),
            10 => "click any group " + r.Next(6),
            11 => "click any kind " + r.Next(8),
            12 => "right " + card,
            13 => "server " + Pick(r, "takes a pet", "put away", "called", "level", "fused", "point"),
            14 => "press " + card,
            _ => Pick(r, "out", "release", "reopen", "click title"),
        };
    }
}

/// <summary>Another player's pet: looked at only.</summary>
public sealed class OtherPetBehaviour : PetBehaviour
{
    protected override string Controller => "otherPet";
    public override MovieDialog Dialog => Field<MovieDialog>("otherPetMovie");

    public override void Open()
    {
        var c = new OtherPetSystemDialogController();
        stock.Give(c, static _ => { });
        c.ShowPet(stock.Bag[PetStock.First], "Player");
        Call("ShowOtherPetWindow", c);
    }

    public override string[] Script => new[]
    {
        "over tab 0; over slot 0; over talenticon 0; over close; out; click tab 0; click slot 0; double slot 0; right slot 0; out; reopen; key Escape",
        "drag slot 0 -> outside; pull title by 60,40; pull title by -900,0; press close; out; release; click close; reopen; click title",
    };

    public override string Wander(Random r) => r.Next(5) switch
    {
        0 => "over " + Pick(r, "any slot 0", "any talent 0", "close", "tab 0"),
        1 => Pick(r, "click", "right", "double") + " any slot 0",
        2 => $"pull title by {r.Next(-80, 80)},{r.Next(-60, 60)}",
        3 => "out",
        _ => Pick(r, "reopen", "press any slot 0", "release"),
    };
}

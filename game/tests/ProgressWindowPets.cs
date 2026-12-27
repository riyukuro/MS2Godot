using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The own pets' window with a pet that is out and one bag full of pets, sweets and lock stones.</summary>
class PetCase : TableCase
{
    protected const long First = 7001, Carrier = 6001;
    public override string MovieField => "petSystemMovie";
    public override string ControllerField => "petSystem";
    public override Type Page => typeof(PhonePetWindow);
    protected GameTables Tables => Model.Tables;
    protected PetSystemDialogController C => (PetSystemDialogController)D.Controller;
    protected readonly Dictionary<long, Item> Bag = new();
    readonly PetInventory own = new();
    protected long Out;
    protected List<ItemData> Kinds;

    protected Item Add(long uid, ItemData d, int rarity, int level, long exp = 0, int amount = 1)
    {
        var item = Item.Create(Tables.Items, d.Id, amount);
        (item.Uid, item.Rarity) = (uid, rarity);
        item.Record = new EquipItem { Id = d.Id, Uid = uid, Rarity = rarity, Amount = amount, PetLevel = level, PetExp = exp, Options = new ItemOptions() };
        return Bag[uid] = item;
    }

    public override void Prepare()
    {
        var items = Tables.Items;
        Tables.PrefetchItemTooltip().Wait();   // in the game a field load has read them
        Kinds = [.. Tables.Pets.Ids.Select(Tables.Pets.Find).Where(p => p.Type == 1 && items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id && !string.IsNullOrEmpty(Tables.ItemName(d.Id)))
            .OrderByDescending(p => p.PassiveSkill != null).ThenByDescending(p => p.SlotNum).Take(20).Select(p => items.Get((int)p.GetItemId()))];
        long uid = First;
        for (int i = 0; i < 34; i++) Add(uid++, Kinds[i % 3 == 0 ? 0 : i % Kinds.Count], 1 + i % 4, i % 3 == 0 ? (int)Tables.PetMaxLevel : 1 + i, 40 * i);
        var carrier = Tables.Pets.Ids.Select(Tables.Pets.Find).Where(p => p.Type == 0 && p.SlotNum >= 16 && items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id && !string.IsNullOrEmpty(Tables.ItemName(d.Id)))
            .OrderByDescending(p => p.SlotNum).First();
        Add(Carrier, items.Get((int)carrier.GetItemId()), 4, 1);
        for (int i = 0; i < 34; i++)
            for (int k = 0; k < 2 + i % 3; k++) (Bag[First + i].Record.Options.Stat[0][3 + k], Bag[First + i].Record.Options.Stat[2][8 + 3 * k]) = (10 + i + k, 5 + k);
        Bag[First].Record.PetLevel = 12;
        Bag[First].Rarity = Bag[First].Record.Rarity = 3;
        Out = First;
        int sweets = 0;
        foreach (int id in items.Ids())
        {
            if (items.Get(id) is not { } d || string.IsNullOrEmpty(Tables.ItemName(id))) continue;
            if (d.IsPetExp && sweets++ < 3 || d.FunctionName == PetRemakeOptionPage.LockFunction && d.FunctionArgInt(0, 0) > 0) Add(uid++, d, Math.Max(1, d.Rank), 0, 0, 30);
        }
        own.ResetSlots((int)carrier.SlotNum);
        int n = 0;
        foreach (int id in items.Ids())
        {
            if (n == own.SlotCount - 3) break;
            if (items.Get(id) is { IsPetItem: false } d && !string.IsNullOrEmpty(Tables.ItemName(id)) && !string.IsNullOrEmpty(d.IconPath)) own.AddItem(new EquipItem { Id = id, Uid = 9000 + n++, Rarity = 1 + n % 5, Amount = n, InventorySlot = -1 });
        }
        Godot.GD.Print($"   pet {Bag[First].Data.Id}, another {carrier.Id}, its bag {own.SlotCount}, sweets and stones {Bag.Count - 34}");
    }

    protected virtual void Give(PetSystemDialogController c)
    {
        c.Gms2 = Tables.Locale == "NA";
        c.Info = () => Out == 0 ? null : new PetIdentity(Out == First ? "Momo" : "", Bag[Out].Record.PetExp, 0, (short)Bag[Out].Record.PetLevel, 1, 1);
        c.PetBag = () => own;
        c.TabItems = tab => Bag.Values.Where(i => i.Data.IsPetItem == (tab == PetSlotBag.PetTab));
        c.FindItem = uid => Bag.GetValueOrDefault(uid);
        c.TabSlotCount = _ => 48;
        c.SummonUid = () => Out;
        c.CollectCount = id => id % 3;
        c.Meso = () => 5_000_000_000;
        c.CountByTag = (_, _) => 500;
        c.Send = p => { D.Sent.Add(p); return true; };
        c.Unsummon = uid => D.Sent.Add("away " + uid);
        c.Summon = uid => D.Sent.Add("out " + uid);
        c.Notice = t => D.Sent.Add("notice " + t);
        c.NoticeText = t => D.Sent.Add("notice " + t);
    }

    public override void Open()
    {
        var c = new PetSystemDialogController { Pet = () => Bag.GetValueOrDefault(Out) };
        Give(c);
        D.Call("ShowPetSystem", c);
    }

    /// <summary>How many pages the window has tabs for.</summary>
    protected virtual int PageCount => 5;

    public override async Task Pictures()
    {
        await D.Look("info", aside: true);
        if (ProgressWindowCheck.Phone) return;       // the places pressed below are those of the desktop's window
        if (C.Native == null && !ProgressWindowCheck.Beside) { Tree(); Godot.GD.Print(new Ms2.Ui.Items.ItemTooltip(C.Model, 0).OptionDescription(Bag[Out]).Replace("\n", "|")); }
        Out = Carrier;
        C.NotifyPage(1);
        await D.Seconds(1);
        await D.Look("carrier", aside: true);
        if (ProgressWindowCheck.Beside)
        {
            // as many slots as show at once: nothing to scroll
            int all = own.SlotCount;
            own.ResetSlots(14);
            C.NotifyPage(1);
            await D.Seconds(1);
            await D.Look("carrier-small", aside: true);
            own.ResetSlots(all);
        }
        Out = 0;
        C.NotifyPage(2);
        await D.Seconds(1);
        // another player's page is never open without a pet: the movie keeps parts of the last one there
        if (!ProgressWindowCheck.Beside || PageCount > 1) await D.Look("none", aside: true);
        Out = First;
        C.NotifyPage(1);
        await D.Seconds(1);
        // the remaking last: it lets nothing be pressed until the server has answered
        foreach (int i in new[] { 1, 2, 4, 3 })
        {
            if (i >= PageCount) return;
            await D.On(72 + 121 * i, 80, true);
            await D.Seconds(1);
            await D.Look("page" + i, aside: true);
            if (i != 4) await Movie(i);
            else if (ProgressWindowCheck.Beside) await SmallGroups();
        }
    }

    /// <summary>The groups of the album whose pets fit, the largest of them and one that is just too large.</summary>
    async Task SmallGroups()
    {
        int[] sizes = [.. Tables.Pets.Collect.GroupPets.OrderBy(k => k.Key).Select(k => k.Value.Count).Take(16)];
        Godot.GD.Print($"   groups of the album: {string.Join(' ', sizes)}");
        int fits = -1, over = -1;
        for (int k = 0; k < sizes.Length; k++)
            if (sizes[k] <= 25) { if (fits < 0 || sizes[k] > sizes[fits]) fits = k; }
            else if (over < 0 || sizes[k] < sizes[over]) over = k;
        foreach (int k in new[] { fits, over })
        {
            if (k < 0) continue;
            await D.On(PetSystemWindow.GroupX + 50, PetSystemWindow.GroupY + PetSystemWindow.GroupHigh * (k + 1.5), true);
            await D.Seconds(1);
            await D.Look("page4-group" + (k + 1), aside: true);
        }
    }

    /// <summary>What a press does in the original's pages: a card, two of what is used up, one of them again.</summary>
    async Task Movie(int i)
    {
        string Chosen() => C.Current switch
        {
            PetComposePage p => $"{p.UidPet} with {string.Join(' ', p.Selected)}",
            PetEvolutionPage p => $"{p.UidPet} with {string.Join(' ', p.Selected)}",
            PetRemakeOptionPage p => $"{p.UidPet}, state {p.State}",
            _ => "another page",
        };
        double cards = 192, food = i == 3 ? 509.8 : 455;
        async Task Press(double x, double y, string what)
        {
            await D.On(x, y, true);
            await D.Frames(3);
            Godot.GD.Print($"   page {i}, {what}: {Chosen()}, sent {string.Join(", ", D.Sent)}");
            await D.Seconds(0.6);
        }
        if (C.Current is PetRemakeOptionPage r) r.OnPacket(new Ms2.Net.Packets.ChangeAttributesPacket(6), null);
        await Press(566 + 30 + 63, cards, "a card");
        await D.Look("page" + i + "-card", aside: true);
        await Press(566 + 30, food, "food");
        await Press(566 + 30, food, "food again");
        await D.Look("page" + i + "-food", aside: true);
        if (i != 3) await Press(18 + 72 + 30, i == 1 ? 390 : 417, "a chosen one");
        if (C.Current is PetRemakeOptionPage talents) { await Talents(talents, Press); return; }
        // the original sends at once and asks nothing: from here on the two have different steps
        if (ProgressWindowCheck.Beside) return;
        if (C.Native == null) { Tree(); return; }
        // the button shows what would go first; a no leaves everything, a yes sends once
        await Press(203 + 84, 592, "the button");
        await D.Look("page" + i + "-ask", aside: true);
        C.NotifyPage(i == 1 ? 0xc : PetEvolutionPage.PointUp);
        await D.Seconds(0.4);
        await D.Look("page" + i + "-said", aside: true);
        if (i != 2) return;
        C.NotifyPage(PetEvolutionPage.Evolved);
        await D.Seconds(0.3);
        await D.Look("page" + i + "-evolved", aside: true);
        await D.Seconds(3);
        C.NotifyPage(1);
    }

    /// <summary>Two locks, the change, and the choice between the old talents and the new ones.</summary>
    async Task Talents(PetRemakeOptionPage page, Func<double, double, string, Task> press)
    {
        double Lock(int i) => (D.Window is PetSystemWindow w ? w.LockTop(i) : PetSystemWindow.LockY[i]) + 11;
        // one version has no locks
        if (C.Model.IsFeatureEnabled(PetRemakeOptionPage.LockFeature))
        {
            await press(101, Lock(0), "the first lock");
            await press(101, Lock(1), "the second lock");
            if (!ProgressWindowCheck.Beside) await D.Look("page3-refused", aside: true);      // the box is the game's, not this window's
            await D.Press(Godot.Key.Escape);
            await D.Seconds(0.2);
            await D.Look("page3-locked", aside: true);
        }
        if (C.Native != null && !ProgressWindowCheck.Beside)
        {
            await press(287, 592, "the button");
            await D.Look("page3-ask", aside: true);
            await D.Press(Godot.Key.Escape);
            await D.Seconds(0.2);
        }
        page.OnPacket(new Ms2.Net.Packets.ChangeAttributesPacket(1) { ApplyUid = page.UidPet, HasBody = true }, r => r);
        await D.Seconds(0.3);
        await D.Look("page3-light", aside: true);
        await D.Seconds(1.5);
        await press(280, 480, "the new talents");
        await D.Look("page3-choice", aside: true);
        await press(287, 592, "the button");
        await D.Look("page3-chosen", aside: true);
        await press(287, 592, "once more");
    }

    /// <summary>The pages under a finger: a tap picks and tells, one press of a button that uses something up asks first.</summary>
    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhonePetWindow)page;
        if (w.View.Tabs.Count < 2) { await Turned(w); return; }
        await Turned(w);
        Out = Carrier;
        await D.Tap(w.Pages, "page 1");
        await D.Tap(w.Pages, "page 0");
        await D.Tap(w.List, "list 1");
        await D.Look("bag");
        await D.Tap(w.List, "item 2");
        await D.Look("bag-item");
        await D.Press(Godot.Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        for (int i = 1; i < w.View.Tabs.Count; i++)
        {
            if (w.View.Page == PetRemakeOptionPage.Frame) break;
            int tab = i == 3 ? w.View.Tabs.Count - 1 : i == w.View.Tabs.Count - 1 ? 3 : i;
            D.Sent.Clear();
            await D.Tap(w.Pages, "page " + tab);
            await D.Seconds(0.5);
            string name = "tab" + tab;
            await D.Look(name);
            if (w.View.Page == PetCollectPage.Frame)
            {
                int last = w.View.GroupPets.Count - 1, known = last;
                while (known > 0 && w.View.PetTip(known) == null) known--;
                if (known < last)
                {
                    await D.Tap(w.List, "pet " + w.View.GroupPets[last].Pet);
                    D.Check(w.View.AlbumPet == 0, "a pet without its item is not picked");
                }
                await D.Tap(w.List, "pet " + w.View.GroupPets[known].Pet);
                D.Check(w.View.AlbumPet == w.View.GroupPets[known].Pet, "the pet is picked");
                await D.Look(name + "-pet");
                await D.Tap(w.List, "groups");
                await D.Look(name + "-groups");
                await D.Press(Godot.Key.Escape);
                int group = w.View.Group;
                await D.Tap(w.List, "next");
                D.Check(w.View.Group == group + 1, "the next group is shown");
                D.Nothing("looking about");
                continue;
            }
            if (C.Current is PetRemakeOptionPage talents) { await Talents(w, talents); return; }
            await D.Tap(w.List, "card 1");
            D.Check(w.Second && w.View.Work.Target != null, "a picked pet leads to what it needs");
            for (int k = 0; k < 3; k++) await D.Tap(w.List, "food 0");
            await D.Look(name + "-food");
            await D.Tap(w.Pet, "put 0");
            D.Nothing("picking");
            await D.Tap(w.Pet, "submit", 2);
            D.Nothing("two taps on the button only ask");
            await D.Look(name + "-ask", measure: false);
            await D.Press(Godot.Key.Escape);
            await D.Seconds(0.3);
            D.Nothing("a no");
            D.Check(D.IsOpen, "the pets stay open after a no");
        }
    }

    async Task Turned(PhonePetWindow w)
    {
        if (w.View.Avatar == null) return;
        var part = w.Pet.Parts.Find(p => p.Name == "figure");
        D.Check(part != null, "the pet stands on the page");
        await D.Tap(w.Pet, "figure");
        await D.Look("turned");
    }

    async Task Talents(PhonePetWindow w, PetRemakeOptionPage page)
    {
        page.OnPacket(new Ms2.Net.Packets.ChangeAttributesPacket(6), null);
        await D.Tap(w.List, "card 1");
        if (w.View.Remake.HasFood)
        {
            await D.Tap(w.List, "list 1");
            await D.Tap(w.List, "food 0");
            await D.Look("talents-food");
            if (w.View.Remake.CanLock) await D.Tap(w.Pet, "lock 0");
        }
        D.Sent.Clear();
        await D.Look("talents-locked");
        await D.Tap(w.Pet, "submit", 2);
        D.Nothing("two taps on the button only ask");
        await D.Look("talents-ask", measure: false);
        await D.Press(Godot.Key.Escape);
        await D.Seconds(0.3);
        D.Nothing("a no");
        page.OnPacket(new Ms2.Net.Packets.ChangeAttributesPacket(1) { ApplyUid = page.UidPet, HasBody = true }, r => r);
        await D.Seconds(2);
        await D.Look("talents-choice");
        await D.Tap(w.List, "choice 1");
        D.Nothing("choosing");
        await D.Look("talents-new");
        await D.Tap(w.List, "submit", 2);
        D.Once<object>("two taps on the choice send once");
        await D.Look("talents-chosen");
    }

    /// <summary>What code has made of the movie: its parts with their classes and places.</summary>
    void Tree()
    {
        void Say(AsDisplayObject o, int depth)
        {
            if (o == null) return;
            string text = o is AsTextField f ? $" \"{f.text}\"" : "";
            Godot.GD.Print(FormattableString.Invariant($"   {new string(' ', 2 * depth)}{o.name} <{o.Class?.Name}> {o.x:0.#},{o.y:0.#} {o.width:0.#}x{o.height:0.#} s{o.scaleX:0.###},{o.scaleY:0.###}{(o.visible ? "" : " hidden")}{text}"));
            if (depth < 6 && o is AsContainer c) for (int i = 0; i < c.numChildren; i++) Say(c.getChildAt(i) as AsDisplayObject, depth + 1);
        }
        Say(D.Movie.Host.Entity as AsDisplayObject, 0);
    }
}

/// <summary>The window of another player's pet.</summary>
sealed class OtherPetCase : PetCase
{
    public override string MovieField => "otherPetMovie";
    public override string ControllerField => "otherPet";
    protected override int PageCount => 1;
    public override void Open()
    {
        var c = new OtherPetSystemDialogController();
        Give(c);
        c.ShowPet(Bag[First], "Player");
        D.Call("ShowOtherPetWindow", c);
    }
}

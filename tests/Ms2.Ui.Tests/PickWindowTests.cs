using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.ChatEmoticons;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The emoticons for the chat, the symbols for the name and the items for the world chat as the engine draws them and as a
/// phone's page, over their real controllers: what the player sees is what the movie gets, and one press does one thing.</summary>
[DataFixture, NonParallelizable]
public class PickWindowTests
{
    static readonly PhoneScreen[] Screens = [new(3120, 1440, 512, 145), new(2400, 1080, 393, 100), new(1280, 720, 267, 60)];

    // ---- emoticons

    sealed class Emoticons
    {
        public ProgressHand Hand;
        public ChatEmoticonDialogController C;
        public EmoticonView View;
        public ChatEmoticonState State;
        public readonly List<uint> Picked = new();
        public bool Phone;

        /// <summary>Every pack of the data; each second one ran out long ago.</summary>
        public Emoticons(bool phone, PhoneScreen? screen = null, double text = 1, bool left = false, int? chat = null)
        {
            Phone = phone;
            var model = ProgressData.Of.Model(50);
            var t = model.Tables.ChatEmoticonData;
            State = new ChatEmoticonState(t) { Now = () => 10_000 };
            var groups = t.Emoticons.Select(e => e.GroupId).Distinct().Order().Select((g, i) => new ChatEmoticonGroup(g, i % 2 == 0 ? long.MaxValue : 5000)).ToArray();
            State.Apply(new ChatStampMessage.List([.. t.Emoticons.Take(3).Select(e => e.Id)], groups));
            C = new(State) { CurrentMessenger = () => "win", Selected = (_, id) => Picked.Add(id), CommonText = id => $"c{id:x} {{0}}" };
            var view = new EmoticonView();
            void Take(EmoticonView v) => C.Native = View = v;
            Hand = new(C, model, phone, () => { Take(view); var h = new EmoticonWindowHost(C, view, () => Take(null)); return (h, h.Window); },
                kit => { Take(view); var page = new PhoneEmoticonWindow(kit, view, left, chat); return (page, new PhoneProgressHost(C, page, () => Take(null))); }, screen, text);
        }

        public void OpenTab(int index) { if (Phone) Hand.Tap("tab " + View.Tabs[index].Id); else Hand.Click(EmoticonSpot.Tab, index); }
        public void Press(int index) { if (Phone) Hand.Tap("emoticon " + View.Emoticons[index].Id); else Hand.Click(EmoticonSpot.Emoticon, index); }
    }

    [Test, GameData, Combinatorial]
    public void EachTabHoldsTheControllersEmoticonsAndAPressHandsOneOver([Values] bool phone)
    {
        var r = new Emoticons(phone);
        Assert.That(r.View.Tabs.Select(t => t.Id), Is.EqualTo(r.C.Tabs.Prepend(ChatEmoticonDialogController.FavoritesTab)));
        Assert.That(r.View.Tab, Is.EqualTo(ChatEmoticonDialogController.FavoritesTab));
        bool on = false, off = false;
        for (int t = 0; t < r.View.Tabs.Count; t++)
        {
            if (t > 0) r.OpenTab(t);
            Assert.That(r.View.TabIndex, Is.EqualTo(t));
            Assert.That(r.View.Emoticons.Select(e => e.Id), Is.EqualTo(r.C.TabEmoticons(r.View.Tab).Select(e => e.Id)));
            foreach (bool enabled in new[] { true, false })
            {
                int at = r.View.Emoticons.ToList().FindIndex(e => e.Enabled == enabled);
                if (at < 0) continue;
                r.Picked.Clear();
                r.Press(at);
                Assert.That(r.Picked, Is.EqualTo(enabled ? new[] { r.View.Emoticons[at].Id } : []), "one that has run out is not handed over");
                if (enabled) on = true; else off = true;
                if (!phone)
                {
                    var tile = r.Hand.Pc.PlaceOf(new((int)EmoticonSpot.Emoticon, at)).Value;
                    Assert.That(r.Hand.Pc.PressSound(tile.X + 5, tile.Y + 5), enabled ? Is.EqualTo(UiSound.ButtonClick) : Is.Null, "only one that can be sent is heard");
                }
                if (phone && !enabled) { Assert.That(r.Hand.Page.PopupName, Is.Not.Null, "it says since when"); Assert.That(r.C.EscapeKey(), Is.True); }
                r.Hand.Run(0.5);
            }
        }
        Assert.That((on, off), Is.EqualTo((true, true)));
        Assert.That(r.C.IsClosed, Is.False, "the window stays");
        r.Hand.Close();
    }

    [Test, GameData]
    public void AnEmptyPageSaysSo([Values] bool phone)
    {
        var r = new Emoticons(phone);
        foreach (var e in r.View.Emoticons.ToList()) r.State.Apply(new ChatStampMessage.Removed(e.Id));
        Assert.That(r.View.Emoticons, Is.Empty);
        if (phone) Assert.That(r.Hand.Says(), Does.Contain("s_chat_emoticon_empty_message")); else Assert.That(((EmoticonWindow)r.Hand.Pc).Empty, Is.True);
        r.Hand.Close();
    }

    [Test, GameData]
    public void ThePagesFitEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text, [Values] bool left)
    {
        var s = Screens[screen];
        var r = new Emoticons(true, s, text, left, s.Width / 2);
        r.Hand.PartsFit("the favourites");
        r.OpenTab(1);
        r.Hand.PartsFit("a tab");
        r.Hand.Close();
        foreach (bool some in new[] { true, false })
        {
            var y = new Symbols(true, s, text);
            y.Hand.PartsFit("the symbols");
            y.Hand.Close();
            var w = new WorldChat(true, some ? 40 : 1, 0, s, text);
            w.Hand.PartsFit("the items");
            w.Hand.Close();
        }
    }

    // ---- the name's symbols

    sealed class Symbols
    {
        public ProgressHand Hand;
        public NametagSymbolSettingController C;
        public NametagSymbolView View;
        public readonly List<IOutPacket> Sent = new();
        readonly bool phone;

        public Symbols(bool phone, PhoneScreen? screen = null, double text = 1, ushort worn = 0)
        {
            this.phone = phone;
            C = new() { Player = () => new NametagSymbols.Player(70, 0, 0, [], 0), Current = () => worn, Send = Sent.Add };
            var view = new NametagSymbolView();
            void Take(NametagSymbolView v) => C.Native = View = v;
            Hand = new(C, ProgressData.Of.Model(70), phone, () => { Take(view); var h = new NametagSymbolWindowHost(C, view, () => Take(null)); return (h, h.Window); },
                kit => { Take(view); var page = new PhoneNametagSymbolWindow(kit, view); return (page, new PhoneProgressHost(C, page, () => Take(null))); }, screen, text);
        }
        public void Press(int row)
        {
            if (phone) { Hand.Tap("symbol " + View.Symbols[row].Id); return; }
            var w = (NametagSymbolWindow)Hand.Pc;
            w.List.Show(row, NametagSymbolWindow.RowHigh); w.MarkAll();
            Hand.Click(SymbolSpot.Symbol, row);
        }
        public void Accept() { if (phone) Hand.Tap("accept"); else Hand.Click(SymbolSpot.Accept); Hand.Run(1); }
    }

    /// <summary>One that is not earned can be chosen too, as in the original, and the server decides.</summary>
    [Test, GameData]
    public void OnlyOkSendsTheChosenSymbolOnce([Values] bool phone)
    {
        ushort worn = new Symbols(phone).C.Rows[1];
        var r = new Symbols(phone, worn: worn);
        Assert.That(r.View.Symbols.Select(s => s.Id), Is.EqualTo(r.C.Rows));
        Assert.That(r.View.Symbols[r.View.Chosen].Id, Is.EqualTo(worn), "the one that is worn");
        int locked = r.View.Symbols.ToList().FindIndex(s => s.Locked), earned = r.View.Symbols.ToList().FindLastIndex(s => !s.Locked);
        r.Press(locked);
        Assert.That(r.View.Chosen, Is.EqualTo(locked));
        r.Press(earned);
        Assert.That((r.View.Chosen, r.Sent.Count), Is.EqualTo((earned, 0)), "a choice alone sends nothing");
        r.Accept();
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new InsigniaRequest(r.C.Rows[earned]) }));
        Assert.That(r.C.IsClosed, Is.True);
        var c = new Symbols(phone, worn: worn);
        c.Press(earned);
        if (phone) c.C.EscapeKey(); else c.Hand.Click(SymbolSpot.Cancel);
        Assert.That((c.Sent.Count, c.C.IsClosed), Is.EqualTo((0, true)));
    }

    // ---- the items for the world chat

    sealed class WorldChat
    {
        public ProgressHand Hand;
        public SelectSuperWorldChatController C = new();
        public SuperChatView View;
        public readonly List<SuperWorldChatRequest> Sent = new();
        readonly bool phone;

        public WorldChat(bool phone, int items, int selected, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            var model = ProgressData.Of.Model(50);
            var kinds = model.Tables.Items.Ids().Select(model.Tables.Items.Get).Where(d => d is { FunctionName: "SuperWorldChat" }).Take(items).ToList();
            Assume.That(kinds, Is.Not.Empty);
            var bag = Enumerable.Range(0, items).Select(i => Item.Create(kinds[i % kinds.Count], 1)).ToList();
            (C.CategoryItems, C.HaveCount, C.SelectedItemId, C.Send) = (() => bag, (_, _) => 3, () => selected < 0 ? 0 : bag[selected].ItemId, Sent.Add);
            var view = new SuperChatView();
            void Take(SuperChatView v) => C.Native = View = v;
            Hand = new(C, model, phone, () => { Take(view); var h = new SuperChatWindowHost(C, view, () => Take(null)); return (h, h.Window); },
                kit => { Take(view); var page = new PhoneSuperChatWindow(kit, view); return (page, new PhoneProgressHost(C, page, () => Take(null))); }, screen, text);
        }
        public void Press(int i) { if (phone) Hand.Tap("card " + i); else Hand.Click(SuperChatSpot.Item, i); Hand.Run(0.5); }
        public void Accept() { if (phone) Hand.Tap("accept"); else Hand.Click(SuperChatSpot.Accept); Hand.Run(1); }
    }

    [Test, GameData]
    public void OneItemAtATimeIsChosenAndSentOnce([Values] bool phone)
    {
        var r = new WorldChat(phone, 8, 1);
        Assert.That((r.View.Items.Count, r.View.Chosen), Is.EqualTo((8, 1)));
        r.Press(2);
        Assert.That(r.View.Chosen, Is.EqualTo(2));
        r.Press(2);
        Assert.That(r.View.Chosen, Is.EqualTo(-1), "the second press lets it go");
        r.Press(0);
        Assert.That(r.Sent, Is.Empty);
        int id = r.C.SlotItems[0];
        r.Accept();
        Assert.That(r.Sent, Is.EqualTo(new[] { SuperWorldChatRequest.Select(id) }));
        Assert.That(r.C.IsClosed, Is.True);
        var none = new WorldChat(phone, 8, 1);
        none.Press(1);
        none.Accept();
        Assert.That(none.Sent, Is.EqualTo(new[] { SuperWorldChatRequest.Clear() }));
    }

    // ---- all of them

    /// <summary>The other form takes the place of the open window: what was chosen and not yet confirmed stays chosen.</summary>
    [Test, GameData]
    public void AChoiceStaysWhenTheOtherFormTakesThePlace([Values] bool phone)
    {
        var s = new Symbols(phone);
        int row = s.View.Symbols.ToList().FindLastIndex(x => !x.Locked);
        s.Press(row);
        s.Hand.Switch(!phone, s.C.ShowAgain);
        Assert.That((row > 0, s.View.Chosen), Is.EqualTo((true, row)));
        s.Hand.Close();
        var w = new WorldChat(phone, 8, 1);
        w.Press(2);
        w.Hand.Switch(!phone, w.C.ShowAgain);
        Assert.That(w.View.Chosen, Is.EqualTo(2));
        w.Hand.Switch(phone, w.C.ShowAgain);
        w.Press(2);
        w.Hand.Switch(!phone, w.C.ShowAgain);
        Assert.That(w.View.Chosen, Is.EqualTo(-1), "none stays none");
        Assert.That((s.Sent.Count, w.Sent.Count), Is.EqualTo((0, 0)));
        w.Hand.Close();
    }

    [Test, GameData]
    public void EachStandsWhereItsMovieDoes()
    {
        var symbols = new Symbols(false);
        var items = new WorldChat(false, 40, 0);
        Assert.That((SelfActingWindowTests.Astray("symbols", symbols.Hand, symbols.C, symbols.View, ProgressData.Of.Model(70)),
            SelfActingWindowTests.Astray("items", items.Hand, items.C, items.View, ProgressData.Of.Model(50))), Is.EqualTo(((string)null, (string)null)));
    }

    [Test, GameData]
    public void AtRestTheyCostNothingAndAGamepadReachesAll([Values] bool phone)
    {
        foreach (var hand in new[] { new Emoticons(phone).Hand, new Symbols(phone).Hand, new WorldChat(phone, 30, 0).Hand })
        {
            if (!phone) hand.PadReachesAll();
            hand.RestsForNothing();
            hand.Close();
        }
    }
}

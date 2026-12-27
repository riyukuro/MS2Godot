using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.ChatEmoticons;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Key = Godot.Key;

namespace Ms2Godot.Tests;

/// <summary>The emotes: a player who has every one of the data's.</summary>
abstract class EmotesCase(bool couple) : TableCase
{
    static bool learnt;
    public override void Prepare()
    {
        if (learnt) return;
        learnt = true;
        var packs = D.Field<UiAssets>("assets").Packs;
        var ids = new List<int>();
        foreach (var lang in new[] { "kr", "en" })
        {
            string file = $"string/{lang}/kordynamicaction.xml";
            if (!packs.Exists("Xml", file)) continue;
            using var s = new MemoryStream(packs.Read("Xml", file));
            foreach (var e in XDocument.Load(s).Root!.Elements("key")) if (int.TryParse((string)e.Attribute("skillID"), out int id) && id > 0 && !ids.Contains(id)) ids.Add(id);
        }
        D.Field<EmotionList>("offlineEmotions").Apply(new EmoteMessage.List([.. ids.Select((id, i) => new EmoteEntry(id, 1, i % 5 != 0, 0, i, i % 7 == 0))]), 0);
        Godot.GD.Print($"   {ids.Count} emotes learnt");
    }
    public override Type Page => typeof(PhoneEmoteWindow);
    protected abstract EmoteView View { get; }

    public override async Task Pictures()
    {
        await D.Look("first");
        if (!D.WalksAlong) return;
        var at = EmoteWindow.PlacesOf(couple, Model.Tables.Locale == "NA");
        await D.On(at.ListX + 30, at.ListY + 30);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        if (!couple)
        {
            await D.On(at.ListX + 30, at.ListY + EmoteWindow.KeyY + 15);
            await D.Seconds(0.5);
            await D.Look("key-over", aside: false);
            await D.On(at.ListX + 30, at.ListY + EmoteWindow.KeyY + 15, true);
            await D.Look("key-waits");
        }
        if (at.SearchX == 0) return;
        await D.On(at.StarX + 14, at.StarY + 14, true);
        await D.Look("favorites");
        await D.On(at.StarX + 14, at.StarY + 14, true);
        await D.On(at.StarX + EmoteWindow.OrderX + 14, at.StarY + 14, true);
        await D.Look("newest");
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (EmoteWindow)window;
        await D.Over((int)EmoteSpot.Emote, 0);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        if (w.View.HasKeys)
        {
            await D.Over((int)EmoteSpot.Key, 0);
            await D.Seconds(0.5);
            await D.Look("key-over", aside: false);
            await D.Click(EmoteSpot.Key, 0);
            D.Check(w.View.Waiting == w.View.Emotes[0].Id, "a press on the field of the key waits for one");
            await D.Look("key-waits");
            await D.Press(Key.Escape);
            D.Check(w.View.Waiting == 0 && D.IsOpen, "Escape ends the wait alone");
        }
        if (w.View.HasTools)
        {
            await D.Click(EmoteSpot.FavoriteOnly);
            D.Check(w.View.Emotes.Count > 0 && w.View.Emotes.All(e => e.Favorite), "the favourites alone");
            await D.Look("favorites");
            await D.Click(EmoteSpot.FavoriteOnly);
            await D.Click(EmoteSpot.Order);
            await D.Look("newest");
            int all = w.View.Emotes.Count;
            string word = w.View.NameOf(w.View.Emotes[0].Id)[..2];
            await D.Click(EmoteSpot.Search);
            await D.Type(word);
            await D.Press(Key.Enter);
            D.Check(w.View.Emotes.Count > 0 && w.View.Emotes.Count < all, $"the search for {word} finds some: {w.View.Emotes.Count} of {all}");
            await D.Look("found");
            await D.Click(EmoteSpot.Cross);
            D.Check(w.View.Emotes.Count == all, "the cross brings all of them back");
        }
        w.Grid.Bar.MoveTo(w.Grid.Bar.Last); w.MarkAll();
        await D.Look("end");
        w.Grid.Bar.MoveTo(0); w.MarkAll();
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneEmoteWindow)page;
        await D.Tap(w.Grid, "details");
        await D.Tap(w.Grid, "emote " + w.View.Emotes[0].Id);
        D.Check(w.PopupName != null, "a tap tells about it while Details is on");
        await D.Look("about");
        if (w.View.HasKeys && w.QuickSlots > 0)
        {
            await D.Tap(w.Popup, "quick slot");
            await D.Look("quick");
        }
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Tap(w.Grid, "details");
        await D.Swipe(w.Grid, 2500);
        D.Check(w.Grid.List.Scroll.Offset > 0, "a finger moves the list");
        await D.Look("swiped");
        if (!w.View.HasTools) return;
        await D.Tap(w.Grid, "favorites");
        await D.Look("favorites");
        await D.Tap(w.Grid, "favorites");
        int all = w.View.Emotes.Count;
        await D.Tap(w.Bar, "search");
        await D.Type(w.View.NameOf(w.View.Emotes[0].Id)[..2]);
        await D.Look("typing");
        await D.Press(Key.Enter);
        await D.Seconds(0.3);
        D.Check(w.View.Emotes.Count > 0 && w.View.Emotes.Count < all, $"the search finds some: {w.View.Emotes.Count} of {all}");
        await D.Look("found");
        await D.Tap(w.Bar, "clear search");
        D.Check(w.View.Emotes.Count == all, "the cross brings all of them back");
    }
}

sealed class EmotesAloneCase() : EmotesCase(false)
{
    public override string MovieField => "dynamicActionMovie";
    public override string ControllerField => "dynamicAction";
    public override void Open() => D.Call("OpenDynamicAction");
    protected override EmoteView View => ((DynamicActionDialogController)D.Controller).Native;
    public override void Listen() => ((DynamicActionDialogController)D.Controller).Send = D.Sent.Add;
}

sealed class EmotesForTwoCase() : EmotesCase(true)
{
    public override string MovieField => "coupleActionMovie";
    public override string ControllerField => "coupleAction";
    public override void Open() => D.Call("OpenCoupleActionDialog", 1L);
    protected override EmoteView View => ((CoupleActionDialogController)D.Controller).Native;
    public override void Listen() => ((CoupleActionDialogController)D.Controller).Send = D.Sent.Add;
}

/// <summary>The emoticons for the chat: a player who has every pack, each fourth one run out, and a few favorites.</summary>
sealed class EmoticonCase : TableCase
{
    static bool given;
    public override string MovieField => "chatEmoticonMovie";
    public override string ControllerField => "chatEmoticon";
    public override Type Page => typeof(PhoneEmoticonWindow);
    ChatEmoticonDialogController C => (ChatEmoticonDialogController)D.Controller;
    readonly List<uint> picked = new();
    public override void Prepare()
    {
        if (given) return;
        given = true;
        var s = D.Field<ChatEmoticonState>("offlineChatEmoticons");
        foreach (var e in s.Table.Emoticons) if (s.FindGroup(e.GroupId) == null) s.AddGroup(e.GroupId, e.GroupId % 4 == 1 ? 1_600_000_000 : e.GroupId % 4 == 2 ? 4_000_000_000 : long.MaxValue);
        s.Now = () => 1_700_000_000;
        foreach (var e in s.Table.Emoticons.Where((_, i) => i % 17 == 0).Take(9)) s.Apply(new ChatStampMessage.MovedToEnd(e.Id));
        Godot.GD.Print($"   {s.Groups.Count} packs, {s.Table.Emoticons.Count()} emoticons");
    }
    public override void Open() => D.Call("OpenChatEmoticon");
    public override void Listen() { C.Send = D.Sent.Add; C.Selected = (_, id) => picked.Add(id); }

    public override async Task Pictures()
    {
        await D.Look("first");
        if (!D.WalksAlong) return;
        await D.On(45, 145);
        await D.Seconds(0.5);
        await D.Look("tab-over", aside: false);
        await D.On(45, 145, true);
        await D.Look("tab");
        await D.On(EmoticonWindow.GridX + 30, EmoticonWindow.GridY + 30);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        await D.On(45, 195, true);
        await D.Look("tab-3");
        await D.On(EmoticonWindow.GridX + 30, EmoticonWindow.GridY + 30);
        await D.Seconds(0.8);
        await D.Look("until", aside: false);
        C.OnCallback("onSelectTab", [-1]);
        Leave();
        await D.Look("empty");
        Come();
    }
    IReadOnlyList<uint> had = [];
    void Leave()
    {
        var s = D.Field<ChatEmoticonState>("offlineChatEmoticons");
        had = [.. s.Favorites];
        foreach (uint id in had) s.Apply(new ChatStampMessage.Removed(id));
    }
    void Come() { foreach (uint id in had) D.Field<ChatEmoticonState>("offlineChatEmoticons").Apply(new ChatStampMessage.MovedToEnd(id)); }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (EmoticonWindow)window;
        await D.Over((int)EmoticonSpot.Tab, 1);
        await D.Seconds(0.5);
        await D.Look("tab-over", aside: false);
        await D.Click(EmoticonSpot.Tab, 1);
        D.Check(w.View.TabIndex == 1 && w.View.Emoticons.Count > 0, "a press opens the tab");
        await D.Look("tab");
        await D.Over((int)EmoticonSpot.Emoticon, 0);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        for (int t = 2; t < w.View.Tabs.Count && !w.View.Emoticons.Any(e => e.Enabled); t++) await D.Click(EmoticonSpot.Tab, t);
        int on = w.View.Emoticons.Index().First(e => e.Item.Enabled).Index;
        picked.Clear();
        await D.Click(EmoticonSpot.Emoticon, on);
        D.Check(picked.Count == 1 && picked[0] == w.View.Emoticons[on].Id, "a press hands one emoticon to the chat");
        await D.Click(EmoticonSpot.Tab, 2);
        await D.Look("tab-3");
        await D.Click(EmoticonSpot.Tab, 0);
        Leave();
        await D.Look("empty");
        Come();
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneEmoticonWindow)page;
        var tab = w.View.Tabs[1].Id;
        await D.Tap(w.Tabs, "tab " + tab);
        D.Check(w.View.Tab == tab, "a tap opens the tab");
        await D.Look("tab");
        for (int t = 2; t < w.View.Tabs.Count && !w.View.Emoticons.Any(e => e.Enabled); t++) await D.Tap(w.Tabs, "tab " + w.View.Tabs[t].Id);
        picked.Clear();
        await D.Tap(w.Grid, "emoticon " + w.View.Emoticons.First(e => e.Enabled).Id);
        D.Check(picked.Count == 1 && D.IsOpen, "a tap hands one emoticon to the chat and the panel stays");
        var until = w.View.Emoticons.FirstOrDefault(e => !e.Enabled);
        if (until.Id != 0)
        {
            await D.Tap(w.Grid, "emoticon " + until.Id);
            D.Check(w.PopupName != null, "one that has run out says so");
            await D.Look("about");
            await D.Press(Key.Escape);
        }
        await D.Swipe(w.Grid, 2500);
        await D.Look("swiped");
        await D.Tap(w.Tabs, "tab -1");
        Leave();
        await D.Look("empty");
        Come();
        // the chat's two buttons: both panels lie in one place
        D.Call("ToggleDynamicAction");
        await D.Seconds(0.5);
        D.Check(D.Field<MovieDialog>("dynamicActionMovie") != null && !D.IsOpen, "the emotes take the place of the emoticons");
        D.Call("ToggleChatEmoticon");
        await D.Seconds(0.5);
        D.Check(D.Field<MovieDialog>("dynamicActionMovie") == null && D.IsOpen, "the emoticons take the place of the emotes");
    }
}

/// <summary>The symbols for the name: a player of level 70 who has earned the title of one.</summary>
sealed class SymbolCase : TableCase
{
    public override string MovieField => "nametagSymbolMovie";
    public override string ControllerField => "nametagSymbol";
    public override Type Page => typeof(PhoneNametagSymbolWindow);
    NametagSymbolSettingController C => (NametagSymbolSettingController)D.Controller;
    public override void Prepare() { }
    public override void Open() => D.Call("ToggleNametagSymbol");
    public override void Listen() => C.Send = D.Sent.Add;

    public override Task Pictures() => Walk(("row-over", 200, 150, false), ("chosen", 200, 150, true), ("locked", 200, 226, true));

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (NametagSymbolWindow)window;
        int on = 0, off = w.View.Symbols.Index().Where(s => s.Item.Locked).Select(s => s.Index).DefaultIfEmpty(1).First();
        await D.Over((int)SymbolSpot.Symbol, on);
        await D.Look("row-over", aside: false);
        await D.Click(SymbolSpot.Symbol, on);
        D.Check(w.View.Chosen == on, "a press chooses the symbol");
        await D.Look("chosen");
        await D.Click(SymbolSpot.Symbol, off);
        D.Check(w.View.Chosen == off, "one that is not earned can be chosen as in the original; the server decides");
        D.Nothing("a choice alone");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneNametagSymbolWindow)page;
        await D.Tap(w.List, "symbol " + w.View.Symbols[0].Id);
        D.Check(w.View.Chosen == 0, "a tap chooses the symbol");
        var off = w.View.Symbols.Skip(1).OrderByDescending(s => s.Locked).First();
        await D.Tap(w.List, "symbol " + off.Id);
        D.Check(w.View.Symbols[w.View.Chosen].Id == off.Id, "one that is not earned can be chosen as in the original; the server decides");
        await D.Look("locked");
        await D.Swipe(w.List, 2500);
        await D.Look("swiped");
        D.Nothing("a choice alone");
    }
}

/// <summary>The items for the world chat: a bag that holds every one of the data's.</summary>
sealed class SuperChatCase : TableCase
{
    public override string MovieField => "selectSuperChatMovie";
    public override string ControllerField => "selectSuperChat";
    SelectSuperWorldChatController C => (SelectSuperWorldChatController)D.Controller;
    public override void Prepare()
    {
        D.Call("OfflineInventory");
        var book = D.Field<ItemBook>("offlineBook");
        long uid = 9_000_000;
        foreach (int id in Model.Tables.Items.Ids().Where(i => Model.Tables.Items.Get(i)?.FunctionName is "SuperWorldChat" or "WeddingChat").Take(24))
        {
            var item = new EquipItem { Id = id, Uid = uid++, Rarity = 1, Amount = 3 };
            for (short free = 0; free < 200 && book.Get(item.Uid) == null; free++) { item.InventorySlot = free; book.Apply(new ItemMessage.Add(item)); }
        }
    }
    public override void Open() => D.Call("OpenSelectSuperWorldChat", new object[] { null });
    public override Type Page => typeof(PhoneSuperChatWindow);
    public override void Listen() => C.Send = D.Sent.Add;
    public override Task Pictures() => Walk(("item-over", 40, 78, false), ("chosen", 40, 78, true), ("second", 103, 78, true), ("again", 103, 78, true), ("empty", 40, 210, true));

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (SuperChatWindow)window;
        await D.Over((int)SuperChatSpot.Item, 0);
        await D.Seconds(0.8);
        await D.Look("item-over", aside: false);
        await D.Click(SuperChatSpot.Item, 0);
        D.Check(w.View.Chosen == 0, "a press chooses the item");
        await D.Look("chosen");
        if (w.View.Items.Count > 1) await D.Click(SuperChatSpot.Item, 1);
        await D.Look("second");
        D.Nothing("a choice alone");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneSuperChatWindow)page;
        await D.Tap(w.List, "card 0");
        D.Check(w.View.Chosen == 0, "a tap chooses the item");
        await D.Look("chosen");
        await D.Tap(w.List, "item 0");
        await D.Look("about");
        await D.Press(Key.Escape);
        D.Nothing("a choice alone");
    }
}

/// <summary>The settings of a tab of the chat: a new one that the chat window has just made.</summary>
sealed class ChatTabCase : TableCase
{
    public override string MovieField => "talkPanelSettingMovie";
    public override string ControllerField => "talkPanelSetting";
    public override Type Page => typeof(PhoneChatTabWindow);
    public override void Prepare() { }
    public override void Open() => D.Field<List<(MovieDialog Movie, MessengerController Side)>>("messengers")[0].Side.AddAdditiveTab();
    public override Task Pictures() => Walk(("name", 200, 75, true), ("sliders", 110, 188, true), ("damage", 100, 326, true), ("thumb", 438, 100, false));

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (ChatTabWindow)window;
        D.Check(!w.View.CanApply, "nothing to apply yet");
        await D.Click(ChatTabSpot.Name);
        await D.Look("name");
        await D.Click(ChatTabSpot.Alpha);
        D.Check(w.View.Alpha is > 40 and < 60, $"a press on the middle of the slider moves its thumb there: {w.View.Alpha}");
        await D.Look("sliders");
        await D.Click(ChatTabSpot.HideDamage);
        D.Check(!w.View.ShowsDamage && w.View.CanApply, "the choice for the damage");
        await D.Look("damage");
        w.List.Bar.MoveTo(w.List.Bar.Last); w.MarkAll();
        await D.Click(ChatTabSpot.Switch, (int)ChatSwitch.Community);
        await D.Look("end");
        w.List.Bar.MoveTo(0); w.MarkAll();
        await D.Click(ChatTabSpot.Apply);
        D.Check(D.IsOpen, "it stays open when it is applied");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneChatTabWindow)page;
        await D.Tap(w.Look, "name");
        await D.Look("typing");
        await D.Press(Key.Escape);
        await D.Tap(w.Messages, "switch " + (int)ChatSwitch.World);
        D.Check(!w.View.On(ChatSwitch.World) && w.View.CanApply, "a tap switches one kind of message");
        await D.Tap(w.Look, "hide");
        await D.Look("damage");
        await D.Swipe(w.Messages, 2500);
        await D.Look("swiped");
        await D.Tap(w.Messages, "apply");
        D.Check(D.IsOpen, "it stays open when it is applied");
    }
}

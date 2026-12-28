using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.ChatEmoticons;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The emotes of a player who has every one.</summary>
public class EmotesBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "dynamicActionMovie";
    protected override string ControllerField => "dynamicAction";
    protected override Type Spots => typeof(EmoteSpot);
    protected override void Fill() => Fresh();
    // the answers of the server change the list
    public override void Fresh()
    {
        base.Fresh();
        WindowStates.LearnEmotes(Field<UiAssets>("assets"), Field<EmotionList>("offlineEmotions"));
    }
    protected override void Show() => Call("OpenDynamicAction");

    public override string[] Script => new[]
    {
        "over emote 0; over emote 1; over star 0; over key 0; over emote 16; over close; over title; out",
        "click emote 0; click emote 3; double emote 1; right emote 2; shift-click emote 0; right key 0; out",
        "press emote 0; over emote 1; release; press emote 0; out; release; press close; out; release",
        "drag emote 0 -> outside; drag emote 1 -> emote 2; drag emote 2 -> title; drag star 1 -> outside; out",
        "wheel emote 1 1; wheel emote 1 3; wheel emote 1 -2; wheel emote 1 60; out; reopen",
        "click down arrow; click down arrow; click up arrow; click track; out; pull thumb by 0,120; pull thumb by 0,-300; wheel title 1; out",
        "over star 0; click star 0; out; click star 1; click favorite only; out; over favorite only; click favorite only; click order; over order; out; click order; out",
        "click search; type a; key Enter; out; over cross; click cross; out",
        "click search; type a; click magnifier; click emote 0; click search; key Backspace; key Enter; out; click search; key Escape; key Escape",
        "over key 0; click key 0; out; click key 1; click key 1; click key 2; click title; out; right key 0; out",
        "click key 0; key F10; out",
        "click key 0; out; key Escape",
        "pull title by 60,40; pull title by -900,0; pull title by 0,900; click emote 0; reopen",
        "click close; reopen; key Escape",
    };

    protected override string[] Habits => new[] { "click favorite only", "click order", "click search", "type a", "key Enter", "key Backspace", "click cross", "click down arrow", "click track", "pull thumb by 0,90", "wheel any 3 1" };
}

/// <summary>The emotes for two.</summary>
public sealed class CoupleBehaviour : EmotesBehaviour
{
    protected override string MovieField => "coupleActionMovie";
    protected override string ControllerField => "coupleAction";
    protected override void Show() => Call("OpenCoupleActionDialog", 1L);
}

/// <summary>The emoticons for the chat.</summary>
public sealed class EmoticonBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "chatEmoticonMovie";
    protected override string ControllerField => "chatEmoticon";
    protected override Type Spots => typeof(EmoticonSpot);
    ChatEmoticonState State_ => Field<ChatEmoticonState>("offlineChatEmoticons");
    List<uint> favorites;
    protected override void Fill()
    {
        Call("ChatEmoticonStateOf");
        WindowStates.GiveEmoticons(State_);
        favorites = State_.Favorites.ToList();
    }
    public override void Fresh()
    {
        foreach (uint id in State_.Favorites.ToList()) State_.Apply(new ChatStampMessage.Removed(id));
        foreach (uint id in favorites) State_.Apply(new ChatStampMessage.MovedToEnd(id));
    }
    protected override void Show() => Call("OpenChatEmoticon");
    public override IEnumerable<(string, string)> State() { yield return ("tab", ((ChatEmoticonDialogController)Controller).SelectedTab.ToString()); }
    public override void Server(string what)
    {
        switch (what)
        {
            case "new favorite": State_.Apply(new ChatStampMessage.MovedToEnd(State_.Table.Emoticons.First(e => !State_.Favorites.Contains(e.Id)).Id)); break;
            case "no favorites": foreach (uint id in State_.Favorites.ToList()) State_.Apply(new ChatStampMessage.Removed(id)); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over emoticon 0; over emoticon 5; over close; over title; out",
        "click emoticon 0; click emoticon 1; double emoticon 2; right emoticon 0; shift-click emoticon 0; press emoticon 0; over emoticon 1; release; press emoticon 0; out; release",
        "click tab 1; out; click tab 1; over emoticon 0; click emoticon 0; click tab 2; over emoticon 0; click emoticon 0; click tab 3; over emoticon 0; click emoticon 0; click tab 0; out",
        "press tab 1; out; release; press tab 1; over tab 2; release; out",
        "click tab 1; wheel emoticon 0 1; wheel emoticon 0 3; wheel emoticon 0 -2; wheel emoticon 0 30; click tab 2; out",
        "wheel tab 1 1; wheel tab 1 4; over tab 5; click tab 6; wheel tab 6 40; wheel tab 6 -60; out; reopen",
        "click tab 1; click down arrow; click up arrow; click track; pull thumb by 0,90; pull thumb by 0,-300; out",
        "server new favorite; out; server no favorites; out; click tab 1; server new favorite; click tab 0; out",
        "pull title by 60,40; pull title by -900,0; pull title by 0,900; click tab 1; reopen; click close; reopen; key Escape",
    };
    protected override string[] Habits => new[] { "server new favorite", "click tab 0", "click tab 1", "click down arrow", "click track", "wheel tab 2 2", "wheel emoticon 1 2" };
}

/// <summary>The symbols for the name.</summary>
public sealed class SymbolBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "nametagSymbolMovie";
    protected override string ControllerField => "nametagSymbol";
    protected override Type Spots => typeof(SymbolSpot);
    protected override void Show() => Call("ToggleNametagSymbol");
    // the whole row is a button in the native window; in the movie the circle at its left lights
    protected override Vector2 PointIn(string part, Rect2 box) => part == "symbol" ? At(box.Position.X + 17, box.GetCenter().Y) : base.PointIn(part, box);

    public override string[] Script => new[]
    {
        "over symbol 0; over symbol 1; over info 0; over info 1; over accept; over cancel; over close; over title; out",
        "click symbol 0; click symbol 0; click symbol 1; double symbol 2; right symbol 0; click info 1; out",
        "press symbol 1; over symbol 2; release; press accept; out; release; press cancel; over accept; release; out",
        "wheel symbol 1 1; wheel symbol 1 2; wheel symbol 1 -1; wheel symbol 1 30; click down arrow; click up arrow; click track; pull thumb by 0,120; pull thumb by 0,-400; out",
        "click symbol 1; click accept; reopen; click cancel; reopen; click accept; reopen; click symbol 2; click cancel; reopen",
        "click symbol 0; key Enter; pull title by 60,40; pull title by -900,0; click symbol 1; key Escape",
    };
    protected override string[] Habits => new[] { "click symbol 0", "click symbol 1", "wheel symbol 1 1", "click down arrow", "click track" };
}

/// <summary>The items for the world chat.</summary>
public sealed class SuperChatBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "selectSuperChatMovie";
    protected override string ControllerField => "selectSuperChat";
    protected override Type Spots => typeof(SuperChatSpot);
    protected override void Fill()
    {
        Call("OfflineInventory");
        WindowStates.GiveWorldChatItems(Model.Tables.Items, Field<ItemBook>("offlineBook"));
    }
    protected override void Show() => Call("OpenSelectSuperWorldChat", new object[] { null });

    public override string[] Script => new[]
    {
        "over item 0; over item 1; over item 6; over accept; over close; over title; out",
        "click item 0; out; click item 0; click item 1; double item 2; right item 0; shift-click item 1; out",
        "press item 0; over item 1; release; press item 1; out; release; press accept; out; release; drag item 0 -> item 1; out",
        "wheel item 1 1; wheel item 1 3; wheel item 1 -5; click down arrow; click up arrow; click track; pull thumb by 0,90; out",
        "click accept; reopen; click item 1; click accept; reopen; click item 0; click item 0; click accept; reopen; click item 0; click close; reopen",
        "pull title by 60,40; pull title by -900,0; click item 0; key Enter; key Escape",
    };
    protected override string[] Habits => new[] { "click item 0", "click item 1", "wheel item 0 1" };
}

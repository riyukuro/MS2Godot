using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The quests of an alliance; their server (<see cref="AllianceStock"/>) answers when it is told to.</summary>
public sealed class AllianceBehaviour : PlacedBehaviour
{
    AllianceStock stock;
    Ms2.Quest.QuestTable Quests { get { Call("QuestLogSource"); return Field<Ms2.Quest.QuestTable>("questTable"); } }
    AllianceQuestDialogController C => Field<AllianceQuestDialogController>("allianceQuest");
    public override MovieDialog Dialog => Field<MovieDialog>("allianceQuestMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "ToggleShop", "ShowBox", "PlayVoice" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "Language", "NpcIllust", "ScriptText", "ItemCountByTag", "Clock" };
    // a new question takes no Enter for a moment, by the clock of the PC
    public override bool Ready => MessageBoxQueue.Layer is not { InputGuarded: true };
    public override Vector2 Corner => -new Vector2((float)AllianceQuestWindow.OffX, (float)AllianceQuestWindow.OffY);
    protected override Type Spots => typeof(AllianceSpot);

    public override void Fresh() => stock = AllianceCase.Stock(Hud, Field<UiModel>("hudModel"), Quests, Field<UiAssets>("assets"));
    public override void Open() => Call("ShowAllianceQuest", stock.Dialog(Field<UiModel>("hudModel")));
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("sent", string.Join("; ", stock.Sent));
        yield return ("ends", stock.Ends.ToString());
        yield return ("quests", C == null ? "" : string.Join(' ', C.ListQuests().Select(q => q.Id)));
    }

    public override void Server(string what)
    {
        if (what.StartsWith("rewards ", StringComparison.Ordinal)) Tell(int.Parse(what[8..]), 2, false);
        else if (what.StartsWith("ends ", StringComparison.Ordinal)) Tell(int.Parse(what[5..]), 1, true);
        else base.Server(what);
    }
    void Tell(int row, int state, bool done)
    {
        var quests = C.ListQuests();
        if (row >= quests.Count) return;
        int id = quests[row].Id;
        stock.Put(id, state, done);
        C.OnQuestUpdated(id);
    }

    /// <summary>The light that goes over the star and along the two edges under it.</summary>
    public override IEnumerable<WindowPart> Parts => base.Parts.Prepend(new("head", -1, new Rect2(new Vector2(1100, 136) + Corner, new Vector2(440, 90)), Runs: true))
        .Prepend(new("edge", -1, new Rect2(new Vector2(890, 268) + Corner, new Vector2(840, 26)), Runs: true));

    bool Tickets => Field<UiModel>("hudModel").IsFeatureEnabled(AllianceQuestDialogController.TicketFeature);

    public override string[] Script => new[]
    {
        "over accept 0; over accept 1; " + (Tickets ? "over ticket 1; " : "") + "over item 0; over item 2; over shop 0; over takeall 0; over endall 0; over close; out",
        "wheel any accept 1 2; over any accept 2; out; wheel any accept 1 -2; reopen",
        (Tickets ? "press ticket 1; release; key Escape; " : "") + "click endall 0; key Escape; click takeall 0; key Escape; out",
        "click officer 0; click shop 0; out",
        "press close; out; release; press shop 0; out; release; press takeall 0; out; release; key Escape",
        "press accept 0; release; reopen; click close; reopen; server rewards 0",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "over " + Pick(r, "accept 0", "accept 1", "takeall 0", "endall 0", "shop 0", "close"),
        2 => "wheel any accept 0 " + Pick(r, "-1", "1"),
        3 => "click officer 0",
        4 => Pick(r, "press takeall 0", "release"),
        5 => "over any item " + r.Next(4),
        6 => "out",
        _ => "reopen",
    };
}

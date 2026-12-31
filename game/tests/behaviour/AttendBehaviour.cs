using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The attendance; its server (<see cref="AttendStock"/>) answers when it is told to.</summary>
public sealed class AttendBehaviour : PlacedBehaviour
{
    AttendStock stock;
    readonly List<string> pages = new();
    AttendGiftDialogController C => Field<AttendGiftDialogController>("attendGift");
    public override MovieDialog Dialog => Field<MovieDialog>("attendGiftMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "Send", "ShowBox", "ShowDetail", "PreviewItem" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "Language", "FindItemUid", "CheckboxChecked", "QuestionStands", "ActionKeyDown", "IsPreviewHudOn" };
    // a new question takes no Enter for a moment, by the clock of the PC
    public override bool Ready => MessageBoxQueue.Layer is not { InputGuarded: true };
    protected override Type Spots => typeof(AttendSpot);

    public override void Fresh() { stock = new AttendStock(Tables, true); pages.Clear(); }
    public override void Open() => Call("ShowAttendGift", stock.Window(pages.Add));
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("event", stock.State.Selected?.Id.ToString() ?? "");
        yield return ("sent", string.Join("; ", stock.Sent));
        yield return ("pages", string.Join(' ', pages));
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "midnight": stock.Midnight(); break;
            case "pays": stock.Pays(); break;
            case "spends": stock.Spends(); break;
            case "refuses": stock.Refuses(); break;
            case "takes": stock.TakenToday(0); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over event 0; over event 1; over event 2; over detail; over pay; over close; out; click event 1; over use; click event 2; click event 0",
        "over day 0; over day 8; over day 9; over day 27; out; click day 3; right day 3; click detail; reopen",
        "click pay; key Escape; click pay; key Enter; server pays; out; server midnight; server takes; over pay; out",
        "click event 1; click use; server spends; over use; out; server midnight; click event 0; click pay; key Enter; server refuses; out",
        "press event 1; out; release; press pay; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; click event 2; click close; reopen; double event 1",
    };

    public override string Wander(Random r) => r.Next(10) switch
    {
        0 or 1 or 2 => "click event " + r.Next(3),
        3 or 4 => "over day " + r.Next(14),
        5 => "over " + Pick(r, "event 0", "event 1", "close"),
        6 => Pick(r, "press event 2", "release"),
        7 => "out",
        8 => "server " + Pick(r, "midnight", "takes", "pays"),
        _ => Pick(r, "reopen", "click day 2", "right day 5"),
    };
}

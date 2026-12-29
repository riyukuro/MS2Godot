using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The clubs; their server (<see cref="ClubStock"/>) answers when it is told to.</summary>
public sealed class ClubBehaviour : PlacedBehaviour
{
    ClubStock stock;
    ClubDialogController heard;
    string own;
    readonly List<string> menus = new();
    ClubDialogController C => Field<ClubDialogController>("club");
    public override MovieDialog Dialog => Field<MovieDialog>("clubMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "ShowBox", "Notice" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "Language", "Common", "CommonKey", "JobName", "MapName", "MyName", "Now", "NameLimit", "BuffName", "BuffIcon", "ProfileImagePath", "InputText", "IsShutdown", "QuestionStands" };
    // a new question takes no Enter for a moment, by the clock of the PC
    public override bool Ready => MessageBoxQueue.Layer is not { InputGuarded: true };
    protected override Type Spots => typeof(ClubSpot);

    public override void Fresh()
    {
        var player = Field<UiModel>("hudModel").Player;
        own ??= player.Name;
        player.Name = ClubStock.Me;
        stock = new ClubStock(Tables);
        menus.Clear();
    }

    public override void Open()
    {
        Set("offlineClubs", stock.Book);
        Call("OpenClub");
        if (heard != C)
        {
            heard = C;
            C.MemberPopupRequested += (_, _, m) => menus.Add(m.Info.Name);
        }
        stock.Listen(C);
        C.RefreshData();
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        // the movie's side keeps the number of the last club that is gone
        yield return ("club", stock.Book.GetClub(C?.ClubId ?? 0)?.Name ?? "");
        yield return ("menu", (Field<object>("popupMenu") is PopupMenuController { IsClosed: false }).ToString());
        yield return ("sent", string.Join("; ", stock.Sent));
        yield return ("menus", string.Join(' ', menus));
        yield return ("members", string.Join(' ', stock.Book.EstablishedClubs.Select(c => c.Id + ":" + c.MemberCount)));
    }

    // the light of the title bar reaches a little below it
    public override IEnumerable<WindowPart> Parts => base.Parts.Append(new WindowPart("light", -1, new Godot.Rect2(0, 55, 780, 5), Runs: true));

    public override void Server(string what)
    {
        switch (what)
        {
            case "leaves": stock.Leaves(ClubStock.Lead, "Dusk"); break;
            case "joins": stock.Joins(ClubStock.Lead, "Kestrel"); break;
            case "out": stock.Out(ClubStock.Lead, "Amber"); break;
            case "leads": stock.Leads(ClubStock.Member, "Amber", ClubStock.Me); break;
            case "renames": stock.Renames(ClubStock.Lead, "Evening Tea"); break;
            case "refuses": stock.Book.Apply(new Ms2.Net.Packets.ClubPacket { Mode = 29 }); break;
            case "gone": stock.Gone(ClubStock.Alone); break;
            case "all gone": foreach (long id in new[] { ClubStock.Lead, ClubStock.Member, ClubStock.Alone }) stock.Gone(id); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over club 0; over club 1; over club 2; over member 0; over member 3; over deed 0; over deed 1; over deed 2; over deed 3; over close; out",
        "click club 1; over deed 0; over deed 1; over deed 2; out; click club 2; over deed 2; out; click club 0; reopen",
        "click deed 1; key Escape; click deed 1; key Enter; server refuses; out; click deed 3; key Escape; click deed 0; key Escape; click deed 2; key Escape; out",
        "right member 1; key Escape; reopen; right member 4; key Escape; reopen; server leaves; server joins; server out; server renames; over deed 2; out",
        "click member 2; double member 1; click club 2; server gone; click club 1; server leads; over deed 0; out; server all gone; out; reopen",
        "press club 1; out; release; press deed 1; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; click club 2; click close; reopen; double club 1",
    };

    public override string Wander(Random r) => r.Next(10) switch
    {
        0 or 1 or 2 => "click club " + r.Next(3),
        3 => "over any member " + r.Next(6),
        4 or 5 => "over " + Pick(r, "club 0", "club 1", "deed 0", "deed 1", "close"),
        6 => Pick(r, "press club 2", "release"),
        7 => "out",
        8 => "server " + Pick(r, "leaves", "joins", "out", "renames"),
        _ => Pick(r, "reopen", "click any member 2"),
    };
}

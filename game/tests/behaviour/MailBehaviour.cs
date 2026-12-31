using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The mailbox over one letter of every kind and enough plain ones for two more pages.</summary>
public sealed class MailBehaviour : BehaviourWindow
{
    MailListController Mail => Field<MailListController>("mail");
    MailWindow Win => Mail?.Native as MailWindow;
    MailBook book;
    static readonly long now = MailFixture.Now;       // one clock for both forms: the letters tell the second they were sent

    public override MovieDialog Dialog => Field<MovieDialog>("mailMovie");
    public override IEnumerable<object> Askers => new object[] { Mail, book };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    public override ICollection<string> Done => new[] { "ErrorCode" };     // a refused request frees the native window's buttons
    /// <summary>The buttons of the open letter stand where its kind has them.</summary>
    public override bool PlacesMove => true;

    public override Task Prepare() => Driver.Seconds(2);

    public override void Fresh()
    {
        book = new MailBook((MailTexts)Call("MailTexts"));
        foreach (var letter in MailFixture.Letters(16, now)) book.AddIfNew(letter);
        Set("offlineMails", book);
    }

    public override void Open()
    {
        Call("OpenMail");
        Mail.HasMerat = _ => true;
        book.Apply(new MailMessage.EndList(), true, now);
    }

    public override void CloseAtOnce() { if (Dialog != null) Mail.CloseAtOnce(); }

    static Rect2 Box((double X, double Y, double W, double H) b) => new((float)b.X, (float)b.Y, (float)b.W, (float)b.H);
    /// <summary>A button of the letter with its edge.</summary>
    static (double, double, double, double) Whole((double X, double Y, double W, double H) b) => (b.X - 2, b.Y - 2, b.W + 4, b.H + 4);
    static Vector2 Mid((double X, double Y, double W, double H) b) => new((float)(b.X + b.W / 2), (float)(b.Y + b.H / 2));
    static Vector2 At(double x, double y) => new((float)x, (float)y);

    static readonly Dictionary<string, MailSpot> Buttons = new()
    {
        ["close"] = MailSpot.Close, ["write"] = MailSpot.Write, ["read marked"] = MailSpot.ReadMarked, ["take marked"] = MailSpot.TakeMarked,
        ["delete marked"] = MailSpot.DeleteMarked, ["page back"] = MailSpot.PageBack, ["page on"] = MailSpot.PageOn, ["mark all"] = MailSpot.MarkAll,
        ["take all"] = MailSpot.TakeAll,
    };

    public override Rect2 Area => new(0, 0, (float)MailWindow.Width, (float)MailWindow.Height);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            foreach (var (name, spot) in Buttons) yield return new(name, -1, Box(MailWindow.Box(spot)));
            for (int i = 0; i < MailWindowState.Tabs; i++) yield return new("tab", i, Box((MailWindow.TabX + i * MailWindow.TabStep, MailWindow.TabY, MailWindow.TabWidth, MailWindow.TabHeight)));
            yield return new("page number", -1, new(233, 583, 26, 36));
            var canvas = Canvas<MailCanvas>();
            for (int i = 0; i < MailWindowState.PageRows; i++) yield return new(canvas?.SenderIsLong(i) == true ? "long row" : "row", i, Box((MailWindow.ListX, MailWindow.ListY + i * MailWindow.RowHeight, MailWindow.RowWidth, MailWindow.RowHeight)));
            if (Win is { Letter: { } l } w)
            {
                yield return new(w.OfferLabel != null ? "offer note" : l.Ad ? "offer price" : w is { Tab: MailWindowState.PlayerTab, Act: MailAct.Take } ? "player's gift" : "act", -1, Box(Whole(w.ActBox)));
                yield return new(l.Ad ? "offer delete" : "remove", -1, Box(Whole(w.RemoveBox)));
                var bar = w.TextBar;
                yield return new("letter bar", -1, Box((MailWindow.PageX + bar.X, MailWindow.PageY + bar.Y, MailWindow.TextBarWidth, bar.Height)));
            }
            yield return new("letter head", -1, Box((MailWindow.PageX, MailWindow.PageY + 8, MailWindow.PageWidth, 86)));
            yield return new("letter", -1, Box((MailWindow.PageX, MailWindow.PageY, MailWindow.PageWidth, 510)));
            yield return new("title", -1, new(0, 0, (float)MailWindow.Width, (float)MailWindow.BarHeight + 10), Runs: true);   // a light runs along it
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        if (Buttons.TryGetValue(kind, out var spot)) return Mid(MailWindow.Box(spot));
        double top = MailWindow.ListY + i * MailWindow.RowHeight;
        var bar = Win?.TextBar ?? default;
        double barX = MailWindow.PageX + bar.X + MailWindow.TextBarWidth / 2, barY = MailWindow.PageY + bar.Y;
        switch (kind)
        {
            case "bar": return At(400, 20);
            case "tab": return At(MailWindow.TabX + i * MailWindow.TabStep + MailWindow.TabWidth / 2, MailWindow.TabY + 16);
            case "row": return At(MailWindow.ListX + 270, top + 16);
            case "mark": return At(MailWindow.ListX + MailWindow.MarkX + 11, top + 16);
            case "sender": return At(MailWindow.ListX + MailWindow.SenderX + 40, top + 16);
            case "left": return At(MailWindow.ListX + MailWindow.LeftX + 36, top + 16);
            case "act": return Mid(Win?.ActBox ?? (MailWindow.PageX + 140, MailWindow.PageY + 467, 84, 29));
            case "remove": return Mid(Win?.RemoveBox ?? (MailWindow.PageX + 226, MailWindow.PageY + 467, 84, 29));
            case "slot": { var (x, y) = Win?.SlotPlace(i) ?? (MailWindow.PageX + MailWindow.SlotX + i * MailWindow.SlotStep, MailWindow.PageY + 379); return At(x + 30, y + 30); }
            case "paper": return At(MailWindow.PageX + 200, MailWindow.PageY + (Win?.TextPlace.Y ?? 103) + (i < 0 ? 120 : i));
            case "link": return At(MailWindow.PageX + MailWindow.TextX + 60, MailWindow.PageY + (Win?.TextPlace.Y ?? 103) + 10);
            case "text up": return At(barX, barY + 10);
            case "text down": return At(barX, barY + bar.Height - 10);
            case "text thumb": return At(barX, (Win?.Text.ThumbY ?? barY + 24) + 10);
            case "text track": return At(barX, barY + bar.Height * (i < 0 ? 85 : i) / 100);
            default: throw new ArgumentException("no part " + kind);
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (Mail is not { } c || Dialog == null) yield break;
        yield return ("page", c.Page.ToString());
    }

    static readonly MethodInfo OpenMailId = typeof(MailListController).GetMethod("OpenMailId", BindingFlags.Instance | BindingFlags.NonPublic);
    long OpenLetter => Mail is { } c && Dialog != null ? (long)OpenMailId.Invoke(c, null) : 0;

    public override void Server(string what)
    {
        string[] a = what.Split(' ');
        // "open": the letter that is open, as the server only answers what was asked for
        long id = a.Length < 2 ? 0 : a[1] == "open" ? OpenLetter : long.Parse(a[1]);
        if (a.Length > 1 && a[1] == "open" && id == 0) return;
        MailMessage answer = a[0] switch
        {
            "read" => new MailMessage.MarkedRead(id, now),
            "taken" => new MailMessage.CollectedAll(id, now),
            "slot" => new MailMessage.Collected(id, true, int.Parse(a[2]), now),
            "gone" => new MailMessage.Deleted(id),
            "bought" => new MailMessage.AdBought(id, now),
            "error" => new MailMessage.Error(0, (byte)id),
            _ => null,
        };
        if (answer == null) base.Server(what);
        else book.Apply(answer, true, now);
    }

    public override string[] Script => new[]
    {
        "over tab 1; over row 0; over row 5; over sender 0; over left 0; over mark 0; over mark all; over page on; over page back; over read marked; over take marked; over delete marked; over write; over close; out",
        "click row 0; over slot 0; over slot 1; over act; over remove; over paper; click slot 1; click row 1; click row 3; click row 4; over act; out",
        "click row 3; click act; server taken open; click row 6; click act; server error 16; click row 4; click remove; server gone open; out",
        "click row 5; wheel paper -1; wheel paper -4; wheel paper 2; pull text thumb by 0,60; click text track 95; click text track 5; press text down; release; click text up; click row 4; click row 5; out",
        "click page on; over row 0; click row 0; click page on; click page on; click page back; click page back; click page back; wheel row 3 -1; wheel row 3 1; out",
        "click tab 1; click row 0; over act; click act; click row 1; click act; shift-click row 3; wheel paper -2; click tab 0; click tab 1; out",
        "click mark 0; click mark 1; click mark 1; over mark 1; click read marked; click mark 2; click take marked; click delete marked; out",
        "click mark all; click mark 0; click mark all; click mark all; click page on; click mark all; click page back; click delete marked; out",
        "click tab 1; click sender 0; right sender 0; right row 0; right row 1; click left 0; double row 2; shift-click row 0; right sender 1; out",
        "click row 12; click link; over link; click row 7; click row 11; click act",
        "click page on; click row 3; click row 4; click row 5; click row 6; out",
        "click row 0; click act; server bought 20; out",
        // where an offer has no check box the movie forgets a press that left its row and came back: not asked here
        "press write; over row 2; over write; release; press row 3; over row 4; release; press mark 3; over row 5; over mark 3; release; press tab 1; over tab 0; release; out",
        "click write; click row 2; key Escape; reopen; click close; reopen; pull bar by 60,40; pull bar by -1200,0; reopen",
        "click row 5; server read 3; server gone 3; server gone 7; click tab 1; server gone 101; out",
    };

    public override string Wander(Random r)
    {
        string i = r.Next(14).ToString();
        return r.Next(16) switch
        {
            0 or 1 or 2 or 3 => "click row " + i,
            4 => "click tab " + r.Next(2),
            5 or 6 => "click mark " + i,
            7 => "click " + Pick(r, "mark all", "read marked", "take marked", "delete marked"),
            8 => "click " + Pick(r, "page on", "page back"),
            9 => "click " + Pick(r, "act", "remove", "slot 0", "write"),
            10 => "wheel " + Pick(r, "paper", "row 3") + " " + Pick(r, "-1", "-4", "2"),
            11 => "over " + Pick(r, "row " + i, "sender " + i, "act", "remove", "slot 0", "mark all", "tab 1"),
            12 => "right " + Pick(r, "sender ", "row ") + i,
            13 => Pick(r, "press act", "press mark 1", "release", "out"),
            14 => "server " + Pick(r, "read open", "taken open", "gone open", "gone 102", "error 16"),
            _ => Pick(r, "reopen", "out"),
        };
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Extended;
using Ms2.Ui.Extended;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// The wanted board (--data with an extended server's files). Its native window has its posters' parts at the same heights, the movie's
/// posters are as high as their words: the movie is played with the button, the item and the arrows where it has them itself, so that both are
/// asked the same. The server's answers are packets ("server opens", "server takes 0", "server claims 2", "server empties", "server closes").
/// </summary>
public sealed class WantedBoardBehaviour : PlacedBehaviour
{
    // the movie's window at an interface of 100 %: its first poster's middle, the way to the next, its arrows, and an item under its ribbon
    const float FirstMiddle = 118, MovieStep = 184, ArrowY = 665, BackMiddle = 20, OnMiddle = 696, UnderRibbon = 45;

    WantedBoardBook Book => Field<WantedBoardBook>("wantedBook");
    WantedBoardDialogController C => Field<WantedBoardDialogController>("wantedBoard");
    WantedNotice[] notices;

    protected override Type Spots => typeof(WantedSpot);
    public override MovieDialog Dialog => Field<MovieDialog>("wantedBoardMovie");
    public override IEnumerable<object> Askers => new object[] { Book, C };
    public override ICollection<string> Ignored => new[] { "Unloaded", "Changed" };
    public override bool Ready => Dialog != null;

    /// <summary>The first open reads the items' data on a worker; each open of the check has its window at once.</summary>
    public override async Task Prepare()
    {
        await base.Prepare();
        if (!ExtendedData.Has(Field<UiAssets>("assets").Packs, ExtendedFeature.WantedBoard))
            throw new InvalidOperationException("the wanted board needs the data of an extended server (MS2_DATA or --data): this data has no wanted posters");
        FrameClock.Give(Book);
        Fresh();
        Open();
        for (int i = 0; i < 600 && Dialog == null; i++) await Driver.Frames(1);
        CloseAtOnce();
    }

    public override void Fresh()
    {
        CloseAtOnce();
        Book.Clear();
        notices = WantedBoardFixture.Notices(WantedBoardTable.Of(Field<UiAssets>("assets").Packs, "en"));
    }

    public override void Open() => Server("opens");
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override void Server(string what)
    {
        var words = what.Split(' ');
        byte kind = WantedBoardMessage.Update;
        switch (words[0])
        {
            case "opens": kind = WantedBoardMessage.Open; break;
            case "takes": notices[int.Parse(words[1])] = notices[int.Parse(words[1])] with { State = WantedState.InProgress }; break;
            case "claims": notices[int.Parse(words[1])] = notices[int.Parse(words[1])] with { State = WantedState.Claimed }; break;
            case "readies": var n = notices[int.Parse(words[1])]; notices[int.Parse(words[1])] = n with { State = WantedState.Ready, Progress = n.Goal }; break;
            case "empties": notices = []; break;
            case "closes": Book.Apply(new() { Kind = WantedBoardMessage.Close }); return;
            default: base.Server(what); return;
        }
        if (WantedBoardMessage.TryRead(WantedBoardFixture.Write(kind, 18727, notices), out var m)) Book.Apply(m);
    }

    // ---- the movie's own places

    public override Vector2 InMovie(string text, Vector2 at)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(static w => w is not ("any" or "some")).ToArray();
        if (words is ["back", ..]) return new(BackMiddle, ArrowY);
        if (words is ["on", ..]) return new(OnMiddle, ArrowY);
        if (words is not ["act" or "item", ..] || at.Y < 60) return at;      // the title bar stands for a part that is not there
        double column = Math.Round((at.X - WantedBoardWindow.ListX - WantedBoardWindow.Step / 2) / WantedBoardWindow.Step);
        float middle = FirstMiddle + MovieStep * (float)column, aside = at.X - (float)(WantedBoardWindow.ListX + WantedBoardWindow.Step * (column + 0.5));
        string[] of = words[0] == "act" ? ["$s_wanted_board_take", "$s_wanted_board_claim", "$s_wanted_board_in_progress"] : ["$s_wanted_board_reward"];
        var here = Words().Where(w => Math.Abs(w.At.X - middle) < 12 && of.Any(k => Said(k) == w.Text)).ToList();
        if (here.Count == 0) throw new ArgumentException($"the movie has no {text} at {middle}: {string.Join(", ", Words().Select(static w => $"{w.Text} {w.At}"))}");
        return words[0] == "act" ? new(middle, here[0].At.Y) : new(middle + aside, here[0].At.Y + UnderRibbon);
    }

    string Said(string key) => Dialog.Host.Player.Translate?.Invoke(key) ?? key;

    /// <summary>The words the movie shows and their middles in the window.</summary>
    IEnumerable<(string Text, Vector2 At)> Words()
    {
        if (Dialog?.Host.Entity is not AsDisplayObject window) yield break;
        var open = new Stack<AsDisplayObject>([window]);
        while (open.TryPop(out var o))
        {
            if (!o.IsVisible) continue;
            if (o is AsTextField { Text.Length: > 0 } t)
            {
                var b = t.GetBounds(window);
                yield return (t.Text.Trim(), new((float)(b.X + b.W / 2), (float)(b.Y + b.H / 2)));
            }
            if (o is AsContainer c) foreach (var child in c.Children) open.Push(child);
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("held", $"{Book.Held} of {Book.Notices.Count}");
        yield return ("book", Book.IsOpen ? "open" : "closed");
        if (Dialog == null) yield break;
        var native = Native as WantedBoardWindow;
        yield return ("range", (native != null ? native.RangeText : Words().Select(static w => w.Text).FirstOrDefault(static t => Regex.IsMatch(t, @"^\d+-\d+ "))) is { Length: > 0 } r ? r : "none");
    }

    public override string[] Script => new[]
    {
        "over act 0; over item 0; out; click act 0; click act 0; server takes 0; click act 0; over act 2; click act 2; click act 2; server claims 2; out",
        "click act 0; click act 3; click act 2; server takes 0; server claims 2; click act 3; out",
        "server takes 0; click act 3; click act 2; server claims 2; click act 3; server takes 3; out",
        "press act 0; out; release; press act 0; server readies 0; release; click act 0; server claims 0; out",
        "click on; out; click on; click act 5; server takes 5; click back; click back; out; wheel act 0 -1; out; wheel act 0 1; click on; server empties; server opens; out",
        "press close; out; release; pull title by 60,40; pull title by -900,0; click close; reopen; key Escape; reopen; server closes; reopen; click title",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "click any act " + r.Next(8),
        2 => "over any " + Pick(r, "act", "item") + " " + r.Next(8),
        3 => "server " + Pick(r, "takes", "readies", "claims") + " " + r.Next(8),
        4 => "click any " + Pick(r, "on", "back") + " 0",
        5 => "out",
        6 => Pick(r, "press", "double") + " any act " + r.Next(4),
        _ => Pick(r, "reopen", "release", "server opens"),
    };
}

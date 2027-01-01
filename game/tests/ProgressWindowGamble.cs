using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>What a talk's gamble gives, and a talk that hears that the box has opened.</summary>
sealed class GambleStock(Ms2.Ui.GameTables tables, Action<object> sent)
{
    /// <summary>Where the talk's lower part begins.</summary>
    public const int Line = 760;
    const int Mesos = 90000001;
    public GambleDialogController Window;
    public readonly List<Item> Items = [];
    readonly int[] ids = [.. Enumerable.Range(20000001, 4000).Where(i => tables.Items.Get(i) != null && !string.IsNullOrEmpty(tables.ItemName(i))).Take(3)];
    /// <summary>The longest names of the data's food and hats, which have to find room in a row.</summary>
    readonly int[] wordy = [.. Enumerable.Range(20000001, 4000).Concat(Enumerable.Range(11300002, 4000)).Where(i => tables.Items.Get(i) != null)
        .OrderByDescending(i => tables.ItemName(i)?.Length ?? 0).Take(3)];
    long uid = 8800;

    public bool Has => ids.Length == 3 && tables.Items.Get(Mesos) != null;

    /// <summary>The client's packet order: the talk's rewards, then the answer that opens the box.</summary>
    public void Give(int many, bool money = false, bool words = false)
    {
        Items.Clear();
        for (int i = 0; i < many; i++)
        {
            bool coin = money && i == many - 1;
            var item = Item.Create(tables.Items, coin ? Mesos : (words ? wordy : ids)[i], 1 + i);
            item.Uid = ++uid;
            item.Count = words ? coin ? uint.MaxValue : 9999u : coin ? 125000u : 1 + 4 * (uint)i;
            Items.Add(item);
        }
        Window.OnGamble(Ms2.Net.Packets.GambleMessage.Open);
    }

    public GambleDialogController Make() => Window = new GambleDialogController
    {
        LowerCutGlobalY = static () => Line, RewardItems = () => Items.ToArray(), ClearReward = Items.Clear, SendTalkNext = () => sent(new GambleNext()),
    };
}
sealed record GambleNext;

/// <summary>The box of a talk's gamble: closed, with one, two and three things out of it.</summary>
sealed class GambleCase : TableCase
{
    public override string MovieField => "gambleMovie";
    public override string ControllerField => "gamble";
    public override Type Page => typeof(PhoneGambleWindow);
    GambleDialogController C => (GambleDialogController)D.Controller;
    GambleStock stock;

    /// <summary>The lights round the box never stop.</summary>
    public override Rect2? Light => new Rect2((float)GambleWindow.BoxX + 60, (float)(GambleWindow.OriginY + GambleWindow.BoxY), 634, 370);
    public override bool EscapeCloses => false;
    /// <summary>The movie opens the box again.</summary>
    public override double Settles => 5;

    public override void Prepare() => D.Check(new GambleStock(Model.Tables, D.Sent.Add).Has, "the data has what the box gives");

    public override void Open()
    {
        stock = new GambleStock(Model.Tables, D.Sent.Add);
        if (!MovieLayerHost.Layers.InTalk) MovieLayerHost.Layers.EnterTalk();     // it only opens over a talk
        D.Call("ShowGamble", stock.Make());
    }

    public override void Begin() => stock.Give(3, true);

    public override void PutBack() { if (MovieLayerHost.Layers.InTalk) MovieLayerHost.Layers.LeaveTalk(); }

    /// <summary>The movie's null point is not the corner of what it shows.</summary>
    public override Vector2 MovieCorner => new(0, (float)-GambleWindow.OriginY);

    public override async Task Pictures()
    {
        await D.Seconds(2.5);
        await D.Look("closed");
        if (D.Page is PhoneGambleWindow page) D.Check(page.Touched.Empty, "a box with nothing out of it leaves the talk to the finger");
        foreach (var (many, money) in ((int, bool)[])[(1, false), (2, true), (3, true)])
        {
            ulong from = Engine.GetProcessFrames();
            var heard = new List<ulong>();
            UiSound.Requested = (name, _) => { if (name == GambleFilm.Sound) heard.Add(Engine.GetProcessFrames() - from); };
            stock.Give(many, money);
            if (many == 3)
                foreach (int tenth in (int[])[8, 16, 18, 20, 22])
                {
                    await D.Seconds(tenth == 8 ? 0.8 : tenth == 16 ? 0.8 : 0.2);
                    await D.Look("opens" + tenth, measure: false);
                    if (D.Canvas is PhonePageCanvas { Page: PhoneGambleWindow box } drawn) D.Check(box.View.Film.Ran - drawn.GambleRan is 0 or 1, $"the page shows the box's frame {box.View.Film.Ran} ({drawn.GambleRan})");
                }
            await D.Seconds(4);
            UiSound.Requested = null;
            GD.Print($"gamble: the box is heard at frame {string.Join(", ", heard)}");
            D.Check(heard.Count == 1, "the box is heard once");
            await D.Look("gives" + many);
        }
        if (D.WalksAlong) return;       // the movie's rows are not made for them
        stock.Give(3, words: true);
        await D.Seconds(4);
        await D.Look("words");
        var film = D.Canvas switch { GambleCanvas c => c.Film, PhonePageCanvas p => p.Gamble, _ => null };
        D.Check(film?.SmallestDrawn >= GambleArt.LeastLetters, $"the longest names can be read ({film?.SmallestDrawn:0.00} of the movie's letters)");
        stock.Give(3, money: true, words: true);
        await D.Seconds(4);
        await D.Look("words-money");
    }

    async Task Answers()
    {
        D.Sent.Clear();
        stock.Give(3, true);
        await D.Seconds(0.8);
        D.Nothing("the talk waits until something is out of the box");
        await D.Seconds(3.5);
        D.Once<GambleNext>("the talk goes on once");
        D.Check(C.Native.Results.Count == 3 && C.Native.Film.ItemAt(2) >= 0, "three things are out");
    }

    public override async Task Mouse(PlacedWindow window)
    {
        await Answers();
        await D.Over((int)GambleSpot.Item, 1);
        await D.Seconds(0.6);
        await D.Look("tip", aside: false);
        D.Sent.Clear();
        await D.Click(GambleSpot.Item, 1);
        await D.Press(Key.Escape);
        await D.Seconds(0.2);
        D.Nothing("a press on an item and Escape tell the talk nothing");
        D.Check(D.IsOpen, "the talk takes the box with it, not a key");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneGambleWindow)page;
        await Answers();
        D.Check(!w.Touched.Empty, "what is out of it can be touched");
        D.Sent.Clear();
        await D.Tap(w.Box, "item 1");
        await D.Seconds(0.4);
        D.Check(!w.Popup.Hidden, "a tap tells about an item");
        await D.Look("item", measure: false);
        D.Check(C.EscapeKey() && w.Popup.Hidden && D.IsOpen, "Back closes what the item tells first");
        D.Check(!C.EscapeKey() && D.IsOpen, "and then belongs to the talk");
        D.Nothing("neither tells the talk anything");
    }
}

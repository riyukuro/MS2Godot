using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/reward_window.tscn, phone_reward.tscn; args after `--`: --size WxH, --window-ui=classic|native, --shot-dir DIR, --phone, --text N,
/// --scale N, --steps FILE): the windows of the reward boxes, of a HudScene without a session; the server's answers are steps. The same
/// steps run in either look, each leaving a shot. Quits with 0 when every step holds.
/// </summary>
public partial class RewardWindowCheck : Node
{
    public override void _Ready() => WorkWindowDriver.Start(this, new RewardWindowDriver());
}

public partial class RewardWindowDriver : WorkWindowDriver
{
    SelectItemBoxController select;
    ItemMultiOpenBoxController multi;
    ItemPreviewController preview;
    Ms2.Ui.UiController open;
    IOpenBox box;
    int looks;
    int sent;
    long ahead;
    bool? own;

    protected override string What => "reward window";
    protected override object Shown => open;
    protected override MovieDialog Movie => open == null ? null : Field<MovieDialog>(open == box ? box.Kind switch { OpenBoxKind.Capsule => "gachaBoxMovie", OpenBoxKind.Lullu => "lulluBoxMovie", _ => "petBoxMovie" } : open == select ? "selectItemBoxMovie" : open == multi ? "itemMultiOpenMovie" : "itemPreviewMovie");
    protected override PhoneWindow Page => Movie?.View?.Native switch { PhoneSelectBoxCanvas c => c.Window, PhoneMultiOpenCanvas c => c.Window, PhonePreviewCanvas c => c.Window, PhoneOpenBoxCanvas c => c.Window, _ => null };
    protected override bool Rests => open != box || box.Kind != OpenBoxKind.Capsule;
    private protected override PhoneSet PageSet => typeof(HudScene).GetMethod("PhoneEnchantSet", Private)!.Invoke(Hud, null) as PhoneSet;
    object Drawn => open == box ? box.Native : open == select ? select.Native : open == multi ? multi.Native : preview.Native;

    protected override string[] Steps =>
    [
        "cost bare", "open select 1", "wait 0.6", "away", "measure", "shot select0", "pick 1", "pick 8", "wait 0.4", "away", "measure", "shot select1", "cost select",
        "windows other", "wait 0.6", "away", "shot selectother", "windows own", "wait 0.6", "picked 1", "take", "wait 0.6", "sent 1",
        "open select 6", "wait 0.6", "away", "measure", "shot six0", "pick 0", "pick 1", "pick 2", "pick 3", "pick 4", "pick 5", "wait 0.4", "away", "measure", "shot six1", "close", "wait 0.6",
        "open multi", "wait 0.4", "away", "measure", "shot multi0", "later 600", "sent 1", "cost multi", "answer 3", "wait 0.2", "measure", "shot multi1",
        "windows other", "wait 0.6", "away", "shot multiother", "windows own", "wait 0.6", "sent 1", "later 200", "sent 2", "stop", "wait 0.6", "later 900", "sent 2",
        "open preview other", "wait 1", "away", "measure", "shot preview0", "skin 1", "pose 1", "wait 0.8", "away", "shot preview1", "turn 120", "near 1", "wait 0.6", "away", "shot preview2", "cost preview",
        "windows other", "wait 1", "away", "shot previewother", "windows own", "wait 1", "away", "shot preview3", "close", "wait 0.4",
        "open preview cube", "wait 1", "away", "measure", "shot previewcube", "open preview pet", "wait 1", "away", "shot previewpet", "close",
        .. new[] { "capsule", "lullu", "simple", "pet" }.Where(kind => kind != "simple" || Tables.Items.Ids().Any(i => Tables.Items.Get(i)?.FunctionName == "OpenItemBoxLulluSimple")).SelectMany(static IEnumerable<string> (kind) =>
        [
            $"open {kind}", "wait 0.6", "away", "measure", $"shot {kind}0", .. (string[])(kind == "capsule" ? ["steady", "alike 240 231 280 140", "beside 232 716 240 26", "beside 64 866 160 30"] : ["beside 42 480 300 24", kind == "pet" ? "beside 36 503 42 24 edge" : "beside 42 503 400 24", "beside 173 433 240 26"]), $"cost {kind}", "windows other", "wait 0.6", "away", $"shot {kind}0other", "windows own", "wait 0.6",
            "press one", "wait 0.5", $"shot {kind}1", "sent 0 0.7", "wait 1.4", "sent 1", "result 1", "wait 0.35", $"shot {kind}2", "wait 2.5", "away", "measure", $"shot {kind}3",
            "windows other", "wait 0.6", "away", $"shot {kind}3other", "windows own", "wait 0.6", "sent 1", "cards",
            "skip", "press ten", "wait 0.3", "sent 2", "result 10", "wait 0.4", $"shot {kind}4", "wait 2.5", "away", "measure", $"shot {kind}5", $"cost {kind}5", "cards", "wait 0.3", $"shot {kind}6", "skip", "close", "wait 0.4",
        ]),
        .. new[] { 2, 3, 4 }.Where(LookIsThere).SelectMany(static look => new[] { $"open capsule {look}", "wait 0.6", "steady", "alike 240 231 280 140", $"shot capsulelook{look}", "close", "wait 0.4" }),
        // a low stage: the machines are higher than the window's 720 units
        .. (IEnumerable<string>)(OnPhone ? [] : new[] { "capsule", "lullu", "pet" }.SelectMany(static kind => new[] { "look 1280x720 100 150", $"open {kind}", "wait 0.6", "away", "measure", $"shot {kind}low", "press ten", "wait 2", "result 10", "wait 3", "away", "measure", $"shot {kind}low10", "cards", "close", "wait 0.4", "look 1280x720 100 100" })),
        "twenty select 1", "twenty multi", "twenty preview other", "twenty capsule", "twenty lullu", "twenty pet",
    ];

    /// <summary>A data set need not have a machine of every look.</summary>
    bool LookIsThere(int look)
    {
        bool there = Tables.Items.Ids().Select(Tables.Items.Get).Any(d => d?.FunctionName == "OpenGachaBox" && Tables.GachaBoxes.Ui(d.FunctionArgInt(0, 0)) == look && ItemGachaBoxDialogController.Drops(Tables, d.FunctionArgInt(0, 0), 10, 0).Count > 0);
        if (!there) GD.Print($"   no machine of look {look} in this data");
        return there;
    }

    // what the window costs, without the search for an item that shows it; --item ID opens one without a search, as the game does
    long bytes;
    readonly Stopwatch watch = new();
    void Begins(int item)
    {
        GD.Print($"   item {item}");
        (bytes, longest) = (GC.GetAllocatedBytesForCurrentThread(), 0);
        watch.Restart();
    }

    static readonly int Given = int.TryParse(EnchantWindowCheck.Arg("--item"), out int id) ? id : 0;

    /// <summary>The machine's base has the colours of its look, and no others from time to time.</summary>
    async Task Steady()
    {
        var at = (Vector2I)At(155, 558).Round();
        Color least = Colors.White, most = Colors.Black;
        for (int i = 0; i < 12; i++)
        {
            await Seconds(0.1);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var c = image.GetPixelv(at);
            least = new Color(Math.Min(least.R, c.R), Math.Min(least.G, c.G), Math.Min(least.B, c.B));
            most = new Color(Math.Max(most.R, c.R), Math.Max(most.G, c.G), Math.Max(most.B, c.B));
        }
        var apart = most - least;
        Check(Math.Max(apart.R, Math.Max(apart.G, apart.B)) < 0.08f, $"the machine's base keeps its colour at {at}: {least.ToHtml(false)} to {most.ToHtml(false)}");
    }

    async Task Look(bool original)
    {
        if (Settings.OriginalInventory == original) return;
        Settings.OriginalInventory = original;
        Call("ShowNativeParts");
        await Seconds(0.6);
    }

    /// <summary>A part of the window has the colours it has in the movie, taken over two seconds of its film.</summary>
    async Task Alike(double x, double y, double w, double h)
    {
        bool was = Settings.OriginalInventory;
        var means = new Vector3[2];
        for (int original = 0; original < 2; original++)
        {
            await Look(original == 1);
            var from = (Vector2I)At(x, y).Round();
            var size = (Vector2I)At(x + w, y + h).Round() - from;
            for (int i = 0; i < 16; i++)
            {
                await Seconds(0.12);
                using var part = await Part(new Rect2I(from, size));
                var sum = Vector3.Zero;
                for (int j = 0; j < size.Y; j++) for (int k = 0; k < size.X; k++) { var c = part.GetPixel(k, j); sum += new Vector3(c.R, c.G, c.B); }
                means[original] += sum / (16 * size.X * size.Y);
            }
        }
        await Look(was);
        var apart = (means[0] - means[1]).Abs();
        Check(Math.Max(apart.X, Math.Max(apart.Y, apart.Z)) < 0.06f, $"the colours at {x},{y} are the movie's: {means[0]} for {means[1]}");
    }

    /// <summary>A text begins where it does in the movie. Of a line the movie lets run out of its field (ours is made smaller) only the left edge is compared.</summary>
    async Task Beside(double x, double y, double w, double h, bool edge)
    {
        bool was = Settings.OriginalInventory;
        var rows = new float[2][,];
        var size = (Vector2I)(At(x + w, y + h) - At(x, y)).Round();
        for (int original = 0; original < 2; original++)
        {
            await Look(original == 1);
            using var part = await Part(new Rect2I((Vector2I)At(x, y).Round(), size));
            rows[original] = new float[part.GetHeight(), part.GetWidth()];
            for (int j = 0; j < part.GetHeight(); j++) for (int i = 0; i < part.GetWidth(); i++) rows[original][j, i] = part.GetPixel(i, j).Luminance;
        }
        await Look(was);
        var (ours, movie) = (rows[0], rows[1]);
        int high = ours.GetLength(0), wide = ours.GetLength(1);
        if (edge)
        {
            int First(float[,] part) => Enumerable.Range(0, wide).FirstOrDefault(i => Enumerable.Range(0, high).Any(j => part[j, i] > 0.35f), wide);
            var (a, b) = (First(ours), First(movie));
            Check(a < wide && b < wide && Math.Abs(a - b) <= 1, $"the text at {x},{y} begins at pixel {a}, the movie's at {b} of {wide}");
            return;
        }
        (double Error, double Move) best = (double.MaxValue, 0);
        for (int step = -40; step <= 40; step++)
        {
            double move = step * 0.1, error = 0;
            for (int j = 0; j < high; j++)
                for (int i = 6; i < wide - 6; i++)
                {
                    double at = i - move;
                    int left = (int)Math.Floor(at);
                    double d = Mathf.Lerp(ours[j, left], ours[j, left + 1], at - left) - movie[j, i];
                    error += d * d;
                }
            if (error < best.Error) best = (error, move);
        }
        Check(Math.Abs(best.Move) <= 0.8, $"the text at {x},{y} stands {-best.Move:0.0} px beside the movie's");
    }

    async Task<Image> Part(Rect2I of)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        return image.GetRegion(of);
    }

    /// <summary>Opens a pick box: with the fewest rewards ("one"), with the most ("longest"), or one of which so many can be taken.</summary>
    void OpenSelect(string which)
    {
        int picks = int.TryParse(which, out int n) ? n : 1;
        var me = Field<InventoryController>("inventory")?.Wearer?.Invoke();       // the list is the one this player gets
        var item = Given != 0 ? Tables.Items.Get(Given) : BoxOf(Tables.Items.Ids().Select(Tables.Items.Get).Where(static d => d?.FunctionName == "SelectItemBox" && d.SelectItemBoxDropBoxId != 0)
            .Select(d => (Data: d, Rewards: SelectItemBoxController.BoxRewards(Tables, d.SelectItemBoxDropBoxId, me?.JobGroup ?? 0, me?.Gender ?? 2).Count)));
        ItemData BoxOf(IEnumerable<(ItemData Data, int Rewards)> boxes) => which switch
        {
            "one" => boxes.Where(static b => b.Rewards > 0).MinBy(static b => b.Rewards).Data,
            "longest" => boxes.MaxBy(static b => b.Rewards).Data,
            _ => boxes.First(b => b.Rewards is >= 20 and < 60 || picks == 1 && b.Rewards == 9).Data,
        };
        // no box of the data lets more than one be taken
        if (picks != 1) (item.FunctionArgs[0], item.FunctionArgs[1]) = (picks.ToString(), item.FunctionArgs[1]);
        var box = Item.Create(Tables.Items, item.Id, 1);
        box.Uid = 1;
        Begins(item.Id);
        typeof(HudScene).GetMethod("OpenSelectItemBox", Private)!.Invoke(Hud, [box]);
        open = select = Field<SelectItemBoxController>("selectItemBox");
        select.OpenContents = (_, indices) => { sent++; Asked.Add("open " + indices); };
    }

    void OpenPreview(string kind)
    {
        int own = Field<Ms2.Ui.UiModel>("hudModel").Player.Gender;
        var data = Given != 0 ? Tables.Items.Get(Given) : Tables.Items.Ids().Select(Tables.Items.Get).First(d => d is { DoNotPreview: 0 } && (kind switch
        {
            "cube" => d.IsInstallItem && string.IsNullOrEmpty(d.InstallPreset), "pet" => d.IsPetItem, "mount" => d.IsRideItem, "emotion" => d.IsEmotionItem,
            "nothing" => ItemPreviewController.AvatarFor(d) == ItemPreviewController.AvatarKind.None && !d.IsGemItem && !string.IsNullOrEmpty(Tables.ItemName(d.Id)),
            _ => d.IsEquip && d.IsGenderAllowed(1 - own) && !d.IsGenderAllowed(own) && Tables.ItemModels.ForItem(d) is { Palette: not 0 } m && m.DefaultColor(0) == -1,
        }));
        var shown = Item.Create(Tables.Items, data.Id, 1);
        Begins(data.Id);
        typeof(HudScene).GetMethod("OpenItemPreview", Private)!.Invoke(Hud, [shown, 1]);
        open = preview = Field<ItemPreviewController>("itemPreview");
        // without a session there is no player whose skin could be the last to choose
        if (preview != null) GD.Print($"   {preview.SkinColors.Count} skin colours, {preview.Avatar}");
    }

    void OpenMulti()
    {
        var data = Given != 0 ? Tables.Items.Get(Given) : Tables.Items.Ids().Select(Tables.Items.Get).First(d => d?.FunctionName == "OpenItemBox" && !string.IsNullOrEmpty(Tables.ItemName(d.Id)));
        var box = Item.Create(Tables.Items, data.Id, 1);
        box.Uid = 2;
        Begins(data.Id);
        ahead = 0;
        var c = new ItemMultiOpenBoxController(3) { NowMs = () => ahead, FindItemById = id => id == data.Id ? box : null, Send = r => { sent++; Asked.Add("request " + r); } };
        c.State.Open(data.Id, 1, "", 1234);
        MovieDialog Shown() => Field<MovieDialog>("itemMultiOpenMovie");
        void Set(string field, object value) => typeof(HudScene).GetField(field, Private)!.SetValue(Hud, value);
        c.Unloaded += () => { Shown()?.Host.Unload(); Shown()?.QueueFree(); Set("itemMultiOpenMovie", null); };
        Set("itemMultiOpen", open = multi = c);
        var view = (MovieDialog)Call("NewMultiOpenView", c);
        Set("itemMultiOpenMovie", view);
        Field<Control>("uiRoot").AddChild(view);
    }

    int have = 500;     // so many keys, coins and boxes lie in the bag
    ItemData petBox;    // the one item that was given a pet box's shape

    /// <summary>Opens a machine, a Lullu box, a simple one or a pet box: of a look or a theme, or the first of the data.</summary>
    void OpenBox(string kind, string look)
    {
        string function = kind == "capsule" ? "OpenGachaBox" : kind == "simple" ? "OpenItemBoxLulluSimple" : "OpenItemBoxLullu";
        int Key(ItemData d) => Tables.Items.TagItemId(ItemTags.ByName(d.FunctionXmlString(d == petBox ? "itemTag" : "keyItemTag")));
        var all = Given != 0 ? [Tables.Items.Get(Given)] : Tables.Items.Ids().Select(Tables.Items.Get).Where(d => d?.FunctionName == function && (kind == "capsule" ? ItemGachaBoxDialogController.Drops(Tables, d.FunctionArgInt(0, 0), 10, 0).Count > 0
            : Key(d) != 0 && (kind != "lullu" || ItemTags.ByName(d.FunctionXmlString("boxItemTag")) != 0) && (look == null || ItemLulluBoxDialogController.ThemeOf(d) == look))).ToList();
        if (kind == "capsule" && look != null) all = [.. all.Where(d => Tables.GachaBoxes.Ui(d.FunctionArgInt(0, 0)) == int.Parse(look))];
        var data = kind == "pet" ? petBox ?? all[^1] : all[0];
        var key = Item.Create(Tables.Items, kind == "capsule" ? data.Id : Key(data), 1);
        key.SetCountClamped(Math.Max(have, 1));
        // no data set has a pet box: an item for a Lullu box takes the shape of one
        if (kind == "pet" && data.FunctionName == function) (data.FunctionParameter, data.FunctionName) = ($"<v itemTag=\"{data.FunctionXmlString("keyItemTag")}\" unCommonBoxId=\"{data.FunctionXmlString("unCommonBoxId")}\"/>", ItemPetBoxDialogController.Function);
        if (kind == "pet") petBox = data;
        Begins(data.Id);
        bool Use(Item item, string mode) { sent++; Asked.Add("use " + mode); return true; }
        // the bag of a hud without a session is empty: the dialogs get their items from here
        void Shows(string name, Ms2.Ui.UiController c)
        {
            string field = char.ToLowerInvariant(name[0]) + name[1..];
            void Set(string which, object value) => typeof(HudScene).GetField(which, Private)!.SetValue(Hud, value);
            c.Unloaded += () => Call($"Close{name}Movie");
            Set(field, open = c);
            var view = (MovieDialog)Call($"New{name}View", c);
            Set(field + "Movie", view);
            Field<Control>("uiRoot").AddChild(view);
        }
        if (kind == "capsule")
        {
            var c = new ItemGachaBoxDialogController { FindItemById = _ => key, HaveCount = _ => have, RequestUse = Use, Self = () => (10, 0) };
            c.SetBoxItemId(Field<Ms2.Ui.UiModel>("hudModel"), data.Id);
            Shows("GachaBox", c);
        }
        else if (kind == "pet")
        {
            var c = new ItemPetBoxDialogController { FindByTag = _ => key, TagCount = _ => have, RequestUse = Use, Self = () => (10, 0) };
            var free = typeof(HudScene).GetMethod("FreePetBoxViews", Private)!.CreateDelegate<Action>(Hud);
            c.CardsCleared += free;
            c.Unloaded += free;
            c.SetBoxItemId(data.Id);
            Shows("PetBox", c);
        }
        else
        {
            var c = new ItemLulluBoxDialogController { FindByTag = _ => key, TagCount = _ => have, RequestUse = Use, Self = () => (10, 0), Mesos = () => 1_000_000 };
            c.SetBoxItemId(data.Id);
            Shows("LulluBox", c);
        }
        box = (IOpenBox)open;
        GD.Print($"   item {data.Id}, {all.Count} of its kind");
    }

    /// <summary>What came out: the first of them is a rare one.</summary>
    void Result(int count, int amount)
    {
        var some = Tables.Items.Ids().Select(Tables.Items.Get).Where(d => d != null && (box.Kind == OpenBoxKind.Pet ? d.IsPetItem : d.IsEquip) && !string.IsNullOrEmpty(Tables.ItemName(d.Id))).Skip(box.Kind == OpenBoxKind.Pet ? 5 * (++looks % 4) : 40 * ++looks).Take(count)
            .Select((d, i) => new ItemScriptBoxItem(d.Id, i % 3 + 1, amount > 0 ? amount : i % 4 + 1, i == 0)).ToList();
        var came = new ItemScriptBoxResult(box.Kind switch { OpenBoxKind.Capsule => ItemScriptBoxResult.GachaMode, OpenBoxKind.Lullu => ItemScriptBoxResult.LulluMode, _ => ItemScriptBoxResult.PetBoxMode }, some);
        switch (open)
        {
            case ItemGachaBoxDialogController c: c.OnResult(came); break;
            case ItemLulluBoxDialogController c: c.OnResult(came); break;
            case ItemPetBoxDialogController c: c.OnResult(came); break;
        }
    }

    Task Press(int button) => OnPhone ? Tap(((PhoneUpgradeWindow)Page).Materials, button switch { OpenBoxWindow.One => "one", OpenBoxWindow.Ten => "ten", _ => "skip" })
        : Drawn is OpenBoxWindow w && w.BoxOf(new(RewardPart.Button, button)) is var b ? Click(b.X + (button == OpenBoxWindow.Skip ? 12 : b.Width / 2), b.Y + b.Height / 2) : Without(button);

    protected override void OnScreen()
    {
        if (Drawn is not RewardWindow w) return;
        var screen = GetViewport().GetVisibleRect().Grow(0.5f);
        void On(string what, ScrollRect b)
        {
            var (from, to) = (At(b.X, b.Y), At(b.X + b.Width, b.Y + b.Height));
            Check(screen.HasPoint(from) && screen.HasPoint(to), $"{what} is not on the screen: {from} to {to} of {screen.Size}");
        }
        On("the cross", w.BoxOf(new(RewardPart.Close)));
        if (w is not OpenBoxWindow o) return;
        for (int i = OpenBoxWindow.One; i <= OpenBoxWindow.CloseCards; i++) if (o.Has(i)) On("button " + i, o.BoxOf(new(RewardPart.Button, i)));
        for (int i = 0; i < o.Board.Result.Count; i++) On("result " + i, o.BoxOf(new(RewardPart.Slot, OpenBoxWindow.Results + i)));
    }

    /// <summary>The movie's buttons are pressed through its controller.</summary>
    Task Without(int button)
    {
        if (button > OpenBoxWindow.Ten) return Task.CompletedTask;
        if (box is ItemGachaBoxDialogController machine) machine.OnCallback("onCanOpenBox", [button == OpenBoxWindow.Ten]);
        else box.Open(button == OpenBoxWindow.Ten);
        return Task.CompletedTask;
    }

    protected override async Task<bool> Step(string name, string[] a)
    {
        switch (name)
        {
            case "open":
                if (open is { IsClosed: false } && Movie != null) { open.Close(); await Seconds(0.4); }
                sent = 0;
                if (a[0] == "select") OpenSelect(a.Length > 1 ? a[1] : "1"); else if (a[0] == "multi") OpenMulti(); else if (a[0] == "preview") OpenPreview(a[1]); else OpenBox(a[0], a.Length > 1 ? a[1] : null);
                double ms = watch.Elapsed.TotalMilliseconds;
                await Frames(2);
                Check(Drawn == null == Settings.OriginalInventory, $"opened {(Drawn == null ? "as the movie" : "natively")}");
                GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
                await Seconds(0.4);
                GD.Print(FormattableString.Invariant($"   the longest frame of its first 0.4 s: {longest * 1000:0} ms"));
                var e = (AsDisplayObject)Movie.Host.Entity;
                GD.Print(FormattableString.Invariant($"   stands at {e.x:0.0} {e.y:0.0}, {e.width:0.0} x {e.height:0.0}"));
                break;
            case "put": break;
            case "skin" or "pose":
                if (OnPhone) await Tap(((PhoneUpgradeWindow)Page).Materials, name + " " + a[0]);
                else await Click(name == "skin" ? 28 + 40 * Int(a, 0) + 19 : 175 + 42 * Int(a, 0) + 20, 655);
                break;
            case "turn":
                float was = preview.AvatarControl.Angle.Z;
                if (Drawn is Ms2.Ui.Hud.PreviewWindow w) { w.RightDown(200, 300); w.MouseMove(200 + Int(a, 0), 300); w.RightUp(200 + Int(a, 0), 300); }
                else if (OnPhone)
                {
                    var f = ((PhonePreviewWindow)Page).Figure;
                    Page.MouseDown(f.X + 100, f.Y + 200); Page.MouseMove(f.X + 100 + Int(a, 0), f.Y + 200); Page.MouseUp(f.X + 100 + Int(a, 0), f.Y + 200, false);
                }
                else preview.AvatarControl.Face(was - Int(a, 0) * AvatarControl.MoveStep);
                Check(preview.AvatarControl.Angle.Z != was, $"the figure turned from {was:0} to {preview.AvatarControl.Angle.Z:0}");
                break;
            case "near": if (OnPhone) await Tap(((PhoneUpgradeWindow)Page).Materials, "nearer"); else preview.OnCallback("OnAvatarMouseWheel", [Int(a, 0)]); break;
            case "pick": await Pick(Int(a, 0, 0)); break;
            case "point": break;
            case "picked":
                if (select.Native != null) Check(select.Picks.Count == Int(a, 0), $"{select.Picks.Count} are picked");
                break;
            case "take": if (OnPhone) await Tap(((PhoneUpgradeWindow)Page).Materials, "take", 2); else await Click(211, 362, 2); break;
            case "stop": if (OnPhone) await Tap(Page.Popup, "cancel"); else await Click(178, 223, 2); break;
            case "later": ahead += Int(a, 0); if (open == multi) multi.Tick(); break;
            case "answer": multi.OnItemBox(new ItemBoxResult(multi.State.BoxId, Int(a, 0), ItemBoxResult.ResultOpened)); break;
            case "press": Passed = 0; await Press(a[0] == "ten" ? OpenBoxWindow.Ten : OpenBoxWindow.One); break;
            case "skip": await Press(OpenBoxWindow.Skip); break;
            case "steady": if (!OnPhone) await Steady(); break;
            case "alike": if (!OnPhone) await Alike(Num(a, 0), Num(a, 1), Num(a, 2), Num(a, 3)); break;
            case "beside": if (!OnPhone) await Beside(Num(a, 0), Num(a, 1), Num(a, 2), Num(a, 3), a.Length > 4); break;
            case "result": Result(Int(a, 0), Int(a, 1, 0)); break;
            case "have": have = Int(a, 0); break;
            case "cards":
                if (box.Kind != OpenBoxKind.Pet) break;
                if (OnPhone) await Tap(Page.Popup, "cards away"); else await Press(OpenBoxWindow.CloseCards);
                break;
            case "sent" when a.Length > 1 && Passed > Num(a, 1): GD.Print($"   {sent} requests after {Passed:0.0} s: too slow to see that none went out before"); break;
            case "sent":   // the movie sends by its own frames, which fall behind the clock on a slow machine: one that is due may come late, one too many never
                for (double by = Passed + 10; sent < Int(a, 0) && Passed < by;) await Frames(1);
                Check(sent == Int(a, 0), $"{sent} requests were sent after {Passed:0.00} s");
                break;
            case "windows":
                bool first = own ??= Settings.OriginalInventory;
                Settings.OriginalInventory = first ^ a[0] == "other";
                int dresses = AvatarView.DressesScripted;
                Call("ShowNativeParts");
                await Frames(2);
                if (open == preview)
                {
                    await Seconds(1);
                    GD.Print($"   the figure was dressed {AvatarView.DressesScripted - dresses} times for the other look");
                    Check(AvatarView.DressesScripted - dresses <= 1, "the figure is dressed more than once for one change of look");
                }
                Check(Drawn == null == Settings.OriginalInventory, "the window is drawn as it is set");
                break;
            case "close": if (open is { IsClosed: false }) open.Close(); break;
            default: return false;
        }
        return true;
    }

    /// <summary>A click or a tap on a reward the window shows without scrolling.</summary>
    async Task Pick(int row)
    {
        if (OnPhone) { await Tap(((PhoneUpgradeWindow)Page).Items, "items " + row); return; }
        await Click(9 + row % 6 * 63 + 20, 48 + row / 6 * 63 + 40);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>A window of the house without a server: a session that stands in a house field, whose owner, build mode and helpers the check chooses.</summary>
abstract class HouseCase : TableCase
{
    protected const long Own = 7001, Other = 7002;
    const int HomeField = 62000000;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    protected LiveSession Session;
    public override bool Remembers => false;

    /// <summary>The session is the check's own: with it, and with no server behind it, other windows would wait for the character's data.</summary>
    public override void PutBack()
    {
        if (Session == null) return;
        D.Set("liveHome", null);
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
        Session.Free();
        Session = null;
    }

    protected static void Give(object of, string field, object value) => of.GetType().GetField(field, Private)!.SetValue(of, value);
    protected void Cube(string name, object value) => typeof(CubeMapInfo).GetProperty(name)!.SetValue(Session.CubeMap, value);

    public override void Prepare()
    {
        if (Session != null) return;
        Session = new LiveSession();
        Give(Session, "selfObject", 1);
        Give(Session, "accountId", Own);
        var enter = new ServerEnter { ObjectId = 1, CharacterId = 1, Channel = 1, Wallet = new long[14], UnlockedMaps = [], UnlockedTaxis = [] };
        Give(Session, "entry", new GameEntry(enter, null, new RequestFieldEnter(0, HomeField, 0, 0, 0, 0, default, default, 0)));
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, Session);
        D.Set("liveHome", Session);
        Model.HasLocalPlayer = true;
        Cube("Owner", Own);
        Cube("Name", "Maple Cottage"); Cube("Area", 10); Cube("Height", 5);
        Session.CubeMap.SetMessage("Welcome to my house! Feel free to look around, sit down at the piano and leave a line in the book before you go home again.");
        Session.CubeMap.SetArchitectScores(3, 128);
        Session.CubeMap.SetBalance(1234567, 890);
        Give(Session.Housing, "<InHouse>k__BackingField", true);
        Give(Session.Housing, "<OwnerId>k__BackingField", Own);
    }

    /// <summary>What the window asks the tooltip for at these places, in the log.</summary>
    protected async Task Tips(params (double X, double Y)[] at)
    {
        var player = D.Movie.Host.Player;
        var real = player.External;
        (double, double) now = default;
        player.External = (name, args) =>
        {
            if (name == "Tooltip") GD.Print($"   tip at {now}: {string.Join(" | ", args.Select(Told))}");
            return real(name, args);
        };
        foreach (var p in at) { now = p; await D.On(p.X, p.Y); await D.Seconds(0.5); }
        await D.Aside();
        player.External = real;
        static string Told(object o) => o is Ms2.Avm2.AsObject a ? "{" + string.Join(", ", a.DynamicKeys.Select(k => k + "=" + a.GetDynamic(k))) + "}" : $"{o}";
    }

    protected void Owner(bool own)
    {
        Cube("Owner", own ? Own : Other);
        Give(Session.Housing, "<OwnerId>k__BackingField", own ? Own : Other);
    }
}

/// <summary>The outside of the home info window: what it reads is the session's, what it asks for is only noted.</summary>
public class HomeInfoTap : DispatchProxy
{
    public IHomeInfoHost Real;
    public List<object> Sent;
    public string[] Names = [];
    public bool RedMerat;
    protected override object Invoke(MethodInfo method, object[] args)
    {
        if (method.Name == nameof(IHomeInfoHost.FieldCharacterName)) return (long)args[0] is var id && id >= 100 && id - 100 < Names.Length ? Names[id - 100] : null;
        if (RedMerat && method.Name == nameof(IHomeInfoHost.FeatureFlag)) return true;
        if (method.ReturnType != typeof(void)) return method.Invoke(Real, args);
        Sent.Add(method.Name == nameof(IHomeInfoHost.Send) ? args[0] : method.Name + string.Concat(args.Select(a => " " + a)));
        return null;
    }
}

/// <summary>The house's words, services and money, for the owner, a visitor, a helper and in the build mode.</summary>
sealed class HomeInfoCase : HouseCase
{
    public override string MovieField => "homeInfoMovie";
    public override string ControllerField => "homeInfo";
    static readonly string[] names = ["Maple", "Orange", "Birch", "Willow", "Hazelnut", "Rosewood", "Elm", "Cherry"];
    HomeInfoDialogController C => (HomeInfoDialogController)D.Controller;
    HomeInfoTap t;
    public override bool EscapeCloses => false;

    public override void Open()
    {
        Session.CubeCraft.Set(0, 0, null, false);
        Cube("PlotMode", 0);
        Owner(true);
        D.Call("OpenHomeInfo");
        var tap = DispatchProxy.Create<IHomeInfoHost, HomeInfoTap>();
        t = (HomeInfoTap)(object)tap;
        (t.Real, t.Sent, t.Names) = ((IHomeInfoHost)typeof(HomeInfoDialogController).GetField("host", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(C), D.Sent, names);
        Give(C, "host", tap);
        C.Fill();
    }

    void Helpers(int count)
    {
        foreach (long id in Session.CubeMap.Helpers.ToArray()) Session.CubeMap.RemoveHelper(id);
        for (int i = 0; i < count; i++) Session.CubeMap.AddHelper(100 + i);
    }

    async Task State(string name, bool own = true, int helpers = 0, int plot = 0, bool build = false)
    {
        Owner(own);
        Helpers(helpers);
        Cube("PlotMode", plot);
        Session.CubeCraft.Set(build ? 1 : 0, 0, null, false);
        C.Fill();
        C.SetItemInfo(plot == 2 ? "Seaside villa" : "", plot == 2 ? "Orange" : "");
        await D.Seconds(0.5);
        await D.Look(name);
    }

    public override async Task Pictures()
    {
        await State("own");
        if (!D.WalksAlong) return;
        await State("own-helpers", helpers: 3);
        await State("own-many", helpers: 8);
        await State("visitor", own: false);
        Give(Session.Housing, "<InHouse>k__BackingField", false);
        await State("visitor-plot", own: false);
        Give(Session.Housing, "<InHouse>k__BackingField", true);
        await State("visitor-helpers", own: false, helpers: 3);
        await State("build", build: true, helpers: 3);
        await State("build-visitor", own: false, build: true, helpers: 3);
        await State("planner", plot: 1);
        await State("preview", plot: 2);
        await Tips((230, 180));
        await State("own-again");
        await Tips((282, 15), (280, 55), (48, 238), (115, 238), (182, 238), (249, 238), (220, 310), (150, 90));
        await State("visitor-tips", own: false);
        await Tips((277, 50), (277, 75), (182, 238), (245, 238));
        await State("own-again");
        C.StartBankCooldown(20000);
        await D.Seconds(0.5);
        await D.Look("cooldown");
        await D.On(282, 15, true);
        await D.Seconds(0.5);
        await D.Look("small");
        await State("small-build", build: true);
        await State("small-visitor", own: false);
        await D.On(282, 15, true);
        await State("large-again");
        await D.On(48, 238);
        await D.Look("over-bank", aside: false);
        await D.On(282, 15);
        await D.Look("over-small", aside: false);
        t.RedMerat = true;
        await State("red-merat");
        t.RedMerat = false;
    }

    /// <summary>What a press asks for, once.</summary>
    async Task Asks(HomeInfoSpot spot, string sent, int index = 0)
    {
        D.Sent.Clear();
        await D.Click(spot, index);
        await D.Seconds(0.2);
        D.Check(D.Sent.Count == (sent == null ? 0 : 1) && (sent == null || $"{D.Sent[0]}".StartsWith(sent)), $"{spot}: sent {string.Join("; ", D.Sent)}");
        D.Sent.Clear();
    }

    /// <summary>A box that a press brings: Esc leaves everything as it was.</summary>
    async Task Boxes(HomeInfoSpot spot, int index = 0)
    {
        await Asks(spot, null, index);
        await D.Look("box-" + spot, measure: false);
        await D.Press(Key.Escape);
        await D.Seconds(0.4);
        D.Nothing($"{spot}, then Esc");
        D.Check(D.IsOpen, "the panel stays");
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var win = (HomeInfoWindow)window;
        await State("mine-own", helpers: 8);
        D.Check(win.ShowsWords && win.ShowsBuild && win.Helpers.Count == 8, "the own house has its words, its money and its helpers");
        await Asks(HomeInfoSpot.Edit, "OpenDialog " + HomeInfoDialogController.EditUiId);
        await Asks(HomeInfoSpot.Book, "ToggleDialog " + HomeInfoDialogController.VisitorsBookUiId);
        await Asks(HomeInfoSpot.Leave, "LeaveHome");
        await Asks(HomeInfoSpot.Bank, "CallBank");
        await Asks(HomeInfoSpot.Doctor, "CallDoctor");
        await Boxes(HomeInfoSpot.Balance);
        await Asks(HomeInfoSpot.Remove, nameof(HomeHelperRemoveRequest), 1);
        await D.On(100, HomeInfoWindow.PanelY + HomeInfoWindow.BuildUnder + 180);
        win.Wheel(100, HomeInfoWindow.PanelY + HomeInfoWindow.BuildUnder + 180, -1);
        await D.Seconds(0.2);
        D.Check(win.Helpers.First > 0, "the wheel moves the helpers");
        await D.Click(HomeInfoSpot.Fold, times: 1);
        await D.Seconds(0.3);
        D.Check(C.PanelMinimized && win.Height == HomeInfoWindow.StripHeight, "folded it is its title only");
        await D.Look("mine-folded");
        await D.Click(HomeInfoSpot.Fold);
        D.Check(!C.PanelMinimized && win.ShowsWords, "and it unfolds");
        await State("mine-visitor", own: false, helpers: 3);
        D.Check(win.PlaceOf(new PlaceHit((int)HomeInfoSpot.Bank)) == null && win.PlaceOf(new PlaceHit((int)HomeInfoSpot.Edit)) == null, "a visitor has no services and no pencil");
        await Boxes(HomeInfoSpot.Vote);
        await State("mine-builder", own: false, build: true, helpers: 3);
        D.Check(win.ShowsBuild && win.PlaceOf(new PlaceHit((int)HomeInfoSpot.Balance)) == null && win.PlaceOf(new PlaceHit((int)HomeInfoSpot.Remove)) == null, "who may build sees the money and the helpers, and changes neither");
        await State("mine-preview", plot: 2);
        await Asks(HomeInfoSpot.Leave, "LeaveHome");
        await State("mine-again");
        C.StartBankCooldown(1500);
        await D.Seconds(0.3);
        D.Check(C.Native.Waits, "the bank's clock runs");
        await D.Seconds(2);
        D.Check(!C.Native.Waits, "and ends");
    }
}

sealed class HomeMenuCase : HouseCase
{
    public override string MovieField => "homeMenuMovie";
    public override string ControllerField => "homeMenu";
    public override bool EscapeCloses => false;
    public override void Open() => D.Call("OpenHomeMenu");
    async Task State(string name, bool own = true, int plot = 0, bool build = false)
    {
        Owner(own);
        Cube("PlotMode", plot);
        Session.CubeCraft.Set(build ? 1 : 0, 0, null, false);
        D.Controller.CloseAtOnce();
        Open();
        await D.Seconds(0.5);
        await D.Look(name);
        if (D.WalksAlong && !ProgressWindowCheck.Beside) await Tips(Enumerable.Range(0, 11).Select(i => (35.0 + 60 * i, 38.0)).ToArray());
    }
    public override async Task Pictures()
    {
        foreach (bool own in new[] { true, false })
            for (int plot = 0; plot < 4; plot++)
                foreach (bool build in new[] { false, true })
                    await State($"{(own ? "own" : "other")}-{plot}{(build ? "-build" : "")}", own, plot, build);
        // the build mode comes and goes while the menu stands
        await State("before", true, 0, false);
        Session.CubeCraft.Set(1, 0, null, false);
        ((HomeMenuDialogController)D.Controller).Refresh(true);
        await D.Seconds(0.5);
        await D.Look("craft-comes");
        Session.CubeCraft.Set(0, 0, null, false);
        ((HomeMenuDialogController)D.Controller).Refresh(false);
        await D.Seconds(0.5);
        await D.Look("craft-goes");
        for (int i = 0; i < 11; i++)
        {
            await D.On(35 + 60 * i, 38);
            await D.Look("over-" + i, aside: false);
        }
    }
}

sealed class HousingPointCase : HouseCase
{
    public override string MovieField => "housingPointMovie";
    public override string ControllerField => "housingPoint";
    public override bool EscapeCloses => false;
    HousingPointDialogController C => (HousingPointDialogController)D.Controller;
    bool build, taken = true, shrink = true;
    int filled;
    (int, int) grade = (3, 9000);

    public override void Open()
    {
        Session.CubeCraft.Set(build ? 1 : 0, 0, null, false);
        Give(Session.Housing, "<Grade>k__BackingField", (ushort)grade.Item1);
        Give(Session.Housing, "<Exp>k__BackingField", (long)grade.Item2);
        D.Call("OpenHousingPointOnEntry");
        C.Send = D.Sent.Add;
        C.TakenToday = () => taken;
        C.FeatureEnabled = _ => shrink;
        C.PlaceCount = mode => (mode, 4 * mode + 6);
        C.CategoryCount = cat => C.Interiors()?.Bonus(cat) is not { } b ? 0 : C.Interiors().BonusCategories.ToList().IndexOf(cat) is var i && i < filled ? (int)b.Count : i % 3;
        C.OnCubesChanged();
    }

    async Task State(string name)
    {
        D.Controller.CloseAtOnce();
        Open();
        await D.Seconds(0.5);
        await D.Look(name);
    }

    public override async Task Pictures()
    {
        build = false; taken = true; filled = 0; grade = (3, 9000);
        await State("small");
        await D.On(172, 188);
        await D.Look("small-over", aside: false);
        build = true;
        await State("build");
        if (!D.WalksAlong) return;
        foreach (var g in new[] { (1, 500), (10, 90000), (30, 900000), (3, 0) })
        {
            grade = g;
            await State("grade" + g.Item1);
        }
        grade = (3, 9000);
        filled = 4;
        await State("some");
        taken = false;
        await State("reward");
        await D.On(307, 156);
        await D.Look("over-reward", aside: false);
        await D.On(186, 346);
        await D.Look("over-smaller", aside: false);
        await D.On(312, 380);
        await D.Look("over-larger", aside: false);
        await D.On(118, 93);
        await D.Look("over-help", aside: false);
        await D.On(172, 409);
        await D.Look("over-fold", aside: false);
        await Tips(Enumerable.Range(0, 96).Select(i => (20.0 + i % 8 * 44, 20.0 + i / 8 * 34)).ToArray());
        filled = 99;
        await State("full");
        taken = true;
        await State("taken");
        shrink = false;
        await State("no-smaller");
        shrink = true;
        await D.On(172, 409, true);
        await D.Seconds(0.8);
        await D.Look("folded");
        await D.On(172, 188, true);
        await D.Seconds(0.8);
        await D.Look("unfolded");
        await D.On(100, 200);
        await D.Roll(true);
        await D.Seconds(0.4);
        await D.Look("wheel");
    }
}

sealed class BuildKeysCase : HouseCase
{
    public override string MovieField => "constructHelpMovie";
    public override string ControllerField => "constructHelp";
    public override bool EscapeCloses => false;
    int plot;
    public override void Open() { Cube("PlotMode", plot); D.Call("SetConstructHelp", true); }
    const double FoldY = 593, FoldedY = 45, PlanFoldY = 632;

    async Task Folding(string name, double y)
    {
        await D.On(150, y);
        await D.Look(name + "over", aside: false);
        await D.On(150, y, true);
        await D.Seconds(0.8);
        await D.Look(name + "folded");
        await D.On(150, FoldedY);
        await D.Look(name + "folded-over", aside: false);
        await D.On(150, FoldedY, true);
        await D.Seconds(0.8);
        await D.Look(name + "again");
    }

    public override async Task Pictures()
    {
        plot = 0;
        D.Controller.CloseAtOnce();
        Open();
        await D.Seconds(0.5);
        await D.Look("first");
        if (!D.WalksAlong) return;
        await Folding("", FoldY);
        plot = 1;
        D.Controller.CloseAtOnce();
        Open();
        await D.Seconds(0.5);
        await D.Look("planner");
        await Folding("planner-", PlanFoldY);
        plot = 0;
    }
}

sealed class CubeBillCase : HouseCase
{
    public override string MovieField => "cubeBillMovie";
    public override string ControllerField => "cubeBillDialog";
    CubeBill bill;
    long[] wallet;
    bool red;
    public override void Prepare() { base.Prepare(); bill ??= new CubeBill { Send = D.Sent.Add, CloseBill = () => (D.Controller as CubeBillDialogController)?.Close() }; }
    void Bill(params (int Kind, long Amount)[] rows)
    {
        bill.Cost.Reset();
        bill.Cost.Kind = 1; bill.Cost.CubeId = 5; bill.Cost.Arg = 3;
        foreach (var (kind, amount) in rows) bill.Cost.Amounts[kind] = amount;
    }
    public override void Open() { if (bill.Cost.Amounts.Count == 0) Bill((1, 1234567)); D.Call("ShowCubeBill", bill); }
    async Task State(string name, bool preview, params (int Kind, long Amount)[] rows)
    {
        D.Controller.CloseAtOnce();
        Bill(rows);
        bill.Cost.Preview = preview;
        D.Call("ShowCubeBill", bill);
        var c = (CubeBillDialogController)D.Controller;
        if (wallet != null || red)
        {
            c.Wallet = () => wallet;
            if (red) c.FeatureOn = _ => true;
            c.SetData();
        }
        await D.Seconds(1);
        await D.Look(name);
    }
    public override async Task Pictures()
    {
        await State("meso", false, (1, 1234567));
        if (!D.WalksAlong) return;
        await State("merat", false, (3, 450));
        await State("both", false, (1, 1234567), (3, 450));
        await State("preview", true, (1, 1234567), (3, 450));
        await State("preview-none", true);
        await State("large", false, (1, 999999999999), (3, 123456789));
        wallet = [0, 0, 100, 200];
        await State("pool", false, (1, 1234567), (3, 450));
        await State("pool-only", false, (3, 250));
        wallet = null;
        red = true;
        await State("red", false, (1, 1234567), (3, 450), (9, 70));
        await State("red-only", false, (9, 70));
        red = false;
        await State("again", false, (1, 1234567));
        await D.On(450, 35);
        await D.Look("over-close", aside: false);
        await D.On(240, 249);
        await D.Look("over-buy", aside: false);
    }
}

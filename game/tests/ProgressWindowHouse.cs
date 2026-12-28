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
        Cube("Area", 10); Cube("Height", 5);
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
    protected override object Invoke(MethodInfo method, object[] args)
    {
        if (method.Name == nameof(IHomeInfoHost.FieldCharacterName)) return (long)args[0] is var id && id >= 100 && id - 100 < Names.Length ? Names[id - 100] : null;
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

    public override void Open()
    {
        D.Call("OpenHomeInfo");
        var tap = DispatchProxy.Create<IHomeInfoHost, HomeInfoTap>();
        var t = (HomeInfoTap)(object)tap;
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
    }
}

sealed class HomeMenuCase : HouseCase
{
    public override string MovieField => "homeMenuMovie";
    public override string ControllerField => "homeMenu";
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
        if (D.WalksAlong) await Tips(Enumerable.Range(0, 11).Select(i => (35.0 + 60 * i, 38.0)).ToArray());
    }
    public override async Task Pictures()
    {
        foreach (bool own in new[] { true, false })
            for (int plot = 0; plot < 4; plot++)
                foreach (bool build in new[] { false, true })
                    await State($"{(own ? "own" : "other")}-{plot}{(build ? "-build" : "")}", own, plot, build);
    }
}

sealed class HousingPointCase : HouseCase
{
    public override string MovieField => "housingPointMovie";
    public override string ControllerField => "housingPoint";
    public override void Open() => D.Call("OpenHousingPointOnEntry");
    public override async Task Pictures()
    {
        await D.Look("first");
        foreach (var (grade, exp) in new[] { (1, 500L), (3, 9000L), (10, 90000L), (30, 900000L) })
        {
            Give(Session.Housing, "<Grade>k__BackingField", (ushort)grade);
            Give(Session.Housing, "<Exp>k__BackingField", exp);
            ((HousingPointDialogController)D.Controller).RefreshInfo();
            await D.Seconds(0.5);
            await D.Look("grade" + grade);
        }
        await Tips(Enumerable.Range(0, 60).Select(i => (20.0 + i % 6 * 60, 12.0 + i / 6 * 42)).ToArray());
        await D.On(172, 409, true);
        await D.Seconds(0.5);
        await D.Look("pressed");
    }
}

sealed class BuildKeysCase : HouseCase
{
    public override string MovieField => "constructHelpMovie";
    public override string ControllerField => "constructHelp";
    public override void Open() => D.Call("SetConstructHelp", true);
    public override async Task Pictures()
    {
        await D.Look("first");
        await Tips((150, 593), (150, 15), (150, 200));
        await D.On(150, 593, true);
        await D.Seconds(0.5);
        await D.Look("pressed");
        Cube("PlotMode", 1);
        D.Controller.CloseAtOnce();
        Open();
        await D.Seconds(0.5);
        await D.Look("planner");
    }
}

sealed class CubeBillCase : HouseCase
{
    public override string MovieField => "cubeBillMovie";
    public override string ControllerField => "cubeBillDialog";
    CubeBill bill;
    public override void Prepare() { base.Prepare(); bill = new CubeBill { Send = D.Sent.Add, CloseBill = () => (D.Controller as CubeBillDialogController)?.Close() }; }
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
        await D.Seconds(1);
        await D.Look(name);
    }
    public override async Task Pictures()
    {
        await State("meso", false, (1, 1234567));
        await State("merat", false, (3, 450));
        await State("both", false, (1, 1234567), (3, 450));
        await State("all", false, (1, 1234567), (2, 40), (3, 450), (4, 90));
        await State("preview", true, (1, 1234567), (3, 450));
        await State("preview-none", true);
        await Tips((450, 35), (240, 245), (100, 200));
    }
}

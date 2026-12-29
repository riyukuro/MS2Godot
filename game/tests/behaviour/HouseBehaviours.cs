using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Ms2.Avm2;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>A window of the house: the own one to begin with; "server visits" makes it another's.</summary>
public abstract class HouseBehaviour : PlacedHudBehaviour
{
    private protected HouseStock House;
    // a word to the movie goes past it when someone listens
    public override ICollection<string> Ignored => new[] { "Diag", "Unloaded", "ReleaseAtlases", "CallMovie", "SetMember", "Changed" };
    protected override void Fill()
    {
        House = new HouseStock();
        Set("liveHome", House.Session);
        Model.HasLocalPlayer = true;
    }

    public override void Fresh()
    {
        base.Fresh();
        Call("CloseClosableDialogs");      // what the other form's run opened
        House.Owner(true);
        House.Helpers(0);
        House.Build(false);
        House.Cube("PlotMode", 0);
    }
}

/// <summary>The house's words, services and money.</summary>
public sealed class HomeInfoBehaviour : HouseBehaviour
{
    protected override string MovieField => "homeInfoMovie";
    protected override string ControllerField => "homeInfo";
    protected override Type Spots => typeof(HomeInfoSpot);
    HomeInfoDialogController C => (HomeInfoDialogController)Controller;
    readonly List<object> sent = new();
    static readonly string[] names = ["Maple", "Orange", "Birch", "Willow", "Hazelnut", "Rosewood", "Elm", "Cherry"];
    protected override bool Ends(string name) => false;

    public override void Fresh() { base.Fresh(); House.Helpers(8); sent.Clear(); }
    protected override void Show()
    {
        Call("OpenHomeInfo");
        var host = typeof(HomeInfoDialogController).GetField("host", Private)!;
        var tap = DispatchProxy.Create<IHomeInfoHost, HomeInfoTap>();
        var t = (HomeInfoTap)(object)tap;
        (t.Real, t.Sent, t.Names) = ((IHomeInfoHost)host.GetValue(C), sent, names);
        host.SetValue(C, tap);
        C.Fill();
    }

    /// <summary>What went to the session, all of it.</summary>
    public override IEnumerable<(string, string)> State()
    {
        yield return ("sent", string.Join("; ", sent.Select(CallRecorder.Say)));
        yield return ("folded", C.PanelMinimized ? "yes" : "no");
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "visits": House.Owner(false); House.Helpers(3); break;
            case "returns": House.Owner(true); House.Helpers(8); break;
            case "helps": House.Owner(false); House.Helpers(3); House.Build(true); break;
            case "builds": House.Build(true); break;
            case "rests": House.Build(false); break;
            case "previews": House.Cube("PlotMode", 2); break;
            case "alone": House.Helpers(0); break;
            default: base.Server(what); return;
        }
        C.Fill();
    }

    public override string[] Script => new[]
    {
        "over fold; over edit; over bank; over doctor; over book; over leave; over balance; over remove 0; over remove 1; out",
        "click edit; click book; click bank; click doctor; click balance; click leave; click remove 0; click remove 1; out",
        "press bank; out; release; press edit; over book; release; press fold; out; release; out",
        "wheel remove 0 1; wheel remove 1 2; wheel remove 1 -5; click down arrow; click down arrow; click up arrow; click track; out",
        "server alone; out; server returns; over remove 0; out",
        "click fold; out; over fold; click fold; out; click fold; reopen; click fold; out",
        "server visits; over vote; over report; out; click vote; click report; click leave; out; server returns; out",
        "server builds; over balance; click balance; out; server rests; out; server helps; over leave; click leave; out",
        "server previews; over leave; click leave; out; key Escape",
    };
    protected override string[] Habits => new[] { "server visits", "server returns", "server helps", "server rests", "wheel any 1 2", "out" };
}

/// <summary>The row of tools over a house.</summary>
public sealed class HomeMenuBehaviour : HouseBehaviour
{
    protected override string MovieField => "homeMenuMovie";
    protected override string ControllerField => "homeMenu";
    protected override Type Spots => typeof(HomeMenuSpot);
    protected override bool Ends(string name) => false;
    protected override void Show() => Call("OpenHomeMenu");

    public override void Server(string what)
    {
        switch (what)
        {
            case "visits": House.Owner(false); break;
            case "builds": House.Build(true); break;
            case "rests": House.Build(false); break;
            default: base.Server(what); return;
        }
        ((HomeMenuDialogController)Controller).Refresh(what == "builds");
    }

    public override string[] Script => new[]
    {
        "over tool 0; over tool 1; over tool 2; over tool 3; over tool 4; over tool 5; over tool 6; out",
        "over tool 7; over tool 8; over tool 9; over tool 10; out; press tool 1; out; release; press tool 2; over tool 3; release; out",
        "server builds; over tool 0; over tool 1; over tool 2; out; server rests; over tool 0; out",
        "server visits; over tool 0; over tool 1; over tool 2; out; reopen; over tool 0; over tool 1; out",
        "right tool 1; wheel tool 1 1; drag tool 1 -> outside; out; key Escape",
    };
    protected override string[] Habits => new[] { "server builds", "server rests", "out" };
}

/// <summary>What the house's furniture is worth.</summary>
public sealed class HousePointsBehaviour : HouseBehaviour
{
    protected override string MovieField => "housingPointMovie";
    protected override string ControllerField => "housingPoint";
    protected override Type Spots => typeof(HousingPointSpot);
    HousingPointDialogController C => (HousingPointDialogController)Controller;
    bool taken;
    protected override bool Ends(string name) => false;
    // the answer that the reward was taken closes nothing: the button only rests
    public override void Fresh()
    {
        base.Fresh();
        taken = false;
        House.Build(true);
        HouseStock.Give(House.Session.Housing, "<Grade>k__BackingField", (ushort)3);
        HouseStock.Give(House.Session.Housing, "<Exp>k__BackingField", 9000L);
    }
    protected override void Show()
    {
        Call("OpenHousingPointOnEntry");
        C.TakenToday = () => taken;
        C.FeatureEnabled = static _ => true;
        C.PlaceCount = static mode => (mode, 4 * mode + 6);
        C.CategoryCount = static cat => cat % 4;
        C.OnCubesChanged();
    }
    public override void Server(string what)
    {
        if (what == "gave") { taken = true; C.OnCubesChanged(); }
        else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over grade; over help; over gift; over take; over smaller 0; over larger 0; over smaller 1; over larger 1; over fold; out",
        "click take; out; server gave; over take; click take; out",
        "click smaller 0; click larger 0; click smaller 1; click larger 1; click help; click gift; out",
        "press take; out; release; press larger 0; over larger 1; release; out",
        "click fold; out; over fold; click fold; out; click fold; click grade; out",
        "wheel grade 1; right take; drag grade -> outside; out; key Escape",
    };
}

/// <summary>The keys of the build mode.</summary>
public sealed class BuildKeysBehaviour : HouseBehaviour
{
    protected override string MovieField => "constructHelpMovie";
    protected override string ControllerField => "constructHelp";
    protected override Type Spots => typeof(ConstructHelpSpot);
    protected override void Show() => Call("SetConstructHelp", true);
    readonly Dictionary<bool, Godot.Rect2[]> narrow = new();
    /// <summary>With the lines the original cuts off at the end of their fields, which are drawn smaller here: known from the native window, the same places in the movie.</summary>
    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            bool folded = Win is ConstructHelpWindow { Folded: true };
            if (Dialog?.View?.Native is Ui.Native.ConstructHelpCanvas canvas) narrow[folded] = canvas.TooWide.ToArray();
            return narrow.GetValueOrDefault(folded, []).Select((r, i) => new WindowPart("narrow line", i, r, Runs: true)).Concat(base.Parts);
        }
    }
    public override string[] Script => new[]
    {
        "over fold; out; press fold; out; release; click fold; out; over fold; click fold; out",
        "click fold; reopen; click fold; double fold; out; wheel body 1; click body; key Escape",
    };
}

/// <summary>What the pieces cost.</summary>
public sealed class CubeBillBehaviour : HouseBehaviour
{
    protected override string MovieField => "cubeBillMovie";
    protected override string ControllerField => "cubeBillDialog";
    protected override Type Spots => typeof(CubeBillSpot);
    protected override bool Ends(string name) => name is "close" or "buy";
    protected override void Show()
    {
        var bill = new CubeBill { Send = _ => { }, CloseBill = () => (Controller as CubeBillDialogController)?.Close() };
        bill.Cost.Kind = 1; bill.Cost.CubeId = 5; bill.Cost.Arg = 3;
        bill.Cost.Amounts[1] = 1234567; bill.Cost.Amounts[3] = 450;
        Call("ShowCubeBill", bill);
    }
    public override string[] Script => new[]
    {
        "over buy; over close; over title; out; press buy; out; release; press close; out; release; out",
        "click buy; out; reopen; double buy; out; reopen; click close",
        "pull title by 60,40; pull title by -900,0; pull title by 0,900; reopen; key Escape",
    };
}

/// <summary>The build mode's list of pieces.</summary>
public sealed class PaletteBehaviour : HouseBehaviour
{
    protected override string MovieField => "cubePaletteMovie";
    protected override string ControllerField => "cubePalette";
    protected override Type Spots => typeof(CubePaletteSpot);
    UgcCubePaletteDialogController C => (UgcCubePaletteDialogController)Controller;
    int Row => C.Native != null ? C.ShownRow : Rt.ToInt32(C.Host.Get(C.Host.Child("m_cubeList"), "selectedIndex"));
    protected override bool Ends(string name) => false;
    protected override void Fill() { base.Fill(); House.CanBuild(); }
    protected override void Show()
    {
        HouseStock.Give(House.Session.Housing, "<OwnerId>k__BackingField", 0L);
        House.Build(true);
        Call("TickCubePalette", 0.0);
        FrameClock.Give(C);     // the list starts the picture's timer, which else began by the PC's clock and ended by the frames
        House.Stock(C.Holder, 0, 0);
        C.RefreshCubeList(true);
    }
    // the build mode opens it again every frame
    public override void CloseAtOnce() { House.Build(false); base.CloseAtOnce(); }
    public override bool Ready => C is not { FocusActive: true } and not { TimerArmed: true };
    public override IEnumerable<(string, string)> State()
    {
        if (C is not { IsClosed: false }) yield break;
        yield return ("row", Row.ToString());
        yield return ("pieces", $"{C.Holder.Cubes.Count}, the first {(C.Holder.Cubes.Count > 0 ? C.Holder.Cubes[0].ItemId : 0)}");
        yield return ("held", $"{House.Session.CubeCraft.Current?.Item?.ItemId ?? 0}");
    }
    public override void Server(string what)
    {
        switch (what)
        {
            case "gives": House.Answer(C.Holder, Row); break;
            case "stocks": House.Stock(C.Holder, 0, 12); C.OnItemAdded(C.Holder.Cubes[0].ItemId, 9000, 0); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over piece 0; over piece 1; over piece 12; over type 1; over main; over sub; over order; over usable; over owned; over search; over magnifier; over picture; out",
        "click piece 1; server gives; out; click piece 12; server gives; over piece 12; out; click piece 3; click piece 4; server gives; out",
        "double piece 2; server gives; right piece 2; press piece 5; out; release; press piece 5; over piece 6; release; out",
        "wheel piece 1 1; wheel piece 1 3; wheel piece 1 -2; click down arrow; click up arrow; click track; pull thumb by 0,60; pull thumb by 0,-300; out",
        "click type 1; server gives; out; click type 2; server gives; out; click type 3; server gives; out; click type 4; out; click type 0; server gives; out",
        "click main; over choice 0; over choice 1; out; click choice 1; server gives; out; click sub; over choice 1; click choice 1; server gives; out",
        "click order; over choice 2; click choice 2; server gives; out; click order; click order; out; click order; click title; out",
        "click usable; server gives; out; click usable; server gives; click owned; out; click owned; server gives; server stocks; out; click owned; server gives; out",
        "click search; type bed; click magnifier; server gives; out; click search; key Backspace; key Enter; server gives; out; click search; key Escape; out",
        "click search; type zzzz; key Enter; out; click piece 0; out; reopen",
    };
    protected override string[] Habits => new[] { "server gives", "server gives", "click type 0", "click type 2", "wheel piece 1 2", "wheel piece 1 -3", "click down arrow", "click usable" };
}

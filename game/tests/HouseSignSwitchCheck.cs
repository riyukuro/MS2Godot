using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/house_sign_switch.tscn; args after `--`: --size WxH, --shot-dir DIR): sale signs and the name over the building
/// guide in a running HudScene while the option "Original windows" is turned on and off: the signs and the open one stay, in the other
/// form, and a sign that goes or comes afterwards does so in the form of the moment. Quits with 0 when all of it holds.
/// </summary>
public partial class HouseSignSwitchCheck : Node
{
    public override void _Ready()
    {
        var size = ProgressWindowCheck.Arg("--size")?.Split('x') is [var w, var h] ? new Vector2I(int.Parse(w), int.Parse(h)) : new Vector2I(1280, 720);
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new HouseSignSwitchDriver { Name = "HouseSignSwitchDriver" });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class HouseSignSwitchDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    readonly List<string> fails = new();
    HudScene hud;

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        bool original = Settings.OriginalInventory;
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        finally { Settings.OriginalInventory = original; }
        foreach (var f in fails) GD.Print("house sign switch: FAIL " + f);
        GD.Print("house sign switch: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    object Field(string name) => typeof(HudScene).GetField(name, Private)!.GetValue(hud);
    void Call(string name) => typeof(HudScene).GetMethod(name, Private, Type.EmptyTypes)!.Invoke(hud, null);
    /// <summary>What the option's row does.</summary>
    void Original(bool on) { Settings.OriginalInventory = on; Call("ShowNativeParts"); }
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    async Task Run()
    {
        await Frames(3);
        for (int i = 0; i < 1200 && (hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        for (int i = 0; i < 1200 && (Field("hudModel") as UiModel)?.ItemSlotSources == null; i++) await Frames(1);
        await Frames(120);
        GetViewport().Disable3D = true;
        Settings.OriginalInventory = false;
        for (int i = 0; i < 3000 && !Ms2Godot.Field.LoadComplete; i++) await Frames(1);
        // the day's first window opens by itself in the middle of the picture, over the signs
        typeof(HudScene).GetField("dailyAutoOpened", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, true);
        Call("CloseClosableDialogs");
        var house = new HouseStock();
        ((UiModel)Field("hudModel")).HasLocalPlayer = true;
        var c = (HouseMarkController)typeof(HudScene).GetMethod("HouseMark", Private)!.Invoke(hud, null);
        var at = GetViewport().GetVisibleRect().Size / UiScale.For(GetViewport().GetVisibleRect().Size);
        c.PcPosition = () => new Vec3(0, 0, 1000);
        c.Project = p => ((float)(at.X * (0.3 + p.X / 5000)), at.Y * 0.45f);
        c.IconState = g => (g, 0);
        c.SaleState = _ => (4, 1000);
        c.Address = g => new HouseMarkController.AddressArgs(0, "Map", "", "1,000", "", "For sale");
        c.PopupDuration = int.MaxValue;
        if ((bool)typeof(HudScene).GetProperty("DailyMissionOpen", Private)!.GetValue(hud)!) ((UiController)Field("dailyMission")).CloseAtOnce();
        using var none = await Empty();
        for (int g = 1; g <= 3; g++) c.Add(g, new Vec3(g == 1 ? 100 : g * 500, 0, 1000), true);
        c.InCubeMode = () => false;
        house.Session.CubeCraft.Set(1, 0, new CubeItemInfo { ItemId = 50200299 }, false);
        house.Session.CubeCraft.ModelAttached();
        house.Session.CubeCraft.CreateGuide(1, HouseStock.Own, new System.Numerics.Vector3(0, 0, 1000), default, 50200299);
        var bird = await Bird();
        using var first = await Look("engine", true);
        Original(true);
        using var movie = await Look("movie", false);
        Original(false);
        using var again = await Look("engine again", true);
        Check(bird is { Shown: true, Main.Length: > 0, Dirty: false }, "the guide's name is written");
        Check(Different(none, first, 0.7f) > 300, "the guide's name is drawn");
        Check(Field("birdHead") == bird && Field("houseMark") == c, "the controllers stayed");
        int wrong = Different(first, again);
        Check(wrong < 60, $"after two turns {wrong} pixels are not as they were");
        int own = Different(none, first), its = Different(none, movie), apart = Different(first, movie);
        GD.Print($"house sign switch: the signs cover {own} pixels, the movie's {its}, and {apart} differ");
        Check(own > 5000 && its > 5000 && apart < its / 4, "both forms show the signs at the same places");
        c.Clear();
        for (int g = 1; g <= 2; g++) c.Add(g, new Vec3(g == 1 ? 100 : g * 500, 0, 1000), true);
        using var fewer = await Look("one less", true);
        Original(true);
        c.Add(4, new Vec3(2000 * 0.9f, 0, 1000), true);
        using var other = await Look("one more", false);
        Check(Different(first, fewer) > 200, "a sign that goes is gone");
        Check(Different(movie, other) > 200, "a sign that comes is there");
        house.Session.CubeCraft.Set(0, 0, null, false);
        Original(false);
        c.Clear();
        await Frames(90);
        Check(c.Marks.Count == 0, "no sign is left");
    }

    async Task<BirdHeadController> Bird()
    {
        for (int i = 0; i < 60 && Field("birdHead") == null; i++) await Frames(1);
        var b = Field("birdHead") as BirdHeadController;
        Check(b != null, "the guide has a name");
        if (b == null) return null;
        var at = GetViewport().GetVisibleRect().Size / UiScale.For(GetViewport().GetVisibleRect().Size);
        b.Project = _ => (at.X * 0.75f, at.Y * 0.3f);
        return b;
    }

    async Task<Image> Empty()
    {
        await Frames(150);
        return await Shot("none");
    }

    /// <summary>The signs after a while, and that they are drawn in the form that is meant.</summary>
    async Task<Image> Look(string name, bool engine)
    {
        await Frames(150);
        Check(Field("houseSigns") != null == engine, $"{name}: the sale signs are {(engine ? "not " : "")}drawn by the engine");
        Check(Field("birdSigns") != null == engine, $"{name}: the guide's name is {(engine ? "not " : "")}drawn by the engine");
        var c = (HouseMarkController)Field("houseMark");
        foreach (var m in c.Marks.Values) Check(m.Visible, $"{name}: the sign of plot {m.Group} shows");
        return await Shot(name);
    }

    async Task<Image> Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        image.Convert(Image.Format.Rgb8);
        if (ProgressWindowCheck.Arg("--shot-dir") is { } dir) { Directory.CreateDirectory(dir); image.SavePng(Path.Combine(dir, name.Replace(' ', '-') + ".png")); }
        return image;
    }

    static int Different(Image a, Image b, float left = 0.29f)
    {
        byte[] x = a.GetData(), y = b.GetData();
        int n = 0, wide = a.GetWidth(), high = a.GetHeight();
        // where the signs stand: the bars, the chat and the guards who talk have a life of their own
        for (int row = high / 5; row < high * 55 / 100; row++)
            for (int i = (row * wide + (int)(wide * left)) * 3, end = (row * wide + wide * 4 / 5) * 3; i < end; i += 3)
                if (Math.Abs(x[i] - y[i]) + Math.Abs(x[i + 1] - y[i + 1]) + Math.Abs(x[i + 2] - y[i + 2]) > 90) n++;
        return n;
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Net;
using Ms2Godot.World;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/first_sign.tscn, needs the game data and a renderer) of the first gauge of a session over a head: the frame that asks
/// for it takes no picture that is still to be read. The gauge of a shield, of a pet that is tamed, over a tomb and the icon of an effect
/// come some frames later, with what they show by then, and none is lost. Quits with 0 when all hold, else 1.
/// </summary>
public partial class FirstSignCheck : Node3D
{
    const int Self = 5, Pet = 6;
    readonly List<string> fails = new();
    void Is(bool ok, string what) { if (!ok) fails.Add(what); }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "first sign: ok" : $"first sign: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Settings.OriginalInventory = false;
        var packs = PackSet.Shared(Settings.DataDir);
        var cam = new Camera3D { Compositor = Ms2Bloom.GammaOut() };
        AddChild(cam);
        cam.Current = true;
        var at = new Vector3(0, 0, -200);
        var root = new Node3D { Position = at };
        AddChild(root);
        var shields = new LiveShieldBars(packs) { SelfObjectId = () => Self, Viewer = () => root };
        shields.Resolve = id => id == Self ? new LiveShieldBars.Target(root, () => at, 0, () => default, () => 0) : null;
        var tamings = new LiveTamingBars(packs) { SelfObjectId = () => Self, Viewer = () => root };
        tamings.Resolve = id => id == Pet ? new LiveTamingBars.Target(root, () => at, () => false, () => 0f, 50, 0) : null;
        var icons = new LiveBuffBalloons(packs) { SelfObjectId = () => Self, Viewer = () => root };
        icons.Resolve = id => id == Self ? new LiveBuffBalloons.Target(root, () => at, true, () => default) : null;
        AddChild(shields);
        AddChild(tamings);
        AddChild(icons);
        await Settled();

        // each is asked for the first time, and asked again while its pictures are read
        var shield = shields.Of(Self);
        Is(shields.Signs.Unread, "the first shield did not wait: the check proves nothing");
        shield?.Set(100, 100);
        shield?.SetShown(true);
        shields.Of(Self)?.Change(40, 100);
        tamings.Sync(Pet, Self, 2000);
        Is(tamings.Signs.Unread, "the first tamed pet did not wait: the check proves nothing");
        tamings.Sync(Pet, Self, 3000);
        icons.Of(Self)?.Show(1, "icon", uint.MaxValue);
        Is(icons.Signs.Unread, "the first icon of an effect did not wait: the check proves nothing");
        Untaken("asks");
        for (int i = 0; i < 600 && (shields.Signs.Unread || tamings.Signs.Unread || icons.Signs.Unread); i++) await Frames(1);
        Untaken("shows");
        await Frames(3);
        Is(shields.Signs.Drawn && shields.Controller.Entities.TryGetValue(Self, out var s) && s.Active && s.Sign is ShieldSign && !s.Reopen && s.Cur == 40,
            "the shield that was asked for is not up");
        Is(tamings.Signs.Drawn && tamings.Controller.Entities.TryGetValue(Pet, out var t) && t.Active && t.Sign is TamingSign && !t.Reopen && t.Cur == 3000,
            "the gauge of the tamed pet is not up");
        Is(icons.Signs.Drawn && icons.Controller.Entities.TryGetValue(Self, out var b) && b.Active && b.Sign is EffectBalloonSign && !b.Reopen,
            "the icon of the effect is not up");

        // one that left its field before the pictures were there
        var gone = new CanvasLayer();
        AddChild(gone);
        int given = 0;
        var marks = new MarkSigns(gone, FieldContents.Ui(packs), _ => given++);
        marks.Start();
        Is(marks.Unread, "the first mark did not wait: the check proves nothing");
        gone.Free();
        await Frames(120);
        Is(!marks.Unread && given == 0, "a layer that is gone still waits, or got its signs");
        Untaken("ends");
    }

    void Untaken(string when)
    {
        Is(HeadSignArt.TakenUnread.Count == 0, $"the frame that {when} took pictures that were not read yet: {string.Join(", ", HeadSignArt.TakenUnread)}");
    }

    // the workers are done with the movies, as they are long before the first of these comes in the game
    async Task Settled()
    {
        ulong from = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - from < 3000) await Frames(1);
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}

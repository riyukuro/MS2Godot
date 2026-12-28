using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/highlight_menu.tscn, args as <see cref="WindowDriver"/>): the notice buttons over the bottom bar of a
/// HudScene without a session, by the numbers of a stand-in player.</summary>
public partial class HighlightMenuCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new HighlightMenuDriver { Name = "HighlightMenuDriver" }, "1280x720");
}

public partial class HighlightMenuDriver : WindowDriver
{
    protected override string Title => "notice buttons";
    readonly List<string> asked = new();
    MovieDialog Movie => Field<MovieDialog>("highlightMenuMovie");
    HighlightGameMenuController Menu => Field<HighlightGameMenuController>("highlightMenu");
    HighlightBar Bar => (Menu.Native as HighlightBarHost)?.Bar;

    /// <summary>The kinds as the controller would show them; its own look at the player, once a second, is held.</summary>
    void Show(int mask)
    {
        Menu.NowMs = () => 0;
        if (Menu.Native != null) Menu.Native.ShowKinds(mask);
        else Menu.Host.Invoke("setMenu", new object[] { HighlightGameMenuController.Kinds.Where((_, i) => (mask >> i & 1) != 0).ToArray() });
        shown = mask;
    }
    int shown;

    /// <summary>The middle of a kind's button: the same in the movie.</summary>
    Vector2 Button(int kind)
    {
        var bar = new HighlightBar();
        bar.Show(shown);
        var b = bar.ButtonRect(kind);
        return At(Movie, (b.X, b.Y, b.W, b.H));
    }

    const int Kinds = 6;

    /// <summary>The light behind a button turns: its corner of the screen is another one a moment later.</summary>
    async Task Turns(int kind)
    {
        const int half = 24, least = 40;
        const float seen = 0.06f;
        var at = Button(kind);
        var area = new Rect2I((int)at.X - half, (int)at.Y - half, 2 * half, 2 * half);
        using var before = GetViewport().GetTexture().GetImage();
        await Seconds(0.35);
        using var after = GetViewport().GetTexture().GetImage();
        int other = 0;
        for (int y = area.Position.Y; y < area.End.Y; y++)
            for (int x = area.Position.X; x < area.End.X; x++)
            {
                var (a, b) = (before.GetPixel(x, y), after.GetPixel(x, y));
                if (Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) > seen) other++;
            }
        GD.Print($"the light behind the button of {HighlightGameMenuController.Kinds[kind]}: {other} pixels changed");
        Check(other >= least, $"the light behind a button turns: {other} pixels changed, at least {least} wanted");
    }

    protected override async Task Walk()
    {
        bool native = !Settings.OriginalInventory;
        Check(Menu.Native != null == native, "the row is the chosen one");
        Menu.MenuAction = def => asked.Add(def.Name);
        Menu.ToggleDialog = id => asked.Add("window " + id);
        await Cost(() => Show(1 << HighlightGameMenuController.Inven), () => Show(0));
        Show(63);
        await Away();
        await Seconds(0.6);
        await Shot("all");
        await Turns(Kinds - 1);
        await Move(Button(1));
        await Seconds(0.8);
        await Shot("marked");
        Input.ParseInputEvent(new InputEventMouseButton { Position = Button(1), GlobalPosition = Button(1), ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
        await Seconds(0.4);
        await Shot("held");
        Check(asked.Count == 0, "a press does nothing before its release: " + string.Join(", ", asked));
        Input.ParseInputEvent(new InputEventMouseButton { Position = Button(1), GlobalPosition = Button(1), ButtonIndex = MouseButton.Left });
        await Seconds(0.2);
        Check(asked.Count == 1, "one click asks once: " + string.Join(", ", asked));
        await Move(Button(2));
        await Seconds(0.8);
        await Shot("bag marked");
        Show(1 | 1 << 3);
        await Away();
        await Seconds(0.6);
        await Shot("two");
        Show(0);
        await Seconds(0.3);
        await Shot("none");
        if (!native) return;
        Show(5);
        await Rests((Node)Movie.View.Native, () => ((IDrawn)Bar).Dirty);
        Settings.OriginalInventory = true;
        Call("ShowNativeParts");
        await Seconds(0.5);
        Check(Menu.Native == null && Movie.View.Native == null, "the option brings the original row at once");
        Menu.NowMs = () => Time.GetTicksMsec();
        Menu.Level = () => 50;
        Menu.StatPointsLeft = () => 3;
        await Seconds(1.5);
        await Shot("original");
        Settings.OriginalInventory = false;
        Call("ShowNativeParts");
        Check(await Until(() => Bar is { Mask: not 0 }), "and ours is back with what there is to do");
        await Shot("back");
    }
}

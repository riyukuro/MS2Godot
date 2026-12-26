using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/phone_system_menu.tscn, args as <see cref="WindowDriver"/>; the density and the safe edges come from
/// MS2_TOUCH_DPI and MS2_TOUCH_SAFE): the Esc menu's page for a phone, measured in each state and pressed.</summary>
public partial class PhoneSystemMenuCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new PhoneSystemMenuDriver { Name = "PhoneSystemMenuDriver" }, "3120x1440");
}

public partial class PhoneSystemMenuDriver : WindowDriver
{
    protected override string Title => "phone system menu";
    protected override bool Fingers => true;
    readonly List<string> asked = new();
    MovieDialog Movie => Field<MovieDialog>("systemMenuMovie");
    SystemMenuController Menu => Field<SystemMenuController>("systemMenu");
    PhoneSystemMenuCanvas Canvas => Movie?.View?.Native as PhoneSystemMenuCanvas;
    PhoneSystemMenuWindow Win => Canvas?.Window;

    void Open(bool leave, int channels, string leaveText = null)
    {
        MapType(leave);
        Call("OpenSystemMenu");
        SystemMenuDriver.Fill(Menu, asked, channels, leaveText);
    }

    protected override async Task Walk()
    {
        await Seconds(5);       // the name of the map stands over every window for a while
        await Pictures();
        await Cost(() => Open(false, 14), () => Menu.CloseAtOnce());
        await LeavesNothing("Esc menu", () => { Open(false, 14); return Menu; }, () => Menu.Close());
        Open(false, 14);
        await Seconds(0.8);
        Check(Win != null, "the phone's page opens");
        if (Win == null) return;
        foreach (var name in Canvas.Set.Art.Missing) Check(false, "no picture for " + name);
        await Look("open", Win, Canvas.Set);
        await Tap(Win, Win.Channels, "channel 5", 2);
        Check(asked.SequenceEqual(new[] { "channel 5" }), "two taps ask once: " + string.Join("; ", asked));
        await Look("picked", Win, Canvas.Set);
        Menu.CloseAtOnce();
        Open(true, 60, "Leave the dungeon and go back to the town you came from");
        await Seconds(0.8);
        await Look("leave", Win, Canvas.Set);
        await Tap(Win, Win.Channels, "channel 60");
        Check(asked.SequenceEqual(new[] { "channel 60" }), "the last channel is asked for: " + string.Join("; ", asked));
        await Look("last", Win, Canvas.Set);
        for (int i = 0; i < 600 && Win.Counting; i++) await Frames(1);
        await Rests(Canvas, () => Win.Dirty);
        foreach (bool original in new[] { true, false })
        {
            Settings.OriginalInventory = original;
            Call("ShowNativeParts");
            await Seconds(1);
            Check(Menu != null && Menu.Native == null == original, "the option changes the open menu at once");
        }
        Check(Win?.Menu.Channels.Count == 60, "with all its channels");
        await Look("again", Win, Canvas.Set);
        Settings.StreamerMode = true;
        await Seconds(0.5);
        await Look("streamer", Win, Canvas.Set);
        Settings.StreamerMode = false;
        await Seconds(0.5);
        await Tap(Win, Win.Lines, "Resume");
        Check(await Until(() => Menu == null), "back to the game closes it");
        Open(false, 3);
        await Seconds(0.8);
        await Tap(Win, Win.Lines, "Exit", 2);
        await Seconds(0.5);
        Check(MessageBoxQueue.Current() != null && Menu == null, "the way out of the game asks first, a double tap too, and the page is gone");
        await Shot("exit");
        await Press(Key.Escape);
        await Seconds(0.5);
        Check(MessageBoxQueue.IsIdle, "one box, and Escape is no");
    }

    protected override async Task Looks()
    {
        Open(true, 60);
        await Seconds(0.8);
        await Look("leave", Win, Canvas.Set);
        Menu.CloseAtOnce();
    }
}

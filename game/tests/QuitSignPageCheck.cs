using System;
using System.Threading;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/quit_sign_page.tscn, a display and either --render-thread): the game ends while a worker makes the next page of the
/// signs over the heads (<see cref="Ui.Native.SignSheet"/>), which waits for the render thread. The quit waits for it
/// (<see cref="EngineCalls.Close"/>) and must keep that thread answering. The first sign is asked for in the frame of the quit. It looks for
/// a quit that hangs; one that does not wait for the page was not seen to fail here in twelve runs, the page is made too fast. Quits
/// with 0; a quit that has not ended after <see cref="Most"/> is stopped with a FAIL line.
/// </summary>
public partial class QuitSignPageCheck : Node
{
    static readonly TimeSpan Most = TimeSpan.FromSeconds(20);

    public override void _Ready()
    {
        using var picture = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        var source = ImageTexture.CreateFromImage(picture);
        if (Ui.Native.SignSheet.Take(source, new Rect2(0, 0, 32, 32)).Page == null) Console.WriteLine("quit while a sign page is made: FAIL no page");
        // no engine call from here: the main thread hangs when this speaks
        new Thread(static () =>
        {
            Thread.Sleep(Most);
            Console.WriteLine($"quit while a sign page is made: FAIL the quit has not ended after {Most.TotalSeconds:0} s");
            Console.Out.Flush();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }) { IsBackground = true }.Start();
        GetTree().Quit();
    }
}

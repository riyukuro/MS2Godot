using Godot;

namespace Ms2Godot;

/// <summary>Whether a pass's target is drawn in the frame the render thread is drawing, kept on the render thread.
/// The main thread changes a pass's state while the render thread is still drawing the previous frame (a separate render
/// thread), so a flag set on the main thread reaches that frame too, whose commands still have the target idle and not drawn;
/// read there, the target's old (empty) contents go into the picture. Set through the server's command queue, this flag
/// changes between the same commands that turn the target's drawing on and off. With no separate render thread the call
/// runs at once. The calls are made once.
/// <see cref="Kept"/> stays set after the target stops being drawn, until the pass gives its full-size buffers back: what the
/// reader made for the pass (Ms2Bloom's copies) is kept and freed with them, not at each switch.</summary>
public sealed class PassDrawnFlag
{
    volatile bool drawn, kept;
    readonly Callable on, off, drop;

    public PassDrawnFlag()
    {
        on = Callable.From(On);
        off = Callable.From(Off);
        drop = Callable.From(Drop);
    }

    void On() => drawn = kept = true;
    void Off() => drawn = false;
    void Drop() => kept = false;

    /// <summary>Render thread: whether the target is drawn in this frame.</summary>
    public bool Drawn => drawn;

    /// <summary>Render thread: whether the pass holds its full-size buffers, drawn in this frame or not.</summary>
    public bool Kept => kept;

    /// <summary>Main thread, after the commands that make the target drawn (size, update mode).</summary>
    public void QueueOn() => RenderingServer.CallOnRenderThread(on);

    /// <summary>Main thread, before the commands that stop the target being drawn (update mode).</summary>
    public void QueueOff() => RenderingServer.CallOnRenderThread(off);

    /// <summary>Main thread, off already: the pass gives its buffers back (idle size) or leaves the tree.</summary>
    public void QueueDrop() => RenderingServer.CallOnRenderThread(drop);
}

using System;
using System.Collections.Generic;
using Godot;

// C# dispose race: for a few ms each frame the main thread makes a small Image, sends it to a texture and disposes it
// at once. With the separate render thread the queued update command holds its own reference to the Image, which the
// render thread drops after the upload. Dispose used to drop the C# reference first and only then read the object's
// C# binding to free its GCHandle: when the render thread dropped the last reference in between, Dispose read freed
// memory and freed the GCHandle a second time, and the runtime later gave that handle to two objects. Each frame also
// makes new C# Nodes and reads each one back through the engine: a Node whose handle was taken over comes back as
// another object or throws InvalidCastException; a crash is also a failure. Quits after Frames frames, exit code 3 when
// any read came back wrong.
public partial class Main : Node
{
    const int Textures = 4, NodesPerFrame = 300, Frames = 1800;
    const double BurstMs = 8;
    readonly List<ImageTexture> textures = new();
    readonly Random rng = new(1);
    List<Node> nodes = new();
    Node holder;
    int frame, wrong, thrown;
    long updates;

    public override void _Ready()
    {
        for (int i = 0; i < Textures; i++)
            textures.Add(ImageTexture.CreateFromImage(Image.CreateEmpty(4, 4, false, Image.Format.Rgba8)));
        holder = new Node();
        AddChild(holder);
    }

    public override void _Process(double delta)
    {
        frame++;
        long end = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(BurstMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        int k = 0;
        while (System.Diagnostics.Stopwatch.GetTimestamp() < end)
        {
            var image = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
            textures[k % Textures].Update(image);
            System.Threading.Thread.SpinWait(rng.Next(0, 400));
            image.Dispose();
            k++;
        }
        updates += k;
        foreach (var n in nodes) n.Free();
        nodes = new List<Node>(NodesPerFrame);
        for (int i = 0; i < NodesPerFrame; i++)
        {
            var n = new Node();
            holder.AddChild(n);
            nodes.Add(n);
        }
        for (int i = 0; i < NodesPerFrame; i++)
        {
            try
            {
                if (!ReferenceEquals(holder.GetChild(i), nodes[i])) wrong++;
            }
            catch (InvalidCastException) { thrown++; }
        }
        if (frame == Frames)
        {
            GD.Print($"HANDLES frames={frame} updates={updates} wrong={wrong} cast_errors={thrown}");
            GetTree().Quit(wrong + thrown == 0 ? 0 : 3);
        }
    }
}

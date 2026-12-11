using System;
using System.Collections.Generic;
using Ms2.Formats.Model;

namespace Ms2.Formats.World;

/// <summary>
/// The raster's lamp lights: every lamp and glowing object the field's own lights leave free (<see cref="NightLamps.Free"/>)
/// as the path tracer's physical light (<see cref="NightLamps.Emitter"/>: the sphere of the lamp's lit parts, inverse square
/// outside it, the engine's omni range window), in a table the field shader reads (ms2_lamps.gdshaderinc), and a grid over
/// the field's ground whose cells name the <see cref="Slots"/> lamps that light the cell's centre most. A ground pixel takes
/// the lamps of its cell, so every draw is lit by the lamps nearest to it however many the field has, at a fixed cost per
/// pixel (a cell fetch and up to <see cref="Slots"/> lamps), with no light rows of the field's 24 taken.
/// <para>Positions are Godot's y-up space (x, z, -y of the field's z-up); the grid lies on x and z.</para>
/// <para>The raster's form is weaker than the tracer's only in reach (<see cref="Reach"/>) and in how many lamps a cell
/// takes; inside that reach the light at a point is the tracer's.</para>
/// </summary>
public sealed class LampGrid
{
    /// <summary>The lamps a grid cell names (one texel's four bytes).</summary>
    public const int Slots = 4;
    /// <summary>A cell names a lamp by its table index plus one in a byte (0: none).</summary>
    public const int MaxLamps = 255;
    /// <summary>The grid's most cells on a side, and its smallest cell (field units, the ground blocks' 150 less a third).</summary>
    public const int MaxSide = 256;
    public const float MinCell = 100f;
    /// <summary>The raster's longest lamp reach (field units): the tracer's reach ends at 1/1024 of white, kilometres for a
    /// bright lamp; past this the light is under the night ambient's step and the window has taken it to 0.</summary>
    public const float Reach = 1500f;

    /// <summary>A lamp's raster light: its place (y-up), reach (field units), the brightness it gives a white surface facing it
    /// one field unit away (linear rgb, at full night: the tracer's energy over metres per unit squared) and the radius of
    /// its lit parts' sphere, inside which the light is flat.</summary>
    public readonly record struct Light(Vec3 At, float Range, float R, float G, float B, float Size);

    public readonly List<Light> Lights = new();
    /// <summary>The grid's corner (x, z), cell size and cell counts; <see cref="Cells"/> holds <see cref="Slots"/> bytes a
    /// cell, row by row (z), each a lamp index plus one, brightest first, 0 after the last.</summary>
    public float X0, Z0, Cell = MinCell;
    public int Nx, Nz;
    public byte[] Cells = Array.Empty<byte>();
    /// <summary>Lamps left out: no lit parts' size or emission known (no tracer light either), or past <see cref="MaxLamps"/>.</summary>
    public int Dropped;
    /// <summary>The lamp each of <see cref="Lights"/> is (same index).</summary>
    public readonly List<NightLamps.Lamp> Lamps = new();
    /// <summary>The lights whose lit parts fade on their controllers over the scene time (<see cref="NightLamps.GlowCycle"/>,
    /// not frozen: a traffic signal's lenses), which <see cref="CycleAt"/> follows each frame as the tracer's do.</summary>
    public readonly List<int> Cycling = new();

    /// <summary>Field z-up to Godot y-up, as FieldBuilder.ToGodotPoint maps it.</summary>
    public static Vec3 YUp(Vec3 p) => new(p.X, p.Z, -p.Y);

    /// <summary>The grid of <paramref name="free"/> (the lamps the field's own lights leave, <see cref="NightLamps.Free"/>), at
    /// most <see cref="MaxLamps"/> of them (spread by power, <see cref="NightLamps.SpreadByPower"/>). A lamp whose lit parts
    /// fade (<see cref="NightLamps.GlowCycle"/>) reaches as far as with every part lit, as the tracer's; a frozen one (a static
    /// entity's controllers) gives what its parts show at <paramref name="frozenAt"/>, the others go into <see cref="Cycling"/>.</summary>
    public static LampGrid Build(List<NightLamps.Lamp> free, float frozenAt = -1f)
    {
        var g = new LampGrid();
        var pick = free.Count > MaxLamps ? NightLamps.SpreadByPower(free, MaxLamps) : free;
        g.Dropped = free.Count - pick.Count;
        foreach (var lamp in pick)
        {
            // metres per unit 1: the energy is then per field unit squared, the reach in field units (both scale out)
            if (NightLamps.Emitter(lamp, 1.0, 1f) is not { } t) { g.Dropped++; continue; }
            float e = (float)t.Energy;
            g.Lights.Add(new Light(YUp(lamp.Head), (float)Math.Min(t.Range, Reach), t.Colour[0] * e, t.Colour[1] * e, t.Colour[2] * e,
                lamp.Size));
            g.Lamps.Add(lamp);
        }
        // the cells rank every lamp by its light with every part lit; a cycling one then gives what its parts show
        g.Place();
        for (int i = 0; i < g.Lights.Count; i++)
        {
            if (g.Lamps[i].Cycle is not { } cycle) continue;
            if (!cycle.Frozen) { g.Cycling.Add(i); continue; }
            var (r, gr, b) = g.CycleAt(i, frozenAt);
            g.Lights[i] = g.Lights[i] with { R = r, G = gr, B = b };
        }
        return g;
    }

    /// <summary>What light <paramref name="i"/> gives (<see cref="Light"/>'s brightness) at scene time
    /// <paramref name="time"/> (seconds) when its lamp's lit parts fade on their controllers: the tracer's energy of what
    /// those parts emit then (<see cref="NightLamps.GlowCycle.EmitAt"/>, <see cref="NightLamps.Power"/>, as FieldLights.CycleLamp
    /// sets the tracer's light) times its colour; 0 while every part is dark.</summary>
    public (float R, float G, float B) CycleAt(int i, float time)
    {
        var lamp = Lamps[i];
        Span<float> e = stackalloc float[3], c = stackalloc float[3];
        lamp.Cycle.EmitAt(time, e);
        float k = (float)NightLamps.Power(e, lamp.Size > 0 ? lamp.LitSurface : 0, 1.0, 1f, NightLamps.TracedScale, c);
        return (c[0] * k, c[1] * k, c[2] * k);
    }

    /// <summary>The light lamp <paramref name="l"/> gives a white surface at <paramref name="p"/> facing <paramref name="n"/>
    /// (unit), linear, at full night: the tracer's omni light (decay 2, the light's size as its flat core,
    /// (1 - (d / range)^4)^2 window). ms2_lamps.gdshaderinc's ms2_lamp_at is this.</summary>
    public static (float R, float G, float B) At(in Light l, Vec3 p, Vec3 n)
    {
        float tx = (float)(l.At.X - p.X), ty = (float)(l.At.Y - p.Y), tz = (float)(l.At.Z - p.Z);
        float d2 = tx * tx + ty * ty + tz * tz, r2 = l.Range * l.Range;
        if (d2 >= r2) return (0, 0, 0);
        float x = d2 / r2, w = 1f - x * x;
        float ndl = MathF.Max(tx * (float)n.X + ty * (float)n.Y + tz * (float)n.Z, 0f) / MathF.Max(MathF.Sqrt(d2), 1e-6f);
        float k = w * w * ndl / MathF.Max(d2, l.Size * l.Size);
        return (l.R * k, l.G * k, l.B * k);
    }

    /// <summary>What a lamp gives the ground straight below it <paramref name="h"/> away horizontally, at the lamp's height
    /// left out (the cell pick's score: the brightest, so the nearest of equal lamps).</summary>
    static float Score(in Light l, float h)
    {
        if (h >= l.Range) return 0;
        float x = h * h / (l.Range * l.Range), w = 1f - x * x;
        return MathF.Max(l.R, MathF.Max(l.G, l.B)) * w * w / MathF.Max(h * h, l.Size * l.Size);
    }

    /// <summary>The lamps of the cell holding (<paramref name="x"/>, <paramref name="z"/>) (y-up), table indices brightest first;
    /// empty outside the grid.</summary>
    public List<int> CellAt(double x, double z)
    {
        var list = new List<int>();
        int cx = (int)Math.Floor((x - X0) / Cell), cz = (int)Math.Floor((z - Z0) / Cell);
        if (cx < 0 || cz < 0 || cx >= Nx || cz >= Nz) return list;
        for (int s = 0; s < Slots; s++)
        {
            int id = Cells[(cz * Nx + cx) * Slots + s];
            if (id == 0) break;
            list.Add(id - 1);
        }
        return list;
    }

    // the grid over every lamp's reach, its cells filled with the brightest lamps reaching them
    void Place()
    {
        if (Lights.Count == 0) return;
        double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
        foreach (var l in Lights)
        {
            x0 = Math.Min(x0, l.At.X - l.Range); x1 = Math.Max(x1, l.At.X + l.Range);
            z0 = Math.Min(z0, l.At.Z - l.Range); z1 = Math.Max(z1, l.At.Z + l.Range);
        }
        Cell = (float)Math.Max(MinCell, Math.Max(x1 - x0, z1 - z0) / MaxSide);
        X0 = (float)x0; Z0 = (float)z0;
        Nx = Math.Clamp((int)Math.Ceiling((x1 - x0) / Cell), 1, MaxSide);
        Nz = Math.Clamp((int)Math.Ceiling((z1 - z0) / Cell), 1, MaxSide);
        Cells = new byte[Nx * Nz * Slots];
        var scores = new float[Nx * Nz * Slots];
        for (int i = 0; i < Lights.Count; i++)
        {
            var l = Lights[i];
            int ax = Math.Max(0, (int)Math.Floor((l.At.X - l.Range - X0) / Cell)), bx = Math.Min(Nx - 1, (int)Math.Floor((l.At.X + l.Range - X0) / Cell));
            int az = Math.Max(0, (int)Math.Floor((l.At.Z - l.Range - Z0) / Cell)), bz = Math.Min(Nz - 1, (int)Math.Floor((l.At.Z + l.Range - Z0) / Cell));
            for (int cz = az; cz <= bz; cz++)
            for (int cx = ax; cx <= bx; cx++)
            {
                // reaches the cell: its nearest point within range
                double nx = Math.Clamp(l.At.X, X0 + cx * Cell, X0 + (cx + 1) * Cell), nz = Math.Clamp(l.At.Z, Z0 + cz * Cell, Z0 + (cz + 1) * Cell);
                if ((nx - l.At.X) * (nx - l.At.X) + (nz - l.At.Z) * (nz - l.At.Z) >= (double)l.Range * l.Range) continue;
                double mx = X0 + (cx + 0.5) * Cell - l.At.X, mz = Z0 + (cz + 0.5) * Cell - l.At.Z;
                float s = Score(l, (float)Math.Sqrt(mx * mx + mz * mz));
                // the cell's own ranking holds a lamp that reaches the cell but not its centre too (s 0, last)
                s = MathF.Max(s, 1e-30f);
                int at = (cz * Nx + cx) * Slots;
                int k = Slots;
                while (k > 0 && (Cells[at + k - 1] == 0 || scores[at + k - 1] < s)) k--;
                if (k >= Slots) continue;
                for (int j = Slots - 1; j > k; j--) { Cells[at + j] = Cells[at + j - 1]; scores[at + j] = scores[at + j - 1]; }
                Cells[at + k] = (byte)(i + 1);
                scores[at + k] = s;
            }
        }
    }
}

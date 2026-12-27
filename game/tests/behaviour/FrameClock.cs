using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// The time both forms of a window live in: the frames of the run, 60 a second, never the PC's clock. A double click, a move
/// waiting for the server and a cooldown then take as long in a slow run as in a fast one.
/// </summary>
public static class FrameClock
{
    static readonly long begin = System.Environment.TickCount64;
    static readonly HashSet<string> names = new() { "Clock", "ClockMs", "NowMs", "NowMsec", "Now", "TickMs", "Ticks", "TickCount", "Milliseconds" };
    const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static long Now => begin + (long)Engine.GetProcessFrames() * 1000 / 60;

    /// <summary>Every movie opened from now on counts its time by it, and the game asks by it what the mouse is over.</summary>
    public static void Movies()
    {
        Ms2.Avm2.Flash.Player.TestClock = _ => () => Now;
        Ms2Godot.Ui.As3View.MouseTestClock = () => (ulong)Now;
    }

    /// <summary>The clocks of a controller or window, and of what it holds itself, read it.</summary>
    public static void Give(object o) => Give(o, 2, new HashSet<object>(ReferenceEqualityComparer.Instance));

    static void Give(object o, int down, HashSet<object> seen)
    {
        if (o == null || o is Delegate or string or IEnumerable or GodotObject || o.GetType().IsValueType || !seen.Add(o)) return;
        if (o.GetType().Namespace?.StartsWith("Ms2.Ui", StringComparison.Ordinal) != true) return;
        for (var t = o.GetType(); t != null && t != typeof(object); t = t.BaseType)
        {
            foreach (var p in t.GetProperties(Own | BindingFlags.DeclaredOnly).Where(p => names.Contains(p.Name) && p.CanWrite))
                if (As(p.PropertyType) is { } clock) p.SetValue(o, clock);
            foreach (var f in t.GetFields(Own | BindingFlags.DeclaredOnly))
            {
                if (names.Contains(f.Name) && !f.IsInitOnly && As(f.FieldType) is { } clock) f.SetValue(o, clock);
                else if (down > 0 && !f.FieldType.IsValueType) Give(f.GetValue(o), down - 1, seen);
            }
        }
    }

    static Delegate As(Type t) =>
        t == typeof(Func<long>) ? new Func<long>(() => Now) :
        t == typeof(Func<ulong>) ? new Func<ulong>(() => (ulong)Now) :
        t == typeof(Func<int>) ? new Func<int>(() => unchecked((int)Now)) :
        t == typeof(Func<uint>) ? new Func<uint>(() => unchecked((uint)Now)) :
        t == typeof(Func<double>) ? new Func<double>(() => Now / 1000.0) : null;      // the windows' double clocks count seconds
}

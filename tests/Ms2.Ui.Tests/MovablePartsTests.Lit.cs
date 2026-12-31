using System.Reflection;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the mouse comes over with the button held on another part of the window.</summary>
public abstract partial class MovablePartsTests
{
    sealed record Spot(object Hit, string Part, double X, double Y, double Width, double Height)
    {
        public (double X, double Y) Middle => (Math.Floor(X + Width / 2), Math.Floor(Y + Height / 2));
    }

    static readonly FieldInfo WindowOf = typeof(NativeWindowHost).GetField("window", BindingFlags.Instance | BindingFlags.NonPublic);

    static object HoverOf(INativeWindow w)
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (var t = w.GetType(); t != null; t = t.BaseType)
        {
            if (t.GetProperty("Hover", All) is { } p) return p.GetValue(w);
            if (t.GetField("hover", All) is { } f) return f.GetValue(w);
        }
        return null;
    }

    /// <summary>The scroll bars a window keeps, also those inside a part of it.</summary>
    static IEnumerable<ListScroll> BarsOf(object o, int depth = 0)
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var t = o.GetType(); t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(All))
            {
                if (f.FieldType.IsPrimitive || f.FieldType == typeof(string) || f.FieldType.Namespace?.StartsWith("Ms2.Ui") != true && !f.FieldType.IsArray) continue;
                if (f.GetValue(o) is not { } v) continue;
                if (v is ListScroll s) yield return s;
                else if (v is ListScroll[] many) foreach (var m in many) { if (m != null) yield return m; }
                else if (depth == 0 && v is not (UiController or UiModel or INativeWindow or Array or Delegate)) foreach (var m in BarsOf(v, 1)) yield return m;
            }
    }

    static IEnumerable<AsDisplayObject> Below(AsDisplayObject o)
    {
        yield return o;
        if (o is AsContainer c) foreach (var k in c.Children.ToArray()) foreach (var d in Below(k)) yield return d;
    }

    /// <summary>Each list has more than it shows: its bar gets a thumb.</summary>
    static int Lengthen(Shown s, INativeWindow w)
    {
        int n = 0;
        if (w != null) foreach (var b in BarsOf(w).Distinct().ToList()) { try { b.SetRows(20, 8); n++; } catch (Exception) { } }
        else
            foreach (var d in Below((AsDisplayObject)s.H.Entity).Where(UiScrollPolicy.IsScrollBar).ToList())
                try { s.H.Invoke(d, "setScrollProperties", 8.0, 0.0, 12.0); s.H.Set(d, "enabled", true); n++; } catch (Exception) { }
        s.Wait(3);
        return n;
    }

    static List<Spot> SpotsOf(Shown s, INativeWindow w)
    {
        var test = w.GetType().GetMethod("HitTest", [typeof(double), typeof(double)]);
        if (test == null) return null;
        var found = new Dictionary<object, Spot>();
        for (int y = 2; y < s.C.WindowClampHeight(); y += 4)
            for (int x = 2; x < s.C.WindowClampWidth(); x += 4)
            {
                object h = test.Invoke(w, [(double)x, (double)y]);
                string part = h?.GetType().GetProperty("Part")?.GetValue(h)?.ToString();
                if (part is null or "None") continue;
                if (h.GetType().GetProperty("Part").GetValue(h) is 0) continue;
                found[h] = !found.TryGetValue(h, out var b) ? new(h, part, x, y, 0, 0)
                    : b with { X = Math.Min(b.X, x), Width = Math.Max(b.X + b.Width, x) - Math.Min(b.X, x), Height = y - b.Y };
            }
        return found.Values.Where(b => test.Invoke(w, [b.Middle.X, b.Middle.Y]).Equals(b.Hit)).GroupBy(b => b.Part).SelectMany(g => g.Take(2)).ToList();
    }

    // a thumb of the movie's may be shorter than ours
    static double HeldY(Spot b) => b.Height > 30 && b.Width < 24 ? b.Y + 10 : b.Middle.Y;

    static INativeWindow WindowIn(Shown s) => s.Window == null ? null : (INativeWindow)WindowOf.GetValue(s.Window);
    static object HitAt(INativeWindow w, (double X, double Y) at) => w.GetType().GetMethod("HitTest", [typeof(double), typeof(double)]).Invoke(w, [at.X, at.Y]);
    static bool OfBar(string part) => part.EndsWith("Up") || part.EndsWith("Down") || part.EndsWith("Track") || part.EndsWith("Thumb");
    static string LookOf(Shown s, Spot b) => PartLooks.OfMovie(s.H, (b.X - 3, b.Y - 3, b.Width + 6, b.Height + 6));

    /// <summary>The parts the movie draws another way with the mouse over them, and how each looks at rest.</summary>
    static Dictionary<Spot, string> Lights(Shown movie, List<Spot> spots)
    {
        var lights = new Dictionary<Spot, string>();
        foreach (var b in spots)
        {
            movie.H.Player.MouseMove(1, 1); movie.Wait(12);
            string rest = LookOf(movie, b);
            movie.H.Player.MouseMove(movie.At.X + b.Middle.X, movie.At.Y + b.Middle.Y); movie.Wait(12);
            if (LookOf(movie, b) != rest) lights[b] = rest;
        }
        return lights;
    }

    /// <summary>The parts of <paramref name="lights"/> that light up while <paramref name="held"/> is held.</summary>
    HashSet<Spot> LitWhileHeld(Row row, bool native, Spot held, Dictionary<Spot, string> lights)
    {
        var lit = new HashSet<Spot>();
        if (Open(row, native) is not { } s) return lit;
        var w = native ? WindowIn(s) : null;
        Lengthen(s, w);
        var (at, p) = (s.At, s.H.Player);
        p.MouseMove(at.X + held.Middle.X, at.Y + HeldY(held)); s.Wait(3);
        p.MouseButton(true); s.Wait(4);
        try
        {
        string grip = native ? "" : LookOf(s, held);
        foreach (var b in lights.Keys.Where(b => b.Part != held.Part))
        {
            if (s.Gone) break;
            at = s.At;
            p.MouseMove(at.X + b.Middle.X, at.Y + b.Middle.Y); s.Wait(12);
            // a window that is taken along leaves nothing under the mouse; a list that went along has another part there
            if (native ? s.At != at || Equals(HoverOf(w), HitAt(w, b.Middle)) : LookOf(s, b) != lights[b]) lit.Add(b);
        }
        if (!native && held.Part.EndsWith("Thumb") && !s.Gone)
        {
            p.MouseMove(s.At.X + held.Middle.X - 60, s.At.Y + HeldY(held)); s.Wait(12);
            TestContext.Out.WriteLine($"{row}: {held.Part} held {grip}, with the mouse off it {LookOf(s, held)}");
        }
        return lit;
        }
        finally { p.MouseButton(false); s.H.PointerGone(); p.CancelDrag(); }      // the pointer is one for all windows of a thread
    }

    /// <summary>A part that is held (a scroll thumb, a text field, a figure that turns) keeps no other part from lighting up under the mouse: the
    /// original's parts each follow the mouse by themselves. A part of a scroll bar moves its thumb when it is pressed, so the thumb is left out there.</summary>
    [Test, GameData]
    public void APartLightsUpWhileAnotherIsHeld() => Sweep(r => r.Native && (r.Moves != "part" || r.Controller == "Messenger"), 1, (row, bad) =>
    {
        if (Open(row, true) is not { } ours || WindowIn(ours) is not { } w) return false;
        Lengthen(ours, w);
        if (SpotsOf(ours, w) is not { } spots || Open(row, false) is not { } movie) return false;
        Lengthen(movie, null);
        var lights = Lights(movie, spots);
        foreach (var held in spots.GroupBy(b => b.Part).Select(g => g.First()))
        {
            var dark = LitWhileHeld(row, false, held, lights).Except(LitWhileHeld(row, true, held, lights))
                .Where(b => !(OfBar(held.Part) && b.Part.EndsWith("Thumb"))).Select(b => b.Hit).ToList();
            if (dark.Count > 0) bad.Add($"with {held.Hit} held these stay dark: {string.Join(", ", dark)}");
        }
        return true;
    });

    /// <summary>The same for every list a window keeps, also those that show only at times.</summary>
    [Test, GameData]
    public void APartLightsUpWhileAnyListIsPulled() => Sweep(r => r.Native && (r.Moves != "part" || r.Controller == "Messenger"), 1, (row, bad) =>
    {
        if (Open(row, true) is not { } s || WindowIn(s) is not { } w) return false;
        Lengthen(s, w);
        if (SpotsOf(s, w) is not { } spots) return false;
        var bars = BarsOf(w).Distinct().ToList();
        for (int i = 0; i < bars.Count; i++)
        {
            w.MouseMove(1, 1);
            bars[i].Press(ScrollPart.Thumb, bars[i].ThumbY + 1);
            if (!bars[i].Dragging) continue;
            var dark = new List<object>();
            foreach (var b in spots.Where(b => !OfBar(b.Part)))
            {
                w.MouseMove(b.Middle.X, b.Middle.Y);
                // the list went along: another row may be there now
                object now = HitAt(w, b.Middle);
                if (!Equals(HoverOf(w), now)) dark.Add(now);
            }
            bars[i].Release();
            if (dark.Count > 0) bad.Add($"with the thumb of list {i} held these stay dark: {string.Join(", ", dark.Distinct())}");
        }
        return bars.Count > 0;
    });

    static bool Lit(INativeWindow w) => HoverOf(w) is { } h && (h is int kind ? kind >= 0 : Convert.ToInt32(h is Enum ? h : h.GetType().GetProperty("Part")?.GetValue(h) ?? 0) != 0);

    /// <summary>With a part held, the ones the mouse could not press stay dark and without a tooltip: those under another window, and for a
    /// finger that wanders all but the held one. Where the mouse is on the window again they light up.</summary>
    [Test, GameData]
    public void WhatTheMouseCannotPressStaysDark() => Sweep(r => r.Native && (r.Moves != "part" || r.Controller == "Messenger"), 8, (row, bad) =>
    {
        if (Open(row, true) is not { } s || WindowIn(s) is not { } w) return false;
        Lengthen(s, w);
        if (SpotsOf(s, w) is not { } spots) return false;
        var p = s.H.Player;
        var tips = 0;
        var call = p.External;
        p.External = (name, args) => { if (name == "Tooltip" && args is ["createTooltip", ..]) tips++; return call?.Invoke(name, args); };
        bool seen = false;
        foreach (var held in spots.Where(b => !b.Part.Contains("Bar")).GroupBy(b => b.Part).Select(g => g.First()))
        {
            if (s.Gone || s.C.IsClosed) break;
            var at = s.At;
            void To(Spot b, bool covered = false) => p.MouseMove(at.X + b.Middle.X, at.Y + (b == held ? HeldY(b) : b.Middle.Y), covered);
            p.ByFinger = false;
            // a place of the window that lets the mouse through lights nothing up, held or not
            var others = spots.Where(b => b.Part != held.Part).Where(b => { To(b); return s.At == at && Equals(HoverOf(w), HitAt(w, b.Middle)); }).ToList();
            To(held);
            // a list that went on under an earlier press has another part there by now
            if (!Equals(HitAt(w, (held.Middle.X, HeldY(held))), held.Hit)) continue;
            p.MouseButton(true);
            if (w.Pressing && s.At == at)
            {
                foreach (var b in others)
                {
                    if (s.Gone || !w.Pressing || s.At != at) break;
                    seen = true;
                    tips = 0;
                    To(b, covered: true);
                    if (Lit(w)) bad.Add($"with {held.Hit} held, {b.Hit} is {HoverOf(w)} under another window");
                    if (tips > 0) bad.Add($"with {held.Hit} held, {b.Hit} has a tooltip under another window");
                    To(b);
                    if (w.Pressing && s.At == at && !Equals(HoverOf(w), HitAt(w, b.Middle))) bad.Add($"with {held.Hit} held, {b.Hit} stays dark after the other window");
                    if (s.Gone || !w.Pressing || s.At != at) break;   // an item that was pulled out of its slot is not held here
                    p.ByFinger = true;
                    tips = 0;
                    To(b);
                    if (Lit(w) && !Equals(HoverOf(w), held.Hit)) bad.Add($"with {held.Hit} held by a finger, {b.Hit} is {HoverOf(w)}");
                    if (tips > 0) bad.Add($"with {held.Hit} held by a finger, {b.Hit} has a tooltip");
                    p.ByFinger = false;
                }
            }
            p.MouseButton(false, covered: true);
            p.CancelDrag();
            s.Wait(1);
            if (s.At != at) break;
        }
        s.H.PointerGone();
        return seen;
    });

    /// <summary>A finger that moves on the part it is on before it lets go has pressed it, as one that stayed still.</summary>
    [Test, GameData]
    public void AFingerThatMovesOnAPartPressesIt() => Sweep(r => r.Native && (r.Moves != "part" || r.Controller == "Messenger"), 8, (row, bad) =>
    {
        if (Open(row, true) is not { } s || WindowIn(s) is not { } w || SpotsOf(s, w) is not { } spots) return false;
        var p = s.H.Player;
        p.ByFinger = true;
        bool seen = false;
        foreach (var b in spots.GroupBy(b => b.Part).Select(g => g.First()))
        {
            if (s.Gone || s.C.IsClosed || w.Pressing) break;
            var at = s.At;
            p.MouseMove(at.X + b.Middle.X, at.Y + b.Middle.Y);
            p.MouseButton(true);
            bool pressed = w.Pressing;
            p.MouseMove(at.X + b.Middle.X + 1, at.Y + b.Middle.Y);
            if (s.Gone || s.At != at || !Equals(HitAt(w, (b.Middle.X + 1, b.Middle.Y)), b.Hit)) { p.MouseButton(false, covered: true); continue; }   // it went along
            p.MouseButton(false);
            if (!pressed || s.Gone || s.C.IsClosed) continue;
            seen = true;
            if (w.Lights != LitParts.All) bad.Add($"{b.Hit} is not under the finger any more when it is let go");
        }
        s.H.PointerGone();
        return seen;
    });
}

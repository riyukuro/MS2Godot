using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// A window in which one part is held while the mouse goes over the others: the thumb of a list, a text field. The parts are found by asking the
/// native window what lies at each point (its <c>HitTest</c>), so one class serves every window; the movie is played with the same places.
/// A part is called as in the window's own list of names, in small letters ("item thumb"). "bar 0" is the first thumb there is, "field 0" the
/// first text field, and "other 0" to "other 5" are six of the remaining parts, spread over the window;
/// a window with fewer begins again at its first.
/// </summary>
public abstract class HeldBehaviour : BehaviourWindow
{
    const int Step = 4;         // the grid the window is asked on
    const int Others = 6;

    static readonly Regex Words = new("(?<!^)([A-Z])");
    object last;
    int bars, fields;
    protected abstract string MovieField { get; }
    /// <summary>What drives the window that is open.</summary>
    protected abstract object Controller { get; }
    /// <summary>The names of the text fields.</summary>
    protected virtual string[] Fields => Array.Empty<string>();
    protected UiModel Model => Field<UiModel>("hudModel");
    protected GameTables Tables => Model.Tables;

    public override MovieDialog Dialog => Field<MovieDialog>(MovieField);
    public override IEnumerable<object> Askers => Controller is { } c ? new[] { c } : Array.Empty<object>();
    public override ICollection<string> Ignored => new[] { "Diag", "Unloaded", "ReleaseAtlases", "Closed", "Gone", "CloseRequested", "Changed" };
    public override bool PlacesMove => true;
    public override bool TipsOnTheWay => false;
    public override bool Timed => false;

    /// <summary>What the window shows, made once.</summary>
    protected virtual void Fill() { }
    /// <summary>The pictures a window wants before it is opened.</summary>
    protected virtual Task Art() => Task.CompletedTask;
    protected abstract void Show();
    /// <summary>Does something once the window stands.</summary>
    protected async void Later(Action what)
    {
        await Driver.Frames(10);
        if (Dialog != null) what();
    }

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Model?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        Fill();
        await Art();
        Settings.OriginalInventory = false;
        Fresh();
        Open();
        await Settle();
        await Driver.Seconds(2);
        if (Win is not { } win) throw new InvalidOperationException("the native window did not open");
        GD.Print($"   {win.GetType().Name}: " + string.Join(", ", Found().Select(p => p.Index < 0 ? p.Kind : $"{p.Kind} {p.Index}").Take(60)));
        (bars, fields) = (Kinds("bar").Count, Kinds("field").Count);
        CloseAtOnce();
        await Driver.Frames(4);
    }

    public override void Fresh() { }

    public override void Open()
    {
        Show();
        last = Native ?? last;
    }

    public override void CloseAtOnce()
    {
        if (Dialog != null) Controller.GetType().GetMethod("CloseAtOnce", Type.EmptyTypes)!.Invoke(Controller, null);
    }

    object Win => Native ?? last;
    /// <summary>The native window that is open; null for none.</summary>
    protected virtual object Native => NativeOf(Controller);

    /// <summary>The native window a controller drives, straight or through the host its movie's calls go to.</summary>
    static object NativeOf(object controller)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        object native = null;
        for (var t = controller?.GetType(); t != null && native == null; t = t.BaseType)
            native = t.GetProperty("Native", any)?.GetValue(controller) ?? t.GetField("Native", any)?.GetValue(controller) ?? t.GetField("native", any)?.GetValue(controller);
        for (var t = native?.GetType(); t != null; t = t.BaseType)
            if (t.GetField("window", any) is { } window) return window.GetValue(native);
        return native;
    }

    static double Size(object win, string name)
    {
        for (var t = win.GetType(); t != null; t = t.BaseType)
        {
            if (t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly) is { } fixedSize) return Convert.ToDouble(fixedSize.GetValue(null));
            if (t.GetProperty(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly) is { } size)
                return Convert.ToDouble(size.GetValue(size.GetMethod!.IsStatic ? null : win));
        }
        throw new InvalidOperationException($"{win.GetType().Name} has no {name}");
    }

    public override Rect2 Area => Win is { } w ? new(0, 0, (float)Size(w, "Width"), (float)Size(w, "Height")) : new(0, 0, 100, 100);

    static string NameOf(object part) => Words.Replace(part.ToString()!, " $1").ToLowerInvariant();

    /// <summary>Every part that some point of the window names, with the points it has.</summary>
    List<WindowPart> Found()
    {
        var parts = new List<WindowPart>();
        if (Win is not { } win) return parts;
        var hit = win.GetType().GetMethod("HitTest", new[] { typeof(double), typeof(double) })!;
        var partOf = hit.ReturnType.GetProperty("Part")!;
        var indexOf = hit.ReturnType.GetProperty("Index");
        var boxes = new Dictionary<(string, int), Rect2>();
        var area = Area;
        var at = new object[2];
        for (int y = 1; y < area.Size.Y; y += Step)
            for (int x = 1; x < area.Size.X; x += Step)
            {
                (at[0], at[1]) = ((double)x, (double)y);
                object found = hit.Invoke(win, at);
                object part = partOf.GetValue(found);
                if (part == null || part.ToString() == "None") continue;
                var key = (NameOf(part), indexOf?.GetValue(found) is int i ? i : 0);
                var cell = new Rect2(x - 1, y - 1, Step, Step);
                boxes[key] = boxes.TryGetValue(key, out var box) ? box.Merge(cell) : cell;
            }
        foreach (var ((name, index), box) in boxes)
            parts.Add(new(name, index <= 0 && !boxes.Keys.Any(k => k.Item1 == name && k.Item2 != index) ? -1 : index, box));
        // the small ones lie over the large ones
        parts.Sort((a, b) => a.Box.Area.CompareTo(b.Box.Area));
        return parts;
    }

    public override IEnumerable<WindowPart> Parts => Found();

    static bool OfList(string name) => name.EndsWith("thumb") || name.EndsWith("track") || name.EndsWith(" up") || name.EndsWith(" down") || name is "up" or "down";
    static bool Ground(string name) => name is "body" or "panel" or "bar" or "drag bar" or "additive";

    List<WindowPart> Kinds(string kind, int index = -1)
    {
        var parts = Found();
        return kind switch
        {
            "bar" => parts.Where(p => p.Kind.EndsWith("thumb")).OrderBy(p => p.Box.Position.X).ToList(),
            "field" => parts.Where(p => Fields.Contains(p.Kind)).OrderBy(p => p.Box.Position.Y).ThenBy(p => p.Box.Position.X).ToList(),
            "other" => parts.Where(p => !OfList(p.Kind) && !Ground(p.Kind) && !Fields.Contains(p.Kind) && p.Box.Size.X >= 8 && p.Box.Size.Y >= 8)
                .OrderBy(p => p.Box.Position.Y).ThenBy(p => p.Box.Position.X).ToList(),
            _ => parts.Where(p => p.Kind == kind && (index < 0 || p.Index == index)).ToList(),
        };
    }

    public override Vector2 Place(string kind, int index)
    {
        var of = Kinds(kind, index);
        int n = Math.Max(0, index);
        if (kind == "other" && of.Count > Others) n = n * (of.Count - 1) / (Others - 1);
        else if (kind == "other" && of.Count > 0) n %= of.Count;
        else if (kind is not ("bar" or "field")) n = 0;
        if (n >= of.Count) throw new ArgumentException($"no part {kind} {index}");
        return PointOf(of[n]);
    }

    /// <summary>A point of the part that no other part covers: its middle where that is its own.</summary>
    Vector2 PointOf(WindowPart part)
    {
        var win = Win;
        var hit = win.GetType().GetMethod("HitTest", new[] { typeof(double), typeof(double) })!;
        bool Own(Vector2 p)
        {
            object found = hit.Invoke(win, new object[] { (double)p.X, (double)p.Y });
            return NameOf(hit.ReturnType.GetProperty("Part")!.GetValue(found)!) == part.Kind
                && (part.Index < 0 || hit.ReturnType.GetProperty("Index")?.GetValue(found) is not int i || i == part.Index);
        }
        var middle = part.Box.GetCenter();
        if (Own(middle)) return middle;
        for (float y = part.Box.Position.Y + 2; y < part.Box.End.Y; y += Step)
            for (float x = part.Box.Position.X + 2; x < part.Box.End.X; x += Step)
                if (Own(new(x, y))) return new(x, y);
        return middle;
    }

    /// <summary>One part is held and the mouse goes over the others, and once out of the window.</summary>
    static string Held(string part) => $"press {part}; over other 1; over other 3; over other 4; out; over other 2; release; out";

    public override string[] Script
    {
        get
        {
            var all = new List<string> { "over other 0; over other 1; over other 2; over other 3; over other 4; over other 5; out" };
            for (int i = 0; i < bars; i++) all.Add(Held("bar " + i));
            for (int i = 0; i < fields; i++) all.Add(Held("field " + i));
            return all.ToArray();
        }
    }

    public override string Wander(Random r) => r.Next(6) switch
    {
        0 when bars > 0 => "press bar " + r.Next(bars),
        0 when fields > 0 => "press field " + r.Next(fields),
        0 or 1 or 2 => "release",
        3 => "out",
        _ => "over other " + r.Next(Others),
    };
}

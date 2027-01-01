using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// Writes down what a window asks for: every delegate without a result, and every one a packet goes to, that an object (a controller, the view that sends its packets)
/// holds is replaced by one that notes its name and values. What a call would open or send is not done unless the window names it,
/// so nothing comes over the window that is looked at.
/// </summary>
public sealed class CallRecorder
{
    const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    readonly List<string> calls = new();

    public void Add(string call) { lock (calls) calls.Add(call); }

    /// <summary>The calls since the last time, in their order.</summary>
    public List<string> Take()
    {
        lock (calls) { var all = calls.ToList(); calls.Clear(); return all; }
    }

    public void Note(string name, object[] args) => Add(name + "(" + string.Join(", ", args.Select(Say)) + ")");

    /// <param name="done">The names whose call is also carried out.</param>
    /// <param name="left">The names that are not looked at at all.</param>
    public void Listen(object target, ICollection<string> done, ICollection<string> left)
    {
        for (var t = target.GetType(); t != null && t != typeof(object); t = t.BaseType)
        {
            var events = t.GetEvents(Own).Select(e => e.Name).ToHashSet();
            foreach (var f in t.GetFields(Own))
                if ((f.IsPublic || events.Contains(f.Name)) && !f.IsInitOnly && !left.Contains(f.Name) && Wrapped(f.FieldType, f.Name, f.GetValue(target) as Delegate, done) is { } w)
                    f.SetValue(target, w);
            foreach (var p in t.GetProperties(Own))
                if (p.CanRead && p.CanWrite && p.GetMethod!.IsPublic && p.GetIndexParameters().Length == 0 && !left.Contains(p.Name)
                    && typeof(Delegate).IsAssignableFrom(p.PropertyType) && Wrapped(p.PropertyType, p.Name, p.GetValue(target) as Delegate, done) is { } w)
                    p.SetValue(target, w);
        }
    }

    readonly HashSet<Delegate> made = new(ReferenceEqualityComparer.Instance);

    Delegate Wrapped(Type type, string name, Delegate was, ICollection<string> done)
    {
        if (!typeof(Delegate).IsAssignableFrom(type) || type.GetMethod("Invoke") is not { } call) return null;
        // a controller kept from opening to opening is listened to already
        if (was != null && made.Contains(was)) return null;
        // what sends a packet says whether it went out
        bool sends = call.ReturnType == typeof(bool) && call.GetParameters().Any(p => typeof(IOutPacket).IsAssignableFrom(p.ParameterType));
        if (call.ReturnType != typeof(void) && !sends) return null;
        var ps = call.GetParameters().Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
        if (ps.Any(p => p.IsByRef)) return null;
        Expression note = Expression.Call(Expression.Constant(this), nameof(Note), null, Expression.Constant(name),
            Expression.NewArrayInit(typeof(object), ps.Select(p => Expression.Convert(p, typeof(object)))));
        if (was != null && done.Contains(name)) note = Expression.Block(note, Expression.Invoke(Expression.Constant(was, type), ps));
        if (sends) note = Expression.Block(note, Expression.Constant(true));
        var heard = Expression.Lambda(type, note, ps).Compile();
        made.Add(heard);
        return heard;
    }

    /// <summary>A value as it stands in the notes: the same words for the same value in both forms of a window.</summary>
    public static string Say(object v) => v switch
    {
        null => "none",
        string s => "\"" + s + "\"",
        bool b => b ? "yes" : "no",
        double d => Math.Round(d, 1).ToString(CultureInfo.InvariantCulture),
        float f => Math.Round(f, 1).ToString(CultureInfo.InvariantCulture),
        Ms2.Net.Packets.EquipItem i => "item " + i.Uid,
        ItemData i => "item kind " + i.Id,
        MessageBoxData b => $"box {b.Type} \"{b.Msg}\"",
        IOutPacket p => p.GetType().Name + " {" + string.Join(", ", p.GetType().GetProperties().Where(x => x.GetIndexParameters().Length == 0).Select(x => x.Name + "=" + Say(x.GetValue(p)))
            .Concat(p.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public).Select(x => x.Name + "=" + Say(x.GetValue(p))))) + "}",
        IDictionary d => "{" + string.Join(", ", d.Keys.Cast<object>().OrderBy(k => k.ToString(), StringComparer.Ordinal).Select(k => k + "=" + Say(d[k]))) + "}",
        Delegate => "a function",
        IEnumerable e => "[" + string.Join(", ", e.Cast<object>().Select(Say)) + "]",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.GetType().IsValueType ? v.ToString() : v.GetType().Name,
    };
}

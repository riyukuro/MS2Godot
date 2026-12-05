using System;
using System.Diagnostics;
using Godot;

// Engine calls into C# instances by name: every notification goes to every C# instance (CSharpInstance::notification
// calls the managed _notification), virtuals such as _process are called by name, and Object::call on a C# object asks
// the managed side first and only then the native methods. The managed side answers through the generated
// InvokeGodotClassMethod chain of the class and all of its bases (4.7). Patch 0007 made CSharpInstance remember the
// (name, argument count) calls a script class answered "no such method" and answer them without a managed call; 4.8
// does the same itself with the per-class method trampolines the source generators register.
// This repro checks the answers stay the same (classes that implement a method still get every call, by inheritance
// too, per class and per argument count; calls a class lacks still reach the native methods) and times the two paths:
// a notification sent to C# nodes without _Notification, and Object.call of a native method on them; the same
// notification sent to plain Nodes (no script) is the floor.
// Prints one CALLS line and quits with 0 when every check held, else 3.
public partial class Main : Node
{
    const int Plains = 2000, Frames = 240, Custom = 7777;
    readonly Plain[] plains = new Plain[Plains];
    readonly Node[] bare = new Node[Plains];
    double bareNs;
    Notified notified;
    Derived derived;
    Plain2 plain2;
    Processed processed;
    int frame, checks, wrong;
    double notifyNs, callNs;
    long sends;

    public override void _Ready()
    {
        for (int i = 0; i < Plains; i++)
        {
            plains[i] = new Plain { Name = $"p{i}" };
            plains[i].SetProcess(true);   // processing on without a _Process: the engine still calls _process by name
            AddChild(plains[i]);
        }
        for (int i = 0; i < Plains; i++) { bare[i] = new Node { Name = $"b{i}" }; AddChild(bare[i]); }
        AddChild(notified = new Notified { Name = "notified" });
        AddChild(derived = new Derived { Name = "derived" });
        AddChild(plain2 = new Plain2 { Name = "plain2" });
        AddChild(processed = new Processed { Name = "processed" });
    }

    void Check(bool ok, string what)
    {
        checks++;
        if (ok) return;
        wrong++;
        if (wrong <= 20) GD.Print($"wrong: {what} (frame {frame})");
    }

    public override void _Process(double delta)
    {
        frame++;
        long t = Stopwatch.GetTimestamp();
        foreach (var p in plains) p.Notification(Custom);
        notifyNs += Stopwatch.GetElapsedTime(t).TotalNanoseconds / Plains;

        t = Stopwatch.GetTimestamp();
        foreach (var b in bare) b.Notification(Custom);
        bareNs += Stopwatch.GetElapsedTime(t).TotalNanoseconds / Plains;

        t = Stopwatch.GetTimestamp();
        int named = 0;
        foreach (var p in plains) if ((StringName)p.Call(Node.MethodName.GetName) == p.Name) named++;
        callNs += Stopwatch.GetElapsedTime(t).TotalNanoseconds / Plains;
        Check(named == Plains, $"native get_name through call {named}/{Plains}");

        notified.Notification(Custom);
        derived.Notification(Custom);
        sends++;
        Check(notified.Got == sends, $"Notified got {notified.Got} of {sends} notifications");
        Check(derived.Got == sends, $"Derived (inherits _Notification) got {derived.Got} of {sends}");

        // "Twice" with one argument exists on Notified (and Derived by inheritance) and on Plain2; with no argument
        // nowhere; Plain has no Twice at all. The misses come first so a cache keyed too loosely would show.
        Check(plains[0].Call(Notified.MethodName.Twice, 2).VariantType == Variant.Type.Nil, "Plain.Twice(2) answered");
        Check(notified.Call(Notified.MethodName.Twice).VariantType == Variant.Type.Nil, "Notified.Twice() answered");
        Check((int)notified.Call(Notified.MethodName.Twice, frame) == 2 * frame, "Notified.Twice(n)");
        Check((int)derived.Call(Notified.MethodName.Twice, frame) == 2 * frame, "Derived.Twice(n)");
        Check((int)derived.Call(Derived.MethodName.Thrice, frame) == 3 * frame, "Derived.Thrice(n)");
        Check((int)plain2.Call(Plain2.MethodName.Twice, frame) == 2 * frame, "Plain2.Twice(n)");
        Check(notified.Call(Derived.MethodName.Thrice, 1).VariantType == Variant.Type.Nil, "Notified.Thrice(1) answered");
        Check((StringName)derived.Call(Node.MethodName.GetName) == derived.Name, "Derived native get_name");

        if (frame < Frames) return;
        Check(processed.Frames >= Frames - 1, $"Processed._Process ran {processed.Frames} of {Frames} frames");
        GD.Print($"CALLS frames={frame} checks={checks} wrong={wrong} notify_ns={notifyNs / frame:F1} call_ns={callNs / frame:F1} bare_ns={bareNs / frame:F1}");
        GetTree().Quit(wrong == 0 ? 0 : 3);
    }
}

public partial class Plain : Node3D
{
}

public partial class Notified : Node3D
{
    public int Got;

    public override void _Notification(int what)
    {
        if (what == 7777) Got++;
    }

    public int Twice(int n) => 2 * n;
}

public partial class Derived : Notified
{
    public int Thrice(int n) => 3 * n;
}

public partial class Plain2 : Node3D
{
    public int Twice(int n) => 2 * n;
}

public partial class Processed : Node
{
    public int Frames;

    public override void _Process(double delta) => Frames++;
}

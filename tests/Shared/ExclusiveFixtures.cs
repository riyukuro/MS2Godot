using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

[assembly: Ms2Godot.Tests.ExclusiveFixtures]

namespace Ms2Godot.Tests;

/// <summary>Makes <c>[NonParallelizable]</c> mean what it says while the assembly's fixtures run side by side. NUnit runs a
/// non-parallel fixture inline on the thread that dispatches it, which can be while fixtures dispatched earlier are still
/// running, so a fixture that sets a process-wide hook, counter or environment variable would see the others' work. Every
/// test of a parallel fixture holds a shared lock, every test of a non-parallel fixture holds the exclusive one.
/// (The set-up of a fixture runs outside the lock: it must only fill the fixture's own fields. A fixture that cannot, holds
/// the exclusive lock itself from its set-up to its tear-down with <see cref="Hold"/> and <see cref="Unhold"/>; its own tests
/// run inside that hold.)
/// The lock belongs to the fixture, not to a thread: NUnit may run a fixture's tear-down on another thread than its set-up,
/// and a thread-bound lock (ReaderWriterLockSlim) then stayed held after the tear-down, so the next fixture to take it and
/// every test after it waited for ever.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ExclusiveFixturesAttribute : Attribute, ITestAction
{
    public ActionTargets Targets => ActionTargets.Test;
    static readonly object gate = new();
    static int readers, writersWaiting;
    static bool writer;
    static ITest holder;   // the fixture holding the lock from its set-up to its tear-down

    // 0 no lock taken (a test of the holder), 1 shared, 2 exclusive; a test's before and after run on one thread
    [ThreadStatic] static int taken;

    static bool Serial(ITest test)
    {
        var m = test.Method?.MethodInfo;
        if (m != null && (m.GetCustomAttribute<NonParallelizableAttribute>(true) != null
            || m.GetCustomAttribute<ParallelizableAttribute>(true) is { Scope: ParallelScope.None })) return true;
        var t = test.TypeInfo?.Type;
        return t != null && (t.GetCustomAttribute<NonParallelizableAttribute>(true) != null
            || t.GetCustomAttribute<ParallelizableAttribute>(true) is { Scope: ParallelScope.None });
    }

    static void EnterWrite()
    {
        lock (gate)
        {
            writersWaiting++;
            while (writer || readers > 0) Monitor.Wait(gate);
            writersWaiting--;
            writer = true;
        }
    }

    static void EnterRead()
    {
        lock (gate)
        {
            while (writer || writersWaiting > 0) Monitor.Wait(gate);
            readers++;
        }
    }

    static void Exit(bool write)
    {
        lock (gate)
        {
            if (write) writer = false; else readers--;
            Monitor.PulseAll(gate);
        }
    }

    static ITest Current => NUnit.Framework.Internal.TestExecutionContext.CurrentContext.CurrentTest;

    /// <summary>Takes the exclusive lock for the calling fixture (from its one-time set-up) until <see cref="Unhold"/>.</summary>
    public static void Hold()
    {
        EnterWrite();
        lock (gate) holder = Current;
    }

    /// <summary>Gives back the calling fixture's hold (from its one-time tear-down, on whatever thread that runs); a no-op without one.</summary>
    public static void Unhold()
    {
        lock (gate)
        {
            if (holder == null || holder != Current) return;
            holder = null;
        }
        Exit(true);
    }

    static bool OfHolder(ITest test)
    {
        lock (gate)
            for (var t = test; t != null; t = t.Parent) if (t == holder) return true;
        return false;
    }

    public void BeforeTest(ITest test)
    {
        if (OfHolder(test)) { taken = 0; return; }
        taken = Serial(test) ? 2 : 1;
        if (taken == 2) EnterWrite(); else EnterRead();
    }

    public void AfterTest(ITest test)
    {
        if (taken != 0) Exit(taken == 2);
        taken = 0;
    }
}

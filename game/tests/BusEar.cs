using System;
using System.Threading;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>Hears a bus beside the main thread, also in a frame that takes long: its loudest level and for how many milliseconds it was over
/// <see cref="HeardDb"/>. Dispose waits for its thread, so none is left at the quit.</summary>
sealed class BusEar : IDisposable
{
    public const float HeardDb = -60f, Silence = -200f;
    readonly int bus;
    readonly Thread thread;
    volatile bool listening = true;
    volatile float loudest = Silence;
    int heardMs;

    public BusEar(int bus)
    {
        this.bus = bus;
        thread = new Thread(Listen) { IsBackground = true };
        thread.Start();
    }

    public float Loudest => loudest;
    public int HeardMs => Volatile.Read(ref heardMs);
    public void Reset() { loudest = Silence; Volatile.Write(ref heardMs, 0); }

    void Listen()
    {
        while (listening)
        {
            float db = AudioServer.GetBusPeakVolumeLeftDb(bus, 0);
            if (db > loudest) loudest = db;
            if (db > HeardDb) Interlocked.Increment(ref heardMs);
            Thread.Sleep(1);
        }
    }

    public void Dispose()
    {
        listening = false;
        thread.Join();
    }
}

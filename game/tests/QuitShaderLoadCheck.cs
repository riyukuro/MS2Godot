using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/quit_shader_load.tscn): the game ends while a worker that reads a player's or npc's model asks for the
/// first form of the character shader. The quit waits for the workers' engine work (<see cref="EngineCalls.Close"/>), and the engine ends
/// a worker's load of a shader file with includes only when the main thread empties its message queue, which the quit does not do any
/// more: such a load must not be a worker's. The worker is in its engine work when the quit begins and asks once this node has left the
/// tree, just before the wait. Quits with 0; a quit that has not ended after <see cref="Most"/> is stopped with a FAIL line.
/// </summary>
public partial class QuitShaderLoadCheck : Node
{
    static readonly TimeSpan Most = TimeSpan.FromSeconds(20);
    static readonly ManualResetEventSlim entered = new(), leaving = new();

    public override void _Ready()
    {
        _ = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), PackSet.Shared(Settings.DataDir));
        Task.Run(static () =>
        {
            if (!EngineCalls.Enter()) return;
            try
            {
                entered.Set();
                leaving.Wait();
                bool made = ModelBuilder.CharacterShaderOf("cull_disabled", "") != null;
                Console.WriteLine(made ? "quit while a worker asks for a shader: ok" : "quit while a worker asks for a shader: FAIL no shader");
            }
            finally { EngineCalls.Leave(); }
        });
        entered.Wait();
        // no engine call from here: the main thread hangs when this speaks
        new Thread(static () =>
        {
            Thread.Sleep(Most);
            Console.WriteLine($"quit while a worker asks for a shader: FAIL the quit has not ended after {Most.TotalSeconds:0} s");
            Console.Out.Flush();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }) { IsBackground = true }.Start();
        GetTree().Quit();
    }

    public override void _ExitTree() => leaving.Set();
}

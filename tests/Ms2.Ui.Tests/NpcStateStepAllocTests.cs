using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The per-frame steps of the npc states NpcLayer runs each frame for every npc in them: the hit timeline (StateHitNPC's
/// height and end), the spawn and removal fades, the skill state's loop keys and the regen state allocate nothing per frame
/// once warmed up.
/// </summary>
public class NpcStateStepAllocTests
{
    const int Npcs = 100, Frames = 600;
    const double Dt = 1.0 / 60;

    [Test]
    public void TheNpcStateStepsAllocateNothingPerFrame()
    {
        var hits = new NpcHitState[Npcs];
        var fades = new AlphaFade[Npcs];
        var loops = new NpcCastLoop[Npcs];
        var regens = new NpcRegenState[Npcs];
        var names = new[] { "Regen_A", "Regen_B" };
        for (int k = 0; k < Npcs; k++)
        {
            hits[k] = new NpcHitState();
            hits[k].Enter(new NpcHitData(0.1f, 0.5f, 100f, k % 2 == 0), 0f, 0f);
            fades[k] = k % 2 == 0 ? AlphaFade.In(0) : AlphaFade.Out(0);
            loops[k] = new NpcCastLoop();
            loops[k].Begin(3, false, 0, 0f, 1f, 0.2f, 0.6f);
            regens[k] = new NpcRegenState();
            regens[k].Enter(1000 + k, true, 0);
        }
        float sink = 0;
        void Frame(double now)
        {
            for (int k = 0; k < Npcs; k++)
            {
                sink += hits[k].Height((float)now);
                if (hits[k].Update((float)now) == NpcHitState.Step.Hold && now > 0.4) hits[k].OnSequenceEnd(false);
                sink += fades[k].Over(now) ? 1f : fades[k].Alpha(now);
                sink += loops[k].Step(now, (uint)(now * 1000));
                if (regens[k].Update(now * 1000) == NpcRegenState.Step.Show) sink += 1;
                if (NpcRegenState.EndsState("Regen_A", names)) sink += 1;
            }
        }
        for (int f = 0; f < 60; f++) Frame(f * Dt);       // warm-up (the JIT's first calls)
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 60; f < 60 + Frames; f++) Frame(f * Dt);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"npc state steps: {Npcs} npcs x {Frames} frames, {bytes} bytes ({sink})");
        Assert.That(bytes, Is.Zero);
    }
}

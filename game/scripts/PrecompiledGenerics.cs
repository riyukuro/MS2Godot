using System.Runtime.CompilerServices;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot;

/// <summary>
/// The framework's generics over structs of ours and the engine's that the frames of a level up were the first to need. Only the
/// game's own image can hold such code, and only for what its own code names: the uses in the libraries left it to the JIT. Named
/// here, the lists' and the dictionaries' code comes with the export. An equality comparer's type is made by reflection and no image
/// has it, so <see cref="Use"/> also runs each once: a worker does that while the field loads.
/// </summary>
static class PrecompiledGenerics
{
    public static void Use()
    {
        var slots = new Dictionary<int, QuickSlotEntry>(0);
        for (int i = 0; i < 8; i++) slots[i] = default;
        slots.TryGetValue(3, out _);
        var talk = new LinkedList<MessengerBrowser.TalkLog>();
        talk.AddLast(default(MessengerBrowser.TalkLog));
        talk.AddFirst(default(MessengerBrowser.TalkLog));
        new List<BurningLevelupEvents.Box>().Add(default);
        foreach (var _ in new Dictionary<ulong, object> { [1] = null }.Values) { }

        Compare<(Rid, int, long, float, float)>();
        Compare<(Rid, int, long)>();
        Compare<(ulong, int, long)>();
        Compare<Transform2D>();
        Compare<Rect2I>();
        Compare<Ms2.Avm2.Flash.HtmlImageAlign>();
        Compare<Movement.ActionAnims.Act>();
        Compare<Ms2.Formats.Options.EffectOpacityGroup>();
        Compare<Ms2.Formats.Model.FaceCull>();
        Compare<Ms2.Net.Inbound>();
        Net.EffectInstance.CompareKeys();
    }

    /// <summary>The default comparer of a type made, and its two methods run.</summary>
    public static void Compare<T>() where T : struct => Run(EqualityComparer<T>.Default);

    // not inlined: where the compiler sees which comparer it is, it takes the comparison itself and the comparer's methods stay unmade
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run<T>(IEqualityComparer<T> of) where T : struct
    {
        of.GetHashCode(default);
        of.Equals(default, default);
    }
}

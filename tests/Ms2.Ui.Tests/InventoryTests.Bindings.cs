using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class InventoryTests
{
    /// <summary>A setter of its own, and what it was called with.</summary>
    static (AsFunction Fn, List<object> Got) Setter(UiHost h)
    {
        var got = new List<object>();
        return (new AsPlainFunction(h.RT, new NativeMethod("setter", (_, a) => { got.Add(a.ElementAtOrDefault(0)); return null; })), got);
    }

    static void Binding(UiHost h, string call, params object[] args) =>
        ((AsFunction)h.RT.GetProperty(h.RT.GetClass("scaleform.clik.data.DataBinding"), Ms2.Avm2.Name.Public(call))).Call(null, args);

    /// <summary>A name has one setter (NotifyBinding::CreateBindingImpl @0x142301140 sets the BindData's data and target anew):
    /// the clip that binds it last has it, and DeleteBindingImpl (@0x142301210) of a clip that lost the name changes nothing.</summary>
    [Test]
    [GameData]
    public void TheClipThatBindsANameLastHasIt()
    {
        Packs();
        var model = NewModel();
        model.HasLocalPlayer = true;
        var (h, c, _) = Load(model);
        int material = c.Tabs.Select((t, i) => (t, i)).First(x => x.t.Name == "material").i;
        h.Set(h.Child("m_tab"), "selectedIndex", material);
        for (int i = 0; i < 3; i++) { h.Player.Tick(); c.Process(); }
        string name = InventoryController.SlotName(0);
        object a = h.Child("m_tab"), b = h.Child("m_expand");
        var (first, gotFirst) = Setter(h);
        var (second, gotSecond) = Setter(h);
        Binding(h, "createBindingImpl", name, first, a);
        Binding(h, "createBindingImpl", name, second, b);
        Assert.That((gotFirst.Count, gotSecond.Count), Is.EqualTo((1, 1)), "each bind pushes to its own setter");
        h.Push(name);
        Assert.That((gotFirst.Count, gotSecond.Count), Is.EqualTo((1, 2)), "a push reaches the last one only");
        Assert.That(h.BindingScope(name), Is.SameAs(b));

        Binding(h, "deleteBindingImpl", name, first, a);
        Assert.That(h.BindingScope(name), Is.SameAs(b), "the clip that lost the name does not clear it");
        Assert.That(gotSecond, Has.Count.EqualTo(2));

        Binding(h, "deleteBindingImpl", name, second, b);
        Assert.That(h.BindingNames, Does.Not.Contain(name));
        Assert.That(gotSecond, Has.Count.EqualTo(3));
        Assert.That(Rt.IsNullish(gotSecond[2]), Is.True, "the setter gets null as the name goes");
    }

    /// <summary>The item lock and break windows make the open inventory build its slots anew when they open and close. The clips
    /// thrown away are gone: they get no more pushes, and nothing of ours holds them.</summary>
    [Test]
    [GameData]
    public void SlotsBuiltAnewDoNotKeepTheOnesBefore()
    {
        Packs();
        var model = NewModel();
        model.HasLocalPlayer = true;
        var (h, c, _) = Load(model);
        int material = c.Tabs.Select((t, i) => (t, i)).First(x => x.t.Name == "material").i;
        h.Set(h.Child("m_tab"), "selectedIndex", material);
        void Turn() { for (int i = 0; i < 5; i++) { h.Player.Tick(); c.Process(); } }
        Turn();
        var seen = Seen(h, c, Turn);
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        int alive = seen.Distinct(ByTarget.Instance).Count(w => w.IsAlive);
        Assert.That(alive, Is.LessThanOrEqualTo(2), "clips of slot 0 still held");
        GC.KeepAlive(h);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static List<WeakReference> Seen(UiHost h, InventoryController c, Action turn)
    {
        var l = new List<WeakReference>();
        for (int i = 0; i < 12; i++)
        {
            bool open = i % 2 == 0;
            c.LockDialogOpen = () => open;
            c.ItemDialogChanged();
            turn();
            string name = InventoryController.SlotName(0);
            var clip = SlotClip(h, SlotList(h), name) ?? h.BindingScope(name);     // the Korean movie's slots do not tell their name, and unbind by themselves
            Assert.That(clip, Is.Not.Null, "slot 0 is shown");
            l.Add(new WeakReference(clip));
        }
        return l;
    }

    /// <summary>The clip under <paramref name="o"/> that shows the slot of this name.</summary>
    static object SlotClip(UiHost h, object o, string name)
    {
        if (o is not Ms2.Avm2.Flash.AsContainer box) return null;
        foreach (var child in box.Children)
        {
            if (Rt.ToString(h.Get(child, "binding")) == name) return child;
            if (SlotClip(h, child, name) is { } found) return found;
        }
        return null;
    }

    sealed class ByTarget : IEqualityComparer<WeakReference>
    {
        public static readonly ByTarget Instance = new();
        public bool Equals(WeakReference a, WeakReference b) => ReferenceEquals(a.Target, b.Target);
        public int GetHashCode(WeakReference w) => w.Target is { } t ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(t) : 0;
    }
}

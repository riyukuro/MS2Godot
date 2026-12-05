using Ms2.Avm2;

namespace Ms2.Ui;

/// <summary>
/// The client's VM interns every namespace by its kind and uri, private ones too: VMAbcFile::GetInternedNamespace
/// (@0x14250ae60) makes each ABC namespace through NamespaceInstanceFactory::MakeNamespace (@0x14241baa0), which looks the
/// {kind, uri} key up before it makes a new one, and a private slot then answers only to that same object
/// (IsSameNamespace, sfr_as3_16.cpp:1547). The movies' private namespaces all have an empty uri, so a private method a
/// subclass declares again under the base's name is the same name in the client: the subclass's method replaces the base's
/// for the base's own calls. In the world map tooltips (commontooltip) TooltipCommon.resize calls its private calcWidth and
/// calcHeight, and TooltipQuest, TooltipList, TooltipEvent and the others declare their own; the client sizes each tooltip
/// by the subclass's rule. Our runtime keeps one namespace per private declaration (Flash's rule), so the base's method
/// answered and a quest tooltip came out narrower than its text.
/// <see cref="Share"/> gives a class's instances the client's binding: each private method name of the class and its
/// bases is bound to the most derived method of that local name and uri.
/// </summary>
public static class ScaleformPrivateNames
{
    /// <summary>Binds every private method name on <paramref name="c"/>'s instance traits to the most derived method with
    /// the same local name and uri in its class chain. Runs once per class.</summary>
    public static void Share(AsClass c)
    {
        if (c?.InstanceTraits == null || c.Super == null) return;
        // the runtime is per movie and a class is never changed after newclass: once per class object
        if (shared.TryGetValue(c, out _)) return;
        shared.AddOrUpdate(c, Done);
        var chain = new List<AsClass>();
        for (var k = c; k != null; k = k.Super) chain.Add(k);
        chain.Reverse();
        // (local, uri) -> the most derived method; and each class's own private method bindings
        var derived = new Dictionary<(string, string), MethodImpl>();
        var own = new List<Binding>();
        foreach (var k in chain)
        {
            if (k.InstanceTraits == null) continue;
            foreach (var b in k.InstanceTraits.All)
            {
                if (b.Kind != BindingKind.Method || b.Ns.Kind != NsKind.Private || b.Method == null) continue;
                if (k.Super?.InstanceTraits?.Find(new Name(b.Local, new[] { b.Ns })) != null) continue;
                derived[(b.Local, b.Ns.Uri)] = b.Method;
                own.Add(b);
            }
        }
        foreach (var b in own)
        {
            var m = derived[(b.Local, b.Ns.Uri)];
            if (ReferenceEquals(m, b.Method)) continue;
            var cur = c.InstanceTraits.Find(new Name(b.Local, new[] { b.Ns }));
            if (cur != null && ReferenceEquals(cur.Method, m)) continue;
            c.InstanceTraits.Set(new Binding { Ns = b.Ns, Local = b.Local, Kind = BindingKind.Method, Method = m });
        }
    }

    // a weak table: each dialog open builds its runtime's classes again, and a closed movie's classes must go
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AsClass, object> shared = new();
    static readonly object Done = new();
}

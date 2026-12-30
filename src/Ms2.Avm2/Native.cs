using System.Reflection;
using System.Runtime.CompilerServices;

namespace Ms2.Avm2;

/// <summary>Marks a C# class as a native AS3 class (instances are created as this C# type, also for AS subclasses).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AsClassAttribute : Attribute
{
    public readonly string Name, Super;
    public bool Dynamic, Final;
    public AsClassAttribute(string name, string super = "Object") { Name = name; Super = super; }
}

/// <summary>Exposes a member to AS3 (under its C# name, or the given one).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field)]
public sealed class AsAttribute : Attribute
{
    public readonly string Name;
    public AsAttribute(string name = null) { Name = name; }
}

/// <summary>The native constructor: <c>void Ctor(object[] args)</c>, run by <c>new</c> and by a subclass's super().</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AsCtorAttribute : Attribute { }

public sealed partial class Runtime
{
    /// <summary>Implementations of AS3 methods declared native in the movies (Scaleform extensions), by "pkg.Class/name".</summary>
    public Dictionary<string, MethodImpl> Natives
    {
        get
        {
            if (natives != null) return natives;
            natives = new();      // made at the first use: a window without a movie calls none
            if (FlashClasses != null) Flash.ScaleformNatives.Install(this);
            return natives;
        }
    }
    Dictionary<string, MethodImpl> natives;
    internal bool HasNatives => natives != null;

    public AsClass NewNativeClass(string qname, AsClass super, Func<AsClass, AsObject> alloc = null, bool dynamic = false)
    {
        int dot = qname.LastIndexOf('.');
        var c = new AsClass
        {
            Runtime = this, Name = qname, LocalName = dot < 0 ? qname : qname[(dot + 1)..], Ns = Ns.Get(NsKind.Public, dot < 0 ? "" : qname[..dot]),
            Super = super, InstancesDynamic = dynamic, IsNative = true,
        };
        c.Class = ClassClass;
        c.InstanceTraits = new TraitTable(super?.InstanceTraits);
        c.Traits = new TraitTable();
        c.Slots = Array.Empty<object>();
        c.Allocator = alloc ?? super?.Allocator;
        c.NativeType = super?.NativeType;
        c.IsErrorClass = super?.IsErrorClass ?? false;
        c.Prototype = new AsObject { Class = ObjectClass, IsPrototypeObject = true, ProtoParent = super?.Prototype };
        c.Prototype.SetDynamic("constructor", c);
        c.Ctor = super?.Ctor;
        DefineGlobal(qname, c);
        return c;
    }

    public static void Method(TraitTable t, string name, Func<object, object[], object> f) =>
        t.Set(new Binding { Ns = Ns.Public, Local = name, Kind = BindingKind.Method, Method = new NativeMethod(name, f) });

    public static void Accessor(TraitTable t, string name, Func<object, object> get, Action<object, object> set = null) =>
        t.Set(new Binding
        {
            Ns = Ns.Public, Local = name, Kind = BindingKind.Accessor,
            Getter = get == null ? null : new NativeMethod("get " + name, (s, a) => get(s)),
            Setter = set == null ? null : new NativeMethod("set " + name, (s, a) => { set(s, a.Length > 0 ? a[0] : Rt.Undef); return Rt.Undef; },
                (s, v) => { set(s, v); return Rt.Undef; }),
        });

    public static void Const(AsClass c, string name, object v)
    {
        var b = c.Traits.AddSlot(Ns.Public, name, 0, v, null, true);
        c.Slots = TraitTable.GrowSlots(c.Slots, c.Traits, b.Slot, v);
    }

    public void Function(string qname, Func<object[], object> f) => DefineGlobal(qname, new AsPlainFunction(this, new NativeMethod(qname, (s, a) => f(a))));

    // ---- reflection binder for [AsClass] types -----------------------------------------------------------------

    /// <summary>Defines a native class from a C# type marked [AsClass]; its base must be defined already. The class object is this
    /// runtime's, what describes its members is the process's (<see cref="Members"/>).</summary>
    public AsClass Bind(Type t)
    {
        var refl = Reflected.GetValue(t, tt => new Members(tt));
        var at = refl.Class ?? throw new ArgumentException(t.Name + " has no [AsClass]");
        var super = at.Super == null ? null : NativeClass(at.Super) ?? throw new InvalidOperationException($"native base {at.Super} of {at.Name} not defined");
        var c = NewNativeClass(at.Name, super, refl.New, at.Dynamic);
        c.NativeType = t;
        c.IsFinal = at.Final;
        refl.Describe(c);
        return c;
    }

    /// <summary>A native type's [AsClass] and [As] members, read once per process (each open binds the flash classes into a new
    /// runtime; reading an attribute again compiles reflection invoke stubs for AttributeUsageAttribute's setters), and their bindings
    /// and trait tables, made once: some forty movies are open in the field, and each one's own took 0.6 MB.</summary>
    sealed class Members
    {
        public readonly AsClassAttribute Class;
        public readonly List<(MethodInfo Method, bool IsCtor, AsAttribute As, Signature Sig)> Methods = new();
        public readonly List<(PropertyInfo Property, AsAttribute As, Signature Get, Signature Set)> Props = new();
        public readonly List<(FieldInfo Field, AsAttribute As)> Fields = new();
        public readonly Func<AsClass, AsObject> New;
        readonly Type type;
        List<Binding> ofInstance;
        TraitTable ofClass, over, instance;     // instance: the instance traits over a base with the traits of over
        NativeMethod ctor;

        /// <summary>Gives <paramref name="c"/>, which has its base's constructor and traits, those of this type.</summary>
        public void Describe(AsClass c)
        {
            lock (this)
            {
                if (ofInstance == null) Make();
                if (ctor != null) c.Ctor = ctor;
                c.Traits = new TraitTable(ofClass);
                c.Slots = c.Traits.NewSlots();
                if (ofInstance.Count == 0) return;
                if (instance != null && c.InstanceTraits.IsCopyOf(over)) { c.InstanceTraits = new TraitTable(instance); return; }
                var super = new TraitTable(c.InstanceTraits);
                foreach (var b in ofInstance) c.InstanceTraits.Set(b);
                if (instance != null || !super.OfProcess) return;
                c.InstanceTraits.OfProcess = true;
                (over, instance) = (super, new TraitTable(c.InstanceTraits));
            }
        }

        void Make()
        {
            string cls = Class.Name;
            var methods = new List<Binding>();
            ofClass = new TraitTable();
            foreach (var (mi, isCtor, asAt, sig) in Methods)
            {
                if (isCtor)
                {
                    NativeCall call = null;
                    // as MethodBase.Invoke did: an exception the constructor throws comes out wrapped
                    ctor = new NativeMethod(cls + "/ctor", (self, a) =>
                    {
                        CheckSelf(type, self, cls);
                        try { (call ??= NativeCall.Of(mi)).Call1(self, a); }
                        catch (Exception e) when (e is not TargetInvocationException) { throw new TargetInvocationException(e); }
                        return Rt.Undef;
                    });
                    continue;
                }
                if (asAt == null || mi.IsSpecialName) continue;
                var name = asAt.Name ?? mi.Name;
                var impl = new NativeMethod(cls + "/" + name, Caller(type, sig, cls, out var one), one, keepsNoArgs: true);
                Add(mi.IsStatic, new Binding { Ns = Ns.Public, Local = name, Kind = BindingKind.Method, Method = impl });
            }
            foreach (var (pi, asAt, g, s) in Props)
            {
                var name = asAt.Name ?? pi.Name;
                var b = new Binding { Ns = Ns.Public, Local = name, Kind = BindingKind.Accessor };
                if (g != null) b.Getter = new NativeMethod(cls + "/get " + name, Caller(type, g, cls, out var gOne), gOne);
                if (s != null) b.Setter = new NativeMethod(cls + "/set " + name, Caller(type, s, cls, out var sOne), sOne);
                Add((g ?? s).Method.IsStatic, b);
            }
            foreach (var (fi, asAt) in Fields) ofClass.AddSlot(Ns.Public, asAt.Name ?? fi.Name, 0, ToAs(fi.GetValue(null)), null, true);
            ofInstance = methods;

            void Add(bool isStatic, Binding b) { if (isStatic) ofClass.Set(b); else methods.Add(b); }
        }

        public Members(Type t)
        {
            type = t;
            New = _ => (AsObject)Activator.CreateInstance(t);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            Class = t.GetCustomAttribute<AsClassAttribute>();
            foreach (var mi in t.GetMethods(all))
            {
                var a = mi.GetCustomAttribute<AsAttribute>();
                Methods.Add((mi, mi.GetCustomAttribute<AsCtorAttribute>() != null, a, a != null && !mi.IsSpecialName ? new Signature(mi) : null));
            }
            foreach (var pi in t.GetProperties(all))
                if (pi.GetCustomAttribute<AsAttribute>() is { } a)
                    Props.Add((pi, a, pi.GetGetMethod(true) is { } g ? new Signature(g) : null, pi.GetSetMethod(true) is { } s ? new Signature(s) : null));
            foreach (var fi in t.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)) if (fi.GetCustomAttribute<AsAttribute>() is { } a) Fields.Add((fi, a));
        }
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, Members> Reflected = new();

    /// <summary>A native type's [AsClass], read once per process.</summary>
    internal static AsClassAttribute AsClassOf(Type t) => Reflected.GetValue(t, tt => new Members(tt)).Class;

    /// <summary>The runtime a native member called on <paramref name="self"/> runs in (a flash class's members are the process's): the
    /// object's own, for a value or null the running one.</summary>
    internal static Runtime Of(object self) =>
        (self as AsObject)?.Class?.Runtime ?? Current ?? throw new InvalidOperationException("a native member was called outside a runtime");

    static void CheckSelf(Type t, object self, string cls)
    {
        if (!t.IsInstanceOfType(self)) throw Of(self).TypeError($"Error #1034: {cls} method called on {Rt.Describe(self)}.");
    }

    /// <summary>What <see cref="Caller"/> reads of a reflected member, once per process: <see cref="MethodBase.GetParameters"/>
    /// copies its array on every call, and the rest test reads an attribute (whose inherit walk reads AttributeUsageAttribute
    /// and compiles reflection stubs).</summary>
    sealed class Signature
    {
        public readonly MethodInfo Method;
        public readonly ParameterInfo[] Params;   // shared: read only
        public readonly bool Rest, Direct;
        public readonly object[] Missing;          // a left-out argument's value (reading DefaultValue boxes it on every read)
        public Signature(MethodInfo mi)
        {
            Method = mi;
            var ps = Params = mi.GetParameters();
            Missing = Array.ConvertAll(ps, NativeCall.Missing);
            Rest = ps.Length > 0 && ps[^1].ParameterType == typeof(object[]) && ps[^1].GetCustomAttribute<ParamArrayAttribute>() != null;
            // the typed call (NativeCall.CallAs): every parameter a type FromAs coerces without a box of its own
            Direct = !Rest && ps.Length <= 5 && Array.TrueForAll(ps, p => Runtime.Direct(p.ParameterType));
        }
    }

    /// <summary>The call of a reflected member from AS3 (the arguments coerced to its parameters' types, the result converted).
    /// <paramref name="one"/> is the same call for exactly one value without an argument array (a setter, a listener),
    /// or null for a member <see cref="NativeCall.CallAs1"/> can't take.</summary>
    static Func<object, object[], object> Caller(Type t, Signature sig, string cls, out Func<object, object, object> one)
    {
        var mi = sig.Method;
        var ps = sig.Params;
        bool rest = sig.Rest, direct = sig.Direct;
        bool isStatic = mi.IsStatic;
        NativeCall native = null;
        Func<object, object[], object> full = (self, a) =>
        {
            if (!isStatic) CheckSelf(t, self, cls);
            native ??= NativeCall.Of(mi);
            if (direct && native.Typed) return native.CallAs(self, a);
            var call = ps.Length == 0 ? Array.Empty<object>() : new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                if (rest && i == ps.Length - 1) { call[i] = a.Length > i ? a[i..] : Array.Empty<object>(); break; }
                var pt = ps[i].ParameterType;
                if (i < a.Length) call[i] = FromAs(self, a[i], pt, ps[i].Name);
                else call[i] = sig.Missing[i];
            }
            // the member's exception comes out as itself (NativeCall unwraps the reflection path's)
            var r = native.Call(self, call);
            return mi.ReturnType == typeof(void) ? Rt.Undef : ToAs(r);
        };
        one = null;
        if (direct && ps.Length <= 1)
            one = (self, v) =>
            {
                if (!isStatic) CheckSelf(t, self, cls);
                native ??= NativeCall.Of(mi);
                return native.Typed ? native.CallAs1(self, v) : full(self, new[] { v });
            };
        return full;
    }

    /// <summary>A parameter type <see cref="From{T}"/> coerces exactly as <see cref="FromAs"/> does.</summary>
    static bool Direct(Type pt) => !pt.IsValueType || pt == typeof(double) || pt == typeof(int) || pt == typeof(uint) || pt == typeof(bool) || pt == typeof(float);

    /// <summary><see cref="FromAs"/> for a parameter of type <typeparamref name="T"/>, without boxing a value type
    /// (only for a type <see cref="Direct"/> takes). <paramref name="self"/> is the object the member is called on.</summary>
    internal static T From<T>(object self, object v, string pname)
    {
        if (typeof(T) == typeof(double)) { double d = Rt.ToNumber(v); return Unsafe.As<double, T>(ref d); }
        if (typeof(T) == typeof(int)) { int i = Rt.ToInt32(v); return Unsafe.As<int, T>(ref i); }
        if (typeof(T) == typeof(uint)) { uint u = Rt.ToUint32(v); return Unsafe.As<uint, T>(ref u); }
        if (typeof(T) == typeof(bool)) { bool b = Rt.ToBoolean(v); return Unsafe.As<bool, T>(ref b); }
        if (typeof(T) == typeof(float)) { float f = (float)Rt.ToNumber(v); return Unsafe.As<float, T>(ref f); }
        if (typeof(T) == typeof(object)) return (T)v;
        if (typeof(T) == typeof(string)) return Rt.IsNullish(v) ? default : (T)(object)Rt.ToString(v);
        if (Rt.IsNullish(v)) return default;
        if (v is T x) return x;
        throw Of(self).TypeError($"Error #1034: Type Coercion failed: cannot convert {Rt.Describe(v)} to {typeof(T).Name} ({pname}).");
    }

    static object FromAs(object self, object v, Type pt, string pname)
    {
        if (pt == typeof(object)) return v;
        if (pt == typeof(string)) return Rt.IsNullish(v) ? null : Rt.ToString(v);
        if (pt == typeof(double)) return Rt.ToNumber(v);
        if (pt == typeof(int)) return Rt.Box(Rt.ToInt32(v));
        if (pt == typeof(uint)) return Rt.ToUint32(v);
        if (pt == typeof(bool)) return Rt.Box(Rt.ToBoolean(v));
        if (pt == typeof(float)) return (float)Rt.ToNumber(v);
        if (Rt.IsNullish(v)) return null;
        if (pt.IsInstanceOfType(v)) return v;
        throw Of(self).TypeError($"Error #1034: Type Coercion failed: cannot convert {Rt.Describe(v)} to {pt.Name} ({pname}).");
    }

    public static object ToAs(object r) => r switch
    {
        null => null,
        bool b => Rt.Box(b),
        int i => Rt.Box(i),
        double d => Rt.Num(d),
        float f => Rt.Num(f),
        uint u => Rt.Uint(u),
        _ => r,
    };
}

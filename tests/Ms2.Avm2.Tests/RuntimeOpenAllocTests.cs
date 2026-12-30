using System.Diagnostics;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// Every dialog open makes a new runtime: the flash classes are bound into it and the movie's and its imports' ABC blocks
/// are loaded. These count what that costs on its own, after the per-process caches are warm: the bytes and time of a new
/// runtime with the flash classes, and of a second open of a dialog movie (the first one fills the caches).
/// </summary>
[DataFixture]
public class RuntimeOpenAllocTests
{
    [Test]
    public void NewRuntimeWithFlashClasses()
    {
        static void New() { var rt = new Runtime(); Player.InstallFlash(rt); }
        New();
        long bytes = Alloc.Least(New);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) New();
        double ms = sw.Elapsed.TotalMilliseconds / 20;
        TestContext.WriteLine($"new runtime + flash classes: {bytes} B, {ms:F3} ms");
        Assert.That(bytes, Is.LessThan(100_000));   // 66664 B; 285776 B while every class was defined in every runtime, 925752 B while each runtime described the classes again, 1052608 B while each subclass copied its base's binding arrays, more while each native global and constant copied every slot
    }

    /// <summary>A window the engine draws has a player with no movie in it: its runtime holds what the player asks for.</summary>
    [Test]
    public void ANativeWindowsRuntimeHoldsOnlyWhatItUses()
    {
        static Player New() => new(new Runtime(), new System.Text.Json.Nodes.JsonObject
            { ["movie"] = "x", ["fps"] = 60, ["stage"] = new System.Text.Json.Nodes.JsonObject { ["width"] = 100.0, ["height"] = 100.0 } });
        New();
        long bytes = Alloc.Least(() => New());
        TestContext.WriteLine($"runtime and player of a window without a movie: {bytes} B");
        Assert.That(bytes, Is.LessThan(110_000));   // 77312 B; 289587 B while all classes were defined in it
    }

    /// <summary>A class defined at its first use is the one a runtime with all of them has, whichever is asked first.</summary>
    [Test]
    public void AClassAskedAloneIsTheSameAsAmongAll()
    {
        var all = new Runtime(); Player.InstallFlash(all); all.DefineAll();
        var names = Builtins.Later.Concat(all.FlashClasses).Select(kv => kv.Value.Ns.Uri.Length == 0 ? kv.Key : kv.Value.Ns.Uri + "." + kv.Key).ToList();
        Assert.That(names, Has.Count.GreaterThan(100));
        static string Of(TraitTable t) => string.Join(",", t.All.Select(b => $"{b.Kind} {b.Ns.Uri}:{b.Local}").OrderBy(x => x, StringComparer.Ordinal));
        foreach (var n in names)
        {
            var rt = new Runtime(); Player.InstallFlash(rt);
            AsClass one = rt.GetClass(n), among = all.GetClass(n);
            Assert.That(one, Is.Not.Null, n);
            Assert.That(rt.GetClass(n), Is.SameAs(one), n);
            Assert.That(one.Name, Is.EqualTo(n));
            Assert.That(one.Super?.Name, Is.EqualTo(among.Super?.Name), n);
            Assert.That(one.Super, Is.SameAs(rt.GetClass(among.Super.Name)), n);
            Assert.That(Of(one.Traits), Is.EqualTo(Of(among.Traits)), n);
            Assert.That(Of(one.InstanceTraits), Is.EqualTo(Of(among.InstanceTraits)), n);
            Assert.That(rt.GetClass("other." + n), Is.Null, n);
        }
    }

    /// <summary>A name is found in the packages it is asked in only, a class that waits as one that is defined.</summary>
    [Test]
    public void AWaitingClassAnswersTheNamesADefinedOneDoes()
    {
        Runtime New() { var rt = new Runtime(); Player.InstallFlash(rt); return rt; }
        Ns pub = Ns.Get(NsKind.Public, ""), display = Ns.Get(NsKind.Public, "flash.display"), face = Ns.Get(NsKind.Public, "flash.display:IThing");
        foreach (var local in new[] { "Sprite", "Date" })
            foreach (var set in new[] { new[] { pub }, new[] { display }, new[] { pub, display }, new[] { face }, new[] { Ns.AS3 }, System.Array.Empty<Ns>() })
            {
                Runtime waits = New(), has = New(); has.DefineAll();
                var n = new Name(local, set);
                Assert.That(waits.FindDefinition(n) != null, Is.EqualTo(has.FindDefinition(n) != null), $"{local} in {string.Join(" ", set.Select(x => x.Uri))}");
            }
        Assert.That(new Runtime().GetClass("flash.display.Sprite"), Is.Null, "a runtime that was given no flash classes");
    }

    [Test]
    [GameData]
    public void SecondOpenOfADialog()
    {
        var d = DataSets.Dir();
        var packs = new PackSet(d);
        var src = new MovieSource(k => packs.FindByFileName("Resource/Gfx", k + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null);
        void Open() => src.Open("uiquestdialog", r => r.Budget = 20_000_000);
        Open();
        long bytes = Alloc.Least(Open);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) Open();
        double ms = sw.Elapsed.TotalMilliseconds / 10;
        TestContext.WriteLine($"second open of uiquestdialog: {bytes} B, {ms:F3} ms");
        Assert.That(bytes, Is.LessThan(1_250_000));   // 1116208 B (Release); 1747648 B while each runtime described the flash classes again, 2589464 B while every loaded script's traits were bound at load
    }

    /// <summary>A dialog's movie and its imports load hundreds of scripts and run a few dozen: a script's traits are bound
    /// when it is first used (its definition looked up, or run as the entry script), never at load.</summary>
    [Test]
    [GameData]
    public void OnlyUsedScriptsBindTheirTraits()
    {
        var packs = new PackSet(DataSets.Dir());
        var src = new MovieSource(k => packs.FindByFileName("Resource/Gfx", k + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null);
        var (rt, player) = src.Open("uiquestdialog", r => r.Budget = 20_000_000);
        player.External = (n, a) => null;
        player.Start();
        int loaded = 0, bound = 0, started = 0;
        foreach (var ctx in rt.Abcs)
            foreach (var so in ctx.Scripts)
            {
                loaded++;
                if (so.Traits != null) bound++;
                if (so.Started) started++;
                Assert.That(so.Traits != null, Is.EqualTo(so.Started), $"{ctx.Label} script {ctx.Scripts.IndexOf(so)}");
            }
        TestContext.WriteLine($"uiquestdialog: {loaded} scripts loaded, {bound} bound, {started} started");
        Assert.That(started, Is.GreaterThan(0));
        Assert.That(bound, Is.LessThan(loaded / 4), "the scripts' traits were bound at load");
    }

    /// <summary>A dialog that opens on its own in play (the revival dialog) is warmed on a worker thread while the field
    /// loads: its first open then reads no movie and costs what a second open costs (no parse, no ABC parse, no layout).</summary>
    [Test]
    [GameData]
    public void AWarmedDialogsFirstOpenCostsASecondOpen()
    {
        var packs = new PackSet(DataSets.Dir());
        int reads = 0;
        byte[] Read(string k) { Interlocked.Increment(ref reads); return packs.FindByFileName("Resource/Gfx", k + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null; }
        const string movie = "uirevivaldialog";
        Assert.That(Read(movie), Is.Not.Null, "both data sets have " + movie);
        var src = new MovieSource(Read);
        Player.InstallFlash(new Runtime());       // the flash classes are described once per process, by the login's first movie
        System.Threading.Tasks.Task.Run(() => src.Warm(movie)).Wait();
        int warmed = reads;
        long first = GC.GetAllocatedBytesForCurrentThread();
        src.Open(movie, r => r.Budget = 20_000_000);
        first = GC.GetAllocatedBytesForCurrentThread() - first;
        int afterOpen = reads;
        long second = Alloc.Least(() => src.Open(movie, r => r.Budget = 20_000_000));
        TestContext.WriteLine($"{movie}: {warmed - 1} movies read by the warm, first open {first} B, second open {second} B");
        Assert.That(afterOpen, Is.EqualTo(warmed), "the first open read a movie the warm left out");
        Assert.That(first, Is.LessThan(second + 400_000), "the first open parsed what the warm should have");
    }

    /// <summary>The libraries a dialog imports (the name tags, the shared components) are read on a worker thread while the
    /// field loads, as an import reads them: the first open of a dialog that imports only those then reads its own movie
    /// and builds no library layout on the opening thread.</summary>
    [Test]
    [GameData]
    public void AWarmedLibraryIsNotReadOrBuiltByTheFirstOpen()
    {
        var packs = new PackSet(DataSets.Dir());
        int reads = 0;
        byte[] Read(string k) { Interlocked.Increment(ref reads); return packs.FindByFileName("Resource/Gfx", k + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null; }
        const string movie = "uimyinfodialog";
        var m = Read(movie) is { } b ? Ms2.Swf.SwfMovie.ParseLight(b) : null;
        Assert.That(m, Is.Not.Null, "both data sets have " + movie);
        var libs = m.Imports.Select(g => System.IO.Path.GetFileNameWithoutExtension(g.Url)).ToList();
        var src = new MovieSource(Read);
        System.Threading.Tasks.Task.Run(() => { foreach (var k in libs) src.WarmLibrary(k); }).Wait();
        int warmed = reads;
        long layouts = GC.GetAllocatedBytesForCurrentThread();
        foreach (var k in libs) src.Layout(k);
        layouts = GC.GetAllocatedBytesForCurrentThread() - layouts;
        src.Open(movie, r => r.Budget = 20_000_000);
        TestContext.WriteLine($"{movie}: imports {string.Join(",", libs)}, {warmed - 1} movies read by the warm, library layouts after it {layouts} B, open read {reads - warmed}");
        Assert.That(layouts, Is.LessThan(16 * 1024), "a library layout was built after the warm");
        Assert.That(reads - warmed, Is.EqualTo(1), "the open read a library the warm left out");
    }

    /// <summary>A method body is decoded the first time it runs in a process (each new movie source's blocks again): the
    /// decode makes the arrays it keeps and nothing else, and reads every body of a dialog and its imports as the
    /// instruction list does (targets, cases and handlers as instruction indexes).</summary>
    [Test]
    [GameData]
    public void ABodysDecodeMakesOnlyTheArraysItKeeps()
    {
        var packs = new PackSet(DataSets.Dir());
        var src = new MovieSource(k => packs.FindByFileName("Resource/Gfx", k + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null);
        var (rt, _) = src.Open("uimyinfodialog", r => r.Budget = 20_000_000);
        var bodies = new List<(AbcContext Ctx, Ms2.Swf.Abc.MethodInfo M)>();
        foreach (var ctx in rt.Abcs) foreach (var m in ctx.Abc.Methods) if (m.Body != null) bodies.Add((ctx, m));
        var codes = new AbcContext.Code[bodies.Count];
        long made = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < codes.Length; i++) codes[i] = bodies[i].Ctx.CodeFor(bodies[i].M);
        made = GC.GetAllocatedBytesForCurrentThread() - made;
        static long Arr(long n, int size) => 24 + (n * size + 7) / 8 * 8;
        long kept = 0, ins = 0;
        for (int i = 0; i < codes.Length; i++)
        {
            var c = codes[i]; int n = c.Op.Length; ins += n;
            kept += 72 + Arr(n, 1) + 4 * Arr(n, 4) + Arr(n, 8) + Arr(c.Handlers.Length, 20);
            foreach (var cs in c.Cases) if (cs != null) kept += Arr(cs.Length, 4);
            var want = Reference(bodies[i].M);
            string at = $"{bodies[i].Ctx.Label} method {bodies[i].M.Index}";
            Assert.That(c.Op, Is.EqualTo(want.Op), at); Assert.That(c.A, Is.EqualTo(want.A), at); Assert.That(c.B, Is.EqualTo(want.B), at);
            Assert.That(c.Target, Is.EqualTo(want.Target), at); Assert.That(c.Off, Is.EqualTo(want.Off), at);
            Assert.That(c.Cases, Is.EqualTo(want.Cases), at); Assert.That(c.Handlers, Is.EqualTo(want.Handlers), at);
        }
        TestContext.WriteLine($"uimyinfodialog + imports: {codes.Length} bodies, {ins} instructions, decode made {made / 1024} KB, kept {kept / 1024} KB");
        Assert.That(made, Is.LessThan(kept * 11 / 10), "the decode made more than the arrays it keeps");   // 1.00x; 4.7x while each body was read into an object per instruction, a list, an offset map and LINQ copies
    }

    [Test]
    [GameData]
    public void ABodysPoolOperandsAreReadIntoOnlyTheArrayKept()
    {
        // generated UI code reads a body's pool operands at its first run (the game's path); the read must make the kept array only
        var packs = new PackSet(DataSets.Dir());
        var src = new MovieSource(k => packs.FindByFileName("Resource/Gfx", k + ".gfx") is { } e ? packs.Read("Resource/Gfx", e) : null);
        var (rt, _) = src.Open("uimyinfodialog", r => r.Budget = 20_000_000);
        var bodies = new List<Ms2.Swf.Abc.MethodInfo>();
        foreach (var ctx in rt.Abcs) foreach (var m in ctx.Abc.Methods) if (m.Body != null) bodies.Add(m);
        var got = new int[bodies.Count][];
        long made = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < got.Length; i++) got[i] = Ms2.Swf.Abc.Translator.ConstOperands(bodies[i]);
        made = GC.GetAllocatedBytesForCurrentThread() - made;
        var pool = typeof(Ms2.Swf.Abc.Translator).GetMethod("PoolOperand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .CreateDelegate<Func<byte, bool>>();
        long kept = 0, ops = 0;
        for (int i = 0; i < got.Length; i++)
        {
            if (got[i].Length > 0) kept += 24 + (got[i].Length * 4L + 7) / 8 * 8;
            ops += got[i].Length;
            var want = Ms2.Swf.Abc.Disasm.Decode(bodies[i].Body.Code).Where(x => pool(x.Op)).Select(x => x.A).ToArray();
            Assert.That(got[i], Is.EqualTo(want), $"method {bodies[i].Index}");
        }
        TestContext.WriteLine($"uimyinfodialog + imports: {got.Length} bodies, {ops} pool operands, read made {made / 1024} KB, kept {kept / 1024} KB");
        Assert.That(made, Is.LessThan(kept * 11 / 10 + 1024), "the pool operand read made more than the arrays it keeps");
    }

    /// <summary>The instruction-list decode the kept arrays must equal.</summary>
    static AbcContext.Code Reference(Ms2.Swf.Abc.MethodInfo m)
    {
        var ins = Ms2.Swf.Abc.Disasm.Decode(m.Body.Code);
        var at = new Dictionary<int, int>();
        for (int i = 0; i < ins.Count; i++) at[ins[i].Off] = i;
        at[m.Body.Code.Length] = ins.Count;
        int Idx(int off)
        {
            if (at.TryGetValue(off, out var x)) return x;
            int best = int.MaxValue, idx = at.Count;
            foreach (var (o, i) in at) if (o >= off && o < best) { best = o; idx = i; }
            return idx;
        }
        return new AbcContext.Code
        {
            Op = ins.Select(i => i.Op).ToArray(), A = ins.Select(i => i.A).ToArray(), B = ins.Select(i => i.B).ToArray(),
            Target = ins.Select(i => i.Target >= 0 ? Idx(i.Target) : -1).ToArray(),
            Cases = ins.Select(i => i.Cases?.Select(Idx).ToArray()).ToArray(),
            Off = ins.Select(i => i.Off).ToArray(),
            Handlers = m.Body.Exceptions.Select(e => (Idx(e.From), Idx(e.To), Idx(e.Target), e.ExcType, e.VarName)).ToArray(),
        };
    }

    [Test]
    public void ABlockLoadedTwiceIntoOneRuntimeHasItsOwnPrivateNamespaces()
    {
        // the namespaces are kept per block for the process; a second load into the same runtime must not share the first
        // load's private namespace (each load's private members are its own), while a load into another runtime may
        var abc = new Ms2.Swf.Abc.AbcFile
        {
            Ints = new int[1], Uints = new uint[1], Doubles = new double[1], Strings = new[] { "", "p", "pkg" },
            Namespaces = new[] { new Ms2.Swf.Abc.Namespace { Name = "*" }, new Ms2.Swf.Abc.Namespace { Kind = 0x05, Name = "p" },
                                 new Ms2.Swf.Abc.Namespace { Kind = 0x16, Name = "pkg" } },
            NsSets = new[] { System.Array.Empty<int>() }, Multinames = new[] { new Ms2.Swf.Abc.Multiname { Kind = 0, Name = "*" } },
            Methods = new Ms2.Swf.Abc.MethodInfo[0], Instances = new Ms2.Swf.Abc.InstanceInfo[0],
            Classes = new Ms2.Swf.Abc.ClassInfo[0], Scripts = new Ms2.Swf.Abc.ScriptInfo[0], Hash = "load-twice-test",
        };
        var rt = new Runtime();
        var first = rt.Load(abc, "m:a");
        var second = rt.Load(abc, "m:b");
        Assert.That(first.NsAt(1).Kind, Is.EqualTo(NsKind.Private));
        Assert.That(second.NsAt(1), Is.Not.SameAs(first.NsAt(1)));
        Assert.That(second.NsAt(2), Is.SameAs(first.NsAt(2)));
        var other = new Runtime().Load(abc, "m:a");
        Assert.That(other.NsAt(1).Kind, Is.EqualTo(NsKind.Private));
    }
}

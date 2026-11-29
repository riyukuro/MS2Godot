using System.Text;
using Ms2.Formats.Pack;
using Ms2.Swf;
using Ms2.Swf.Abc;

// AbcProbe: what is in the ActionScript 3 code of the UI movies.
//   AbcProbe stats [--data DIR]                 opcode histogram, classes, external references, shared code over every movie
//   AbcProbe dump <movie> [--class SUBSTR] [--out FILE]   pseudo C# for the classes of one movie
//   AbcProbe classes <movie>                    class list with super classes
//   AbcProbe members [--out FILE]              member use on TextField / TextArea receivers over every movie (TSV: member, uses, movies)
//   AbcProbe grep <regex> [--out FILE]          movie, class and decompiled line of every match over every movie
//   AbcProbe controls [--out FILE]              TSV: the CLIK controls placed over every movie, by kind (placements, movies)
//   AbcProbe contract [--out FILE]              TSV over every movie: classes, method signatures, ExternalInterface.call and getUserData sites
string data = Environment.GetEnvironmentVariable("MS2_DATA");
bool dyn = false; var pos = new List<string>(); string classFilter = null, outFile = null;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--data") data = args[++i];
    else if (args[i] == "--class") classFilter = args[++i];
    else if (args[i] == "--out") outFile = args[++i];
    else if (args[i] == "--dynamic") dyn = true;
    else pos.Add(args[i]);
}
if (pos.Count == 0 || string.IsNullOrEmpty(data)) { Console.Error.WriteLine("usage: AbcProbe stats|dump|classes [movie] [--data DIR] (MS2_DATA)"); return 2; }
var packs = new PackSet(data);

List<(string Name, AbcFile Abc)> LoadAbc(string entry)
{
    var m = SwfMovie.Parse(packs.Read("Resource/Gfx", entry));
    return m.AbcBlocks.Select(b => (b.Name, AbcFile.Parse(b.Data))).ToList();
}

switch (pos[0])
{
    case "dump":
    {
        var entry = pos[1].Contains('.') ? pos[1] : pos[1] + ".gfx";
        var sb = new StringBuilder();
        int classes = 0; int methods = 0, unstructured = 0, unknown = 0, merges = 0, tries = 0, switches = 0;
        foreach (var (_, abc) in LoadAbc(entry))
        {
            var d = new Decompiler(abc) { AllDynamic = dyn };
            for (int ci = 0; ci < abc.Instances.Length; ci++)
            {
                var n = abc.ClassName(ci);
                if (classFilter != null && !n.Contains(classFilter, StringComparison.OrdinalIgnoreCase)) continue;
                sb.AppendLine(d.Class(ci)); classes++;
            }
            methods += d.Methods; unstructured += d.Unstructured; unknown += d.Unknown; merges += d.StackMerges; tries += d.TryBlocks; switches += d.Switches;
        }
        Console.Error.WriteLine($"{classes} classes, {methods} method bodies, {unstructured} gotos, {switches} switches, {merges} stack merges, {tries} methods with try/catch, {unknown} unsupported");
        if (outFile != null) File.WriteAllText(outFile, sb.ToString()); else Console.Write(sb);
        return 0;
    }
    case "classes":
    {
        foreach (var (_, abc) in LoadAbc(pos[1].Contains('.') ? pos[1] : pos[1] + ".gfx"))
            for (int ci = 0; ci < abc.Instances.Length; ci++)
                Console.WriteLine($"{abc.ClassName(ci)} : {abc.Name(abc.Instances[ci].Super)}");
        return 0;
    }
    case "stats": return Stats.Run(packs);
    case "members":
    {
        // Which members the movies use on a TextField / TextArea. The decompiler types fields and parameters but not locals, so a
        // receiver counts when it is a field or parameter declared TextField / TextArea (or the TextFieldEx static helpers);
        // a call is a row of its own by argument count.
        var rxField = new System.Text.RegularExpressions.Regex(@"^\s+(?:public|private|protected|internal)\s+(?:static\s+)?(?:TextField|TextArea)\s+(\w+)\s*[;=]");
        var rxHead = new System.Text.RegularExpressions.Regex(@"^  [^/\s].*\((.*)\)\s*\{\s*$");
        var rxParam = new System.Text.RegularExpressions.Regex(@"(?:TextField|TextArea)\s+(a\d+)");
        var rxEx = new System.Text.RegularExpressions.Regex(@"TextFieldEx\.(\w+)");
        var uses = new SortedDictionary<string, (int N, HashSet<string> Movies)>();
        // a call is a row of its own by argument count: getTextFormat() and getTextFormat(b, e) differ
        static string Call(string open, string l, int end)
        {
            if (open != "(" && open != "()") return "";
            if (open == "()") return "(0)";
            int depth = 1, n = 1;
            for (int i = end; i < l.Length && depth > 0; i++) { char ch = l[i]; if (ch is '(' or '[' or '{') depth++; else if (ch is ')' or ']' or '}') depth--; else if (ch == ',' && depth == 1) n++; }
            return "(" + n + ")";
        }
        void Hit(string m, string movie) { uses.TryGetValue(m, out var c); (c.Movies ??= new()).Add(movie); uses[m] = (c.N + 1, c.Movies); }
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e))
        {
            SwfMovie sm;
            try { sm = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); } catch (FormatException) { continue; }
            var movie = Path.GetFileNameWithoutExtension(e).ToLowerInvariant();
            foreach (var (_, raw) in sm.AbcBlocks)
            {
                var abc = AbcFile.Parse(raw);
                var d = new Decompiler(abc);
                var text = new List<string>();
                for (int ci = 0; ci < abc.Instances.Length; ci++) text.AddRange(d.Class(ci).Split('\n'));
                var names = new HashSet<string>();
                foreach (var l in text) { var m = rxField.Match(l); if (m.Success) names.Add(m.Groups[1].Value); }
                var paramNames = new HashSet<string>();
                foreach (var l in text)
                {
                    var h = rxHead.Match(l);
                    if (h.Success) { paramNames.Clear(); foreach (System.Text.RegularExpressions.Match pm in rxParam.Matches(h.Groups[1].Value)) paramNames.Add(pm.Groups[1].Value); }
                    foreach (System.Text.RegularExpressions.Match em in rxEx.Matches(l)) Hit("TextFieldEx." + em.Groups[1].Value, movie);
                    foreach (var n in names)
                        foreach (System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(l, @"(?<![\w])(?:\w+\.)*" + System.Text.RegularExpressions.Regex.Escape(n) + @"\.(\w+)(\(\)|\()?"))
                            Hit(mm.Groups[1].Value + Call(mm.Groups[2].Value, l, mm.Index + mm.Length), movie);
                    foreach (var n in paramNames)
                        foreach (System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(l, @"(?<![\w.])" + n + @"\.(\w+)(\(\)|\()?"))
                            Hit(mm.Groups[1].Value + Call(mm.Groups[2].Value, l, mm.Index + mm.Length), movie);
                }
            }
        }
        var sbm = new StringBuilder();
        foreach (var (m, c) in uses) sbm.Append(m).Append('\t').Append(c.N).Append('\t').Append(c.Movies.Count).Append('\t').AppendLine(string.Join(",", c.Movies.Take(6)));
        File.WriteAllText(outFile ?? "members.tsv", sbm.ToString());
        return 0;
    }
    case "contract":
    {
        // TSV over every movie: class rows, instance method signatures, ExternalInterface.call sites (one line of
        // decompiled code each). The input of the C++ <-> AS data contract; shared library classes show up in many movies.
        var w = new StringBuilder();
        var rx = new System.Text.RegularExpressions.Regex("ExternalInterface\\.call\\(.*?, \\\"(\\w+)\\\"");
        var ud = new System.Text.RegularExpressions.Regex("getUserData\\([^,]+, \\\"(\\w+)\\\"");
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e))
        {
            SwfMovie sm;
            try { sm = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); } catch (FormatException) { continue; }
            var movie = Path.GetFileNameWithoutExtension(e).ToLowerInvariant();
            foreach (var (_, raw) in sm.AbcBlocks)
            {
                var abc = AbcFile.Parse(raw);
                var d = new Decompiler(abc) { AllDynamic = true };
                for (int ci = 0; ci < abc.Instances.Length; ci++)
                {
                    var cn = abc.ClassName(ci);
                    w.Append("class\t").Append(movie).Append('\t').Append(cn).Append('\t').AppendLine(abc.Name(abc.Instances[ci].Super));
                    foreach (var t in abc.Instances[ci].Traits)
                    {
                        if (t.Kind is not (TraitKind.Method or TraitKind.Setter)) continue;
                        var mi = abc.Methods[t.MethodIndex];
                        var ps = Enumerable.Range(0, mi.ParamCount).Select(i => (mi.ParamNames != null && i < mi.ParamNames.Length ? mi.ParamNames[i] : "p" + i) + ":" + abc.Local(mi.ParamTypes[i]));
                        if (mi.NeedRest) ps = ps.Append("...rest");
                        w.Append(t.Kind == TraitKind.Setter ? "set\t" : "fn\t").Append(movie).Append('\t').Append(cn).Append('\t').Append(abc.Local(t.Name)).Append('\t')
                         .Append(string.Join(", ", ps)).Append('\t').AppendLine(abc.Local(mi.ReturnType));
                    }
                    foreach (var line in d.Class(ci).Split('\n'))
                    {
                        foreach (System.Text.RegularExpressions.Match mt in ud.Matches(line))
                            w.Append("ud\t").Append(movie).Append('\t').Append(cn).Append('\t').Append(mt.Groups[1].Value).Append('\t').AppendLine(line.Trim().Replace('\t', ' '));
                        foreach (System.Text.RegularExpressions.Match mt in rx.Matches(line))
                            w.Append("cb\t").Append(movie).Append('\t').Append(cn).Append('\t').Append(mt.Groups[1].Value).Append('\t').AppendLine(line.Trim().Replace('\t', ' '));
                    }
                }
            }
        }
        File.WriteAllText(outFile ?? "contract.tsv", w.ToString());
        return 0;
    }
    case "grep":
    {
        // grep <regex>: every decompiled line that matches, as movie <tab> class <tab> line (one line per site)
        var rxg = new System.Text.RegularExpressions.Regex(pos[1]);
        var w = new StringBuilder();
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e))
        {
            SwfMovie sm;
            try { sm = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); } catch (FormatException) { continue; }
            foreach (var (_, raw) in sm.AbcBlocks)
            {
                var abc = AbcFile.Parse(raw);
                var d = new Decompiler(abc) { AllDynamic = true };
                for (int ci = 0; ci < abc.Instances.Length; ci++)
                {
                    var txt = d.Class(ci);
                    if (!rxg.IsMatch(txt)) continue;
                    var cls = abc.ClassName(ci);
                    foreach (var line in txt.Split('\n'))
                        if (rxg.IsMatch(line)) w.Append(e).Append('\t').Append(cls).Append('\t').Append(line.Trim()).Append('\n');
                }
            }
        }
        if (outFile != null) File.WriteAllText(outFile, w.ToString()); else Console.Write(w.ToString());
        return 0;
    }
    case "controls":
    {
        // controls [--out FILE]: the CLIK controls placed in every movie, by the first CLIK class each placed symbol's class
        // derives from (its own movie's ABC). TSV: kind, placements, movies; then movies with a placed control and the
        // placements whose symbol comes from another movie (imports; counted by their export name).
        string[] kinds = { "scaleform.clik.controls.CheckBox", "scaleform.clik.controls.RadioButton", "scaleform.clik.controls.DropdownMenu",
            "scaleform.clik.controls.ListItemRenderer", "scaleform.clik.controls.ScrollBar", "scaleform.clik.controls.ScrollIndicator",
            "scaleform.clik.controls.Slider", "scaleform.clik.controls.ButtonBar", "scaleform.clik.controls.ScrollingList",
            "scaleform.clik.controls.TileList", "scaleform.clik.controls.OptionStepper", "scaleform.clik.controls.NumericStepper",
            "scaleform.clik.controls.Button", "scaleform.clik.core.UIComponent" };
        var counts = new Dictionary<string, (int Places, HashSet<string> Movies)>();
        var imported = new Dictionary<string, int>();
        var byClass = new Dictionary<(string Cls, string Kind), int>();
        var sound = new Dictionary<string, (int Places, HashSet<string> Movies)>();
        int moviesWith = 0, movies = 0;
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e))
        {
            SwfMovie sm;
            try { sm = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); } catch (FormatException) { continue; }
            movies++;
            var super = new Dictionary<string, string>();
            foreach (var (_, raw) in sm.AbcBlocks)
            {
                var abc = AbcFile.Parse(raw);
                for (int ci = 0; ci < abc.Instances.Length; ci++) super[abc.ClassName(ci)] = abc.Name(abc.Instances[ci].Super);
            }
            string KindOf(string cls)
            {
                for (int guard = 0; cls != null && guard < 64; guard++)
                {
                    if (Array.IndexOf(kinds, cls) >= 0) return cls;
                    // the game's own controls (scaleform.ms2.controls.TabButton, DropDownMenu, ...) count as their own kind
                    if (cls.StartsWith("scaleform.ms2.controls.", StringComparison.Ordinal) && cls.IndexOf('.', 23) < 0) return cls;
                    if (!super.TryGetValue(cls, out cls)) return null;
                }
                return null;
            }
            var importName = sm.Imports.SelectMany(g => g.Assets).GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First().Name);
            bool any = false;
            List<string> Chain(string cls)
            {
                var chain = new List<string>();
                for (int guard = 0; cls != null && guard < 64; guard++) { chain.Add(cls); if (!super.TryGetValue(cls, out cls)) break; }
                return chain;
            }
            string ClassOf(int id) => sm.SymbolClasses.TryGetValue(id, out var c) ? c : sm.Characters.TryGetValue(id, out var ch) ? ch.ClassName : null;
            static bool Has(List<string> chain, string part) => chain.Exists(c => c.Contains(part, StringComparison.OrdinalIgnoreCase));
            // the sound kind of a placement whose class derives from CLIK's Button (every one plays its sound map from
            // setState): by the control it sits in (a scroll bar's arrows and thumb, a slider's thumb, a drop-down's list),
            // then by its own class
            string SoundKind(List<string> self, List<string> parent)
            {
                if (!self.Contains("scaleform.clik.controls.Button")) return null;
                if (Has(parent, "ScrollBar") || Has(parent, "ScrollIndicator")) return "scroll";
                if (Has(parent, "Slider")) return "slider";
                if (Has(self, "CheckBox")) return "check box";
                if (Has(self, "RadioButton")) return "radio";
                if (Has(self, "DropDown")) return "combo";
                if (Has(self, "ListItemRenderer") || Has(self, "Renderer")) return "list select";
                if (Has(self, "Tab")) return "tab";
                return "button";
            }
            void Walk(Timeline t, List<string> parent)
            {
                if (t == null) return;
                foreach (var frame in t.Frames)
                    foreach (var op in frame)
                    {
                        if (op.Place?.CharacterId is not int id) continue;
                        string cls = sm.SymbolClasses.TryGetValue(id, out var c) ? c : sm.Characters.TryGetValue(id, out var ch) ? ch.ClassName : null;
                        var kind = cls == null ? null : KindOf(cls.Replace("::", "."));
                        if (kind == null && cls != null && cls.Contains("::")) kind = KindOf(cls);
                        if (cls != null && SoundKind(Chain(cls.Replace("::", ".")), parent) is { } sk)
                        {
                            if (!sound.TryGetValue(sk, out var sv)) sv = (0, new HashSet<string>());
                            sv.Movies.Add(e);
                            sound[sk] = (sv.Places + 1, sv.Movies);
                        }
                        if (kind != null)
                        {
                            any = true;
                            byClass[(cls, kind)] = byClass.GetValueOrDefault((cls, kind)) + 1;
                            if (!counts.TryGetValue(kind, out var v)) v = (0, new HashSet<string>());
                            v.Movies.Add(e);
                            counts[kind] = (v.Places + 1, v.Movies);
                        }
                        else if (importName.TryGetValue(id, out var name))
                            imported[name] = imported.GetValueOrDefault(name) + 1;
                    }
            }
            Walk(sm.Root, new List<string>());
            foreach (var ch in sm.Characters.Values)
                if (ch.Timeline != null) Walk(ch.Timeline, ClassOf(ch.Id) is { } pc ? Chain(pc.Replace("::", ".")) : new List<string>());
            if (any) moviesWith++;
        }
        var w = new StringBuilder();
        foreach (var (k, v) in counts.OrderByDescending(p => p.Value.Places)) w.Append(k).Append('\t').Append(v.Places).Append('\t').Append(v.Movies.Count).Append('\n');
        w.Append($"movies\t{movies}\twith a control\t{moviesWith}\n");
        foreach (var (k, v) in sound.OrderByDescending(p => p.Value.Places)) w.Append("sound\t").Append(k).Append('\t').Append(v.Places).Append('\t').Append(v.Movies.Count).Append('\n');
        foreach (var ((cls, kind), n) in byClass.OrderByDescending(p => p.Value)) w.Append("class\t").Append(cls).Append('\t').Append(kind).Append('\t').Append(n).Append('\n');
        foreach (var (name, n) in imported.OrderByDescending(p => p.Value).Take(40)) w.Append("import\t").Append(name).Append('\t').Append(n).Append('\n');
        if (outFile != null) File.WriteAllText(outFile, w.ToString()); else Console.Write(w.ToString());
        return 0;
    }
    case "decompile-all":
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int movies = 0, classes = 0, methods = 0, gotos = 0, switches = 0, merges = 0, tries = 0, unknown = 0, lines = 0;
        var callbacks = new Dictionary<string, HashSet<string>>(); var rx = new System.Text.RegularExpressions.Regex("ExternalInterface\\.call\\(.*?, \\\"(\\w+)\\\"");
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e))
        {
            SwfMovie sm;
            try { sm = SwfMovie.Parse(packs.Read("Resource/Gfx", e)); } catch (FormatException) { continue; }
            if (sm.AbcBlocks.Count == 0) continue;
            movies++;
            foreach (var (_, raw) in sm.AbcBlocks)
            {
                var abc = AbcFile.Parse(raw);
                var d = new Decompiler(abc) { AllDynamic = true };
                for (int ci = 0; ci < abc.Instances.Length; ci++)
                {
                    var txt = d.Class(ci); lines += txt.Count(c => c == '\n'); classes++;
                    foreach (System.Text.RegularExpressions.Match mt in rx.Matches(txt)) { if (!callbacks.TryGetValue(mt.Groups[1].Value, out var hs)) callbacks[mt.Groups[1].Value] = hs = new(); hs.Add(e); }
                }
                methods += d.Methods; gotos += d.Unstructured; switches += d.Switches; merges += d.StackMerges; tries += d.TryBlocks; unknown += d.Unknown;
            }
        }
        Console.WriteLine($"decompiled {movies} movies, {classes} classes, {methods} method bodies, {lines} lines in {sw.Elapsed.TotalSeconds:F0}s; gotos {gotos}, switches {switches}, stack merges {merges}, methods with try/catch {tries}, decompile failures/unsupported {unknown}");
        Console.WriteLine($"ExternalInterface.call callback names found in the code: {callbacks.Count} distinct, {callbacks.Sum(k => k.Value.Count)} (name, movie) pairs");
        foreach (var k in callbacks.OrderByDescending(k => k.Value.Count).Take(15)) Console.WriteLine($"  {k.Key} in {k.Value.Count} movies");
        return 0;
    }
}
return 2;

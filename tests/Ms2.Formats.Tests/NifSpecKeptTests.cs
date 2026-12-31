using System.Xml.Linq;
using Ms2.Formats.Nif;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The nif description keeps what the readers ask of nif.xml and not the document: the same names, bases and fields as the
/// file, and no element or description text in memory.</summary>
public class NifSpecKeptTests
{
    [Test]
    public void TypesAndFieldsAreTheFiles()
    {
        var path = NifEnv.NifXml();
        var root = XDocument.Load(path).Root!;
        var spec = new NifSpec(path);
        var objects = root.Elements("niobject").ToDictionary(e => (string)e.Attribute("name"));
        var structs = root.Elements("struct").ToDictionary(e => (string)e.Attribute("name"));
        Assert.That(objects, Has.Count.GreaterThan(100));

        List<string> Expected(XElement e)
        {
            var own = e.Elements("field").Where(f => (string)f.Attribute("abstract") != "true"
                && ((string)f.Attribute("since") is not { } since || NifExpr.ParseVersion(since) <= spec.Version)
                && ((string)f.Attribute("until") is not { } until || NifExpr.ParseVersion(until) >= spec.Version)
                && ((string)f.Attribute("vercond") is not { } cond || spec.EvalGlobal(spec.Expr(cond)) != 0))
                .Select(f => string.Join("|", (string)f.Attribute("name"), (string)f.Attribute("type"), (string)f.Attribute("template"), (string)f.Attribute("onlyT"),
                    (string)f.Attribute("excludeT"), (string)f.Attribute("width"), (string)f.Attribute("binary") == "true", f.Attribute("cond") != null, f.Attribute("length") != null,
                    f.Attributes().Count(a => a.Name.LocalName.StartsWith("arg", StringComparison.Ordinal))));
            var all = (string)e.Attribute("inherit") is { } parent && objects.ContainsKey((string)e.Attribute("name")) ? Expected(objects[parent]) : new List<string>();
            all.AddRange(own);
            return all;
        }

        foreach (var (name, e) in objects.Concat(structs))
        {
            Assert.That(spec.HasObject(name), Is.EqualTo(objects.ContainsKey(name)), name);
            Assert.That(spec.IsStruct(name), Is.EqualTo(structs.ContainsKey(name)), name);
            Assert.That(spec.Fields(name).Select(f => string.Join("|", f.Name, f.Type, f.Template, f.OnlyT, f.ExcludeT, f.WidthName, f.Binary, f.Cond != null, f.Length != null, f.Args.Length)),
                Is.EqualTo(Expected(e)), name);
            for (var (up, at) = (e, name); up != null; up = (string)up.Attribute("inherit") is { } b ? objects[at = b] : null)
                Assert.That(objects.ContainsKey(name) || at == name ? spec.IsA(name, at) : true, name + " is " + at);
        }
    }

    [Test]
    public void TheDocumentIsNotBuilt()
    {
        var path = NifEnv.NifXml();
        _ = new NifSpec(path);
        // alloc-window: the size of one read against a limit hundreds of kilobytes above it
        long before = GC.GetAllocatedBytesForCurrentThread();
        var spec = new NifSpec(path);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.Out.WriteLine($"{bytes / 1048576.0:F2} MB allocated for one read");
        Assert.That(bytes, Is.LessThan(1_700_000), "1.3 MB; with the document 2.3");
        GC.KeepAlive(spec);
    }
}

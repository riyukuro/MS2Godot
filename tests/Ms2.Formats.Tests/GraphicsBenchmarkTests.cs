using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Tests for GraphicsBenchmark (CGameOption::GetBenchmarkLevel @0x1412438f0, gameoption.cpp:1943-2035;
/// SetQuality @0x14125e1f0, gameoptionstruct.cpp:2059-2076) and ScreenModes.Startup fresh-install application
/// (MS2RenderService::OnInit, ms2renderservice.cpp:708-711).
/// </summary>
[DataFixture]
public class GraphicsBenchmarkTests
{
    static readonly XDocument BenchXml = XDocument.Parse("""
        <ms2>
          <vga name="geforce gt 730" value="50" />
          <vga name="geforce gtx 1060" value="180" />
          <vga name="geforce rtx 3080" value="500" />
        </ms2>
        """);

    static readonly XDocument BenchOptXml = XDocument.Parse("""
        <ms2>
          <option level="0" value="60" bandWidth="50" />
          <option level="1" value="150" bandWidth="100" />
          <option level="2" value="300" bandWidth="200" />
          <option level="3" value="600" bandWidth="400" />
        </ms2>
        """);

    [Test]
    public void EvaluateMatchesClientHardwareTierRules()
    {
        // Low VRAM (<= 2048 MB) forces tier 0
        Assert.That(GraphicsBenchmark.Evaluate(1024, "NVIDIA GeForce RTX 3080", BenchXml, BenchOptXml), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(2048, "NVIDIA GeForce RTX 3080", BenchXml, BenchOptXml), Is.EqualTo(0));

        // Software / CPU adapters force tier 0
        Assert.That(GraphicsBenchmark.Evaluate(0, "llvmpipe (LLVM 17.0.6, 256 bits)", BenchXml, BenchOptXml, deviceKind: GpuDeviceKind.Cpu), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(0, "Microsoft Basic Display Driver", BenchXml, BenchOptXml), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(0, "AnyCpuDevice", BenchXml, BenchOptXml, deviceKind: GpuDeviceKind.Cpu), Is.EqualTo(0));

        // NVIDIA prefix stripped and matched case-insensitively (including VRAM suffix normalization)
        Assert.That(GraphicsBenchmark.Evaluate(4096, "NVIDIA GeForce GT 730", BenchXml, BenchOptXml), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(6144, "NVIDIA GeForce GTX 1060", BenchXml, BenchOptXml), Is.EqualTo(2));
        Assert.That(GraphicsBenchmark.Evaluate(6144, "NVIDIA GeForce GTX 1060 6GB", BenchXml, BenchOptXml), Is.EqualTo(2));
        Assert.That(GraphicsBenchmark.Evaluate(10240, "NVIDIA GeForce RTX 3080", BenchXml, BenchOptXml), Is.EqualTo(3));

        // Named post-2016 high-tier discrete GPUs get top tier; unknown discrete and integrated keep client fallback tier 1 (gameoption.cpp:2033)
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce RTX 4090", BenchXml, BenchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(3));
        Assert.That(GraphicsBenchmark.Evaluate(0, "AMD Radeon RX 7900 XTX", BenchXml, BenchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(3));
        Assert.That(GraphicsBenchmark.Evaluate(0, "Unknown Discrete GPU", BenchXml, BenchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(1));
        Assert.That(GraphicsBenchmark.Evaluate(8192, "Unknown Integrated GPU", BenchXml, BenchOptXml, deviceKind: GpuDeviceKind.Integrated), Is.EqualTo(1));
        Assert.That(GraphicsBenchmark.Evaluate(8192, "Unknown Adapter", BenchXml, BenchOptXml), Is.EqualTo(1));

        // Vendor 2 uses bandWidth table (gameoption.cpp:1952-1979)
        Assert.That(GraphicsBenchmark.Evaluate(8192, "Vendor2", BenchXml, BenchOptXml, isVendor2: true, bandwidth: 40), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(8192, "Vendor2", BenchXml, BenchOptXml, isVendor2: true, bandwidth: 150), Is.EqualTo(2));
        Assert.That(GraphicsBenchmark.Evaluate(8192, "Vendor2", BenchXml, BenchOptXml, isVendor2: true, bandwidth: 900), Is.EqualTo(3));
    }

    [Test]
    public void StartupAppliesBenchmarkQualityOnlyWhenFreshAndNeverOverridesAfterSave()
    {
        var modes = new ScreenModes(new[] { new DisplayMode(1920, 1080, 32), new DisplayMode(1024, 768, 32) });
        var g = new GameOption.Graphic();

        // Fresh install applies benchmark tier (Quality, ShadowLevel, EffectStep clamped 1..3)
        modes.Startup(g, fresh: true, 1920, 1080, out bool save, benchmarkQuality: 0);
        Assert.That(save, Is.True);
        Assert.That((g.Quality, g.ShadowLevel, g.EffectStep), Is.EqualTo((0, 0, 1)));

        modes.Startup(g, fresh: true, 1920, 1080, out save, benchmarkQuality: 3);
        Assert.That((g.Quality, g.ShadowLevel, g.EffectStep), Is.EqualTo((3, 3, 3)));

        // After user saves GameOption.xml (fresh becomes false), a second Startup call never overrides saved quality
        var doc = new XDocument(new XElement("ms2"));
        var opt = new GameOption(0);
        opt.GraphicOption.Quality = 2;
        opt.GraphicOption.ShadowLevel = 1;
        opt.GraphicOption.EffectStep = 2;
        opt.Save(doc);
        Assert.That(GameOption.IsCurrent(doc), Is.True);

        var reloaded = new GameOption(0);
        reloaded.Load(doc, _ => false);
        modes.Startup(reloaded.GraphicOption, fresh: false, 1920, 1080, out save, benchmarkQuality: 0);
        Assert.That(save, Is.False);
        Assert.That((reloaded.GraphicOption.Quality, reloaded.GraphicOption.ShadowLevel, reloaded.GraphicOption.EffectStep), Is.EqualTo((2, 1, 2)));
    }

    /// <summary>The HDR option (the bloom) of a first start: off with every card as old as the client's table and with a guess, on with the
    /// newer ones. The quality and the shadows stay what the benchmark gives.</summary>
    [Test, GameData]
    public void OlderCardsStartWithoutTheBloom()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bench = PackXml.Parse(packs.Read("Xml", "table/benchmark.xml"));
        var benchOpt = PackXml.Parse(packs.Read("Xml", "table/benchmarkoption.xml"));
        var quality = GraphicOptionTable.Parse(PackXml.Parse(packs.Read("Xml", "table/graphicoption.xml")));
        Assert.That(quality.IsHdrSupported(3), Is.True);

        GameOption.Graphic FirstStart(string card, GpuDeviceKind kind)
        {
            var g = new GameOption.Graphic();
            new ScreenModes(new[] { new DisplayMode(1920, 1080, 32) }).Startup(g, fresh: true, 1920, 1080, out _,
                GraphicsBenchmark.Evaluate(0, card, bench, benchOpt, deviceKind: kind), quality,
                GraphicsBenchmark.StartsWithHdrBloom(card, bench, kind));
            return g;
        }

        foreach (var (card, level) in new[]
        {
            ("AMD Radeon RX 580", 3), ("Radeon RX 580 Series", 3), ("AMD Radeon RX 580 2048SP", 3),
            ("AMD Radeon RX 480", 3), ("AMD Radeon RX 570", 3), ("AMD Radeon RX 590", 3), ("AMD Radeon RX Vega 56", 3),
            ("NVIDIA GeForce GTX 1080", 3), ("NVIDIA GeForce GTX 1080 Ti", 3), ("NVIDIA GeForce GTX 1070 Ti", 3),
            ("NVIDIA GeForce GTX 1060 6GB", 3), ("NVIDIA GeForce GTX 1050", 2), ("AMD Radeon RX 550", 1), ("AMD Radeon RX 640", 3),
            ("Unknown Discrete GPU", 1),
        })
        {
            var g = FirstStart(card, GpuDeviceKind.Discrete);
            Assert.That(g.DisplayHdr, Is.False, card);
            Assert.That((g.Quality, g.ShadowLevel), Is.EqualTo((level, level)), card);
        }
        Assert.That(FirstStart("Radeon (TM) RX 480 Graphics", GpuDeviceKind.Discrete).DisplayHdr, Is.False, "the name of the Windows driver");
        foreach (var card in new[] { "Intel(R) UHD Graphics 630", "AMD Radeon 780M Graphics", "Intel(R) Arc(TM) B390 GPU" })
            Assert.That(FirstStart(card, GpuDeviceKind.Integrated).DisplayHdr, Is.False, card);
        Assert.That(FirstStart("llvmpipe", GpuDeviceKind.Cpu).DisplayHdr, Is.False);

        foreach (var card in new[]
        {
            "NVIDIA GeForce RTX 3060", "NVIDIA GeForce(R)  RTX 2060", "NVIDIA GeForce RTX 4090", "NVIDIA GeForce GTX 1650", "AMD Radeon RX 5600 XT",
            "AMD Radeon RX 6400", "AMD Radeon RX 6800 XT", "AMD Radeon RX 7900 XTX", "Intel(R) Arc(TM) A750 Graphics",
        })
        {
            var g = FirstStart(card, GpuDeviceKind.Discrete);
            Assert.That((g.DisplayHdr, g.Quality, g.ShadowLevel), Is.EqualTo((true, 3, 3)), card);
        }

        foreach (var chip in new[] { "Mali-G710", "Adreno (TM) 740" })
            Assert.That(GraphicsBenchmark.StartsWithHdrBloom(chip, bench, GpuDeviceKind.Integrated, phone: true), Is.True, "a phone's preset is as before");
    }

    /// <summary>One card has several driver names: with and without "Graphics", "Series" or "(TM)", and with Mesa's "(RADV ...)" at the
    /// end. Each of them gets the card's own level; a card outside the table and a chip inside a processor keep level 1.</summary>
    [Test, GameData]
    public void EveryDriverNameOfACardGetsItsLevel()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bench = PackXml.Parse(packs.Read("Xml", "table/benchmark.xml"));
        var benchOpt = PackXml.Parse(packs.Read("Xml", "table/benchmarkoption.xml"));
        int Level(string name, GpuDeviceKind kind) => GraphicsBenchmark.Evaluate(0, name, bench, benchOpt, deviceKind: kind);

        foreach (var (card, level) in new[] { ("RX 470", 3), ("RX 480", 3), ("RX 570", 3), ("RX 580", 3), ("RX 460", 2), ("RX 550", 1), ("RX 560", 1) })
            foreach (var maker in new[] { "", "AMD " })
                foreach (var radeon in new[] { "Radeon ", "Radeon (TM) ", "Radeon(TM) " })
                    foreach (var end in new[] { "", " Graphics", " Series", " 8GB", " Graphics (RADV POLARIS10)", " Series (RADV POLARIS10)" })
                    {
                        string name = maker + radeon + card + end;
                        Assert.That(Level(name, GpuDeviceKind.Discrete), Is.EqualTo(level), name);
                        Assert.That(GraphicsBenchmark.StartsWithHdrBloom(name, bench, GpuDeviceKind.Discrete), Is.False, name);
                    }

        foreach (var name in new[]
        {
            "AMD Radeon(TM) Graphics", "AMD Radeon Graphics (RADV RAPHAEL)", "AMD Radeon 780M Graphics", "AMD Radeon 780M Graphics (RADV PHOENIX)",
            "AMD Radeon(TM) R5 Graphics", "AMD Radeon(TM) R7 Graphics", "Intel(R) UHD Graphics", "Intel(R) HD Graphics 630",
        })
            Assert.That(Level(name, GpuDeviceKind.Integrated), Is.EqualTo(1), name);
    }

    /// <summary>The names Windows and Mesa give the graphics inside a processor and the laptop chips keep the level they had before the
    /// endings were taken off, and a row of the table is found with an ending as without: no ending turns one card into another.</summary>
    [Test, GameData]
    public void AnEndingTurnsNoCardIntoAnother()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bench = PackXml.Parse(packs.Read("Xml", "table/benchmark.xml"));
        var benchOpt = PackXml.Parse(packs.Read("Xml", "table/benchmarkoption.xml"));
        int Level(string name) => GraphicsBenchmark.Evaluate(0, name, bench, benchOpt);

        foreach (var (name, level) in new[]
        {
            ("Radeon Graphics", 1), ("AMD Radeon(TM) Graphics", 1), ("AMD Radeon(TM) Vega 8 Graphics", 1), ("AMD Radeon Vega 11 Graphics", 1),
            ("AMD Radeon 780M Graphics", 1), ("AMD Radeon 890M Graphics", 1), ("AMD Radeon R7 200 Series", 1), ("AMD Custom GPU 0405 (RADV VANGOGH)", 1),
            ("Intel(R) Iris(R) Xe Graphics", 1), ("Intel(R) Iris(R) Plus Graphics", 1), ("Intel(R) HD Graphics", 1), ("Intel(R) UHD Graphics 630", 1),
            ("Intel(R) Arc(TM) Graphics", 1), ("Intel(R) Arc(TM) A770 Graphics", 3), ("NVIDIA GeForce MX450", 1),
            ("NVIDIA GeForce GTX 1050 Laptop GPU", 2), ("NVIDIA GeForce GTX 1650 Laptop GPU", 3), ("NVIDIA GeForce RTX 3060 Laptop GPU", 3),
        })
            Assert.That(Level(name), Is.EqualTo(level), name);

        var rows = bench.Root!.Elements("vga").Select(v => (string)v.Attribute("name")).Where(n => !string.IsNullOrEmpty(n)).ToList();
        Assert.That(rows, Has.Count.GreaterThan(400));
        foreach (var row in rows)
            foreach (var end in new[] { " Graphics", " Series", " (RADV CHIP)" })
                Assert.That(Level(row + end), Is.EqualTo(Level(row)), row + end);
    }

    /// <summary>Names as the drivers give them: the Vega graphics of a Ryzen are no Vega card, a Mesa name ends in its own driver text, and
    /// the old cards that no row names stay at the level 1 of the client.</summary>
    [Test, GameData]
    public void DriverNamesOfProcessorGraphicsAndMesaFindTheirLevel()
    {
        using var packs = new PackSet(DataSets.Dir());
        var bench = PackXml.Parse(packs.Read("Xml", "table/benchmark.xml"));
        var benchOpt = PackXml.Parse(packs.Read("Xml", "table/benchmarkoption.xml"));
        foreach (var (name, kind, level) in new[]
        {
            ("AMD Radeon(TM) RX Vega 11 Graphics", GpuDeviceKind.Integrated, 1), ("AMD Radeon(TM) RX Vega 10 Graphics", GpuDeviceKind.Integrated, 1),
            ("AMD Radeon(TM) RX Vega 11 Graphics", GpuDeviceKind.Unknown, 1), ("AMD Radeon RX Vega 10 Graphics (RADV RAVEN)", GpuDeviceKind.Unknown, 1),
            ("AMD Radeon(TM) RX Vega 8 Graphics", GpuDeviceKind.Unknown, 1),
            ("AMD Radeon RX Vega 56", GpuDeviceKind.Discrete, 3), ("AMD Radeon RX Vega 64", GpuDeviceKind.Discrete, 3),
            ("Radeon RX Vega 64 (RADV VEGA10)", GpuDeviceKind.Discrete, 3),
            ("AMD Radeon RX 580 Series (radeonsi, polaris10, LLVM 17.0.6, DRM 3.57, 6.8.0-45-generic)", GpuDeviceKind.Discrete, 3),
            ("AMD Radeon RX 480 Graphics (radeonsi, polaris10, LLVM 17.0.6, DRM 3.57, 6.8.0-45-generic)", GpuDeviceKind.Discrete, 3),
            ("AMD Radeon Graphics (radeonsi, raphael_mendocino, LLVM 17.0.6, DRM 3.57, 6.8.0-45-generic)", GpuDeviceKind.Integrated, 1),
            ("AMD Radeon R9 Fury Series", GpuDeviceKind.Discrete, 1), ("AMD Radeon R9 Fury Series (radeonsi, fiji, LLVM 17.0.6)", GpuDeviceKind.Discrete, 1),
            ("AMD Radeon RX 550", GpuDeviceKind.Discrete, 1), ("AMD Radeon RX 560", GpuDeviceKind.Discrete, 1),
            ("AMD Radeon RX 560 Series (radeonsi, polaris11, LLVM 17.0.6)", GpuDeviceKind.Discrete, 1),
        })
            Assert.That(GraphicsBenchmark.Evaluate(0, name, bench, benchOpt, deviceKind: kind), Is.EqualTo(level), name);
    }

    /// <summary>A stored options file keeps its HDR option on every card.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public void AStoredFileKeepsItsBloom(bool stored)
    {
        var g = new GameOption.Graphic { DisplayHdr = stored, Quality = 3, ShadowLevel = 3 };
        new ScreenModes(new[] { new DisplayMode(1920, 1080, 32) }).Startup(g, fresh: false, 1920, 1080, out _, 3, null, hdrBloom: false);
        Assert.That(g.DisplayHdr, Is.EqualTo(stored));
    }

    [Test, GameData]
    public void RealDataBenchmarkTablesEvaluateModernLegacyAndSoftwareAdapters()
    {
        using var packs = new PackSet(DataSets.Dir());
        if (!packs.Exists("Xml", "table/benchmark.xml") || !packs.Exists("Xml", "table/benchmarkoption.xml"))
            Assert.Fail("Expected table/benchmark.xml and table/benchmarkoption.xml in game data");
        var benchXml = PackXml.Parse(packs.Read("Xml", "table/benchmark.xml"));
        var benchOptXml = PackXml.Parse(packs.Read("Xml", "table/benchmarkoption.xml"));

        // Named modern high-tier discrete GPUs + real vendor trademark/spacing strings + GTX 1060 6GB / 1070 Ti / 1080 Ti get top tier (3)
        foreach (var modern in new[]
        {
            "NVIDIA GeForce RTX 2060", "NVIDIA GeForce RTX 3060", "NVIDIA GeForce RTX 3080", "NVIDIA GeForce RTX 4090",
            "NVIDIA  GeForce(R)  RTX 3060", "NVIDIA GeForce(R) GTX 1060 6GB",
            "NVIDIA GeForce GTX 1650", "NVIDIA GeForce GTX 1060 6GB",
            "NVIDIA GeForce GTX 1070 Ti", "NVIDIA GeForce GTX 1080 Ti",
            "AMD Radeon RX 580", "AMD Radeon RX 5600 XT", "AMD Radeon RX 6800 XT", "AMD Radeon RX 7900 XTX",
            "Intel Arc A750", "Intel(R) Arc(TM) A750 Graphics", "Intel(R) Arc(tm) B580 Graphics",
        })
        {
            Assert.That(GraphicsBenchmark.Evaluate(0, modern, benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete),
                Is.EqualTo(3), modern);
        }
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce GTX 1060 6GB", benchXml, benchOptXml), Is.EqualTo(3));

        // Legacy listed GPUs keep their table tiers (including GTX 1050 = tier 2, no false positive from 1070 Ti / 1080 Ti)
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce GTX 1050", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(2));
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce(R) GTX 1050", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(2));

        // Unlisted old/low-end discrete GPUs must NOT jump to tier 3; they keep client fallback tier 1
        foreach (var lowEnd in new[]
        {
            "NVIDIA GeForce GT 610", "NVIDIA GeForce GT 710", "NVIDIA GeForce GT 730", "NVIDIA GeForce GT 1030",
            "NVIDIA GeForce 210", "NVIDIA GeForce MX150", "NVIDIA GeForce MX250", "NVIDIA GeForce MX330",
            "AMD Radeon R5 230", "AMD Radeon R7 240", "AMD Radeon HD 5450", "AMD Radeon HD 6450",
            "AMD Radeon RX 550", "AMD Radeon RX 560",
            "NVIDIA Quadro K420", "NVIDIA Quadro NVS 310",
            "Unknown Discrete GPU",
        })
        {
            Assert.That(GraphicsBenchmark.Evaluate(0, lowEnd, benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete),
                Is.EqualTo(1), lowEnd);
        }

        // Legacy listed GPUs keep their table tiers
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce GTX 1080", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(3));
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce GTX 950", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(2));
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce GTX 960M", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(1));
        Assert.That(GraphicsBenchmark.Evaluate(0, "NVIDIA GeForce GT 720", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Discrete), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(0, "Intel HD P530", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Integrated), Is.EqualTo(0));

        // Software / CPU adapters get tier 0; unknown integrated keeps tier 1 fallback
        Assert.That(GraphicsBenchmark.Evaluate(0, "llvmpipe", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Cpu), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(0, "Microsoft Basic Display Driver", benchXml, benchOptXml), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(0, "Intel UHD Graphics 999", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Integrated), Is.EqualTo(1));
        Assert.That(GraphicsBenchmark.Evaluate(0, "Intel UHD 630", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Integrated), Is.EqualTo(1));
        Assert.That(GraphicsBenchmark.Evaluate(0, "AMD Radeon 780M", benchXml, benchOptXml, deviceKind: GpuDeviceKind.Integrated), Is.EqualTo(1));

        // AMD bandwidth path preserved (benchmarkOption.xml: 76/128/264/50000)
        Assert.That(GraphicsBenchmark.Evaluate(0, "AMD Radeon", benchXml, benchOptXml, isVendor2: true, bandwidth: 64), Is.EqualTo(0));
        Assert.That(GraphicsBenchmark.Evaluate(0, "AMD Radeon", benchXml, benchOptXml, isVendor2: true, bandwidth: 100), Is.EqualTo(1));
        Assert.That(GraphicsBenchmark.Evaluate(0, "AMD Radeon", benchXml, benchOptXml, isVendor2: true, bandwidth: 200), Is.EqualTo(2));
        Assert.That(GraphicsBenchmark.Evaluate(0, "AMD Radeon", benchXml, benchOptXml, isVendor2: true, bandwidth: 512), Is.EqualTo(3));
    }
}

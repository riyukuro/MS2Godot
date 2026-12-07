using System.Globalization;
using System.Text.RegularExpressions;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every constant the tables set, over the data of MS2_DATA (KMS2_DEV or KMS2) and MS2_GMS2_DATA (GMS2), read as the client
/// reads it: Constants::Lookup(int*) is atoi of the picked row's text (FUN_140718170, packetlogger.cpp:144) and
/// Lookup(float*) is (float)atof (FUN_140718450, :186), so a set key never falls back to the default
/// (GetOr, unit_1402ab440_constantsblocks.cpp:655-672). The tables write floats as "0.8f"; the strict parse this replaced
/// read those as the default.
/// </summary>
[NonParallelizable]
[DataFixture]
public class ClientConstantsParseSweepTests
{
    const int IntSentinel = int.MinValue + 7;
    const uint UIntSentinel = 0xDEAD_BEEFu;
    const long LongSentinel = long.MinValue + 13;
    const float FloatSentinel = -12345.5f;

    static readonly Regex IntPrefix = new(@"^[ \t\n\v\f\r]*([+-]?)(\d+)", RegexOptions.CultureInvariant);
    static readonly Regex PlainInteger = new(@"^[ \t\n\v\f\r]*[+-]?\d+[ \t\n\v\f\r]*$", RegexOptions.CultureInvariant);
    static readonly Regex FloatSuffix = new(@"^\s*[+-]?(?:\d+\.?\d*|\.\d+)f\s*$", RegexOptions.CultureInvariant);
    static readonly Regex FloatPrefix = new(@"^\s*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)", RegexOptions.CultureInvariant);

    /// <summary>atoi as the MSVC CRT runs it (strtol, clamped to the 32-bit long).</summary>
    static int Atoi(string s)
    {
        var m = IntPrefix.Match(s);
        if (!m.Success) return 0;
        var v = System.Numerics.BigInteger.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        if (m.Groups[1].Value == "-") v = -v;
        return v > int.MaxValue ? int.MaxValue : v < int.MinValue ? int.MinValue : (int)v;
    }

    /// <summary>_atoi64 as the MSVC CRT runs it (strtoi64, clamped to the 64-bit signed int).</summary>
    static long Atoi64(string s)
    {
        var m = IntPrefix.Match(s);
        if (!m.Success) return 0;
        var v = System.Numerics.BigInteger.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        if (m.Groups[1].Value == "-") v = -v;
        return v > long.MaxValue ? long.MaxValue : v < long.MinValue ? long.MinValue : (long)v;
    }

    static float Atof(string s)
    {
        var m = FloatPrefix.Match(s);
        return m.Success ? (float)double.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture) : 0f;
    }

    [TestCase("0.8f", 0, 0.8f)]
    [TestCase("150.f", 150, 150f)]
    [TestCase("", 0, 0f)]
    [TestCase("x", 0, 0f)]
    [TestCase(" 2", 2, 2f)]
    [TestCase("3abc", 3, 3f)]
    [TestCase("-4", -4, -4f)]
    [TestCase("1e3", 1, 1000f)]
    [TestCase(".5", 0, 0.5f)]
    [TestCase("+7.25", 7, 7.25f)]
    [TestCase("99999999999", int.MaxValue, 99999999999f)]
    public void ASetKeyReadsAsAtoiAndAtof(string text, int wantInt, float wantFloat)
    {
        var c = new ClientConstants(new Dictionary<string, string> { ["K"] = text });
        Assert.That(c.Int("K", IntSentinel), Is.EqualTo(wantInt));
        Assert.That(c.UInt("K", UIntSentinel), Is.EqualTo(unchecked((uint)wantInt)));
        Assert.That(c.Float("K", FloatSentinel), Is.EqualTo(wantFloat));
        Assert.That((c.Int("Missing", IntSentinel), c.UInt("Missing", UIntSentinel), c.Long("Missing", LongSentinel), c.Float("Missing", FloatSentinel)),
            Is.EqualTo((IntSentinel, UIntSentinel, LongSentinel, FloatSentinel)), "an unset key keeps the default");
    }

    [TestCase("50001301", 50001301L)]
    [TestCase("20001697", 20001697L)]
    [TestCase("555204064091045904", 555204064091045904L)]
    [TestCase("10000000000", 10000000000L)]
    [TestCase("9223372036854775807", long.MaxValue)]
    [TestCase("-9223372036854775808", long.MinValue)]
    [TestCase("99999999999999999999", long.MaxValue)]
    [TestCase("-99999999999999999999", long.MinValue)]
    [TestCase("0.8f", 0L)]
    [TestCase("", 0L)]
    [TestCase("x", 0L)]
    [TestCase(" +42abc", 42L)]
    [TestCase("-4", -4L)]
    public void ASetKeyReadsAsAtoi64(string text, long wantLong)
    {
        var c = new ClientConstants(new Dictionary<string, string> { ["K"] = text });
        Assert.That(c.Long("K", LongSentinel), Is.EqualTo(wantLong));
        Assert.That(c.Long("Missing", LongSentinel), Is.EqualTo(LongSentinel));
    }

    [Test, GameData]
    public void EveryConstantReadsAsTheClientReadsIt()
    {
        var d = DataSets.Dir();
        using var packs = new PackSet(d);
        var c = FeatureElements.Constants(packs);
        var problems = new List<string>();
        var floatChanged = new List<string>();
        int keys = 0, intChanged = 0, plainInts = 0, above24 = 0;
        foreach (var key in c.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var raw = c.String(key);
            if (raw == null) continue;
            keys++;
            int wantInt = Atoi(raw);
            uint wantUInt = unchecked((uint)wantInt);
            long wantLong = Atoi64(raw);
            float wantFloat = Atof(raw);
            int gotInt = c.Int(key, IntSentinel);
            uint gotUInt = c.UInt(key, UIntSentinel);
            long gotLong = c.Long(key, LongSentinel);
            float gotFloat = c.Float(key, FloatSentinel);
            if (gotInt != wantInt) problems.Add($"{key}=\"{raw}\": int {gotInt}, the client's {wantInt}");
            if (gotUInt != wantUInt) problems.Add($"{key}=\"{raw}\": uint {gotUInt}, the client's {wantUInt}");
            if (gotLong != wantLong) problems.Add($"{key}=\"{raw}\": long {gotLong}, the client's {wantLong}");
            if (gotFloat != wantFloat) problems.Add($"{key}=\"{raw}\": float {gotFloat}, the client's {wantFloat}");
            if (PlainInteger.IsMatch(raw) && long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long exact))
            {
                plainInts++;
                if (Math.Abs(exact) > (1L << 24)) above24++;
                if (gotLong != exact) problems.Add($"{key}=\"{raw}\": Long lost precision ({gotLong} != {exact})");
                if (exact >= int.MinValue && exact <= int.MaxValue && gotInt != (int)exact)
                    problems.Add($"{key}=\"{raw}\": Int lost precision ({gotInt} != {exact})");
                if (exact >= 0 && exact <= int.MaxValue && gotUInt != (uint)exact)
                    problems.Add($"{key}=\"{raw}\": UInt lost precision ({gotUInt} != {exact})");
            }
            // what the strict parse it replaced read
            int oldInt = int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oi) ? oi : IntSentinel;
            float oldFloat = float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float of) ? of : FloatSentinel;
            // the tables' float spelling, "0.8f": the strict parse read every one as the default
            if (oldFloat != wantFloat && FloatSuffix.IsMatch(raw)) floatChanged.Add($"{key}=\"{raw}\"");
            if (oldInt != wantInt && IntPrefix.IsMatch(raw)) intChanged++;
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {keys} constants ({plainInts} plain integer keys, {above24} with |v| > 2^24), {problems.Count} differences; " +
            $"{floatChanged.Count} written as \"<number>f\", which the strict parse read as the default: {string.Join(", ", floatChanged)}; {intChanged} with a leading number that is not a plain int");
        Assert.That(keys, Is.GreaterThan(0));
        Assert.That(plainInts, Is.GreaterThan(0));
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(60)));
    }

    [Test, GameData]
    public void GameTablesLargeIntegerConstantsPreserveExactPrecision()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var c = FeatureElements.Constants(packs);
        var tables = GameTables.Shared(packs, "KR");

        // CharacterAbilityOpenQuestID (clientconstants.h: Value<unsigned int>, default 90000060u; KMS table sets 50001301):
        // reading through Float truncated 50001301 -> 50001300 (KMS) and default 90000060 -> 90000064 (GMS2).
        string openQuestRaw = c.String("CharacterAbilityOpenQuestID");
        uint wantOpenQuest = openQuestRaw != null ? uint.Parse(openQuestRaw.Trim(), CultureInfo.InvariantCulture) : 90000060u;
        Assert.That(tables.CharacterAbilityOpenQuestID, Is.EqualTo(wantOpenQuest),
            $"CharacterAbilityOpenQuestID ({wantOpenQuest}) must not truncate through float32");

        // WeddingProposeItemID (clientconstants.h: Value<unsigned int>, default 11600482; KMS table sets 20001697):
        // reading through Float truncated 20001697 -> 20001696.
        string proposeRaw = c.String("WeddingProposeItemID");
        int wantPropose = proposeRaw != null ? int.Parse(proposeRaw.Trim(), CultureInfo.InvariantCulture) : 11600482;
        Assert.That(tables.WeddingProposeItemId, Is.EqualTo(wantPropose),
            $"WeddingProposeItemID ({wantPropose}) must not truncate through float32");

        // gemPetSkinBaseItemID (clientconstants.h: Value<unsigned int>, default 70100000u > 2^24)
        string petSkinRaw = c.String("gemPetSkinBaseItemID");
        uint wantPetSkin = petSkinRaw != null ? uint.Parse(petSkinRaw.Trim(), CultureInfo.InvariantCulture) : 70100000u;
        Assert.That(tables.GemPetSkinBaseItemID, Is.EqualTo(wantPetSkin),
            $"gemPetSkinBaseItemID ({wantPetSkin}) must not truncate through float32");
    }
}

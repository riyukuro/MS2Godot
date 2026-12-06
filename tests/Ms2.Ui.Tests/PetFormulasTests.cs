using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pet compose and evolution Lua calcs (luautil.cpp:1246-1350); every expected value is the precompiled chunk's own
/// answer under a Lua 5.1 interpreter.</summary>
public class PetFormulasTests
{
    [TestCase(1, 3000L)]
    [TestCase(4, 30000L)]
    [TestCase(6, 0L)]
    public void BookCost(int rank, long cost) => Assert.That(PetFormulas.EnchantBookCost(rank), Is.EqualTo(cost));

    [TestCase(1, 2, (ushort)3, 4L, 5000L)]
    [TestCase(3, 1, (ushort)5, 0L, 210000L)]
    [TestCase(5, 1, (ushort)3, 0L, 550000L)]
    [TestCase(6, 1, (ushort)1, 0L, 0L)]
    public void EnchantCost(int pet, int item, ushort level, long exp, long cost) =>
        Assert.That(PetFormulas.EnchantCost(pet, item, level, exp), Is.EqualTo(cost));

    [TestCase(1, 2, (ushort)5, 100L, 3u, 10u, (ushort)60, 268580L, 4500L)]
    [TestCase(1, 3, (ushort)1, 0L, 20u, 10u, (ushort)50, 9888L, 0L)]
    [TestCase(1, 1, (ushort)1, 0L, 70u, 10u, (ushort)70, 675L, 0L)]
    [TestCase(1, 4, (ushort)3, 10L, 0u, 10u, (ushort)70, 378008L, 6750L)]
    [TestCase(1, 5, (ushort)2, 7L, 59u, 10u, (ushort)0, 81605L, 0L)]
    [TestCase(2, 2, (ushort)1, 0L, 30u, 10u, (ushort)60, 2988L, 0L)]
    public void EnchantExp(int pet, int item, ushort level, long exp, uint count, uint limit, ushort levelLimit, long want, long bonus) =>
        Assert.That(PetFormulas.EnchantExp(pet, item, level, exp, count, limit, levelLimit), Is.EqualTo((want, bonus)));

    [TestCase(1, 20000L)]
    [TestCase(4, 500000L)]
    [TestCase(5, 0L)]
    public void EvolutionCost(int rank, long cost) => Assert.That(PetFormulas.EvolutionCostOf(rank), Is.EqualTo(cost));

    [TestCase(2, (ushort)50, (ushort)1)]
    [TestCase(6, (ushort)50, (ushort)0)]
    public void EvolutionResultLevel(int rank, ushort limit, ushort level) =>
        Assert.That(PetFormulas.EvolutionResultLevel(rank, limit), Is.EqualTo(level));
}

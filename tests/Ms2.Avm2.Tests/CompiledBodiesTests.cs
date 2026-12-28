using Ms2.Avm2;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

public class CompiledBodiesTests
{
    [Test]
    public void ABlockFindsItsBodiesInTheSharedTable()
    {
        CompiledBody a = (_, _, _) => 1, b = (_, _, _) => 2;
        var table = new[] { a, null, b };
        const string hash = "test-shared-bodies", own = "test-own-bodies";
        try
        {
            GeneratedCode.Register(hash, table, new[] { 2, -1, 0, 1 });
            var found = GeneratedCode.Find(hash);
            Assert.That(new[] { found[0], found[1], found[2], found[3], found[4] }, Is.EqualTo(new[] { b, null, a, null, null }));
            GeneratedCode.Register(own, table);
            found = GeneratedCode.Find(own);
            Assert.That(new[] { found[0], found[1], found[2], found[3] }, Is.EqualTo(new[] { a, null, b, null }));
        }
        finally { GeneratedCode.Remove(hash); GeneratedCode.Remove(own); }
        Assert.That(GeneratedCode.Find(hash), Is.Null);
    }
}

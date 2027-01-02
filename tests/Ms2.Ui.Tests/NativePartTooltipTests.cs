using System.Reflection;
using System.Runtime.CompilerServices;
using Ms2.Ui.Hud;
using Ms2.Ui.ServerWindows;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The native parts name their tooltips by a number: two with the same one on a stage would take each other's away.</summary>
public class NativePartTooltipTests
{
    [Test]
    public void EveryPartHasATooltipNumberOfItsOwn()
    {
        var number = typeof(NativeHudPart).GetProperty("TooltipId", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // the buffs' strips are given theirs: the own buffs', the target's and those of a duel's enemy
        var taken = new List<(string Part, int Number)> { ("own buffs", -1), ("target's buffs", -4), ("duel's buffs", -34), ("parts that only show something", NativeShownPart.NoTooltip) };
        foreach (var part in typeof(NativeHudPart).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(NativeHudPart)) && !t.IsAbstract && !t.IsSubclassOf(typeof(NativeShownPart)) && t != typeof(BuffStrip) && t != typeof(NativeServerNotice)))
        {
            object made = RuntimeHelpers.GetUninitializedObject(part);
            taken.Add((part.Name, (int)number.GetValue(made)!));
            var (form, which) = made switch { NativeExpBar => ("prestige bar", "Prestige"), NativeDamageMeter => ("own meter", "Single"), _ => default };
            if (form == null) continue;
            part.GetField($"<{which}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(made, true);
            taken.Add((form, (int)number.GetValue(made)!));
        }
        // the line of an announcement is one part with two users, each of which gives it its own
        foreach (var line in typeof(NoticeLineController).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(NoticeLineController)) && !t.IsAbstract))
            taken.Add((line.Name, (int)typeof(NoticeLineController).GetProperty("TooltipId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(RuntimeHelpers.GetUninitializedObject(line))!));
        Assert.That(taken, Has.Count.GreaterThan(8));
        Assert.That(taken.GroupBy(t => t.Number).Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join(", ", g.Select(t => t.Part))}"), Is.Empty);
        Assert.That(taken.Select(t => t.Number), Has.All.Negative, "a movie counts its own up from 1");
    }
}

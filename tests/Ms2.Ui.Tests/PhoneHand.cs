using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A finger on a phone's page of a window that works on an item.</summary>
sealed class PhoneHand(PhoneUpgradeWindow page)
{
    double now;

    public PhoneUpgradeWindow Page { get; } = page;

    public static PhoneKit KitOf(PhoneScreen? on, double text, int width = PhoneWorkWindow.LayoutWidth) => new(new PhoneMetrics(on ?? PhonePartsTests.Phone, width, text), new PhonePartsTests.Letters());

    public double Clock() => now;

    public void Run(double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0)
        {
            now += 1 / 60.0;
            Page.Advance(1 / 60.0);
        }
        Page.Settle();
    }

    public PhonePart Part(PhoneArea area, string name)
    {
        Page.Settle();
        var p = area.Find(name) ?? area.List?.Parts.FirstOrDefault(q => q.Name == name);
        Assert.That(p, Is.Not.Null, $"{name} in {area.Name}: {string.Join(", ", area.Parts.Concat(area.List?.Parts ?? []).Select(q => q.Name))}");
        return p;
    }

    public void Tap(PhoneArea area, string name)
    {
        var p = Part(area, name);
        bool still = area.Parts.Contains(p);
        if (!still) area.List.Show(p);
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        Page.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        Page.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        now += 0.02;
        Page.Settle();
    }

    /// <summary>All the texts of an area.</summary>
    public string Says(PhoneArea area)
    {
        Page.Settle();
        return string.Join("\n", area.Parts.Concat(area.List?.Parts ?? []).SelectMany(p => p.Texts).Select(t => t.Text));
    }

    /// <summary>Every part stands inside its area, what is tapped is large enough, and nothing that is tapped lies over another part or the list.</summary>
    public void PartsFit(string when)
    {
        Page.Settle();
        foreach (var a in Page.Areas)
        {
            foreach (var p in a.Parts) Assert.That(a.Box.Has(p.Box), Is.True, $"{when}: {p.Name} in {a.Name}");
            foreach (var p in a.Parts.Concat(a.List?.Parts ?? []).Where(p => p.Tap != null))
                Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(Page.M.Tap), $"{when}: {p.Name} in {a.Name}");
            var tapped = a.Parts.Where(p => p.Tap != null).ToList();
            for (int i = 0; i < tapped.Count; i++)
                for (int k = i + 1; k < tapped.Count; k++) Assert.That(Overlap(tapped[i].Box, tapped[k].Box), Is.False, $"{when}: {tapped[i].Name} over {tapped[k].Name}");
            if (a.List is not { Parts.Count: > 0 } list) continue;
            foreach (var p in list.Parts) Assert.That(p.Box.X >= 0 && p.Box.Right <= list.View.W, Is.True, $"{when}: {p.Name} in the list of {a.Name}");
            foreach (var p in a.Parts.Where(p => p.Box.W > 0 && p.Tap != null)) Assert.That(Overlap(p.Box, list.View), Is.False, $"{when}: {p.Name} over the list of {a.Name}");
        }
        Assert.That(Page.Item.Box.Right <= Page.Items.Box.X && Page.Items.Box.Right <= Page.Materials.Box.X, Is.True, when + ": the areas stand beside each other");
    }
    static bool Overlap(PhoneRect a, PhoneRect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
}

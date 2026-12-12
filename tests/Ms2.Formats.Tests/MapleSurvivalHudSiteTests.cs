using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The HUD's wiring of the Mushking Royale windows that has no data to test: the pass window follows the party book from a place that
/// runs after the party is watched (BuildHud runs first, and only WatchParty sets the book), the skin window's plus buttons are answered
/// while that window is not ported, the squad register refusal is a kind 1 notice, and the pass window's live step is a test hook.
/// </summary>
public class MapleSurvivalHudSiteTests
{
    static string Text(string rel) => File.ReadAllText(Path.Combine(GameDir(), rel)).Replace("\r\n", "\n");

    static string Body(string text, string signature)
    {
        int at = text.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThanOrEqualTo(0), signature);
        int open = text.IndexOf('{', at), depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[open..(i + 1)];
        }
        return text[open..];
    }

    [Test]
    public void ThePassWindowFollowsThePartyFromAfterTheBookIsKnown()
    {
        var hud = Text("ui/HudScene.cs");
        int watch = hud.IndexOf("        WatchParty();", StringComparison.Ordinal);
        int follow = hud.IndexOf("        WatchMapleSurvivalParty();", StringComparison.Ordinal);
        Assert.That(watch, Is.GreaterThanOrEqualTo(0));
        Assert.That(follow, Is.GreaterThan(watch), "after WatchParty, which sets partyBook");
        var survival = Text("ui/HudScene.MapleSurvival.cs");
        Assert.That(Body(survival, "void WatchMapleSurvival()"), Does.Not.Contain("partyBook"), "BuildHud runs it before the book exists");
        Assert.That(Body(survival, "void WatchMapleSurvivalParty()"), Does.Contain("FollowParty(partyBook"));
        Assert.That(Body(survival, "void UnwatchMapleSurvival()"), Does.Contain("unwatchMapleSurvivalParty?.Invoke()"));
    }

    [Test]
    public void TheSkinPlusAndTheRefusalNoticeAreWired()
    {
        var survival = Text("ui/HudScene.MapleSurvival.cs");
        Assert.That(Regex.IsMatch(survival, @"OpenSkinWindow\s*=\s*OpenMapleSurvivalSkin\s*,"), "the plus opens the skin window");
        Assert.That(Body(survival, "void OpenMapleSurvivalSkin(int slot)"), Does.Contain("new MapleSurvivalSkinDialogController"));
        Assert.That(Regex.IsMatch(survival, @"StopTail\s*=\s*\(\)\s*=>\s*mapleSurvivalSkinView\?\.StopSkinTail\(\)\s*,"), "a pick stops the tail");
        Assert.That(Regex.IsMatch(survival, @"PreviewSkin\s*=\s*PreviewMapleSurvivalSkin\s*,"), "a pick previews on the window avatar");
        var preview = Body(survival, "void PreviewMapleSurvivalSkin(int category, int value)");
        Assert.That(preview, Does.Contain("PreviewSkinTail(value)"));
        Assert.That(preview, Does.Contain("PreviewSkinRide(value, item?.IsRideItem == true, item?.RideeId ?? 0)"));
        Assert.That(preview, Does.Contain(".Find(item.GlideItemId)"));
        Assert.That(Regex.IsMatch(survival, @"m\.SystemNotice\s*=\s*\(text,\s*kind\)\s*=>[^;]*ShowSystemNotice\?\.Invoke\(text,\s*kind,\s*true\)"));
    }

    [Test]
    public void TheLiveStepOfThePassWindowIsATestHookOnly()
    {
        var live = Text("ui/HudScene.LiveCombat.cs");
        Assert.That(Regex.IsMatch(live, @"#if MS2_TESTHOOKS\n\s*case ""survpass"":[^\n]*\n\s*case ""survskin"":[^\n]*\n#endif\n"));
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null;
    }
}

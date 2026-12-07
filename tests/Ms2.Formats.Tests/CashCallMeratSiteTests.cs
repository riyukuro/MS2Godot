using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// CCashCallManager::FUN_140b030b0 (cashcallmanager.cpp:123-128) refuses the merat air taxi when GetMeratBalance() is below
/// MeratAirTaxiPrice (GetMeratBalance, unit_14092f420_accountsessionstate.cpp:570,643, is the four merat wallet kinds summed).
/// The facts the live session hands <c>CashCall.Start</c> must carry that balance: left at 0, the box's yes after the world map's
/// merat check passed was always refused ("cash call ...: Refused kind 1 item 0").
/// </summary>
public class CashCallMeratSiteTests
{
    [Test]
    public void TheCashCallFactsCarryTheMeratBalance()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "net", "LiveSession.CashCall.cs")).Replace("\r\n", "\n");
        var facts = Regex.Match(text, @"CashCallFacts CashCallFactsNow\(int field\)\s*\{.*?\n    \}\n", RegexOptions.Singleline);
        Assert.That(facts.Success, "CashCallFactsNow not found");
        Assert.That(facts.Value, Does.Match(@"MeratBalance\s*=\s*CashCallMerats\?\.Invoke\(\)\s*\?\?\s*Me\.MeratBalance\s*,"),
            "the facts fall back to the session character's wallet, never to 0");
        Assert.That(text, Does.Contain("public Func<long> CashCallMerats;"));
    }

    [Test]
    public void TheHudHandsTheWalletsMeratSumToTheCall()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "ui", "HudScene.cs")).Replace("\r\n", "\n");
        var start = Regex.Match(text, @"c\.StartCashCall = field =>\s*\{.*?\n        \};", RegexOptions.Singleline);
        Assert.That(start.Success, "the HUD's StartCashCall wiring was not found");
        Assert.That(start.Value, Does.Match(@"live\.CashCallMerats = \(\) => .*CurrencyWallet\.Merat\(hudModel\.Player\)"));
        Assert.That(start.Value, Does.Not.Contain("??="), "the session outlives a HUD scene: a latched first model would go stale");
        Assert.That(text, Does.Match(@"livePortals\.CashCallFeature = null; livePortals\.CashCallMerats = null;"), "the scene's exit takes its reads back");
    }

    [Test]
    public void TheSessionCharacterKeepsTheWalletAndTheHudSeedsItsModels()
    {
        var live = File.ReadAllText(Path.Combine(GameDir(), "net", "LiveSession.cs")).Replace("\r\n", "\n");
        Assert.That(live, Does.Match(@"Inbound\.Meret\)\) \{ var m = MeretUpdate\.Read\(p\.Reader\(\)\); Me\.Apply\(m\); MeretReceived\?\.Invoke\(m\); \}"),
            "a Meret updates the character before the scene's handler, so one that came early is kept");
        var hud = File.ReadAllText(Path.Combine(GameDir(), "ui", "HudScene.cs")).Replace("\r\n", "\n");
        Assert.That(Regex.Matches(hud, @"\bSeedWallet\(").Count, Is.EqualTo(3), "the definition and both models' (upper HUD, HUD movies)");
        Assert.That(hud, Does.Contain("p.SeedMerats(live.Me)"));
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null!;
    }
}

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
        Assert.That(facts.Value, Does.Match(@"MeratBalance\s*=\s*CashCallMerats\?\.Invoke\(\)\s*\?\?\s*0\s*,"));
        Assert.That(text, Does.Contain("public Func<long> CashCallMerats;"));
    }

    [Test]
    public void TheHudHandsTheWalletsMeratSumToTheCall()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "ui", "HudScene.cs")).Replace("\r\n", "\n");
        var start = Regex.Match(text, @"c\.StartCashCall = field =>\s*\{.*?\n        \};", RegexOptions.Singleline);
        Assert.That(start.Success, "the HUD's StartCashCall wiring was not found");
        Assert.That(start.Value, Does.Match(@"live\.CashCallMerats \?\?= \(\) => .*CurrencyWallet\.Merat\(hudModel\.Player\)"));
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

using System.Text.RegularExpressions;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The timer dialogs' low-time effect: UITimerDialog::vfunc_72 (@0x141b26780, uitimerdialog.cpp:56), UITriggerTimerDialog::vfunc_72
/// (@0x141b33200, uitriggertimerdialog.cpp:70) and UIPvPObserverDialog::vfunc_72 (@0x141a91400, uipvpobserverdialog.cpp:147-151) start
/// the common resource's timeLimit effect with CEffectService::FUN_1411a49c0 (no owner, kind 0) and stop it with FUN_1411a6060. The
/// effect xml is one soundEvent part, so the game scene must play it as a kept effect with no actor and stop it by its handle; the
/// dialogs' controllers already call both hooks.
/// </summary>
[DataFixture]
public class TimeLimitEffectTests
{
    [Test]
    [GameData]
    public void TimeLimitIsOneSoundEventPartOfTheSystemGroup()
    {
        var (packs, _) = NifEnv.Open();
        var common = System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/commonresource.xml"));
        var m = Regex.Match(common, "<timeLimit\\s+value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.That(m.Success, "commonresource.xml has a timeLimit row");
        var parts = new EffectTable(packs).Get(m.Groups[1].Value);
        Assert.That(parts, Is.Not.Null, m.Groups[1].Value);
        var part = parts.Single();
        Assert.That(part.Type, Is.EqualTo("soundEvent"));
        Assert.That(part.SoundGroup, Is.EqualTo("MS2Sound/Sound/System"));
        Assert.That(part.SoundEvent, Is.Not.Empty);
    }

    /// <summary>The three scene files hand the effect to the field's effect layer, no actor, and stop it by the handle; the old
    /// stand-in that only logged the name is gone.</summary>
    [TestCase("ui/HudScene.RoomTimer.cs", "PlayEffect = roomTimerEffect.Play", "StopEffectOf = roomTimerEffect.Stop")]
    [TestCase("ui/HudScene.TriggerTimer.cs", "PlayEffect = triggerTimerEffect.Play", "StopEffect = triggerTimerEffect.Stop")]
    [TestCase("ui/HudScene.PvpObserver.cs", "PlayEffect = pvpObserverEffect.Play", "StopEffect = pvpObserverEffect.Stop")]
    public void TheTimerDialogsPlayAndStopTheEffectInTheField(string file, string playHook, string stopHook)
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), file)).Replace("\r\n", "\n");
        Assert.That(text, Does.Not.Contain("no screen effect path"));
        Assert.That(text, Does.Contain(playHook));
        Assert.That(text, Does.Contain(stopHook));
    }

    /// <summary>The stop reaches the field the effect was kept in only: each field's effect layer numbers its kept effects
    /// from 1, so a handle of a field already left must not stop an effect of the new one.</summary>
    [Test]
    public void TheEffectStopsOnlyInTheFieldItWasKeptIn()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "ui/HudScene.RoomTimer.cs")).Replace("\r\n", "\n");
        Assert.That(text, Does.Contain("scope = live?.KeptEffectScope;\n            return live?.SpawnKeptEffectAt(name, System.Numerics.Vector3.Zero) ?? 0;"));
        Assert.That(text, Does.Contain("if (live != null && ReferenceEquals(scope, live.KeptEffectScope)) live.StopKeptEffect(id);"));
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

using Ms2.Audio;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// <see cref="UiSound.HudKeys"/>, the system sounds the game decodes ahead at each field open, on the data of MS2_DATA and
/// of MS2_GMS2_DATA: every key is a row that resolves to an event with waves for either gender, and every wave is a short
/// one the UI keeps decoded (the game's kept-stream limit, 256 KB of PCM), so the list is a small bounded read-ahead
/// (8 waves, 488 KB of PCM on both data sets).
/// </summary>
[NonParallelizable]
[DataFixture]
public class HudSoundKeysTests
{
    /// <summary>The game's UiAudio.KeptStreamBytes.</summary>
    const int KeptStreamBytes = 256 * 1024;

    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void EveryHudKeyIsAShortKeptSound(string variable)
    {
        var d = DataSets.Dir();
        using var packs = new PackSet(d);
        var table = SystemSoundTable.Parse(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/systemsound.xml")));
        bool kr = TablePath.Region(e => packs.Exists("Xml", e)) == "kr";
        var lib = new SoundLibrary(System.IO.Path.Combine(d, "Sound"), kr ? 0 : 2);
        var waves = new HashSet<string>();
        long bytes = 0;
        foreach (var key in UiSound.HudKeys)
            for (int gender = 0; gender <= 1; gender++)
            {
                var path = table.Resolve(key, gender, 1, false);
                Assert.That(path, Is.Not.Null.And.Not.Empty, $"{key} gender {gender}");
                var clips = lib.ResolveEventClips(path);
                Assert.That(clips, Is.Not.Null.And.Not.Empty, $"{key}: {path}");
                foreach (var c in clips)
                {
                    long pcm = (long)(c.Seconds * c.Frequency * System.Math.Max(1, c.Channels) * 2);
                    Assert.That(pcm, Is.LessThanOrEqualTo(KeptStreamBytes), $"{key}: {c.Name}");
                    if (waves.Add(c.Name)) bytes += pcm;
                }
            }
        TestContext.Out.WriteLine($"{variable}: {UiSound.HudKeys.Length} keys, {waves.Count} waves, {bytes / 1024} KB of PCM");
        Assert.That(waves.Count, Is.LessThanOrEqualTo(16));
        Assert.That(bytes, Is.LessThanOrEqualTo(1 << 20));
    }
}

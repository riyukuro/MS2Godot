using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Where the native windows' pictures are made (game/ui/native/README.md, "The pictures of a window"). The perf gate's
/// field.*.window_arts counts the windows whose pictures are made in the field load, but not what is started as a part of the HUD
/// (NativeWindowArt.StartPart) nor what is flattened without NativeWindowArt. So the parts are listed here with the reason why the
/// first frame can show them, and nothing else flattens pictures.
/// </summary>
public class NativeArtSiteTests
{
    /// <summary>The parts of the HUD: what its canvas asks for, and how the first frame of a field can show it.</summary>
    static readonly Dictionary<string, string> Parts = new(StringComparer.Ordinal)
    {
        ["BuffStripCanvas.Ask"] = "the buffs a character enters the field with",
        ["TargetBarCanvas.Ask"] = "a monster beside the place the character enters at is its target at once",
        ["KillCountCanvas.Ask"] = "its dialog is made with the HUD, and the first kill shows it at once",
        ["StanceBarCanvas.Ask"] = "its dialog is made with the HUD, and the first stance shows it at once",
        ["CastBarCanvas.Ask"] = "its dialog is made with the HUD, and the first cast shows it at once",
        ["ActionTooltipCanvas.Ask"] = "its dialog is made with the HUD, and an npc beside the place the character enters at shows it at once",
        ["PointerCanvas.Ask"] = "always shown: the pointer",
        ["UpperHudCanvas.Ask"] = "always shown: clock, money and buttons",
        ["SystemTextCanvas.Ask"] = "the field's name comes up with the first frames of a field",
        ["NoticeDialogCanvas.Ask"] = "the tab's handle stands at the edge from the first frame of a field",
        ["GuideCanvas.Ask"] = "a tutorial's line may come with the first frames of a field",
        ["EventWidgetCanvas.Ask"] = "the widgets of running events open as a field is entered",
        ["AdPushCanvas.Ask"] = "the signs of running offers stand beside the widgets as a field is entered",
        ["MinimapCanvas.Ask"] = "always shown",
        ["MainBarCanvas.AskBar"] = "always shown: values, slots and buttons",
        ["ExpBarCanvas.AskExp"] = "always shown",
        ["ExpBarCanvas.AskPrestige"] = "always shown for a character with prestige",
        ["ChatCanvas.Ask"] = "always shown",
        ["GroupChatBarCanvas.Ask"] = "always shown beside the chat",
        ["HighlightCanvas.Ask"] = "part of the display from the first frame",
        ["GameMenuCanvas.Ask"] = "part of the display from the first frame",
        ["GroupChatCanvas.Ask"] = "a player who is in a group chat already has its window open (else it is started as a window)",
        ["QuestGuideCanvas.Ask"] = "the tracker is made with the HUD and shows the character's quests",
        ["PartyCanvas.Ask"] = "a player who is in a party already has its frames open (else it is started as a window)",
        ["PhoneChatCanvas.Ask"] = "the phone's chat, always shown in place of the chat windows",
        ["NameSignArt.Ask"] = "always shown: the names over the heads of the player, the others and the npcs",
        ["HpBarArt.Ask"] = "always shown: the health bars over the heads of the player, the others and the npcs",
        ["BalloonSignArt.Ask"] = "always shown: the chat balloons over the heads",
        ["ProfileSignArt.Ask"] = "always shown: the profile pictures over the heads",
        ["LabelSignArt.Ask"] = "always shown: the texts over portals and placed cubes",
        ["BootySignArt.Ask"] = "always shown: the boxes over furniture that holds an item",
        ["MarkSignArt.Ask"] = "always shown: the marks over gathering nodes",
        ["QuestArrowSignArt.Ask"] = "always shown: the marks of the quest guide",
        ["DamageSignArt.Ask"] = "always shown: the animations of the damage numbers",
        ["DamageWordArt.Ask"] = "always shown: the words and digits of the damage numbers",
        ["DamageFontArt.Ask"] = "in play: a gem's damage font, when somebody comes who wears it",
        ["EmoticonSignArt.Ask"] = "always shown: how the emoticons over the heads rise and sink; each emoticon comes with the first one that has it",
        ["EmoticonCardArt.Ask"] = "the card of a finger game over the heads: the game is over before another one is shown",
        ["EffectBalloonArt.Ask"] = "always shown: the icons of effects over the heads",
        ["ShieldSignArt.Ask"] = "always shown: the shield gauges over the heads of the player and the party",
        ["EpSignArt.Ask"] = "always shown: the stamina hexagon beside the own name",
        ["TamingSignArt.Ask"] = "in play: the gauge over a pet of the field, when the player begins to tame it",
        ["HouseSignArt.Ask"] = "always shown: the signs over the plots of a map with houses",
        ["BirdSignArt.Ask"] = "in play: the name over the guide who is followed",
        ["EmoteFilmArt.Ask"] = "a feeling over an npc's head in a talk: small, and the talk goes on before another one is shown",
        ["TombSignArt.Ask"] = "in play: the gauge over a tomb, there with the tomb; the own one is made with the HUD",
        ["PhoneChatCanvas.AskButton"] = "its button, always shown",
        ["RandomCouponCanvas.Ask"] = "in play: the film of a random coupon, when the market opens that can show it",
        ["CutSceneFilmCanvas.AskFilm"] = "in play: a film of a cut scene, when its trigger names it; the pane stays black until it is read",
    };

    /// <summary>The files that may flatten pictures: each makes them on a worker and counts them.</summary>
    static readonly string[] Makers = { "ui/native/NativeWindowArt.cs", "ui/native/PhoneArt.cs", "ui/native/NativePictures.Later.cs", "ui/native/PictureFilm.cs" };

    /// <summary>An Ask that is no window's or part's own: it is called by another one, or a check scene's only.</summary>
    static readonly string[] Shared = { "RewardPainter.Ask", "TalkScenery.Ask", "MainInfoCanvas.Ask", "SlotRow.Ask", "MainBarCanvas.Ask", "PadCanvas.Ask", "MapPainter.Ask",
        "BoardCanvas.Ask", "BoardFilm.Ask", "SocketFilm.Ask", "LapenshardFilm.Ask", "BreakCanvas.Ask", "BreakFilm.Ask", "MergeFilm.Ask",
        "MergeCanvas.Ask", "ScrollCanvas.Ask", "NoticeFilm.Ask", "SliderBubble.Ask",
        "OpenBoxArt.Ask", "PetCards.Ask", "PetCards.AskCards",
        "AchieveCanvas.Ask", "DailyMissionCanvas.Ask", "AdventureLevelCanvas.Ask", "CharacterAbilityCanvas.Ask", "MasteryCanvas.Ask",
        "LevelUpGuideCanvas.Ask", "LearningQuestCanvas.Ask", "LevelUpPackageCanvas.Ask", "GameDictionaryCanvas.Ask", "FishingBookCanvas.Ask",
        "PetSystemCanvas.Ask", "ItemLockCanvas.Ask", "ItemTreasureMapCanvas.Ask", "JobChangeCanvas.Ask", "GambleCanvas.Ask", "GambleArt.Ask", "ChangeJobCanvas.Ask", "CartoonCanvas.Ask", "PlayInstrumentCanvas.Ask", "SystemShopCanvas.Ask",
        "ArenaCanvas.Ask", "RankDuelCanvas.Ask", "DuelResultCanvas.Ask", "PvpRankingCanvas.Ask", "PvpResultCanvas.Ask", "PvpTeamScoreCanvas.Ask", "PvpTeamResultCanvas.Ask", "PvpGuildResultCanvas.Ask",
        "PvpGuildTeamCanvas.Ask", "WorldChampionCanvas.Ask", "PvpFlagGaugeCanvas.Ask", "PrizeMoneyCanvas.Ask", "FlipDigits.Ask", "WatchCanvas.Ask", "SurvivalLobbyCanvas.Ask", "SurvivalResultCanvas.Ask",
        "AttendGiftCanvas.Ask", "ClubCanvas.Ask", "AllianceQuestCanvas.Ask", "MenuIcon.Ask", "CountDigit.Ask", "Rounds.Ask",
        "HomeInfoCanvas.Ask", "HomeMenuCanvas.Ask", "HousingPointCanvas.Ask", "ConstructHelpCanvas.Ask", "CubePaletteCanvas.Ask", "CubeBillCanvas.Ask",
        "VipCanvas.Ask", "OfferCanvas.Ask", "VipGoodsShopCanvas.Ask", "SmartBillCanvas.Ask", "AdPushLimitedCanvas.Ask", "SalonsCanvas.Ask", "ServiceBillCanvas.Ask", "SceneExitCanvas.Ask", "BeautyCanvas.Ask", "ClosetCanvas.Ask",
        "PlacedCanvas.Ask" };       // the parts for colours and shares, which their windows ask for

    [Test]
    public void EveryPartOfTheHudIsListed()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, text) in Sources())
            foreach (Match m in Regex.Matches(text, @"\bStartPart\((?!UiAssets )([^;{]*)\)"))
            {
                if (file == "ui/native/NativeWindowArt.cs") continue;       // Start's own call
                var ask = Regex.Match(m.Groups[1].Value, @"(\w+)\.(Ask\w*)[\s)]*$");
                found.TryAdd(ask.Success ? $"{ask.Groups[1].Value}.{ask.Groups[2].Value}" : m.Value, file);
            }
        Assert.That(found.Keys.Except(Parts.Keys).Select(k => $"game/{found[k]}: {k}"), Is.Empty,
            "started in the field load, not listed: use NativeWindowArt.Start in PrepareWindowArts, or list it with the reason why the first frame shows it");
        Assert.That(Parts.Keys.Except(found.Keys), Is.Empty, "listed, started nowhere");
    }

    [Test]
    public void OnlyTheCountedMakersFlattenPictures()
    {
        var bad = new List<string>();
        foreach (var (file, text) in Sources())
            if (!Makers.Contains(file))
                foreach (Match m in Regex.Matches(text, @"\bnew (Native\.)?(NativePictures|NativeWindowArt|PhoneArt)\("))
                    bad.Add($"game/{file}: {m.Value}");
        Assert.That(bad, Is.Empty, "pictures flattened where the perf gate does not count them: use NativeWindowArt.Start");
        var phone = Sources().Single(f => f.File == "ui/native/PhoneArt.cs").Text;
        Assert.That(phone, Does.Contain("NativeWindowArt.Start(").And.Contain("NativeWindowArt.CountWindow()"), "a phone window's pictures are counted with and without slots");
        var later = Sources().Single(f => f.File == "ui/native/NativePictures.Later.cs").Text;
        Assert.That(Regex.Matches(later, @"\bnew NativePictures\(").Count, Is.EqualTo(1));
        Assert.That(later, Does.Contain("NativeWindowArt.CountWork("), "what is flattened for a sign that asks for it is counted");
    }

    /// <summary>Who decides in one frame how signs over heads are drawn, and waits for their pictures: only what is made while a field or the
    /// display is built.</summary>
    static readonly Dictionary<string, string> TakersAtOnce = new(StringComparer.Ordinal)
    {
        ["ui/HeadSigns.cs Choose()"] = "the option changed in its menu",
        ["ui/GaugeSigns.cs Choose()"] = "StartNow: after Start has seen that the pictures are read, or for a caller of this list",
        ["ui/NameSign.cs Choose()"] = "the first name of a layer: made with the field's npcs and the player",
        ["ui/HpBarSign.cs Choose()"] = "the first health bar of a layer: the player's is made with the display, and all share its pictures",
        ["ui/DamageSigns.cs Choose()"] = "asked at a hit; DamageText asks before, when the pictures are read",
        ["scripts/world/NpcEmoticons.cs StartNow()"] = "built with the field, behind its loading picture",
        ["ui/HudScene.HouseSigns.cs HouseSignArt.Usable"] = "the plots of a map are listed with its field",
        ["ui/HudScene.HouseSigns.cs BirdSignArt.Usable"] = "TickBirdHead makes the dialog when the pictures are read",
    };

    /// <summary>A frame that both asks for an atlas and takes it reads the disk itself, or waits for the reader (4 to 13 ms at the first gauge over
    /// a tomb). GaugeSigns.Start does not: it asks <c>Read</c>, and takes the pictures in a later frame.</summary>
    [Test]
    public void NoFrameTakesPicturesOfSignsThatAreNotRead()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, text) in Sources())
        {
            if (file.StartsWith("tests/")) continue;
            foreach (Match m in Regex.Matches(text, @"(?<!void )(?<!\w)Choose\(\);")) found.TryAdd(file + " Choose()", m.Value);
            foreach (Match m in Regex.Matches(text, @"\w\.StartNow\(\)")) found.TryAdd(file + " StartNow()", m.Value);
            foreach (Match m in Regex.Matches(text, @"\b(\w+Art)\.Of\([^()]*\)\.Usable\b")) found.TryAdd($"{file} {m.Groups[1].Value}.Usable", m.Value);
            // art.Usable stands in the answer of a layer's own Usable, or behind the question whether the pictures are read
            if (file == "ui/native/HeadSignArt.cs") continue;
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                if (Regex.IsMatch(lines[i], @"\b(art|words|font)( is \{ Usable: true \}|\.Usable\b)") && !lines[i].Contains("override bool Usable")
                    && !lines[i].Contains(".Read") && !(i >= 2 && (lines[i - 1] + lines[i - 2]).Contains(".Read)")) && !lines[i].Contains("static bool Turned("))
                    found.TryAdd($"{file}:{i + 1}", lines[i].Trim());
        }
        Assert.That(found.Where(f => !TakersAtOnce.ContainsKey(f.Key)).Select(f => $"game/{f.Key}: {f.Value}"), Is.Empty,
            "takes the pictures of signs in the frame that asks for them: use GaugeSigns.Start, or ask HeadSignArt.Read first and come again");
        Assert.That(TakersAtOnce.Keys.Except(found.Keys), Is.Empty, "listed, found nowhere");
        var signs = Sources().Where(f => f.File.StartsWith("ui/") && !f.File.StartsWith("ui/native/")).SelectMany(f => Regex.Matches(f.Text, @"override bool Read => ([^;]*);")).ToArray();
        Assert.That(signs, Has.Length.GreaterThan(12));
        Assert.That(signs.Select(m => m.Groups[1].Value), Is.All.EqualTo("art.Read"), "a layer's Read is the one of its pictures");
    }

    /// <summary>The login screen's moving picture is laid out outside a field, and counted all the same.</summary>
    [Test]
    public void TheMovingPictureIsCounted()
    {
        var film = Sources().Single(f => f.File == "ui/native/PictureFilm.cs").Text;
        Assert.That(Regex.Matches(film, @"\bnew NativePictures\(").Count, Is.EqualTo(1));
        Assert.That(film, Does.Contain("NativeWindowArt.CountWork("));
    }

    /// <summary>Every window's and part's pictures have a cap in the cost check and are looked through by the census.</summary>
    [TestCase("NativeArtCostCheck.cs")]
    [TestCase("NativePictureCensusCheck.cs")]
    public void EveryAskHasARowInTheCheck(string check)
    {
        var asks = Sources().Where(s => s.File.StartsWith("ui/native/", StringComparison.Ordinal))
            .SelectMany(s => Regex.Matches(s.Text, @"public static void (Ask\w*)\(NativePictures ").Select(m => $"{ClassAt(s.Text, m.Index)}.{m.Groups[1].Value}"))
            .Except(Shared).ToList();
        Assert.That(asks, Has.Count.GreaterThanOrEqualTo(19));
        var text = File.ReadAllText(Path.Combine(GameDir(), "tests", check));
        Assert.That(asks.Where(a => !Regex.IsMatch(text, $@"\b{Regex.Escape(a)}\b")), Is.Empty, $"no row in game/tests/{check}");
    }

    /// <summary>The class of the file's top level that this place is in: a file can hold two canvases.</summary>
    static string ClassAt(string text, int at) => Regex.Matches(text[..at], @"^\w[\w ]*\bclass (\w+)", RegexOptions.Multiline)[^1].Groups[1].Value;

    /// <summary>An icon the readers bring later is drawn by NativeWindowCanvas.LookForReadIcons, which asks the canvas what the slot shows: without
    /// ShownLook the slot stays without its icon until something else draws it.</summary>
    [Test]
    public void EveryCanvasWithItemSlotsSaysWhatTheyShow()
    {
        var bad = new List<string>();
        int found = 0;
        foreach (var group in Sources().Where(s => s.File.StartsWith("ui/native/")).SelectMany(s => Regex.Matches(s.Text, @"^\w[\w ]*\bclass (\w+)", RegexOptions.Multiline).Select(m => (Class: m.Groups[1].Value, s.Text))).GroupBy(x => x.Class))
        {
            if (group.Key == "NativeWindowCanvas" || !group.Any(x => Regex.IsMatch(x.Text, @"(?<!void )\bDrawSlotLook\("))) continue;
            found++;
            foreach (string method in new[] { "BagSlotLook ShownLook(", "void DrawSlot(" })
                if (!group.Any(x => x.Text.Contains("override " + method))) bad.Add($"{group.Key}: no {method[..^1]}");
        }
        Assert.That(found, Is.GreaterThan(12));
        Assert.That(bad, Is.Empty, "it draws item slots (DrawSlotLook)");
    }

    /// <summary>A film draws its items through NativeWindowCanvas.DrawIcon or a slot's look: an icon it fetched itself would be read and decoded in the frame.</summary>
    [Test]
    public void NoFilmFetchesAnIconItself()
    {
        var films = Sources().Where(s => s.File.StartsWith("ui/native/") && s.File.EndsWith("Film.cs")).ToList();
        Assert.That(films, Has.Count.GreaterThan(5));
        Assert.That(films.Where(s => Regex.IsMatch(s.Text, @"\bimage\(|\bImageFile(?:Uncached)?\(")).Select(s => s.File), Is.Empty);
    }

    static IEnumerable<(string File, string Text)> Sources()
    {
        var game = GameDir();
        foreach (var dir in new[] { "ui", "scripts", "flow", "net", "audio" })
            foreach (var path in Directory.EnumerateFiles(Path.Combine(game, dir), "*.cs", SearchOption.AllDirectories))
                yield return (Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/'), Regex.Replace(File.ReadAllText(path), @"//[^\n]*", ""));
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

using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the level up package, the guide, the learning quests, the dictionary and the fish book: more rows of
/// <see cref="ProgressLooks"/>.</summary>
public partial class HudScene
{
    // ---- the level up package

    ProgressLook packageLook;
    ProgressLook PackageLook() => packageLook ??= new(Native.LevelUpPackageCanvas.Movie, Native.LevelUpPackageCanvas.Ask)
    {
        Shown = () => LevelUpPackageOpen ? levelUpPackageMovie : null,
        IsNative = () => levelUpPackage?.Native != null,
        Again = () => { levelUpPackage.Keep(); levelUpPackageMovie = levelUpPackageMovie.ReplacedBy(NewPackageView); },
    };

    MovieDialog NewPackageView()
    {
        var c = levelUpPackage;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(packageLook, c, PhoneLevelUpPackageWindow.LayoutWidth,
            () => { var h = new LevelUpPackageWindowHost(c); return (h, (art, image, missing) => new Native.LevelUpPackageCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneLevelUpPackageWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    // ---- the level-up guide

    ProgressLook guideLook;
    ProgressLook GuideLook() => guideLook ??= new(Native.LevelUpGuideCanvas.Movie, Native.LevelUpGuideCanvas.Ask)
    {
        Shown = () => levelUpGuide is { IsClosed: false } ? levelUpGuideMovie : null,
        IsNative = () => levelUpGuide?.Native != null,
        Again = () => { levelUpGuide.Keep(); levelUpGuideMovie = levelUpGuideMovie.ReplacedBy(NewGuideView); },
    };

    MovieDialog NewGuideView()
    {
        var c = levelUpGuide;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(guideLook, c, PhoneLevelUpGuideWindow.LayoutWidth,
            () => { var h = new LevelUpGuideWindowHost(c); return (h, (art, image, missing) => new Native.LevelUpGuideCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneLevelUpGuideWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    // ---- the learning quests

    ProgressLook learningLook;
    ProgressLook LearningLook() => learningLook ??= new(Native.LearningQuestCanvas.Movie, Native.LearningQuestCanvas.Ask)
    {
        Shown = () => learningQuest is { IsClosed: false } ? learningQuestMovie : null,
        IsNative = () => learningQuest?.Native != null,
        Again = () => { learningQuest.Keep(); learningQuestMovie = learningQuestMovie.ReplacedBy(NewLearningView); },
    };

    MovieDialog NewLearningView()
    {
        var c = learningQuest;
        c.Native = null;
        _ = ProgressLooks;
        var m = NewProgressView(learningLook, c, PhoneLearningQuestWindow.LayoutWidth,
            () => { var h = new LearningQuestWindowHost(c); return (h, (art, image, missing) => new Native.LearningQuestCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneLearningQuestWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
        // the movie's own video player draws nothing by itself
        if (c.Native == null) m.AddChild(new MovieVideo(m, assets.Packs, () => m.Host.Child("m_video") is Ms2.Avm2.Flash.AsContainer video ? video.getChildByName("videoPlayer") : null));
        return m;
    }

    // ---- the dictionary

    ProgressLook dictionaryLook;
    ProgressLook DictionaryLook() => dictionaryLook ??= new(Native.GameDictionaryCanvas.Movie, Native.GameDictionaryCanvas.Ask)
    {
        Shown = () => gameDictionary is { IsClosed: false } ? gameDictionaryMovie : null,
        IsNative = () => gameDictionary?.Native != null,
        Again = () => { gameDictionary.Keep(); gameDictionaryMovie = gameDictionaryMovie.ReplacedBy(NewDictionaryView); },
    };

    MovieDialog NewDictionaryView()
    {
        var c = gameDictionary;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(dictionaryLook, c, PhoneGameDictionaryWindow.LayoutWidth,
            () => { var h = new GameDictionaryWindowHost(c); return (h, (art, image, missing) => new Native.GameDictionaryCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneGameDictionaryWindow(kit); return (new PhoneGameDictionaryHost(c, page), page); });
    }

    // ---- the fishing book

    ProgressLook fishingLook;
    ProgressLook FishingLook() => fishingLook ??= new(Native.FishingBookCanvas.Movie, Native.FishingBookCanvas.Ask)
    {
        Shown = () => fishingBook is { IsClosed: false } ? fishingBookMovie : null,
        IsNative = () => fishingBook?.Native != null,
        Again = () => { fishingBook.Keep(); fishingBookMovie = fishingBookMovie.ReplacedBy(NewFishingBookView); },
    };

    MovieDialog NewFishingBookView()
    {
        var c = fishingBook;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(fishingLook, c, PhoneFishingBookWindow.LayoutWidth,
            () => { var h = new FishingBookWindowHost(c); return (h, (art, image, missing) => new Native.FishingBookCanvas(h, assets, art, image, missing)); },
            kit => { var page = new PhoneFishingBookWindow(kit); c.Native = page.View; return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page); });
    }
}

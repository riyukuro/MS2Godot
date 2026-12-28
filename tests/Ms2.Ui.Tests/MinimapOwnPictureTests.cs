using System.Collections.Generic;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The own circle's picture is asked for once a key, not with each own stat (<see cref="MinimapController.OnOwnPicture"/>).</summary>
public class MinimapOwnPictureTests
{
    [Test]
    public void AMissingPictureIsAskedForOnceAKey()
    {
        var asked = new List<string>();
        var images = new ProfileImages { Exists = _ => false };
        int downloads = 0;
        images.DownloadRequested += (key, _, _) => { downloads++; images.Downloaded(key, false); };   // the server has no file
        string Path(long id, string key) { asked.Add(id + ":" + key); return images.Path(id, key, true); }
        var c = new MinimapController { CharacterId = 7 };

        c.OnOwnPicture(null, Path);                             // built before the own user block is in
        Assert.That(c.PlayerImage, Is.EqualTo(images.Path(7, "", true)), "no key: the default image");
        for (int i = 0; i < 100; i++) c.OnOwnPicture("data/profiles/avatar/7/a.png", Path);     // the own stats of a fight
        Assert.Multiple(() =>
        {
            Assert.That(downloads, Is.EqualTo(1));
            Assert.That(asked, Is.EqualTo(new[] { "7:", "7:data/profiles/avatar/7/a.png" }));
            Assert.That(c.PlayerImage, Is.EqualTo(images.Path(7, "", true)));
        });
        c.OnOwnPicture("data/profiles/avatar/7/b.png", Path);   // a new picture
        Assert.That(downloads, Is.EqualTo(2));
    }

    [Test]
    public void APictureInTheFolderShows()
    {
        var images = new ProfileImages { Exists = _ => true };
        var c = new MinimapController { CharacterId = 7 };
        c.OnOwnPicture("data/profiles/avatar/7/a.png", (id, key) => images.Path(id, key, true));
        Assert.That(c.PlayerImage, Is.EqualTo(images.ProfileImagePath("data/profiles/avatar/7/a.png", false)));
    }
}

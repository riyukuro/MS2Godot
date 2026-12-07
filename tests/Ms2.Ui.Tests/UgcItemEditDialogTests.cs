using Ms2.Avm2.Flash;
using Ms2.Avm2;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The item design dialog (uiugcitemeditdialog, UIUGCItemEditDialog @0x141b3bd60 and friends; needs MS2_DATA): the movie's
/// calls, the design pick, the make chain (boxes, price, upload), the result and the rename box.</summary>
[DataFixture]
public class UgcItemEditDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        var d = DataSets.Dir();
        packs = TestData.Packs(d);
        src = TestData.Movies(packs);
    }

    sealed class Files : IUgcFiles
    {
        public readonly HashSet<string> OnDisk = new();
        public readonly List<string> Edited = new(), Folders = new();
        public IEnumerable<UgcFileEntry> List(string folder)
        {
            yield return new UgcFileEntry("a.png", 20, 20, false);
            yield return new UgcFileEntry("b.jpg", 10, 10, false);
        }
        static string N(string p) => p.Replace('/', '\\');
        public bool Exists(string path) => OnDisk.Contains(N(path)) || path.Contains("Thumbnail") || path.Contains("Equip");
        public long? WriteTime(string path) => null;
        public (int Width, int Height)? ImageSize(string path) => (64, 64);
        public int MakeThumbnail(string src, string dst, int size) { OnDisk.Add(N(dst)); return 0; }
        public void DeleteFiles(string folder) { }
        public bool Copy(string src, string dst) => false;
        public byte[] Read(string path) => null;
        public void Delete(string path) { }
        public void OpenFolder(string folder) => Folders.Add(folder);
        public void OpenInEditor(string path) => Edited.Add(path);
        public void PickImage(string dir, string filter, Action<string> picked) => picked("");
    }

    sealed class Rig
    {
        public UgcItemEditDialogController C;
        public UgcManager M;
        public Files Fs = new();
        public List<MessageBoxData> Boxes = new();
        public List<MessageBoxData> Terms = new();
        public List<int> Common = new(), BoxIds = new();
        public List<string> Notices = new();
        public List<(int Kind, int Count, string Name, long Price, int Meret)> Sent = new();
        public int Sounds; public IEnumerable<string> Errs; Action tick;
        public List<string> Urls = new();

        public Rig(bool load = true)
        {
            Packs();
            var tables = new GameTables(packs, "en");
            var model = new UiModel(tables) { HasLocalPlayer = true };
            model.Player.Mesos = 1_000_000;
            M = new UgcManager(Fs, tables)
            {
                HasLocalPlayer = () => true, InField = () => true, User = () => new UgcUser(1, 100, 200),
                CommonNotice = Common.Add, Box = (id, _, _) => BoxIds.Add(id),
            };
            C = new UgcItemEditDialogController(M)
            {
                ShowData = Boxes.Add,
                ShowTermsBox = (bit, title, text, cb) =>
                {
                    var b = new MessageBoxData(0x1b) { Title = title, Msg = text, Callback = cb };
                    Terms.Add(b);
                    return b;
                },
                Notice = Notices.Add,
                Design = id => id == 11100001 ? new UgcDesignInfo(id, 1, 1, 100) : null,
                Designs = () => new[] { new UgcDesignInfo(11100001, 1, 1, 100) },
                ContentKind = _ => 1,
                SendItemUpload = (k, c, n, p, m) => { Sent.Add((k, c, n, p, m)); return 1; },
                MadeSound = () => Sounds++,
            };
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            p.ImageSize = url => { Urls.Add(url); return url.Contains(":avatar/") ? (10, 10) : null; };
            Errs = rt.Errors; tick = () => p.Tick(); var host = new UiHost(p, C, model);
            if (load) { Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors)); for (int i = 0; i < 10; i++) p.Tick(); }
            Assert.That(M.OpenEquipUpload(), Is.True);
        }

        public AsObject Row(int id)
        {
            var o = new AsObject();
            C.Host.Set(o, "itemID", id);
            return o;
        }

        /// <summary>A design picked, the image list built and the first image previewed (the upload's file).</summary>
        public void Ready()
        {
            Assert.That(C.OnChangeIndexDesign(Row(11100001)), Is.True);
            C.OnCallback("onChangeIndexImage", new object[] { 0 });
        }

        /// <summary>The upload's picked file (ShowRenameBox needs one, uiugcitemeditdialog OnItemEditComplete).</summary>
        public void PickFile()
        {
            var up = M.Current;
            Assert.That(up, Is.Not.Null, "an upload after the image pick");
            Assert.That(up.Kind, Is.AnyOf(1, 2, 7));
            if (up.File != null) return;
            var f = new UgcUploadFile();
            f.Set("Ugc\\a.png", "a.png", 20, 20);
            up.File = f;
        }

        /// <summary>The first visible design with item data (ugcdesign.xml rows of the loaded set).</summary>
        public int DesignId()
        {
            foreach (var d in C.Model.Tables.UgcDesigns.All)
                if (d.Visible && C.Model.Tables.Items.Get(d.ItemId) != null) return d.ItemId;
            Assert.Fail("no visible design with item data");
            return 0;
        }

        /// <summary>A made item of the first design.</summary>
        public Ms2.Ui.Items.Item MadeItem()
        {
            var it = Ms2.Ui.Items.Item.Create(C.Model.Tables.Items, DesignId(), 1);
            Assert.That(it, Is.Not.Null);
            return it;
        }

        /// <summary>The close tween run out.</summary>
        public bool Closed() { for (int i = 0; i < 120 && !C.IsClosed; i++) tick(); return C.IsClosed; }
        public void Tick(int n = 1) { for (int i = 0; i < n; i++) tick(); }

        public int Count => (int)Rt.ToNumber(C.Host.Invoke(C.Host.Entity, "getMakeCount"));
    }

    [GameData]
    [Test] public void TheMovieLoadsAndInitDataIsAnswered() {
        var r = new Rig();
        Assert.That(r.Errs, Is.Empty);
        Assert.That(r.C.ImagesPerPage, Is.GreaterThan(0));
        Assert.That(r.C.DialogId, Is.EqualTo(0x4e69));
    }

    [GameData]
    [Test] public void EveryCallbackTheMovieMakesIsAnswered() {
        var r = new Rig();
        var calls = new (string, object[])[]
        {
            ("onChangeModel", new object[] { 1 }), ("onClickOpenFolder", new object[0]), ("onChangeIndexDesign", new object[] { new AsObject() }),
            ("onChangeIndexImage", new object[] { -1 }), ("onDoubleClickImage", new object[] { -1 }), ("onClickMake", new object[] { -1 }),
            ("onImageScrollPosition", new object[] { 0 }), ("onClickInitialize", new object[0]), ("onClickNewDraw", new object[0]),
            ("onStartCapture", new object[] { 1, 2, 3, 4 }), ("onClickAddImage", new object[0]), ("onChangeIndexDropDownCategory", new object[] { new AsObject() }),
            ("onChangeIndexDropDownGender", new object[] { 0 }),
        };
        foreach (var (name, args) in calls)
            Assert.That(r.C.OnCallback(name, args), Is.True, name);
        Assert.That(r.C.OnCallback("onNotACall", new object[0]), Is.False);
    }

    [GameData]
    [Test] public void TheAvatarCallsTurnTheShownModel() {
        var r = new Rig();
        var events = new List<string>();
        r.C.PcAvatarEvent = (n, _) => events.Add(n);
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        var pc = r.C.Avatar;
        Assert.That(pc, Is.Not.Null);
        Assert.That(r.C.OnCallback("OnAvatarMouseDown", new object[] { 1 }), Is.True);
        Assert.That(r.C.OnCallback("OnAvatarMouseMove", new object[] { 20, 0, 1 }), Is.True);
        Assert.That(pc.Angle.Z, Is.Not.EqualTo(AvatarControl.PlayerStartZ));
        Assert.That(r.C.OnCallback("OnAvatarMouseWheel", new object[] { 1 }), Is.True);
        Assert.That(r.C.OnCallback("OnAvatarClickPose", new object[] { 2 }), Is.True);
        Assert.That(r.C.OnCallback("OnAvatarSkinColor", new object[] { 1u, 2u }), Is.True);
        Assert.That(events, Is.EqualTo(new[] { "OnAvatarClickPose", "OnAvatarSkinColor" }));
        // the cube model (3) is no UIAvatarPC: the pose and skin calls are not its
        r.C.OnCallback("onChangeModel", new object[] { 3 });
        Assert.That(r.C.Avatar, Is.Not.SameAs(pc));
        Assert.That(r.C.OnCallback("OnAvatarClickPose", new object[] { 2 }), Is.False);
        // an out-of-range model keeps the shown avatar, and its class decides the pose and skin calls
        r.C.OnCallback("onChangeModel", new object[] { -1 });
        Assert.That(r.C.OnCallback("OnAvatarClickPose", new object[] { 2 }), Is.False, "the cube is still shown");
        r.C.OnCallback("onChangeModel", new object[] { 0 });
        r.C.OnCallback("onChangeModel", new object[] { 7 });
        Assert.That(r.C.OnCallback("OnAvatarSkinColor", new object[] { 1u, 2u }), Is.True, "the player model is still shown");
        // each model keeps its own turn
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        Assert.That(r.C.Avatar, Is.SameAs(pc));
        r.C.Close();
        Assert.That(r.C.Avatar, Is.Null);
        Assert.That(r.C.OnCallback("OnAvatarMouseDown", new object[] { 1 }), Is.False, "no avatar after the close");
    }

    [GameData]
    [Test] public void TheOpenFolderAndTheCaptureAreKept() {
        var r = new Rig();
        r.C.OnCallback("onStartCapture", new object[] { 10, 20, 30, 40 });
        Assert.That((r.C.Capturing, r.C.CaptureRect), Is.EqualTo((true, (10, 40, 20, 60))));
        r.C.OnCallback("onChangeModel", new object[] { 3 });
        Assert.That(r.C.ModelIndex, Is.EqualTo(3));
    }

    [GameData]
    [Test] public void EachModelFacesItsPreviewAngleAndTheTargetLoadsOnce() {
        var r = new Rig();
        // SetAvatarAngle without a design: FUN_141b48480(GetPreviewKind(kind), 0): PC 270, cube 135, mount 270
        foreach (var (model, angle) in new[] { (0, 270f), (3, 135f), (4, 270f), (2, 270f) })
        {
            r.C.OnCallback("onChangeModel", new object[] { model });
            Assert.That(r.C.Avatar.Angle, Is.EqualTo((0f, 0f, angle)), "model " + model);
            Assert.That(r.C.ModelAvatar(model), Is.SameAs(r.C.Avatar));
        }
        r.Tick(3);     // the image loader answers on the next frames
        Assert.That(r.C.ViewLoaded, Is.True);
        Assert.That(r.Urls.Count(u => System.Text.RegularExpressions.Regex.IsMatch(u, $@"^img://{r.C.Host.Id}:avatar/[1-9]\d*/[1-9]\d*$")), Is.EqualTo(1),
            "LoadRenderTarget once, while there is no view: " + string.Join(", ", r.Urls));
        // a turned model turns back to its start angle
        r.C.OnCallback("onChangeModel", new object[] { 3 });
        r.C.OnCallback("OnAvatarMouseDown", new object[] { 1 });
        r.C.OnCallback("OnAvatarMouseMove", new object[] { 30, 0, 1 });
        Assert.That(r.C.Avatar.Angle.Z, Is.Not.EqualTo(135f));
        r.C.Avatar.ResetAngle();
        Assert.That(r.C.Avatar.Angle.Z, Is.EqualTo(135f));
        r.C.Close();
        Assert.That((r.C.ViewLoaded, r.C.ModelAvatar(3)), Is.EqualTo((false, (AvatarControl)null)));
    }

    [GameData]
    [Test] public void EveryDesignFacesTheModelBySlotOrKind() {
        var r = new Rig();
        var t = r.C.Model.Tables;
        r.C.Design = id => t.UgcDesigns.Get(id)?.Info;
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        int equips = 0, rows = 0;
        foreach (var row in t.UgcDesigns.All)
        {
            var d = t.Items.Get(row.ItemId);
            if (d == null) continue;
            Assert.That(r.C.OnChangeIndexDesign(r.Row(row.ItemId)), Is.True, "design " + row.ItemId);
            int slot = t.ItemModels.Get(d.ItemPreset)?.FirstSlotType ?? 0;
            // SetAvatarAngle with the design (uiugcitemeditdialog.cpp): an equip's first group 7 faces 90, 10 faces 334, any other 270;
            // an install item 135; a ride item 270; anything else 0
            float want = slot != 0 && d.Type == 1 ? (slot == 7 ? 90f : slot == 10 ? 334f : 270f)
                : d.Type == 6 ? 135f : d.Type == 9 ? 270f : 0f;
            if (slot != 0 && d.Type == 1) equips++;
            Assert.That(r.C.Avatar.Angle.Z, Is.EqualTo(want), $"design {row.ItemId} type {d.Type} slot {slot}");
            rows++;
        }
        Assert.That((rows > 0, equips > 0), Is.EqualTo((true, true)), "design rows with item data");
    }

    [GameData]
    [Test] public void ThePlayersModelWearsTheDesignOverItsOwnSlot() {
        var r = new Rig();
        var t = r.C.Model.Tables;
        r.C.Design = id => t.UgcDesigns.Get(id)?.Info;
        int id = 0; IReadOnlyList<int> slots = null; Ms2.Ui.Items.ItemData data = null;
        foreach (var row in t.UgcDesigns.All)
            if (t.Items.Get(row.ItemId) is { Type: 1 } d && t.ItemModels.ForItem(d).SlotTypes is { Count: > 0 } st && st[0] != 0x13)
            { id = row.ItemId; slots = st; data = d; break; }
        Assert.That(id, Is.Not.EqualTo(0), "an equip design");
        int gender = data.GenderLimit == 2 ? 0 : data.GenderLimit;
        r.C.Gender = () => gender;
        var covered = (Ms2.Net.Packets.EquipSlot)slots[0];
        var other = covered == Ms2.Net.Packets.EquipSlot.SH ? Ms2.Net.Packets.EquipSlot.GL : Ms2.Net.Packets.EquipSlot.SH;
        var own = new List<Ms2.Net.Packets.EquipItem>
        {
            new() { Id = 1, Uid = 101, Slot = covered }, new() { Id = 2, Uid = 102, Slot = other },
        };
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        Assert.That(r.C.DressPc(own), Is.SameAs(own), "no design yet");
        Assert.That(r.C.OnChangeIndexDesign(r.Row(id)), Is.True);
        var worn = r.C.DressPc(own);
        Assert.That(worn.Select(e => (e.Id, e.Uid, e.Slot)), Is.EqualTo(new[] { (2, 102L, other), (id, r.C.ItemUid, covered) }));
        r.C.OnCallback("onChangeModel", new object[] { 4 });
        Assert.That(r.C.DressPc(own), Is.SameAs(own), "the mount model wears nothing");
        if (data.GenderLimit != 2)
        {
            r.C.OnCallback("onChangeModel", new object[] { 1 });
            r.C.Gender = () => 1 - gender;
            Assert.That(r.C.DressPc(own), Is.SameAs(own), "IsGenderAllowed refuses the other gender");
        }
    }

    [GameData]
    [Test] public void PickingADesignTakesTheKindAndTheViewer() {
        var r = new Rig();
        int worn = 0;
        r.C.ItemWorn = id => worn = id;
        Assert.That(r.C.OnChangeIndexDesign(r.Row(5)), Is.False, "an unknown design");
        Assert.That(r.C.ItemId, Is.EqualTo(0));
        Assert.That(r.C.OnChangeIndexDesign(r.Row(11100001)), Is.True);
        Assert.That((r.C.ItemId, r.C.Kind, worn), Is.EqualTo((11100001, 1, 11100001)));
        Assert.That(r.C.ItemUid, Is.Not.EqualTo(0));
        Assert.That(r.M.Current.Kind, Is.EqualTo(1));
        Assert.That(r.M.Current.Viewer, Is.TypeOf<UgcItemViewer>());
        Assert.That(r.M.FileCount, Is.EqualTo(2), "the kind's folder was read");
    }

    [GameData]
    [Test] public void MakeWithoutAnImageOrADesignAsksToPick() {
        var r = new Rig();
        Assert.That(r.C.OnClickMake(0), Is.False, "no design");
        r.Ready();
        Assert.That(r.C.OnClickMake(-1), Is.False, "no image");
        Assert.That(r.BoxIds, Is.EqualTo(new[] { 0x2e0, 0x2e0 }));
        Assert.That(r.Terms, Is.Empty);
    }

    [GameData]
    [Test] public void MakeAsksTheMesoPriceAndYesSendsTheUpload() {
        var r = new Rig();
        r.Ready();
        int count = r.Count;
        if (count == 0) Assert.Ignore("the movie's count starts at 0");
        Assert.That(r.C.OnClickMake(0), Is.True);
        Assert.That(r.Terms, Has.Count.EqualTo(1));
        var box = r.Terms[0];
        Assert.That(box.ArgLong(0, -1), Is.EqualTo(100L * count));
        Assert.That(r.Sent, Is.Empty, "nothing before the answer");
        box.InvokeCallback(0, null);
        Assert.That(r.Sent, Is.EqualTo(new[] { (1, count, "", 100L * count, 0) }));
        Assert.That(r.Sounds, Is.EqualTo(1));
    }

    [GameData]
    [Test] public void ANoAnswerSendsNothing() {
        var r = new Rig();
        r.Ready();
        if (r.Count == 0) Assert.Ignore("the movie's count starts at 0");
        r.C.OnClickMake(0);
        r.Terms[0].InvokeCallback(1, null);
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test] public void AChangedPriceIsRefused() {
        var r = new Rig();
        r.Ready();
        Assert.That(r.C.Send(1, 0), Is.False);
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test] public void NoMoneyOrNoVoucherSendsNothing() {
        var r = new Rig();
        r.Ready();
        int count = r.Count;
        long total = 100L * count;
        r.C.HasFunds = (_, _) => false;
        Assert.That(r.C.Send(total, 0), Is.False, "no money");
        Assert.That(r.C.Send(total, 1), Is.False, "the meret flag without a voucher");
        r.C.VoucherCount = () => 1;
        r.C.HasFunds = (_, _) => true;
        Assert.That(r.C.Send(total, 1), Is.True);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(r.Sent[0].Meret, Is.EqualTo(1));
    }

    [GameData]
    [Test] public void APlayerWithoutTheMoneyIsNotSentAMake() {
        var r = new Rig();
        r.Ready();
        int count = r.Count;
        if (count == 0) Assert.Ignore("the movie's count starts at 0");
        r.C.Design = id => new UgcDesignInfo(id, 1, 3, 100);   // merat
        r.C.Model.Player.Mesos = 1_000_000; r.C.Model.Player.Merats = 0;
        Assert.That(r.C.Send(100L * count, 0), Is.False, "no merat");
        Assert.That(r.Sent, Is.Empty);
        r.C.Model.Player.Merats = 100L * count;
        Assert.That(r.C.Send(100L * count, 0), Is.True);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test] public void AShortfallShowsItsCurrencysNotice() {
        var r = new Rig();
        r.Ready();
        int count = r.Count;
        if (count == 0) Assert.Ignore("the movie's count starts at 0");
        var lack = new List<int>();
        r.C.LackCurrency = lack.Add;
        r.C.Model.Player.Mesos = 0;
        Assert.That(r.C.Send(100L * count, 0), Is.False);
        r.C.VoucherCount = () => 0;
        Assert.That(r.C.Send(100L * count, 1), Is.False, "the meret flag without a voucher asks nothing");
        Assert.That(lack, Is.EqualTo(new[] { 1 }));
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test] public void AVoucherAsksTheMeretBox() {
        var r = new Rig();
        r.Ready();
        if (r.Count == 0) Assert.Ignore("the movie's count starts at 0");
        r.C.Voucher = () => "Voucher";
        r.C.VoucherCount = () => 99;
        Assert.That(r.C.OnClickMake(0), Is.True);
        var box = r.Terms[0];
        Assert.That(box.Check1, Is.EqualTo("Voucher"));
        box.InvokeCallback(0, null);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(r.Sent[0].Meret, Is.EqualTo(1));
    }

    [GameData]
    [Test] public void TheScreenshotModeAsksFirst() {
        var r = new Rig();
        r.Ready();
        if (r.Count == 0) Assert.Ignore("the movie's count starts at 0");
        r.C.ScreenshotMode = () => true;
        int saved = -1;
        r.C.SaveScreenshot = k => saved = k;
        r.C.OnClickMake(0);
        r.Terms[0].InvokeCallback(0, null);
        Assert.That(r.Sent, Is.Empty, "the screenshot box comes first");
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Boxes[0].InvokeCallback(0, null);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        Assert.That(saved, Is.EqualTo(1));
    }

    [GameData]
    [Test] public void ABannedNameIsRefused() {
        var r = new Rig();
        r.Ready();
        if (r.Count == 0) Assert.Ignore("the movie's count starts at 0");
        r.C.BanText = n => "banned";
        Assert.That(r.C.OnClickMake(0), Is.False);
        Assert.That(r.Boxes.Select(b => b.Msg), Is.EqualTo(new[] { "banned" }));
        Assert.That(r.Terms, Is.Empty);
    }

    [GameData]
    [Test] public void AnImageThatIsNotThePreviewedOneAsksAgain() {
        var r = new Rig();
        r.Ready();
        if (r.Count == 0) Assert.Ignore("the movie's count starts at 0");
        Assert.That(r.C.OnClickMake(1), Is.False, "image 1 was never previewed");
        Assert.That(r.BoxIds, Does.Contain(0x2e2));
        Assert.That(r.Terms, Is.Empty);
    }

    [GameData]
    [Test] public void TheMakeResultNoticesAndCloses() {
        var r = new Rig();
        r.C.OnMakeResult(0);
        Assert.That(r.Common, Is.EqualTo(new[] { 0x464 }));
        Assert.That(r.C.IsClosed, Is.False);
        r.C.OnMakeResult(7);
        Assert.That(r.Closed(), Is.True);
    }

    [GameData]
    [Test] public void ADesignRowCarriesTheSlotNameGenderCategoryAndOrder() {
        var r = new Rig();
        int id = r.DesignId();
        var row = r.C.FillDesignEntry(new UgcDesignInfo(id, 1, 0, 100, true, 0, 60004, 7));
        Assert.That(row, Is.Not.Null);
        var data = r.C.Model.Tables.Items.Get(id);
        int gender = data.GenderLimit switch { 2 => 3, 0 => 1, 1 => 2, _ => 0 };
        Assert.That((row["itemID"], row["itemName"], row["slotMax"], row["gender"], row["category"], row["displayOrder"]),
            Is.EqualTo(((object)(uint)id, (object)r.C.Model.Tables.ItemName(id), (object)1, (object)gender, (object)60004, (object)7)));
        Assert.That(row["iconData"], Is.Not.Null);
        Assert.That(r.C.Model.Tables.Items.Get(1999999999), Is.Null);
        Assert.That(r.C.FillDesignEntry(new UgcDesignInfo(1999999999, 1, 0, 100)), Is.Null, "an id without item data");
    }

    [GameData]
    [Test] public void TheRenameBoxStartsTheNextUpload() {
        var r = new Rig();
        r.Ready();
        r.PickFile();
        r.C.ShowRenameBox(r.MadeItem());
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        Assert.That(r.Boxes[0].Type, Is.EqualTo(0x11));
        var before = r.M.Current;
        r.Boxes[0].InvokeCallback(0, null);
        Assert.That(r.M.Current, Is.Not.SameAs(before), "a new upload");
        Assert.That(r.C.ItemId, Is.EqualTo(0), "the item cleared");
        Assert.That(r.C.IsClosed, Is.False);
    }

    [GameData]
    [Test] public void AnEditClosesAfterTheRenameBox() {
        var r = new Rig();
        r.C.EditItemUid = 77;
        r.Ready();
        r.PickFile();
        r.C.ShowRenameBox(r.MadeItem());
        r.Boxes[0].InvokeCallback(0, null);
        Assert.That(r.Closed(), Is.True);
    }

    [GameData]
    [Test] public void TheCategoryClearsTheDesign() {
        var r = new Rig();
        r.Ready();
        var tab = new AsObject();
        r.C.Host.Set(tab, "sortGender", true);
        r.C.OnCallback("onChangeIndexDropDownCategory", new object[] { tab });
        Assert.That(r.C.ItemId, Is.EqualTo(0));
    }

    [GameData]
    [Test] public void TheImageTooltipIsTheRowText() {
        var r = new Rig();
        var renderer = new AsObject();
        var data = new AsObject();
        r.C.Host.Set(data, "tooltip", "a.png");
        r.C.Host.Set(renderer, "data", data);
        Assert.That(r.C.GetTooltip(new object[] { "image", renderer }), Is.Not.Null);
        Assert.That(r.C.GetTooltip(new object[] { "other", renderer }), Is.Null);
    }

    [GameData]
    [Test] public void TheNameLimitsComeFromTheConstants() {
        Packs();
        var t = new GameTables(packs, "en");
        var k = FeatureElements.Constants(packs);
        Assert.That(t.UgcNameLengthMin, Is.EqualTo(k.Int("UgcNameLengthMin", 3)));
        Assert.That(t.UgcNameLengthMax, Is.EqualTo(k.Int("UgcNameLengthMax", 14)));
        Assert.That(t.UgcShopSellMinPrice, Is.GreaterThanOrEqualTo(0));
        Assert.That(t.UgcShopSellMaxPrice, Is.GreaterThanOrEqualTo(t.UgcShopSellMinPrice));
    }

    [GameData]
    [Test] public void AFullBagStopsAWearableDesignButNotAnInstallOne() {
        var r = new Rig();
        r.C.ItemTab = _ => 1;
        r.C.EmptySlotCount = _ => 0;
        r.Ready();
        if (r.Count == 0) Assert.Ignore("the movie's count starts at 0");
        Assert.That(r.C.OnClickMake(0), Is.False, "a wearable item needs a free bag slot");
        Assert.That(r.Terms, Is.Empty);
        r.C.ContentKind = _ => 2;
        Assert.That(r.C.OnClickMake(0), Is.True, "an install item skips the bag check");
        Assert.That(r.Terms, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test] public void ClosingForgetsTheEditedItem() {
        var r = new Rig();
        r.C.EditItemUid = 77;
        r.C.Close();
        Assert.That(r.C.EditItemUid, Is.Zero, "the next design is a new item, not the old one's edit");
    }

    [GameData]
    [Test] public void AModeOfOneRefusesTheOpen() {
        var r = new Rig();
        r.C.Close();
        r.M.Mode = () => 1;
        Assert.That(r.C.Open(), Is.False);
        Assert.That(r.Common, Does.Contain(0x2e7));
    }

    /// <summary>FUN_141b3fb60 (uiugcitemeditdialog.cpp:1020-1083) dresses a PC only through the design's model; an equip item without
    /// one (itemPreset 0 or no model row) leaves the own items as they are, never a throw.</summary>
    [GameData]
    [Test] public void ADesignWithoutAModelLeavesThePcsOwnItems() {
        var r = new Rig();
        var t = r.C.Model.Tables;
        int badId = 0; Ms2.Ui.Items.ItemData badData = null;
        foreach (var id in ItemFunctionSweepTests.ItemIds(packs))
            if (t.Items.Get(id) is { IsEquip: true } d && t.ItemModels.ForItem(d) == null) { badId = id; badData = d; break; }
        if (badId == 0) Assert.Ignore("every equip item has a model in this data set");
        r.C.Design = id => id == badId ? new UgcDesignInfo(badId, 1, 0, 100) : null;
        r.C.Gender = () => badData.GenderLimit == 2 ? 0 : badData.GenderLimit;
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        Assert.That(r.C.OnChangeIndexDesign(r.Row(badId)), Is.True);
        var own = new List<Ms2.Net.Packets.EquipItem> { new() { Id = 1, Uid = 1, Slot = Ms2.Net.Packets.EquipSlot.SH } };
        Assert.That(r.C.DressPc(own), Is.SameAs(own));
    }

    /// <summary>OnChangeModel (@0x141b434c0, uiugcitemeditdialog.cpp:1665-1678): back on a model made before, SetItem(m_spItem)
    /// dresses it and faces it again; ClearDesign (@0x141b40220) is SetItem(0), the PC back to its own items.</summary>
    [GameData]
    [Test] public void AModelShownAgainWearsThePickedDesignAndAClearTakesItOff() {
        var r = new Rig();
        var t = r.C.Model.Tables;
        r.C.Design = id => t.UgcDesigns.Get(id)?.Info;
        int id = 0; Ms2.Ui.Items.ItemData data = null;
        foreach (var row in t.UgcDesigns.All)
            if (t.Items.Get(row.ItemId) is { IsEquip: true } d && t.ItemModels.Get(d.ItemPreset)?.FirstSlotType == 7)
            { id = row.ItemId; data = d; break; }
        Assert.That(id, Is.Not.EqualTo(0), "a slot-7 equip design");
        r.C.Gender = () => data.GenderLimit == 2 ? 0 : data.GenderLimit;
        var worn = new List<int>();
        r.C.ItemWorn = worn.Add;
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        Assert.That(r.C.Avatar.Angle.Z, Is.EqualTo(270f));
        r.C.OnCallback("onChangeModel", new object[] { 3 });
        Assert.That(r.C.OnChangeIndexDesign(r.Row(id)), Is.True);
        worn.Clear();
        r.C.OnCallback("onChangeModel", new object[] { 1 });
        Assert.That(worn, Is.EqualTo(new[] { id }), "model 1 shown again wears the picked design");
        Assert.That(r.C.Avatar.Angle.Z, Is.EqualTo(90f), "and faces the design's start angle (slot 7)");
        worn.Clear();
        r.C.OnCallback("onChangeIndexDropDownGender", Array.Empty<object>());
        Assert.That(worn, Is.EqualTo(new[] { 0 }), "ClearDesign takes the design off");
    }

    /// <summary>Only UIAvatarPC::vfunc_1 (@0x1418ba9f0) installs CLimitCharRotate; the cube (@0x1418bd9a0) and the mount
    /// (@0x1418be280) keep m_spRotLimit empty, so UIAvatarBase::vfunc_12 (uiavatarbase.cpp:280-286) pitches them freely.</summary>
    [GameData]
    [Test] public void OnlyThePcModelsTakeTheCharTurnLimit() {
        foreach (int model in new[] { 3, 4 })
        {
            var r = new Rig();
            r.C.RotateLimit = new AvatarRotateLimit(340f, 20f);
            r.C.OnCallback("onChangeModel", new object[] { model });
            r.C.OnCallback("OnAvatarMouseDown", new object[] { 1 });
            r.C.OnCallback("OnAvatarMouseMove", new object[] { 0, -200, 1 });
            Assert.That(r.C.Avatar.Angle.Y, Is.EqualTo(70f).Within(0.01f), $"model {model} has no char turn limit");
        }
        var pc = new Rig();
        pc.C.RotateLimit = new AvatarRotateLimit(340f, 20f);
        pc.C.OnCallback("onChangeModel", new object[] { 0 });   // model 1 is made by the open, before the limit is set
        pc.C.OnCallback("OnAvatarMouseDown", new object[] { 1 });
        pc.C.OnCallback("OnAvatarMouseMove", new object[] { 0, -200, 1 });
        Assert.That(pc.C.Avatar.Angle.Y, Is.Not.EqualTo(70f).Within(0.01f), "the PC model keeps the limit");
    }
}

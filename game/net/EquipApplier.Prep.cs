using System.Diagnostics;
using System.Threading.Tasks;
using System.Xml.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// The gear prep of a player about to be dressed (another player's FieldAddUser): the models <see cref="Apply"/> would read
/// for the first time are read and parsed on a worker, and the textures the texture cache lacks decoded there, so that the
/// dress itself only builds nodes. The client reads its nif streams on CNiStreamLoadThread (nifeffectparam.cpp:1392-1500,
/// "Background nif reader": Enqueue @0x141550f90 reads a path on the worker, Get @0x141551140 takes the finished stream or
/// loads it inline). A model the prep failed to read is left to <see cref="Nif"/>, which reads and warns as before.
/// </summary>
public sealed partial class EquipApplier
{
    /// <summary>The dressed bodies move onto a pose texture (RemotePoses), so the worn models' shaders are made ready in those
    /// forms too.</summary>
    internal bool Posed;

    /// <summary>A read or decode the preps not yet taken share (main thread, but for the worker's fields).</summary>
    internal abstract class GearShared
    {
        /// <summary>The worker's batch that reads it.</summary>
        public Task Work;
        /// <summary>Every prep that listed it let go of it before a take: its worker skips it.</summary>
        public volatile bool Dropped;
        /// <summary>Preps that list it and have not taken or dropped it.</summary>
        public int Refs;
        /// <summary>A take handed it over (its warnings pushed, its model or pixels given to the dress).</summary>
        public bool Taken;
    }

    /// <summary>A gear model a worker reads for the preps that list it: one read however many entering players wear it.</summary>
    internal sealed class GearModel : GearShared
    {
        public string Key, Archive, Entry, KfmEntry, Error;
        public KfmFile Kfm;
        public ModelData Data;
        /// <summary>The model's load warnings, pushed by the first take.</summary>
        public List<string> Warnings;
        /// <summary>The texture files its meshes name (key, pack, entry), found by the worker.</summary>
        public List<(string Key, string Archive, string Entry)> Textures;
        /// <summary>An effect file the worn items play (its xml path): the worker reads its parts' list; the nifs the list names
        /// come as <see cref="FxEntry"/> models of the next batch.</summary>
        public string FxXml;
        public List<Ms2.Formats.World.EffectPart> FxParts;
        /// <summary>An effect nif of the effect archive, read ahead of its first build (<see cref="Ui.EffectNif.ReadOff"/>).</summary>
        public string FxEntry;
        public Ui.EffectNif.Ahead Fx;
        /// <summary>The riding row a player comes in on, for a rider of <see cref="MountGender"/>: its model and first sequences
        /// (<see cref="Mount.ReadOff"/>); 0 for a model that is none.</summary>
        public int RideId, MountGender;
        public Mount.Ahead Mount;
        public IReadOnlyDictionary<string, string> MountActions;
        /// <summary>The body folder of a player's own model ("male", "female"), read with its files and the first sequences it plays
        /// (<see cref="Movement.ActionAnims.ReadAhead"/>); null for a model that is none.</summary>
        public string Body;
        public Movement.ActionAnims.Act[] BodyActs;
        public List<(string Key, ModelBuilder.ClipKeys Keys)> BodyClips;
        /// <summary>No model: the texture of a makeup item's decal (<see cref="ListDecal"/>).</summary>
        public bool Decal;
        /// <summary>The read ran to its end (a model the read never reached, its batch failing, is left to the dress).</summary>
        public volatile bool Read;
    }

    /// <summary>A texture's pixels a worker decodes for the preps that need it: one decode however many players draw it.</summary>
    internal sealed class GearTexture : GearShared
    {
        public string Key, Archive, Entry, Warning;
        /// <summary>The pixels, set under <see cref="EngineCalls.Gate"/> unless the texture was dropped meanwhile.</summary>
        public Image Img;
        /// <summary>Their size; taken for this large until they are decoded.</summary>
        public volatile int Bytes = 256 << 10;
        /// <summary>A worn effect loads it after the dress (<see cref="Ui.EffectNif.Ahead.Later"/>): the dress makes it.</summary>
        public bool Later;
    }

    /// <summary>The most bytes of pixels that wait for a dress: past it a prep's own decodes start when others were dressed. A crowd
    /// of any size then holds no more than this and one player's; a mount and a change of gear do not wait. Whoever holds pixels has all of them, so they never wait for each other.</summary>
    public static long PixelsMost = Settings.Phone ? 24 << 20 : 64 << 20;
    /// <summary>Checks: the most that waited.</summary>
    public static long PixelsPeak;

    /// <summary>The pixels decoded, or being decoded, that no dress has taken (main thread).</summary>
    long PixelsWaiting()
    {
        long bytes = 0;
        foreach (var t in gearTextures.Values) if (!t.Taken) bytes += t.Bytes;
        PixelsPeak = Math.Max(PixelsPeak, bytes);
        return bytes;
    }

    public sealed class GearPrep
    {
        /// <summary>-1 the item tables' reads started, 0 the models listed, 1 their reads started, 2 the textures' decodes
        /// started; past 2 done.</summary>
        internal int Stage = -1;
        /// <summary>The player's worn items and how they are worn, for the listing that follows the tables.</summary>
        internal List<EquipItem> Items;
        internal int Gender, RideId;
        internal Ms2.Ui.Hud.PcItemUse.WornRule Rule;
        internal bool InBattle;
        /// <summary>A change of a dressed body: the items the body shows, and its held item (<see cref="PrepareChange"/>); null for a whole dress.</summary>
        internal Dictionary<EquipSlot, WornEquips.SlotKey> Was;
        internal EquipItem Held;
        /// <summary>Its reads and decodes run on a thread of their own, not behind the other players' in the pool (<see cref="Work"/>).</summary>
        internal bool First;
        internal (string Dir, string Nif, Movement.ActionAnims.Act[] Acts) Body;
        /// <summary>Other reads of its player's arrival, done when the prep is.</summary>
        internal Task Also;
        /// <summary>Asked once the item tables have the worn items: more such reads (null for none).</summary>
        internal Func<Task> Listing;
        /// <summary>The item table files this prep waits for (<see cref="ListTables"/>).</summary>
        internal readonly List<Task> Tables = new();
        internal readonly List<GearModel> Models = new();
        internal readonly List<GearTexture> Textures = new();
        internal readonly HashSet<string> Listed = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The worn hair's and cap's models, whose morph meshes take the player's own weights (<see cref="ListMorphs"/>).</summary>
        internal readonly List<(EquipItem Item, string Key, GearModel Model)> Morphed = new();
        /// <summary>The workers on them.</summary>
        internal readonly List<Task> Morphs = new();
        internal readonly List<string> Warnings = new();
        /// <summary>The models a take brought, whose meshes are made one at a time (<see cref="WarmStep"/>), and where that is.</summary>
        internal readonly List<WarmModel> Warm = new();
        internal int WarmAt, WarmMesh;
        /// <summary>The self node of an item's nif, by its key: only that node's meshes are drawn.</summary>
        internal readonly Dictionary<string, string> SelfNodes = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Its models and pixels are handed over (<see cref="Take"/>).</summary>
        internal bool Taken;
        /// <summary>The textures whose pixels the take staged in the builder, let go (or handed back) after the dress.</summary>
        internal readonly List<GearTexture> Staged = new();
        internal bool Dropped;
        /// <summary>Its player was counted as held past its time.</summary>
        public bool Late;
        /// <summary>How many of <see cref="Models"/> the texture stage or the effects' nif listing has looked at.</summary>
        internal int FxListed;
        long started = Stopwatch.GetTimestamp();
        /// <summary>The frame it began in, for a gate run, whose holds are counted in frames.</summary>
        public readonly ulong Began = Godot.Engine.GetProcessFrames();
        /// <summary>It takes the place of <paramref name="before"/>, a change not worn yet: the player has waited since that one, so
        /// change upon change cannot hold a body in its old gear for longer than one may.</summary>
        internal void WaitsSince(GearPrep before) => started = before.started;
        /// <summary>The time since the prep, or the first of the changes it replaces, started.</summary>
        public double Ms => Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        public bool Empty => Stage >= 0 && Models.Count == 0 && Morphs.Count == 0;
    }

    /// <summary>Gear models workers read and textures workers decoded for a dress; gear models <see cref="Nif"/> read on
    /// the main thread (for logs and checks).</summary>
    public static int GearReadOff, GearDecodedOff, GearMainReads;
    /// <summary>Effect nifs of worn items read by workers and handed to the model cache (for logs and checks).</summary>
    public static int GearFxReadOff;
    /// <summary>The workers' gear model reads and texture decodes (each once, for every prep that needs it; logs and checks).</summary>
    public static int GearWorkerReads, GearWorkerDecodes;

#if MS2_TESTHOOKS
    /// <summary>Checks only: called by a worker before it reads its models (a slow disk).</summary>
    internal static Action ReadHook;
#endif

    /// <summary>The item archive's kfm files the players here wore, kept beside their models (<see cref="nifs"/>): the next wearer's
    /// prep reads neither again.</summary>
    readonly Dictionary<string, KfmFile> kfms = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The gear models and textures the preps not yet taken share, by key (main thread): a second player wearing
    /// the same gear waits for the first one's read instead of reading it again.</summary>
    readonly Dictionary<string, GearModel> gearModels = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, GearTexture> gearTextures = new(StringComparer.Ordinal);

    /// <summary>An asset path's pack, entry and <see cref="nifs"/> key (<see cref="Nif"/>'s lookup).</summary>
    static (string Archive, string Entry, string Key) NifKey(string xmlPath)
    {
        const string root = "Data/Resource/Model/";
        string archive = ItemArchive, entry = xmlPath.Replace('\\', '/');
        if (entry.StartsWith(root, StringComparison.OrdinalIgnoreCase) && entry.IndexOf('/', root.Length) is int slash and > 0)
        {
            archive = "Resource/Model/" + entry[root.Length..slash];
            entry = entry[(slash + 1)..];
        }
        entry = entry.ToLowerInvariant();
        return (archive, entry, archive == ItemArchive ? entry : archive + "/" + entry);
    }

    /// <summary>
    /// Lists the models <see cref="Apply"/> would read first for <paramref name="items"/> on a <paramref name="gender"/> body
    /// under <paramref name="rule"/> (the drawn items, their gender's assets, the first model's cap variant, the pony kfms, as
    /// <see cref="AddPart"/> takes them) and starts the worker on the ones no other prep reads (main thread). The item table
    /// files the items need and nobody read yet are read by the workers first. The effects the dress starts with them are listed too: the items' idle effects out of the battle
    /// stance, and with <paramref name="inBattle"/> also those in it (the player's stance is set right after its dress), and the
    /// weapons' enchant glows, and the model of the mount <paramref name="rideId"/> the player rides. <paramref name="body"/>: the
    /// player's own model with the sequences it plays first, when no player has it yet (<see cref="BodyOf"/>). <paramref name="also"/>: other
    /// reads of the arrival, which the prep is not done before; <paramref name="listing"/> starts those that ask for the items' rows.
    /// </summary>
    public GearPrep Prepare(IEnumerable<EquipItem> items, int gender, Ms2.Ui.Hud.PcItemUse.WornRule rule, bool inBattle = false,
        int rideId = 0, (string Dir, string Nif, Movement.ActionAnims.Act[] Acts) body = default, Task also = null, Func<Task> listing = null)
    {
        var p = new GearPrep { Also = also, Listing = listing, Body = body, RideId = rideId, Items = items as List<EquipItem> ?? items.ToList(), Gender = gender, Rule = rule, InBattle = inBattle };
        Advance(p, false);
        return p;
    }

    /// <summary>
    /// The prep of a change of a dressed body's worn items (<see cref="Reapply"/> with the same <paramref name="items"/> and
    /// <paramref name="held"/>): only the slots a new model comes into, and the ones whose variant hangs on them. Null when none comes
    /// (something is taken off, or a kept item changed), or this applier did not dress the body. <paramref name="first"/>: the own
    /// body's, which the player looks at: it does not queue behind a crowd that comes into view.
    /// </summary>
    public GearPrep PrepareChange(Node3D visual, IEnumerable<EquipItem> items, EquipItem held, bool inBattle, bool first = false)
    {
        if (!looks.TryGetValue(visual, out var was)) return null;
        var worn = items as List<EquipItem> ?? items.ToList();   // perf-ok: once per change of a player's gear
        // what the change shows asks the tables for each item: one they do not have yet is read by the workers first (ListTables), and
        // the slots are worked out after that (ListGear)
        if (HasTables(worn, held, was.Rule))
        {
            var look = new BuiltLook { Gender = was.Gender, Rule = was.Rule };
            if (NewSlots(was.Keys, Drawn(WithHeld(look, worn, held), look)) == null) return null;
        }
        var p = new GearPrep { Items = worn, Gender = was.Gender, Rule = was.Rule, InBattle = inBattle, Was = was.Keys, Held = held, First = first };
        Advance(p, false);
        return p;
    }

    /// <summary>The slots of <paramref name="shown"/> whose item is not in <paramref name="was"/>, with the ones whose variant hangs on
    /// them; null when there is none.</summary>
    static HashSet<EquipSlot> NewSlots(Dictionary<EquipSlot, WornEquips.SlotKey> was, List<EquipItem> shown)
    {
        HashSet<EquipSlot> slots = null;
        foreach (var (slot, key) in WornEquips.Shown(shown))
            if (!was.TryGetValue(slot, out var k) || k.Id != key.Id) (slots ??= new()).Add(slot);
        slots?.UnionWith(VariantSlots);
        return slots;
    }

    /// <summary>Whether the tables have the rows of these items: a lookup of one reads no file.</summary>
    bool HasTables(List<EquipItem> items, EquipItem held, Ms2.Ui.Hud.PcItemUse.WornRule rule)
    {
        var data = rule == null ? null : LiveSession.ItemTable();
        foreach (var item in items)
            if (item.Slot != EquipSlot.SK && !Has(item.Id) || item.Slot == EquipSlot.FA && !Look.FaceTexture.HasItemGroup(packs, item.Id)) return false;
        return held == null || Has(held.Id);

        bool Has(int id) => shared.RowsRead.Contains(id) && docs.ContainsKey(presets.TryGetValue(id, out int preset) ? preset : id)
            && (data == null || data.HasLoaded(id) || shared.Reads.TryGetValue((TableKind.Data, DataFile(id)), out var t) && t.IsCompleted);   // read without a result: an id without data
    }

    /// <summary>The file of the item data table that has the item: its group's, or its own.</summary>
    int DataFile(int id) => packs.Exists("Xml", $"itemdata/{id / 100000}.xml") ? id / 100000 : id;

    /// <summary>Starts the reads of the item table files <see cref="FindItem"/> of the prep's items would read (the items' rows
    /// and models; a row that names another item's model needs that one's file, found once the row is read). False when the
    /// tables have them all.</summary>
    bool ListTables(GearPrep p)
    {
        p.Tables.Clear();
        List<Task> own = null;
        // the lists of the archives ListGear looks in: the first lookup in one reads its list (6 MB for the effects'); a player
        // who wears nothing looks in none and waits for nothing
        if (p.Items.Exists(i => i.Slot != EquipSlot.SK))
            Done(TableKind.Archives, 0, () => packs.Exists(ItemArchive, "") | packs.Exists(Ui.EffectNif.EffectArchive, ""));
        foreach (var item in p.Items) if (item.Slot != EquipSlot.SK) Rows(item.Id);
        if (p.Held != null) Rows(p.Held.Id);
        if (p.RideId != 0) Done(TableKind.Ride, p.RideId, () => RideRow(p.RideId));
        // a new face plays the emotions of its own group (PC::vfunc_69); an arrival reads it with its other reads
        if (p.Was != null)
            foreach (var item in p.Items)
            {
                if (item.Slot != EquipSlot.FA) continue;
                int id = item.Id;
                if (Look.FaceTexture.HasItemGroup(packs, id)) shared.Reads.Remove((TableKind.Face, id));
                else Done(TableKind.Face, id, () => Look.FaceTexture.ItemGroup(packs, id));
            }
        // the item's own data, which the wear rule and the name tag's enchant symbol ask for
        if (p.Rule != null && LiveSession.ItemTable() is { } data)
        {
            foreach (var item in p.Items) Data(data, item.Id);
            if (p.Held != null) Data(data, p.Held.Id);
        }
        if (own != null) Work(p, () => { foreach (var t in own) t.RunSynchronously(TaskScheduler.Default); });   // a read that throws keeps it in its task
        return p.Tables.Count > 0;

        void Rows(int id)
        {
            int model = id;
            if (shared.RowsRead.Contains(id) || Done(TableKind.Item, id, () => ReadItem(packs, id)))
            {
                OwnRow(id);
                if (presets.TryGetValue(id, out int preset)) model = preset;
            }
            if (!docs.ContainsKey(model) && Done(TableKind.Model, model, () => ItemRowFiles.Model(model))) FindModel(model);
        }

        void Data(Ms2.Ui.Items.ItemDataTable data, int id)
        {
            int key = DataFile(id);
            if (data.HasLoaded(id)) shared.Reads.Remove((TableKind.Data, key));
            else Done(TableKind.Data, key, () => data.Get(id));   // one that failed stays: the lookup says why
        }

        // whether the file's read ended; started, or waited for with the prep that started it
        bool Done<T>(TableKind kind, int id, Func<T> read)
        {
            if (!shared.Reads.TryGetValue((kind, id), out var t))
            {
                if (p.First) (own ??= new()).Add(t = new Task<T>(read));
                else t = Task.Run(read);
                shared.Reads[(kind, id)] = t;
                TableReadsOff++;
            }
            if (t.IsCompleted) return true;
            if (!p.Tables.Contains(t)) p.Tables.Add(t);
            return false;
        }
    }

    /// <summary>The mount's row read into <see cref="Movement.RideData.Of"/>; one that does not read is left to the ride on, which says so.</summary>
    object RideRow(int id) { try { return Movement.RideData.Of(packs, id); } catch (Exception) { return null; } }

    /// <summary>The name in front of the sequences of a player who holds <paramref name="worn"/>'s weapons (<see cref="SaveWeaponRig"/>'s
    /// action), null without a weapon. The tables have the items' rows.</summary>
    internal string WeaponPrefixOf(List<EquipItem> worn)
    {
        EquipItem rh = worn.Find(static i => i.Slot == EquipSlot.RH), lh = worn.Find(static i => i.Slot == EquipSlot.LH);
        if (rh == null && lh == null) return null;
        int right = rh == null ? 0 : WeaponSubtype(rh.Id), left = lh == null ? 0 : WeaponSubtype(lh.Id);
        if (!WeaponActions.IsAllowed(right, left)) left = 0;
        return (WeaponActions.FindAction(right, left) ?? WeaponActions.FindAction(0, 0))?.Prefix;
    }

    /// <summary>Lists the prep's models and effects (the tables have its items' rows).</summary>
    void ListGear(GearPrep p)
    {
        IEnumerable<EquipItem> items = p.Items;
        if (p.Rule != null && LiveSession.ItemTable() is { } data)
            foreach (var item in p.Items)
                if (!data.HasLoaded(item.Id) && !shared.Reads.ContainsKey((TableKind.Data, item.Id)) && !shared.Reads.ContainsKey((TableKind.Data, item.Id / 100000)))
                    ItemDataMainReads++;   // one read without a result stays in the reads: an id without data
        int gender = p.Gender;
        bool inBattle = p.InBattle;
        var look = new BuiltLook { Gender = gender, Rule = p.Rule };
        items = WithHeld(look, items, p.Held);
        look.Shown = Drawn(items, look);
        HashSet<EquipSlot> only = null;
        if (p.Was != null && (only = NewSlots(p.Was, look.Shown)) == null) return;   // nothing new comes: changed at once
        (look.FoldCap, look.HairCap) = FoldCapOf(items, null, look);
        look.Worn = items as List<EquipItem> ?? items.ToList();   // perf-ok: once per player who comes into view, only when it is no list yet
        if (p.Body.Dir != null) ListBody(p);
        if (p.RideId != 0) ListMount(p);
        bool glows = EnchantGlow && EnchantEffectShown();
        foreach (var item in look.Shown)
        {
            if (item.Slot == EquipSlot.SK || only?.Contains(item.Slot) == false) continue;
            if (item.Slot == EquipSlot.FD) { ListDecal(p, item); continue; }
            var im = FindItem(item.Id);
            if (im == null) continue;
            if (IdleNamesOf(item.Id, out var idle))
            {
                ListEffect(p, idle.Slot0(false)); ListEffect(p, idle.Character(false));
                if (inBattle) { ListEffect(p, idle.Slot0(true)); ListEffect(p, idle.Character(true)); }
            }
            if (glows) ListEffect(p, EnchantNif(look, item));
            bool first = true;
            foreach (var slot in im.Element("slots")?.Elements("slot") ?? Enumerable.Empty<XElement>())
            {
                XElement asset = null;
                foreach (var a in slot.Elements("asset")) if (ForGender(a, gender)) { asset = a; break; }
                if (asset == null) continue;
                string name = (string)asset.Attribute("name") ?? "";
                if (first) { first = false; name = VariantName(look, item, name); }
                bool attached = !string.IsNullOrEmpty((string)asset.Attribute("targetnode")) || (string)asset.Attribute("replace") == "1";
                int had = p.Models.Count;
                bool nif = name.TrimEnd().EndsWith(".nif", StringComparison.Ordinal);
                if (nif) { p.SelfNodes[NifKey(name).Key] = (string)asset.Attribute("selfnode"); ListNif(p, name); }
                else if (attached) ListKfm(p, name);
                if (item.Slot is EquipSlot.HR or EquipSlot.CP)
                    p.Morphed.Add((item, nif ? NifKey(name).Key : null, p.Models.Count > had ? p.Models[^1] : null));
                foreach (var a in slot.Elements("asset"))
                    if (a != asset && (string)a.Attribute("pony") == "1" && ForGender(a, gender)) ListKfm(p, (string)a.Attribute("name") ?? "");
            }
        }
    }

    /// <summary>A makeup item's texture, which its decal on the face draws (<see cref="ApplySkinDecal"/>); it has no model.</summary>
    void ListDecal(GearPrep p, EquipItem item)
    {
        if (Ms2.Ui.Items.CharacterDecal.Of(FindItem(item.Id)) is not { } decal || Ms2.Ui.Items.CharacterDecal.Transform(item.Appearance) == null) return;
        string archive = Ms2.Ui.Items.CharacterDecal.Archive, entry = Ms2.Ui.Items.CharacterDecal.Entry(decal.Texture);
        if (string.IsNullOrEmpty(entry) || !packs.Exists(archive, entry)) return;
        string tex = mb.TextureKey(archive, entry), key = "decal:" + tex;
        if (NifCache.HasTexture(packs, tex) || !p.Listed.Add(key)) return;
        if (!gearModels.TryGetValue(key, out var m))
            gearModels[key] = m = new GearModel { Key = key, Decal = true, Textures = new() { (tex, archive, entry) }, Read = true };
        Ref(p, m);
    }

    void ListNif(GearPrep p, string name)
    {
        var (archive, entry, key) = NifKey(name);
        if (nifs.ContainsKey(key) || !p.Listed.Add(key)) return;
        if (gearModels.TryGetValue(key, out var shared)) { Ref(p, shared); return; }
        if (!packs.Exists(archive, entry)) return;
        // as Nif: a model pack other than the item one is searched for its textures too
        if (Array.IndexOf(mb.TextureArchives, archive) < 0) mb.TextureArchives = [.. mb.TextureArchives, archive];
        Ref(p, gearModels[key] = new GearModel { Key = key, Archive = archive, Entry = entry });
    }

    void ListBody(GearPrep p)
    {
        string entry = p.Body.Dir + "/" + p.Body.Nif, key = ModelBuilder.ModelArchive + "/" + entry;
        if (nifs.ContainsKey(key) || !p.Listed.Add(key) || !packs.Exists(ModelBuilder.ModelArchive, entry)) return;
        if (!gearModels.TryGetValue(key, out var m))
            gearModels[key] = m = new GearModel { Key = key, Archive = ModelBuilder.ModelArchive, Entry = entry, Body = p.Body.Dir, BodyActs = p.Body.Acts };
        Ref(p, m);
    }

    /// <summary>The player model a taken prep read (<see cref="Prepare"/>'s body), with the clips read with it; null for one none
    /// read. The clips are given once.</summary>
    public ModelData BodyOf(string dir, string nif, out List<(string Key, ModelBuilder.ClipKeys Keys)> clips)
    {
        bodyClips.Remove(dir, out clips);
        return nifs.GetValueOrDefault(ModelBuilder.ModelArchive + "/" + dir + "/" + nif);
    }
    readonly Dictionary<string, List<(string Key, ModelBuilder.ClipKeys Keys)>> bodyClips = new();

    void ListKfm(GearPrep p, string name)
    {
        string kfmName = name.Replace("urn:gamebryo-animation:", "").Replace("urn:", "");
        string kfmEntry = packs.FindByFileName(ItemArchive, kfmName.ToLowerInvariant() + ".kfm");
        if (kfmEntry == null || !p.Listed.Add(kfmEntry)) return;
        if (kfms.TryGetValue(kfmEntry, out var worn) && nifs.ContainsKey(NifBeside(kfmEntry, worn))) return;
        string key = "kfm:" + kfmEntry;
        if (!gearModels.TryGetValue(key, out var m)) gearModels[key] = m = new GearModel { Archive = ItemArchive, KfmEntry = kfmEntry };
        Ref(p, m);
    }

    /// <summary>The nif of an item kfm: the file it names, beside it.</summary>
    static string NifBeside(string kfmEntry, KfmFile kfm) =>
        kfmEntry[..(kfmEntry.LastIndexOf('/') + 1)] + System.IO.Path.GetFileName(kfm.Nif.Replace('\\', '/')).ToLowerInvariant();

    void ListMount(GearPrep p)
    {
        if (mb.Keeps || Mount.Kept(packs, p.RideId, p.Gender)) return;
        string key = $"mount:{p.RideId}:{p.Gender}";
        if (!p.Listed.Add(key)) return;
        if (!gearModels.TryGetValue(key, out var m))
            gearModels[key] = m = new GearModel { Key = key, RideId = p.RideId, MountGender = p.Gender, MountActions = Mount.ActionTable(packs) };
        Ref(p, m);
    }

    /// <summary>An effect file: its parts' list, read by the worker when this data set has not read it yet.</summary>
    void ListEffect(GearPrep p, string xml)
    {
        if (string.IsNullOrEmpty(xml)) return;
        string key = "fxml:" + xml;
        if (!p.Listed.Add(key)) return;
        Ui.EffectNif.SearchEffects(mb);
        if (!gearModels.TryGetValue(key, out var m)) gearModels[key] = m = new GearModel { Key = key, FxXml = xml };
        Ref(p, m);
    }

    /// <summary>The nifs of the prep's effect files whose lists are read, those the model cache lacks: a second batch of its
    /// first stage. False when none is new.</summary>
    bool ListEffectNifs(GearPrep p)
    {
        int had = p.Models.Count;
        for (; p.FxListed < had; p.FxListed++)
        {
            if (p.Models[p.FxListed].FxParts is not { } parts) continue;
            foreach (var part in parts)
            {
                if (part.Type != "nif" || string.IsNullOrEmpty(part.FilePath)) continue;
                if (Ms2.Formats.World.EffectLod.PartSkipped(part.LodSkipLevel, Ms2.Formats.World.EffectLod.Step)) continue;
                string entry = Ui.EffectNif.EntryOf(part.FilePath), key = "fx:" + entry;
                if (!p.Listed.Add(key) || Ui.EffectNif.Ready(mb, packs, entry) || !packs.Exists(Ui.EffectNif.EffectArchive, entry)) continue;
                if (!gearModels.TryGetValue(key, out var m)) gearModels[key] = m = new GearModel { Key = key, FxEntry = entry };
                Ref(p, m);
            }
        }
        return p.Models.Count > had;
    }

    /// <summary>The meshes of the worn hair and cap at the player's own weights (<see cref="WeightHair"/>, <see cref="PlaceCap"/>), those no
    /// player had yet: a worker makes them, for the dress to take (<see cref="MorphMesh"/>). The models are read.</summary>
    void ListMorphs(GearPrep p)
    {
        List<(ModelMesh Mesh, float Weight, TaskCompletionSource<ModelMesh> Done)> make = null;
        foreach (var (item, key, gear) in p.Morphed)
        {
            if ((key == null ? null : nifs.GetValueOrDefault(key) ?? gearModels.GetValueOrDefault(key)?.Data) is not { } md && (md = gear?.Data) == null) continue;
            foreach (var m in md.Meshes)
            {
                float w;
                if (item.Slot == EquipSlot.HR && m.HairMorph != null)
                {
                    var (w0, w1) = HairWeights(item);
                    w = HairMorphMath.PartOf(m.FileName) == 1 ? w1 : w0;
                }
                else if (item.Slot == EquipSlot.CP && m.CapMorph != null && CapPlacementMath.AttachMode(FindItem(item.Id)?.Element("customize")) == 0) w = CapPlacementMath.MorphWeight(item.Appearance);
                else continue;
                if (morphMeshes.ContainsKey((m, w))) continue;
                if (morphWork.TryGetValue((m, w), out var running)) { p.Morphs.Add(running); continue; }
                if (morphWork.Count >= MorphMeshesKept) morphWork.Clear();
                var done = new TaskCompletionSource<ModelMesh>(TaskCreationOptions.RunContinuationsAsynchronously);
                morphWork[(m, w)] = done.Task;
                p.Morphs.Add(done.Task);
                (make ??= new()).Add((m, w, done));
            }
        }
        p.Morphed.Clear();
        if (make != null) Work(p, () => MakeMorphs(make));
    }

    /// <summary>The morph meshes workers make or made for a dress that has not taken them, by mesh and weight (main thread).</summary>
    readonly Dictionary<(ModelMesh, float), Task<ModelMesh>> morphWork = new();
    /// <summary>Morph meshes the workers made, and those the main thread made itself (for logs and checks).</summary>
    public static int MorphWorkerMade, MorphMainMade;

    /// <summary>The worker's morph meshes: each a copy at its weight, its engine mesh made with it. One that fails is left to the dress.</summary>
    static void MakeMorphs(List<(ModelMesh Mesh, float Weight, TaskCompletionSource<ModelMesh> Done)> batch)
    {
        foreach (var (m, w, done) in batch)
        {
            ModelMesh copy = null;
            try
            {
                copy = m.AtWeight(w);
                NativeMeshes.Ahead(copy);
                System.Threading.Interlocked.Increment(ref MorphWorkerMade);
            }
            catch (Exception ex) { copy = null; EngineCalls.Warn($"gear prep: morph of {m.Name}: {ex.Message}"); }
            finally { done.SetResult(copy); }
        }
    }

    /// <summary>Starts a prep's work: in the pool, where it queues behind what others started, or on a thread of its own for a
    /// <see cref="GearPrep.First"/> one.</summary>
    static Task Work(GearPrep p, Action work) => p.First
        ? Task.Factory.StartNew(work, System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach, TaskScheduler.Default)
        : Task.Run(work);

    static void Ref(GearPrep p, GearModel m) { m.Refs++; p.Models.Add(m); }

    /// <summary>Moves a prep's workers on: false while a read or decode it needs runs (<paramref name="wait"/> waits for
    /// them; another prep's worker may be the one reading them).</summary>
    public bool Advance(GearPrep p, bool wait)
    {
        for (;;)
        {
            switch (p.Stage)
            {
                case -1:
                    foreach (var t in p.Tables)
                    {
                        if (t.IsCompleted) continue;
                        if (!wait) return false;
                        try { t.Wait(); } catch (AggregateException) { }   // read again by the lookup, which throws
                    }
                    if (ListTables(p)) continue;
                    ListGear(p);
                    if (p.Listing?.Invoke() is { } more) p.Also = p.Also == null ? more : Task.WhenAll(p.Also, more);
                    p.Listing = null;
                    p.Stage = p.Models.Count == 0 && p.Morphed.Count == 0 ? 3 : 0;
                    continue;
                case 0:
                    // the models no worker reads yet are this prep's batch
                    p.Stage = 1;
                    List<GearModel> batch = null;
                    foreach (var m in p.Models) if (m.Work == null && !m.Decal) (batch ??= new()).Add(m);
                    if (batch == null) continue;
                    var read = Work(p, () => ReadGear(batch));
                    foreach (var m in batch) m.Work = read;
                    continue;
                case 1:
                    if (!Done(p.Models, wait, p)) return false;
                    if (ListEffectNifs(p)) { p.Stage = 0; continue; }
                    if (!wait && p.Was == null && p.Items.Count > 0 && PixelsWaiting() is > 0 and var pixels && pixels >= PixelsMost) return false;   // a mount or a change waits for nobody
                    ListMorphs(p);
                    p.Stage = 2;
                    // the textures no cache holds and no worker decodes yet are this prep's batch; the others are waited for
                    List<GearTexture> decode = null;
                    foreach (var m in p.Models)
                    {
                        if (m.Textures == null) continue;
                        foreach (var t in m.Textures)
                        {
                            if (!p.Listed.Add(t.Key) || NifCache.HasTexture(packs, t.Key)) continue;
                            if (!gearTextures.TryGetValue(t.Key, out var gt))
                            {
                                gearTextures[t.Key] = gt = new GearTexture { Key = t.Key, Archive = t.Archive, Entry = t.Entry };
                                (decode ??= new()).Add(gt);
                            }
                            gt.Later |= m.Fx?.Later.Contains(t.Key) == true;
                            gt.Refs++;
                            p.Textures.Add(gt);
                        }
                    }
                    if (decode != null)
                    {
                        var work = Work(p, () => DecodeGear(decode));
                        foreach (var t in decode) t.Work = work;
                    }
                    continue;
                case 2:
                    if (!Done(p.Textures, wait, p)) return false;
                    foreach (var t in p.Morphs) if (!t.IsCompleted) { if (!wait) return false; t.Wait(); }
                    p.Stage = 3;
                    continue;
                default:
                    if (p.Also is { IsCompleted: false } also)
                    {
                        if (!wait) return false;
                        try { also.Wait(); } catch (AggregateException) { }   // read again by the spawn, which throws
                    }
                    return true;
            }
        }
    }

    /// <summary>Whether the batches reading <paramref name="items"/> are done; <paramref name="wait"/> waits for them. A
    /// batch's own failure (the reads and decodes catch theirs) is kept as a warning; its items are left to the dress.</summary>
    static bool Done(IReadOnlyList<GearShared> items, bool wait, GearPrep p)
    {
        foreach (var item in items)
        {
            if (item.Work == null || item.Work.IsCompleted) continue;
            if (!wait) return false;
            try { item.Work.Wait(); } catch (AggregateException) { }
        }
        Task faulted = null;
        foreach (var item in items) if (item.Work is { IsFaulted: true } && item.Work != faulted)
            p.Warnings.Add($"gear prep: {(faulted = item.Work).Exception?.InnerException?.Message}");
        return true;
    }

    /// <summary>The worker's models: each kfm read for its nif, each nif read and parsed as <see cref="Nif"/> reads it, and
    /// the texture files their meshes name looked up; their shaders are translated here too (ModelBuilder.ReadyShaders). A model every prep let go meanwhile is skipped.</summary>
    void ReadGear(List<GearModel> batch)
    {
#if MS2_TESTHOOKS
        ReadHook?.Invoke();
#endif
        HashSet<string> names = null, keys = null;
        foreach (var m in batch)
        {
            if (m.Dropped) continue;
            try
            {
                if (m.FxXml != null)
                {
                    m.FxParts = Effects.Get(m.FxXml);
                    m.Read = true;
                    continue;
                }
                if (m.FxEntry != null)
                {
                    m.Fx = Ui.EffectNif.ReadOff(mb, packs, m.FxEntry);
                    m.Textures = m.Fx.Textures;
                    m.Read = true;
                    continue;
                }
                if (m.RideId != 0)
                {
                    m.Mount = Mount.ReadOff(mb, packs, m.MountActions, m.RideId, m.MountGender);
                    m.Textures = m.Mount.Textures;
                    m.Read = true;
                    continue;
                }
                if (m.KfmEntry != null)
                {
                    var kfm = KfmFile.Load(packs, ItemArchive, m.KfmEntry);
                    m.Entry = NifBeside(m.KfmEntry, kfm);
                    m.Key = m.Entry;
                    m.Kfm = kfm;
                    if (!packs.Exists(ItemArchive, m.Entry)) { m.Read = true; continue; }
                }
                var warnings = new List<string>();
                m.Data = mb.ReadModelOff(m.Archive, m.Entry, warnings);
                if (warnings.Count > 0) m.Warnings = warnings;
                NativeMeshes.Ahead(m.Data);
                if (m.Kfm != null)
                {
                    string folder = m.KfmEntry[..(m.KfmEntry.LastIndexOf('/') + 1)];
                    WornClips.Ahead(packs, mb.Spec, ItemArchive, folder, m.Kfm, m.Data);
                    FreeControllers.Ahead(packs, mb.Spec, ItemArchive, folder.TrimEnd('/'), m.Entry, m.Kfm, m.Data);
                }
                ModelBuilder.ReadyShaders(m.Data, plain: true, baked: Posed);
                System.Threading.Interlocked.Increment(ref GearWorkerReads);
                (names ??= new(StringComparer.OrdinalIgnoreCase)).Clear();
                (keys ??= new(StringComparer.Ordinal)).Clear();
                ModelBuilder.TextureNames(m.Data, names);
                var textures = new List<(string, string, string)>(names.Count);
                foreach (var n in names)
                    if (mb.FindQuiet(n) is { Entry: not null } at && mb.TextureKey(at.Archive, at.Entry) is var key && keys.Add(key))
                        textures.Add((key, at.Archive, at.Entry));
                m.Textures = textures;
                if (m.Body != null) m.BodyClips = Movement.ActionAnims.ReadAhead(packs, mb, m.Data, m.Body, m.BodyActs);
                m.Read = true;
            }
            catch (Exception ex) { m.Error = ex.Message; m.Data = null; m.Kfm = null; m.Fx = null; m.Mount = null; m.Read = true; }
        }
    }

    /// <summary>The worker's pixels (<see cref="ModelBuilder.DecodeOffThread"/>), each set on its texture under the gate; a
    /// texture every prep let go meanwhile is skipped, or its pixels let go. A texture that fails to read or decode is left
    /// to the dress (which warns).</summary>
    void DecodeGear(List<GearTexture> batch)
    {
        foreach (var t in batch)
        {
            if (t.Dropped) continue;
            Image img = null;
            try { img = mb.DecodeOffThread(t.Archive, t.Entry, true); }
            catch (Exception ex) { t.Warning = $"gear prep: {t.Archive}/{t.Entry}: {ex.Message}"; }
            if (img == null) { t.Bytes = 0; continue; }
            t.Bytes = (int)img.GetDataSize();
            System.Threading.Interlocked.Increment(ref GearWorkerDecodes);
            lock (EngineCalls.Gate)
            {
                if (EngineCalls.Closed) return;
                if (t.Dropped) img.Dispose();
                else t.Img = img;
            }
        }
    }

    /// <summary>Takes a prep before its dress (main thread; waits for a worker still on it): its models become
    /// <see cref="Nif"/>'s, its pixels wait in the builder for the dress's textures. A model or texture an earlier take of
    /// another player already handed over is in the builder's caches then.</summary>
    public void Take(GearPrep p)
    {
        if (p.Taken) return;
        Advance(p, true);
        p.Taken = true;
        foreach (var w in p.Warnings) GD.PushWarning(w);
        p.Warnings.Clear();
        foreach (var m in p.Models)
        {
            if (!m.Taken)
            {
                m.Taken = true;
                if (m.Warnings != null) foreach (var w in m.Warnings) GD.PushWarning(w);
            }
            // a model the worker failed on or never reached, or a kfm it could not read, is left to the dress's own read
            // (which warns)
            if (m.Fx != null) { if (!Ui.EffectNif.Kept(packs, m.FxEntry)) { Ui.EffectNif.Adopt(packs, m.FxEntry, m.Fx); GearFxReadOff++; } }
            else if (m.Mount != null) { if (!Mount.Kept(packs, m.RideId, m.MountGender)) Mount.Adopt(packs, m.RideId, m.MountGender, m.Mount); }
            else if (m.Read && m.Error == null && m.Key != null && m.FxXml == null && m.RideId == 0 && !m.Decal)
            {
                if (m.Kfm != null) kfms[m.KfmEntry] = m.Kfm;
                if (!nifs.ContainsKey(m.Key))
                {
                    nifs[m.Key] = m.Data == null ? null : mb.Adopt(m.Archive, m.Entry, m.Data);
                    if (m.Data != null) GearReadOff++;
                    if (m.BodyClips != null) { bodyClips[m.Body] = m.BodyClips; m.BodyClips = null; }
                }
            }
            Warm(p, m);
            Unref(m);
        }
        p.Models.Clear();
        foreach (var t in p.Textures)
        {
            if (!t.Taken)
            {
                t.Taken = true;
                if (t.Warning != null) { GD.PushWarning(t.Warning); t.Warning = null; }
                if (t.Img != null) { mb.Stage(t.Key, t.Img); t.Img = null; p.Staged.Add(t); GearDecodedOff++; }
            }
            Unref(t);
        }
        p.Textures.Clear();
    }

    /// <summary>After the dress: the staged pixels no texture took and the kfm files no part read are let go. Pixels this
    /// dress did not take (it threw, or no longer wears the item) go back to their texture while another prep still needs
    /// it and the texture cache does not hold it, so that prep's take stages them instead of its dress decoding them on the
    /// main thread.</summary>
    public void Release(GearPrep p)
    {
        foreach (var t in p.Staged)
        {
            if (t.Later) mb.MakeStaged(t.Archive, t.Entry);   // the effect's first particle finds the texture
            var img = mb.Unstage(t.Key);
            if (img == null) continue;   // the dress took them
            if (t.Refs > 0 && !NifCache.HasTexture(packs, t.Key))
            {
                t.Img = img; t.Taken = false;
                GearDecodedOff--;   // the next take counts them
            }
            else img.Dispose();
        }
        p.Staged.Clear();
    }

    /// <summary>A prep no dress takes (its player left, or the layer): the models and textures no other prep needs stop
    /// and their pixels are let go. One taken already has its models in the cache: their meshes are still made (<see cref="WarmLoose"/>).</summary>
    public void Drop(GearPrep p)
    {
        if (p.Dropped) return;
        p.Dropped = true;
        if (p.Taken) { loose.Enqueue(p); return; }
        foreach (var m in p.Models) Unref(m);
        p.Models.Clear();
        foreach (var t in p.Textures) Unref(t);
        p.Textures.Clear();
    }

    /// <summary>A prep is done with a model: the last one lets it go (its worker skips it when not yet read).</summary>
    void Unref(GearModel m)
    {
        if (--m.Refs > 0) return;
        string key = m.KfmEntry != null ? "kfm:" + m.KfmEntry : m.Key;
        if (gearModels.TryGetValue(key, out var cur) && cur == m) gearModels.Remove(key);
        if (!m.Taken) m.Dropped = true;
    }

    /// <summary>A prep is done with a texture: the last one lets it go, and its pixels no take handed to the builder.</summary>
    void Unref(GearTexture t)
    {
        if (--t.Refs > 0) return;
        if (gearTextures.TryGetValue(t.Key, out var cur) && cur == t) gearTextures.Remove(t.Key);
        // a taken texture's pixels are the builder's, and its worker is done
        if (t.Taken) return;
        lock (EngineCalls.Gate)
        {
            t.Dropped = true;
            if (t.Img != null && !EngineCalls.Closed) t.Img.Dispose();
            t.Img = null;
        }
    }
}

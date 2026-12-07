using Godot;
using Ms2.Ui;
using FileAccess = Godot.FileAccess;
using HttpClient = Godot.HttpClient;
using Ms2.Formats.Text;

namespace Ms2Godot.Net;

/// <summary>
/// The files behind <see cref="ProfileImages"/> and <see cref="GuildMarks"/>: the client's download folders (Custom/Download/Profile,
/// Custom/Download/Guild) are user://ugc/profile/ and user://ugc/guild/, a requested key is fetched from the web host with an HttpRequest (CUgcDownloadProfile), and the
/// upload (CSoapClient::UploadUgcFile) posts to the host's urq.aspx. One node for the run, under the live session; the
/// pictures' paths work without it (every key then stays on the default image).
/// </summary>
public sealed partial class ProfileImageService : Node
{
    /// <summary>The download folder.</summary>
    public const string Dir = "user://ugc/profile/";

    /// <summary>The guild mark folder (Custom/Download/Guild, GetGuildMarkPath @0x141029440).</summary>
    public const string GuildDir = "user://ugc/guild/";

    static ProfileImages images;
    static GuildMarks marks;
    static ProfileImageService instance;
    static readonly Dictionary<string, ImageTexture> textures = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, ImageTexture> markTextures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The run's paths and downloads; the default image is read from the data on first use.</summary>
    public static ProfileImages Images => images ??= New();

    /// <summary>The run's guild mark paths and downloads (CUgcDownloadGuildMark); the no-guild image is read from the data on
    /// first use, the host is the profile pictures' (one DAT_143accfc0).</summary>
    public static GuildMarks Marks => marks ??= NewMarks();

    static ProfileImages New()
    {
        var im = new ProfileImages { Exists = name => name.Length > 0 && FileAccess.FileExists(Dir + name) };
        im.NoProfile = CommonResource("DEFAULT_PROFILE_IMAGE_PATH");
        im.DownloadRequested += (key, url, name) =>
            instance?.Fetch(Images.Host, Dir, key, url, name, ok => { if (ok) textures.Remove(name); Images.Downloaded(key, ok); });
        return im;
    }

    static GuildMarks NewMarks()
    {
        var gm = new GuildMarks { Exists = name => name.Length > 0 && FileAccess.FileExists(GuildDir + name) };
        gm.NoGuild = CommonResource("DEFAULT_GUILD_MARK_IMAGE_PATH");
        gm.DownloadRequested += (key, url, name) =>
            instance?.Fetch(Marks.Host, GuildDir, key, url, name, ok => { if (ok) markTextures.Remove(name); Marks.Downloaded(key, ok); });
        return gm;
    }

    /// <summary>A table/commonresource.xml value, "" when it is not there.</summary>
    static string CommonResource(string key)
    {
        try
        {
            var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
            if (!packs.Exists("Xml", "table/commonresource.xml")) return "";
            var doc = PackXml.Parse(packs.Read("Xml", "table/commonresource.xml"));
            return (string)doc.Root?.Element(key)?.Attribute("value") ?? "";
        }
        catch (Exception e) { GD.PushWarning($"ugc images: no {key} ({e.Message})"); return ""; }
    }

    /// <summary>The service node under <paramref name="parent"/>, once.</summary>
    public static void Attach(Node parent)
    {
        if (instance != null) return;
        parent.AddChild(instance = new ProfileImageService { Name = "ProfileImages", ProcessMode = ProcessModeEnum.Always });
        _ = Images;
        _ = Marks;
    }

    public override void _ExitTree()
    {
        if (instance == this) instance = null;
    }

    /// <summary>The downloaded picture of a file name, or null while it is not there.</summary>
    public static Texture2D Texture(string name) => Load(Dir, name, textures);

    /// <summary>The downloaded guild mark of a file name, or null while it is not there.</summary>
    public static Texture2D MarkTexture(string name) => Load(GuildDir, name, markTextures);

    static Texture2D Load(string dir, string name, Dictionary<string, ImageTexture> cache)
    {
        if (!Ms2.Ui.UgcPaths.SafeFileName(name)) return null;
        if (cache.TryGetValue(name, out var t)) return t;
        if (!FileAccess.FileExists(dir + name)) return null;
        var img = Image.LoadFromFile(ProjectSettings.GlobalizePath(dir + name));
        if (img == null || img.IsEmpty()) return null;
        return cache[name] = ImageTexture.CreateFromImage(img);
    }

    /// <summary>A key's download into <paramref name="dir"/> (a .part file renamed when complete); <paramref name="done"/> gets
    /// whether the file is in. No <paramref name="host"/> (the caller's, which built <paramref name="url"/>): failed at once.</summary>
    void Fetch(string host, string dir, string key, string url, string name, Action<bool> done)
    {
        if (string.IsNullOrEmpty(host) || Ms2.Ui.UgcPaths.FileUnder(dir, name) == null) { done(false); return; }
        DirAccess.MakeDirRecursiveAbsolute(dir);
        string part = dir + name + ".part";
        var http = new HttpRequest { DownloadFile = part, Timeout = 20 };
        AddChild(http);
        http.RequestCompleted += (result, code, _, _) =>
        {
            bool ok = result == (long)HttpRequest.Result.Success && code == 200 && FileAccess.FileExists(part);
            if (ok) ok = DirAccess.RenameAbsolute(part, dir + name) == Error.Ok;
            if (!ok && FileAccess.FileExists(part)) DirAccess.RemoveAbsolute(part);
            GD.Print($"ugc images: {(ok ? "downloaded" : $"download failed ({result}, {code})")} {key}");
            http.QueueFree();
            done(ok);
        };
        if (http.Request(url) != Error.Ok) { http.QueueFree(); done(false); }
    }

    /// <summary>
    /// CSoapClient::UploadUgcFile in SOAP mode 2: the body posted to urq.aspx up to 3 times, 500 ms apart, while the answer
    /// is code 5 (no answer) or 6 (not two fields); <paramref name="done"/> gets the last answer's text (UploadPendingUgc
    /// keeps it and reads no code). False without a web host (not SOAP mode 2: UploadPendingUgc's 1).
    /// </summary>
    public static bool Post(byte[] body, Action<string> done)
    {
        var url = Images.UploadUrl;
        if (instance == null || url == null) return false;
        instance.Post(url, body, 3, (_, text) => done(text));
        return true;
    }

    void Post(string url, byte[] body, int tries, Action<int, string> done)
    {
        var http = new HttpRequest { Timeout = 20 };
        AddChild(http);
        http.RequestCompleted += (result, code, _, reply) =>
        {
            http.QueueFree();
            var (c, text) = result == (long)HttpRequest.Result.Success ? ProfileImages.ParseUploadReply(reply) : (5, "");
            if ((c == 5 || c == 6) && tries > 1)
            {
                GD.Print($"profile images: upload answer {code} '{System.Text.Encoding.UTF8.GetString(reply ?? Array.Empty<byte>())}', trying again");
                GetTree().CreateTimer(0.5, ignoreTimeScale: true).Timeout += () => Post(url, body, tries - 1, done);
                return;
            }
            done(c, text);
        };
        if (http.RequestRaw(url, new[] { "Content-Type: application/octet-stream" }, HttpClient.Method.Post, body) != Error.Ok)
        { http.QueueFree(); done(5, ""); }
    }
}

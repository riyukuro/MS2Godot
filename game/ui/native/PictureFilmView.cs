using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>Shows a <see cref="PictureFilm"/>: drawn once, then the renderer plays it. No code of ours runs while it does.</summary>
public sealed partial class PictureFilmView : Control
{
    const string Code = """
        shader_type canvas_item;
        // lights and pictures lie between each other: with the colour times its alpha one state draws both
        render_mode blend_premul_alpha, unshaded;
        global uniform float ms2_hdr_2d;
        uniform sampler2D film : filter_nearest, repeat_disable;
        uniform float clock = 0.0;      // in frames
        uniform float tints = 1.0;      // 0: without what is added to the colours
        varying flat vec4 mul;
        varying flat vec4 plus;         // and 1 for a light
        varying flat vec4 region;

        vec3 to_linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
        vec3 to_srgb(vec3 c) { return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }
        vec4 at(int i) { return texelFetch(film, ivec2(i % WIDTH, i / WIDTH), 0); }

        void vertex() {
            int head = int(CUSTOM0.x);
            region = CUSTOM1;
            mul = vec4(1.0);
            plus = vec4(0.0);
            vec2 x = vec2(1.0, 0.0), y = vec2(0.0, 1.0), o = vec2(0.0);
            int time = int(floor(clock + 0.01));
            int levels = int(at(head + 2).x);
            for (int i = 0; i < levels; i++) {
                ivec4 a = ivec4(at(head + 3 + i * 2)), b = ivec4(at(head + 4 + i * 2));       // frames, first, last, once; start, stride, stored, anew
                int f = a.w == 1 ? min(time, a.x - 1) : time % a.x;
                if (time < 0 || f < a.y || f > a.z) { mul.a = 0.0; break; }
                int place = b.x + b.y * min(f - a.y, b.z - 1);
                vec4 xy = at(place), rest = at(place + 1);
                o += x * rest.x + y * rest.y;
                vec2 across = x * xy.x + y * xy.y;
                y = x * xy.z + y * xy.w;
                x = across;
                if (b.y == 4) {
                    plus.rgb += mul.rgb * at(place + 3).rgb;
                    mul.rgb *= at(place + 2).rgb;
                }
                mul.a *= rest.z;
                time = b.w == 1 ? f - a.y : time - a.y;
            }
            vec4 own = at(head), added = at(head + 1);
            plus = vec4((plus.rgb + mul.rgb * added.rgb) * tints, added.a);
            mul *= own;
            VERTEX = mul.a > 0.0 ? x * VERTEX.x + y * VERTEX.y + o : vec2(0.0);
        }

        void fragment() {
            vec4 c = texture(TEXTURE, clamp(UV, region.xy, region.zw));
            float a = c.a * mul.a;
            vec3 rgb = c.rgb * (ms2_hdr_2d > 0.5 ? to_linear(mul.rgb) : mul.rgb);
            if (plus.rgb != vec3(0.0)) rgb = ms2_hdr_2d > 0.5 ? to_linear(clamp(to_srgb(rgb) + plus.rgb, 0.0, 1.0)) : clamp(rgb + plus.rgb, 0.0, 1.0);
            COLOR = vec4(rgb * a, plus.a > 0.5 ? 0.0 : a);
        }
        """;
    static Shader shader;
    static Shader Player => shader ??= new Shader { Code = Code.Replace("WIDTH", PictureFilm.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)) };

    static readonly StringName ClockName = "clock", FilmName = "film", TintsName = "tints";
    static readonly NodePath ClockPath = "shader_parameter/clock";

    public readonly PictureFilm Film;
    readonly List<(Rid Mesh, Texture2D Page)> parts = new();
    ShaderMaterial player;
    ImageTexture data;
    Tween tween;

    /// <summary>Its pages are taken from <paramref name="assets"/> here. What it lacks is <see cref="PictureFilm.Broken"/>.</summary>
    public PictureFilmView(PictureFilm film, UiAssets assets)
    {
        Film = film;
        Name = "Film";
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(false);
        foreach (var run in film.Runs)
        {
            var page = run.File == null ? null : assets.Atlas(run.File);
            if (run.File != null && page == null) { film.Broken ??= "no atlas " + run.File; break; }
            parts.Add((MeshOf(run), page));
        }
        if (film.Broken != null) return;
        var bytes = film.Bytes();
        data = ImageTexture.CreateFromImage(Image.CreateFromData(PictureFilm.Width, bytes.Length / (PictureFilm.Width * 16), false, Image.Format.Rgbaf, bytes));
        player = new ShaderMaterial { Shader = Player };
        player.SetShaderParameter(FilmName, data);
        player.SetShaderParameter(ClockName, 0f);
        Material = player;
    }

    static Rid MeshOf(PictureFilm.Run run)
    {
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = run.At.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = run.Uv.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = run.Head.ToArray();
        arrays[(int)Mesh.ArrayType.Custom1] = run.Region.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = run.Order.ToArray();
        var mesh = RenderingServer.MeshCreate();
        RenderingServer.MeshAddSurfaceFromArrays(mesh, RenderingServer.PrimitiveType.Triangles, arrays, null, null,
            (RenderingServer.ArrayFormat)(((long)RenderingServer.ArrayCustomFormat.RFloat << (int)RenderingServer.ArrayFormat.FormatCustom0Shift)
                | ((long)RenderingServer.ArrayCustomFormat.RgbaFloat << (int)RenderingServer.ArrayFormat.FormatCustom1Shift)));
        return mesh;
    }

    public override void _Draw()
    {
        // the corners lie where the card puts them: what is told here only keeps the engine from leaving the item out
        RenderingServer.CanvasItemSetCustomRect(GetCanvasItem(), true, new Rect2(-20000, -20000, 40000, 40000));
        foreach (var (mesh, page) in parts) RenderingServer.CanvasItemAddMesh(GetCanvasItem(), mesh, null, null, page?.GetRid() ?? default);
    }

    /// <summary>The frame shown, counted from the film's begin; on and on past the end of its first clip.</summary>
    public double Clock => player == null ? 0 : (double)player.GetShaderParameter(ClockName);

    /// <summary>Plays from <paramref name="frame"/> on.</summary>
    public void Play(double frame = 0)
    {
        Stand(frame);
        if (player == null) return;
        tween = CreateTween();
        tween.TweenProperty(player, ClockPath, frame + LongRun * Film.Fps, LongRun).From(frame);
        tween.TweenCallback(Callable.From(() => Play(Film.Frames)));     // hours later: a number that grows on loses its fractions
    }

    const double LongRun = 4 * 3600;

    /// <summary>Stands still at <paramref name="frame"/>.</summary>
    public void Stand(double frame)
    {
        tween?.Kill();
        tween = null;
        player?.SetShaderParameter(ClockName, (float)frame);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete) return;
        foreach (var (mesh, _) in parts) RenderingServer.FreeRid(mesh);
        parts.Clear();
    }

    /// <summary>Whether colours are added as the client adds them. The clips of <see cref="MovieClipNode"/> only multiply, so a check that
    /// compares with them leaves it out.</summary>
    internal bool Tints { set => player?.SetShaderParameter(TintsName, value ? 1f : 0f); }

    /// <summary>What it holds in the graphics card's memory besides its pages, for the checks.</summary>
    internal long Bytes => data == null ? 0 : (long)data.GetWidth() * data.GetHeight() * 16;
}

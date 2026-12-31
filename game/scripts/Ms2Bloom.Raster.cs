using System.Collections.Generic;
using System.Linq;
using Godot;
using Godot.Collections;

namespace Ms2Godot;

/// <summary>
/// The passes on the Mobile renderer, as draws. Its colour buffer is no storage image (10 bits a channel that hold half the
/// value, so 0 to 2), so what the compute passes write in place is blended over the picture here, with the client's numbers:
/// the bloom is added (s + g_fBloomScale b). Nothing is converted: the camera's environment does that after the
/// tonemapper's encode (<see cref="GammaGuard"/>), and there a value above 1 ends at 1, as in the client's 8-bit scene.
/// Draws and no compute, because this renderer is also the one for phones whose driver fails in the other's compute passes.
/// STILL-OPEN: the outline, the heat haze and the depth of field (advancedEffect, which no option dialog sets) have no draws here.
/// </summary>
public partial class Ms2Bloom
{
    /// <summary>The draws; the ones from <see cref="Add"/> on go to the scene.</summary>
    enum Draw { Bright, Blur, Add }
    static readonly Draw[] AllDraws = System.Enum.GetValues<Draw>();
    const int DrawKey = 1000;   // a draw's SetKey.Mode, past the compute modes

    readonly Rid[] drawShaders = new Rid[AllDraws.Length];
    readonly System.Collections.Generic.Dictionary<(Draw, long), Rid> drawPipes = new();

    /// <summary>A texture drawn to: its framebuffer and how much of a value it holds (2: half, <see cref="DrawPasses"/>).</summary>
    readonly record struct Drawn(Rid Buffer, long Format, float Holds);
    readonly System.Collections.Generic.Dictionary<Rid, Drawn> drawn = new();

    readonly float[] drawValues = new float[12];
    readonly byte[] drawBytes = new byte[48];

    const string DrawVertex = @"#version 450
void main() { gl_Position = vec4(vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2) * 2.0 - 1.0, 0.0, 1.0); }
";

    // holds: a scene texel times it is the value (the engine's luminance multiplier of this renderer)
    const string DrawCode = @"
layout(push_constant, std430) uniform Params { vec2 step_uv; vec2 px; float threshold; float offset; float scale; float glow_scale;
	float holds; float _pad0; float _pad1; float _pad2; } pc;
layout(location = 0) out vec4 color;
vec3 q8(vec3 x) { return floor(clamp(x, 0.0, 1.0) * 255.0 + 0.5) / 255.0; }
#if DRAW == BRIGHT
// as compute mode 0: the 4x4 block's mean of the 8-bit scene through the bright pass, plus the glow target's part
layout(set = 0, binding = 0) uniform sampler2D scene;
layout(set = 0, binding = 1) uniform sampler2D glow;
void main() {
	ivec2 q = ivec2(gl_FragCoord.xy);
	ivec2 last = textureSize(scene, 0) - 1;
	vec3 s = vec3(0.0);
	for (int y = 0; y < 4; y++)
		for (int x = 0; x < 4; x++)
			s += min(texelFetch(scene, min(q * 4 + ivec2(x, y), last), 0).rgb * pc.holds, vec3(1.0));
	s /= 16.0;
	vec3 b = max(s - pc.threshold, vec3(0.0));
	float g = textureLod(glow, gl_FragCoord.xy * pc.px, 0.0).r;
	color = vec4(min(b / (b + pc.offset) + g * s * pc.glow_scale, vec3(1.0)), 1.0);
}
#elif DRAW == BLUR
// as compute mode 1
layout(set = 0, binding = 0) uniform sampler2D src;
void main() {
	const float w[15] = BLOOM_W;
	vec2 uv = gl_FragCoord.xy * pc.px;
	vec3 s = vec3(0.0);
	for (int i = 0; i < 15; i++) s += w[i] * textureLod(src, uv + float(i - 7) * pc.step_uv, 0.0).rgb;
	color = vec4(s, 1.0);
}
#else
// the bloom of mode 2, added by the blend
layout(set = 0, binding = 0) uniform sampler2D bloom;
void main() { color = vec4(pc.scale * textureLod(bloom, gl_FragCoord.xy * pc.px, 0.0).rgb / pc.holds, 0.0); }
#endif
";

    /// <summary>The bloom blur's fifteen weights, as compute mode 1 works them out at each pixel.</summary>
    static string BloomWeights()
    {
        const double rho = 3.0;
        var w = Enumerable.Range(-7, 15).Select(i => 2.0 * System.Math.Exp(-i * i / (2.0 * rho * rho)) / System.Math.Sqrt(2.0 * System.Math.PI * rho * rho));
        return "float[15](" + string.Join(", ", w.Select(v => v.ToString("0.0########", System.Globalization.CultureInfo.InvariantCulture))) + ")";
    }

    static string DrawText(Draw draw) => "#version 450\n" + string.Concat(AllDraws.Select(d => $"#define {d.ToString().ToUpperInvariant()} {(int)d}\n")) +
        $"#define DRAW {(int)draw}\n#define BLOOM_W {BloomWeights()}\n" + DrawCode;

    static byte[] DrawVertexCode(RenderingDevice rd, Ms2.Formats.Cache.ShaderCodeCache codes) =>
        codes.Get("draw-vertex", DrawVertex, t => TranslateDraw(rd, t, true));

    static byte[] DrawFragmentCode(RenderingDevice rd, Ms2.Formats.Cache.ShaderCodeCache codes, Draw draw) =>
        codes.Get("draw-" + draw.ToString().ToLowerInvariant(), DrawText(draw), t => TranslateDraw(rd, t, false));

    static byte[] TranslateDraw(RenderingDevice rd, string text, bool vertex)
    {
        using var source = new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl };
        if (vertex) source.SourceVertex = text; else source.SourceFragment = text;
        using var made = rd.ShaderCompileSpirVFromSource(source);
        var error = vertex ? made.CompileErrorVertex : made.CompileErrorFragment;
        if (string.IsNullOrEmpty(error)) return vertex ? made.BytecodeVertex : made.BytecodeFragment;
        GD.PushError("bloom draw shader: " + error);
        return null;
    }

    /// <summary>Has a worker translate the draws' shaders into this install's files (<see cref="ReadyAhead"/>).</summary>
    static void TranslateDraws(RenderingDevice rd, Ms2.Formats.Cache.ShaderCodeCache codes)
    {
        if (!EngineCalls.Enter()) return;
        try
        {
            DrawVertexCode(rd, codes);
            foreach (var draw in AllDraws) DrawFragmentCode(rd, codes, draw);
        }
        finally { EngineCalls.Leave(); }
    }

    /// <summary>Render thread: the draws' shaders. They are small, so every effect with something to draw has all of them; the
    /// views' shared conversion (<see cref="GammaOut"/>) never gets here.</summary>
    bool HasDraws()
    {
        if (drawShaders[0].IsValid) return true;
        if (setup < 0) return false;
        codes ??= Codes(driver);
        var vertex = DrawVertexCode(rd, codes);
        foreach (var draw in AllDraws)
        {
            var fragment = vertex == null ? null : DrawFragmentCode(rd, codes, draw);
            if (fragment == null)
            {
                setup = -1;
                FreeDraws();
                return false;
            }
            using var spirv = new RDShaderSpirV { BytecodeVertex = vertex, BytecodeFragment = fragment };
            drawShaders[(int)draw] = rd.ShaderCreateFromSpirV(spirv);
        }
        return true;
    }

    void FreeDraws()
    {
        foreach (var d in drawn.Values)
            if (rd.FramebufferIsValid(d.Buffer)) rd.FreeRid(d.Buffer);
        drawn.Clear();
        for (int i = 0; i < drawShaders.Length; i++)
        {
            if (drawShaders[i].IsValid) rd.FreeRid(drawShaders[i]);   // frees its pipelines too
            drawShaders[i] = default;
        }
        drawPipes.Clear();
    }

    /// <summary>What a texture is drawn to with, asked of the device once a texture. A freed texture takes its framebuffer
    /// with it and its id is never handed out again.</summary>
    Drawn BufferOf(Rid texture)
    {
        if (drawn.TryGetValue(texture, out var known) && rd.FramebufferIsValid(known.Buffer)) return known;
        if (drawn.Count >= 32)
        {
            foreach (var d in drawn.Values)
                if (rd.FramebufferIsValid(d.Buffer)) rd.FreeRid(d.Buffer);
            drawn.Clear();
        }
        using var format = rd.TextureGetFormat(texture);
        using var one = new Godot.Collections.Array { texture };
        var buffer = rd.FramebufferCreate(new Array<Rid>(one));
        // the engine's rule (RenderSceneBuffersRD::get_luminance_multiplier): the 10-bit buffer holds half the value, a float one all of it
        return drawn[texture] = new(buffer, rd.FramebufferGetFormat(buffer), format.Format == RenderingDevice.DataFormat.A2B10G10R10UnormPack32 ? 2f : 1f);
    }

    Rid PipeOf(Draw draw, long format)
    {
        if (drawPipes.TryGetValue((draw, format), out var known)) return known;
        using var part = new RDPipelineColorBlendStateAttachment
        {
            EnableBlend = draw == Draw.Add,
            SrcColorBlendFactor = RenderingDevice.BlendFactor.One,
            DstColorBlendFactor = RenderingDevice.BlendFactor.One,
            ColorBlendOp = RenderingDevice.BlendOperation.Add,
            WriteA = draw < Draw.Add,
        };
        using var blend = new RDPipelineColorBlendState { Attachments = new Array<RDPipelineColorBlendStateAttachment> { part } };
        using var raster = new RDPipelineRasterizationState();
        using var samples = new RDPipelineMultisampleState();
        using var depth = new RDPipelineDepthStencilState();
        return drawPipes[(draw, format)] = rd.RenderPipelineCreate(drawShaders[(int)draw], format, RenderingDevice.InvalidFormatId,
            RenderingDevice.RenderPrimitive.Triangles, raster, samples, depth, blend);
    }

    void DrawOne(long list, Draw draw, long format, Vector2I size, Vector2 step, float holds, Uniform a = default, Uniform b = default)
    {
        var pc = drawValues;   // render thread only
        pc[0] = step.X; pc[1] = step.Y; pc[2] = 1f / size.X; pc[3] = 1f / size.Y; pc[4] = Threshold; pc[5] = Offset;
        pc[6] = BloomScale; pc[7] = GlowScale; pc[8] = holds;
        System.Buffer.BlockCopy(pc, 0, drawBytes, 0, drawBytes.Length);
        rd.DrawListBindRenderPipeline(list, PipeOf(draw, format));
        if (a.Tex.IsValid) rd.DrawListBindUniformSet(list, UniformSet(new SetKey(DrawKey + (int)draw, a, b, default, default, default, default, default)), 0);
        rd.DrawListSetPushConstant(list, drawBytes, (uint)drawBytes.Length);
        rd.DrawListDraw(list, false, 1, 3);
    }

    /// <summary>One draw that fills its own target.</summary>
    void Fill(Draw draw, Rid target, Vector2I size, Vector2 step, float holds, Uniform a, Uniform b = default)
    {
        var to = BufferOf(target);
        long list = rd.DrawListBegin(to.Buffer, RenderingDevice.DrawFlags.IgnoreColorAll);
        DrawOne(list, draw, to.Format, size, step, holds, a, b);
        rd.DrawListEnd();
    }

    /// <summary>The frame's draws (Mobile renderer): with the bloom on, its bright pass and blur at quarter size, then one list on the
    /// scene with the bloom. Nothing at all with HDR off.</summary>
    void DrawPasses(RenderSceneBuffersRD buffers, Vector2I size, Vector2I window)
    {
        bool bloom = !ConvertOnly && size.X >= 4 && size.Y >= 4;
        if (!bloom)
        {
            if (bright.IsValid) FreeTargets();
            return;
        }
        if (!HasDraws()) return;
        var color = buffers.GetColorLayer(0, false);
        var scene = BufferOf(color);
        if (bloom)
        {
            var q = size / 4;
            if (q != quarter || !bright.IsValid)
            {
                FreeTargets();
                quarter = q;
                bright = Target(q);
                blurH = Target(q);
                blurV = Target(q);
            }
            var texel = 1f / (window.X / 4);   // the client steps both blur passes by 1 / width
            var glowPass = Glow;
            var glowTex = glowPass != null && IsInstanceValid(glowPass) ? glowPass.Texture() : default;
            Fill(Draw.Bright, bright, q, default, scene.Holds, Sampled(0, color, true), Sampled(1, glowTex.IsValid ? glowTex : black));
            Fill(Draw.Blur, blurH, q, new Vector2(texel, 0), 1f, Sampled(0, bright, true));
            Fill(Draw.Blur, blurV, q, new Vector2(0, texel), 1f, Sampled(0, blurH, true));
        }
        long list = rd.DrawListBegin(scene.Buffer, RenderingDevice.DrawFlags.DefaultAll);
        if (bloom) DrawOne(list, Draw.Add, scene.Format, size, default, scene.Holds, Sampled(0, blurV));
        rd.DrawListEnd();
    }
}

using System.Collections.Generic;
using System.Linq;
using Godot;
using Godot.Collections;

namespace Ms2Godot;

/// <summary>
/// The passes on the Mobile renderer, as draws. Its colour buffer is no storage image (10 bits a channel that hold half the
/// value, so 0 to 2), so what the compute passes write in place is blended over the picture here, with the client's numbers:
/// the bloom is added (s + g_fBloomScale b), the outline is mixed in by its own alpha, and a heat haze replaces the pixels it
/// moves or brightens, read from a copy of the scene. Nothing is converted: the camera's environment does that after the
/// tonemapper's encode (<see cref="GammaGuard"/>), and there a value above 1 ends at 1, as in the client's 8-bit scene.
/// Draws and no compute, because this renderer is also the one for phones whose driver fails in the other's compute passes.
/// A draw the driver refuses takes only its own effect with it (<see cref="Can"/>).
/// STILL-OPEN: the depth of field (advancedEffect, which no option dialog sets) has no draws here.
/// </summary>
public partial class Ms2Bloom
{
    /// <summary>The draws; the ones from <see cref="Add"/> on go to the scene.</summary>
    internal enum Draw { Bright, Blur, Copy, Depth, DepthSamples, Add, Bend, Limit, Outline }
    static readonly Draw[] AllDraws = System.Enum.GetValues<Draw>();
    const int DrawKey = 1000;   // a draw's SetKey.Mode, past the compute modes

    readonly Rid[] drawShaders = new Rid[AllDraws.Length];
    readonly bool[] drawTried = new bool[AllDraws.Length];
    readonly System.Collections.Generic.Dictionary<(Draw, long), Rid> drawPipes = new();   // an invalid id: refused

    /// <summary>A texture drawn to: its framebuffer and how much of a value it holds (2: half, <see cref="DrawPasses"/>).</summary>
    readonly record struct Drawn(Rid Buffer, long Format, float Holds);
    readonly System.Collections.Generic.Dictionary<Rid, Drawn> drawn = new();

    /// <summary>The draws taken as refused by the driver, a bit each (a check sets it before the first frame).</summary>
    internal int RefusedDraws;
    /// <summary>The pipelines made so far (a check reads it: nothing is to be made in play).</summary>
    internal int DrawPipelines => drawPipes.Count;

    readonly float[] drawValues = new float[12];
    readonly byte[] drawBytes = new byte[48];

    const string DrawVertex = @"#version 450
void main() { gl_Position = vec4(vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2) * 2.0 - 1.0, 0.0, 1.0); }
";

    // holds: a scene texel times it is the value (the engine's luminance multiplier of this renderer)
    const string DrawCode = @"
layout(push_constant, std430) uniform Params { vec2 step_uv; vec2 px; float threshold; float offset; float scale; float glow_scale;
	float holds; float z_near; float z_far; float _pad; } pc;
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
#elif DRAW == COPY
layout(set = 0, binding = 0) uniform sampler2D scene;
void main() { color = textureLod(scene, gl_FragCoord.xy * pc.px, 0.0); }
#elif DRAW == DEPTH
// as compute mode 18
layout(set = 0, binding = 0) uniform sampler2D depth;
void main() {
	float raw = textureLod(depth, gl_FragCoord.xy * pc.px, 0.0).r;
	color = vec4(raw > 0.0 ? pc.z_near * pc.z_far / (raw * (pc.z_far - pc.z_near) + pc.z_near) : 1e30, 0.0, 0.0, 1.0);
}
#elif DRAW == DEPTHSAMPLES
// the same with multisampling: this renderer resolves no depth for a compositor effect, so the samples are averaged here,
// as the other renderer's resolve does
layout(set = 0, binding = 0) uniform sampler2DMS depth;
void main() {
	ivec2 p = ivec2(gl_FragCoord.xy * pc.px * vec2(textureSize(depth)));
	float raw = 0.0;
	int n = textureSamples(depth);
	for (int i = 0; i < n; i++) raw += texelFetch(depth, p, i).r;
	raw /= float(n);
	color = vec4(raw > 0.0 ? pc.z_near * pc.z_far / (raw * (pc.z_far - pc.z_near) + pc.z_near) : 1e30, 0.0, 0.0, 1.0);
}
#elif DRAW == ADD
// the bloom of mode 2, added by the blend
layout(set = 0, binding = 0) uniform sampler2D bloom;
void main() { color = vec4(pc.scale * textureLod(bloom, gl_FragCoord.xy * pc.px, 0.0).rgb / pc.holds, 0.0); }
#elif DRAW == BEND
// mode 2's shimmer: only the pixels the haze moves or brightens, the others keep the scene and the bloom added to it
layout(set = 0, binding = 0) uniform sampler2D bloom;
layout(set = 0, binding = 1) uniform sampler2D scopy;
layout(set = 0, binding = 2) uniform sampler2D shimmer;
bool moved(vec3 s) { return abs(s.r - 0.5) > 0.03 || abs(s.g - 0.5) > 0.03; }
void main() {
	vec2 uv = gl_FragCoord.xy * pc.px;
	vec3 s = q8(textureLod(shimmer, uv, 0.0).rgb);
	vec2 uv2 = uv + (2.0 * s.rg - 1.0) * 0.01;
	bool bent = moved(s) && moved(q8(textureLod(shimmer, uv2, 0.0).rgb));
	if (!bent && s.b == 0.0) discard;
	vec2 bu = bent ? uv2 : uv;
	ivec2 size = textureSize(scopy, 0);
	vec3 base = min(texelFetch(scopy, clamp(ivec2(floor(bu * vec2(size))), ivec2(0), size - 1), 0).rgb * pc.holds, vec3(1.0));
	color = vec4(min((base + pc.scale * textureLod(bloom, bu, 0.0).rgb) * (1.0 + s.b), vec3(1.0)) / pc.holds, 1.0);
}
#elif DRAW == LIMIT
// the 8-bit scene the outline is mixed into: at most 1 (the blend keeps the smaller)
void main() { color = vec4(vec3(1.0 / pc.holds), 1.0); }
#else
// as compute mode 4 and outline(): the mask's nine taps, 8-bit, and the mix by the blend (colour a + scene (1 - a))
layout(set = 0, binding = 0) uniform sampler2D omask;
void main() {
	const vec3 c0 = vec3(240.0, 178.0, 102.0) / 255.0 * 3.0;
	const vec3 c1 = vec3(178.0, 240.0, 102.0) / 255.0 * 3.0;
	const float w[9] = float[](0.05, 0.09, 0.13, 0.15, 0.16, 0.15, 0.13, 0.09, 0.05);
	vec2 uv = gl_FragCoord.xy * pc.px;
	vec3 t = vec3(0.0);
	for (int i = 0; i < 9; i++) t += w[i] * textureLod(omask, uv + float(i - 4) * pc.step_uv, 0.0).rgb;
	vec2 b = q8(t).xy;
	vec2 m = textureLod(omask, uv, 0.0).xy;
	bool first = b.x - b.y >= 0.0;
	float a = clamp((first ? m.x : m.y) >= 1.0 ? 0.0 : max(b.x, b.y), 0.0, 1.0);
	if (a == 0.0) discard;
	color = vec4((first ? c0 : c1) * a / pc.holds, a);
}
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

    /// <summary>Has a worker translate the draws' shaders into this install's files (<see cref="ReadyAhead"/>); a game that ends
    /// waits for one of them at most.</summary>
    static void TranslateDraws(RenderingDevice rd, Ms2.Formats.Cache.ShaderCodeCache codes)
    {
        for (int i = -1; i < AllDraws.Length; i++)
        {
            if (!EngineCalls.Enter()) return;
            try { _ = i < 0 ? DrawVertexCode(rd, codes) : DrawFragmentCode(rd, codes, AllDraws[i]); }
            finally { EngineCalls.Leave(); }
        }
    }

    /// <summary>Render thread: a draw's shader; an invalid id when it does not translate or the driver refuses it, which is asked once.</summary>
    Rid ShaderOf(Draw draw)
    {
        int i = (int)draw;
        if (drawTried[i]) return drawShaders[i];
        drawTried[i] = true;
        if ((RefusedDraws >> i & 1) != 0) return default;
        codes ??= Codes(driver);
        if (DrawVertexCode(rd, codes) is not { } vertex || DrawFragmentCode(rd, codes, draw) is not { } fragment) return default;
        using var spirv = new RDShaderSpirV { BytecodeVertex = vertex, BytecodeFragment = fragment };
        return drawShaders[i] = rd.ShaderCreateFromSpirV(spirv);
    }

    static readonly bool[] refusedLogged = new bool[AllDraws.Length];

    /// <summary>The draw can be made for that target. A refused one is not asked for again: what needs it is left out, the rest
    /// of the picture stays, and the log says so once.</summary>
    bool Can(Draw draw, long format)
    {
        if (PipeOf(draw, format).IsValid) return true;
        if (!refusedLogged[(int)draw]) GD.Print($"renderer: Mobile, the driver refuses the draw {draw}: {Without(draw)}");
        refusedLogged[(int)draw] = true;
        return false;
    }

    static string Without(Draw draw) => draw switch
    {
        Draw.Bright or Draw.Blur or Draw.Add => "no bloom and no glow",
        Draw.Copy or Draw.Bend => "no heat haze",
        Draw.Depth or Draw.DepthSamples => "no heat haze while walls hide it (the first haze option)",
        Draw.Limit => "outlines over very bright places are brighter",
        _ => "no outline",
    };

    void FreeDraws()
    {
        foreach (var d in drawn.Values)
            if (rd.FramebufferIsValid(d.Buffer)) rd.FreeRid(d.Buffer);
        drawn.Clear();
        for (int i = 0; i < drawShaders.Length; i++)
        {
            if (drawShaders[i].IsValid) rd.FreeRid(drawShaders[i]);   // frees its pipelines too
            drawShaders[i] = default;
            drawTried[i] = false;
        }
        drawPipes.Clear();
        made = default;
    }

    /// <summary>What a texture is drawn to with, asked of the device once a texture. A freed texture takes its framebuffer
    /// with it and its id is never handed out again.</summary>
    Drawn BufferOf(Rid texture)
    {
        if (!texture.IsValid) return default;   // the device had no room for it
        if (drawn.TryGetValue(texture, out var known) && rd.FramebufferIsValid(known.Buffer)) return known;
        // only the entries of freed textures go: this frame still draws to the scene's, asked for before its smaller targets'
        if (drawn.Count >= 32)
            foreach (var (old, d) in drawn)
                if (!rd.FramebufferIsValid(d.Buffer)) drawn.Remove(old);
        using var format = rd.TextureGetFormat(texture);
        using var one = new Godot.Collections.Array { texture };
        var buffer = rd.FramebufferCreate(new Array<Rid>(one));
        // the engine's rule (RenderSceneBuffersRD::get_luminance_multiplier): the 10-bit buffer holds half the value, a float one all of it
        if (!buffer.IsValid) return default;
        return drawn[texture] = new(buffer, rd.FramebufferGetFormat(buffer), format.Format == RenderingDevice.DataFormat.A2B10G10R10UnormPack32 ? 2f : 1f);
    }

    Rid PipeOf(Draw draw, long format)
    {
        if (drawPipes.TryGetValue((draw, format), out var known)) return known;
        var shader = ShaderOf(draw);
        if (!shader.IsValid) return drawPipes[(draw, format)] = default;
        using var part = new RDPipelineColorBlendStateAttachment
        {
            EnableBlend = draw is Draw.Add or Draw.Limit or Draw.Outline,
            SrcColorBlendFactor = RenderingDevice.BlendFactor.One,
            DstColorBlendFactor = draw == Draw.Outline ? RenderingDevice.BlendFactor.OneMinusSrcAlpha : RenderingDevice.BlendFactor.One,
            ColorBlendOp = draw == Draw.Limit ? RenderingDevice.BlendOperation.Minimum : RenderingDevice.BlendOperation.Add,
            WriteA = draw < Draw.Add,
        };
        using var blend = new RDPipelineColorBlendState { Attachments = new Array<RDPipelineColorBlendStateAttachment> { part } };
        using var raster = new RDPipelineRasterizationState();
        using var samples = new RDPipelineMultisampleState();
        using var depth = new RDPipelineDepthStencilState();
        return drawPipes[(draw, format)] = rd.RenderPipelineCreate(shader, format, RenderingDevice.InvalidFormatId,
            RenderingDevice.RenderPrimitive.Triangles, raster, samples, depth, blend);
    }

    void DrawOne(long list, Draw draw, long format, Vector2I size, Vector2 step, float holds, Uniform a = default, Uniform b = default, Uniform c = default)
    {
        var pc = drawValues;   // render thread only
        pc[0] = step.X; pc[1] = step.Y; pc[2] = 1f / size.X; pc[3] = 1f / size.Y; pc[4] = Threshold; pc[5] = Offset;
        pc[6] = BloomScale; pc[7] = GlowScale; pc[8] = holds; pc[9] = zNear; pc[10] = zFar; pc[11] = 0f;
        System.Buffer.BlockCopy(pc, 0, drawBytes, 0, drawBytes.Length);
        rd.DrawListBindRenderPipeline(list, PipeOf(draw, format));
        if (a.Tex.IsValid) rd.DrawListBindUniformSet(list, UniformSet(new SetKey(DrawKey + (int)draw, a, b, c, default, default, default, default)), 0);
        rd.DrawListSetPushConstant(list, drawBytes, (uint)drawBytes.Length);
        rd.DrawListDraw(list, false, 1, 3);
    }

    /// <summary>One draw that fills its own target; false when it cannot be made.</summary>
    bool Fill(Draw draw, Rid target, Vector2I size, Vector2 step, float holds, Uniform a, Uniform b = default)
    {
        var to = BufferOf(target);
        if (!to.Buffer.IsValid || !Can(draw, to.Format)) return false;
        long list = rd.DrawListBegin(to.Buffer, RenderingDevice.DrawFlags.IgnoreColorAll);
        DrawOne(list, draw, to.Format, size, step, holds, a, b);
        rd.DrawListEnd();
        return true;
    }

    /// <summary>The shimmer target when a haze is drawn this frame, else an invalid id, as <see cref="ShimmerTarget"/>; the scene
    /// copy has the scene's own format.</summary>
    Rid HazeTarget(Vector2I size, RenderData renderData, Rid color)
    {
        var pass = Shimmer;   // read once: the main thread owns the field
        var tex = pass != null && pass.Drawn && IsInstanceValid(pass) ? pass.Texture() : default;
        if (!tex.IsValid)
        {
            if (sceneCopy.IsValid && !(pass != null && pass.Kept && IsInstanceValid(pass))) FreeShimmerTargets();
            return default;
        }
        if (size != copySize)
        {
            FreeShimmerTargets();
            copySize = size;
            using var format = rd.TextureGetFormat(color);
            sceneCopy = Target(size, format.Format);
        }
        occludeDepth = pass.Occlude ? ShimmerPass.DepthTarget(out occludeSize) : default;
        if (occludeDepth.IsValid && (occludeSize.X < 2 || !Planes(renderData) || ortho > 0.5f)) occludeDepth = default;
        return tex;
    }

    readonly record struct Shown(long Format, bool Bloom, bool Outline, bool Haze, bool Hidden, bool Samples);
    Shown made;

    /// <summary>The pipelines of every effect these options can show, made in the first frame with them, behind the loading cover:
    /// left to the first outlined target or the first haze, that frame waited for the driver.</summary>
    void MakeAhead(Shown now, Rid color)
    {
        if (now == made) return;
        made = now;
        if (now.Outline) { PipeOf(Draw.Limit, now.Format); PipeOf(Draw.Outline, now.Format); }
        if (now.Bloom) PipeOf(Draw.Add, now.Format);
        if (!now.Haze) return;
        PipeOf(Draw.Bend, now.Format);
        using var format = rd.TextureGetFormat(color);
        PipeInto(Draw.Copy, format.Format);
        // only the one in use: a driver is not asked for a multisampled depth it may not read
        if (now.Hidden) PipeInto(now.Samples ? Draw.DepthSamples : Draw.Depth, RenderingDevice.DataFormat.R32Sfloat);
    }

    /// <summary>The pipeline of a draw into a target of our own that is not there yet; a small one stands in for it.</summary>
    void PipeInto(Draw draw, RenderingDevice.DataFormat format)
    {
        var small = Target(new Vector2I(4, 4), format);
        var to = BufferOf(small);
        if (to.Buffer.IsValid) PipeOf(draw, to.Format);
        drawn.Remove(small);
        if (small.IsValid) rd.FreeRid(small);   // its framebuffer goes with it
    }

    /// <summary>The frame's draws (Mobile renderer): with the bloom on, its bright pass and blur at quarter size, then one list on the
    /// scene with the bloom, the haze and the outline. Nothing at all with HDR off and nothing outlined.</summary>
    void DrawPasses(RenderSceneBuffersRD buffers, RenderData renderData, Vector2I size, Vector2I window)
    {
        var outline = Outline;   // read once: the main thread owns the field
        var mask = outline != null && outline.Drawn && IsInstanceValid(outline) ? outline.Texture() : default;
        bool bloom = !ConvertOnly && size.X >= 4 && size.Y >= 4;
        if (!bloom)
        {
            if (bright.IsValid) FreeTargets();
            if (sceneCopy.IsValid) FreeShimmerTargets();
            if (outline == null || size.X < 1 || size.Y < 1) return;   // the character views end here
        }
        var color = buffers.GetColorLayer(0, false);
        var scene = BufferOf(color);
        if (!scene.Buffer.IsValid) return;
        MakeAhead(new(scene.Format, bloom, outline != null, bloom && Shimmer != null, Shimmer is { Occlude: true }, buffers.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled), color);
        if (!bloom && !mask.IsValid) return;
        var shimmer = bloom ? HazeTarget(size, renderData, color) : default;
        if (bloom)
        {
            var q = size / 4;
            if (q != quarter)
            {
                FreeTargets();
                quarter = q;
                bright = Target(q);
                blurH = Target(q);
                blurV = Target(q);
            }
            var texel = 1f / (window.X / 4);   // the client steps both blur passes by 1 / width
            var glowPass = Glow;
            var glowTex = glowPass != null && IsInstanceValid(glowPass) && glowPass.Drawn ? glowPass.Texture() : default;   // not drawn: nothing glows
            bloom = Can(Draw.Add, scene.Format)
                && Fill(Draw.Bright, bright, q, default, scene.Holds, Sampled(0, color, true), Sampled(1, glowTex.IsValid ? glowTex : black))
                && Fill(Draw.Blur, blurH, q, new Vector2(texel, 0), 1f, Sampled(0, bright, true))
                && Fill(Draw.Blur, blurV, q, new Vector2(0, texel), 1f, Sampled(0, blurH, true));
        }
        bool haze = shimmer.IsValid && Can(Draw.Bend, scene.Format);
        if (haze && occludeDepth.IsValid)
        {
            bool samples = buffers.GetMsaa3D() != RenderingServer.ViewportMsaa.Disabled;
            haze = Fill(samples ? Draw.DepthSamples : Draw.Depth, occludeDepth, occludeSize, default, 1f, Sampled(0, buffers.GetDepthLayer(0, samples), true));
        }
        haze = haze && Fill(Draw.Copy, sceneCopy, size, default, 1f, Sampled(0, color, true));
        bool outlined = mask.IsValid && Can(Draw.Outline, scene.Format), limited = outlined && Can(Draw.Limit, scene.Format);
        if (!bloom && !haze && !outlined) return;
        long list = rd.DrawListBegin(scene.Buffer, RenderingDevice.DrawFlags.DefaultAll);
        if (bloom) DrawOne(list, Draw.Add, scene.Format, size, default, scene.Holds, Sampled(0, blurV));
        if (haze) DrawOne(list, Draw.Bend, scene.Format, size, default, scene.Holds, Sampled(0, bloom ? blurV : black), Sampled(1, sceneCopy, true), Sampled(2, shimmer, true));
        if (outlined)
        {
            if (limited) DrawOne(list, Draw.Limit, scene.Format, size, default, scene.Holds);
            DrawOne(list, Draw.Outline, scene.Format, size, OutlineStep(window), scene.Holds, Sampled(0, mask, true));
        }
        rd.DrawListEnd();
    }
}

using System.Numerics;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every camera nif of Resource/Model/Camera against the angles the client takes from it: the NiCamera's world
/// rotation, ToEulerAnglesXYZ negated (camera.cpp:2335-2350, actioncameramode.cpp:65-68, triggeractioncli.cpp:923-934),
/// with the chain built here from the file's matrices in stream order (NiMatrix3.cpp:23-30) and the keyed rotations.
/// </summary>
[DataFixture]
public class ActionCameraPathDataTests
{
    static double[] Mul(double[] a, double[] b)
    {
        var o = new double[9];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
                o[r * 3 + c] = a[r * 3] * b[c] + a[r * 3 + 1] * b[3 + c] + a[r * 3 + 2] * b[6 + c];
        return o;
    }

    [Test]
    [GameData]
    public void EveryCameraNifSamplesTheClientsNiCameraRotationAndCamera01Position()
    {
        var nx = CoupleEmotionTableTests.NifXmlPath();
        if (nx == null) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        var spec = new NifSpec(nx);
        var packs = TestData.Packs(DataSets.Dir());
        var names = packs.List("Resource/Model/Camera").Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e).ToList();
        Assert.That(names, Does.Contain("eff_beginner_camera_cast_left.nif"), "the static camera nifs are in the archive");
        var bad = new List<string>();
        foreach (var e in names)
        {
            var nif = NifFile.Load(spec, packs.Read("Resource/Model/Camera", e));
            var b = nif.Blocks;
            var parent = new int[b.Count];
            Array.Fill(parent, -1);
            for (int i = 0; i < b.Count; i++)
                if (b[i].Has("Children"))
                    foreach (long c in b[i].Ints("Children"))
                        if (c >= 0 && c < b.Count && parent[c] < 0) parent[c] = i;
            int cam = b.FindIndex(x => x.Type == "NiCamera");
            Assert.That(cam, Is.GreaterThanOrEqualTo(0), $"{e} has a NiCamera");
            var chain = new List<int>();
            for (int c = cam; c >= 0; c = parent[c]) chain.Insert(0, c);
            var anim = KfAnimation.FromControllers(nif);
            var path = ActionCameraPath.FromNif(nif, new ActionCameraData(e, e, false, -1f));
            foreach (double frac in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
            {
                double t = path.MaxTime * frac;
                double[] w = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                double[] wt = { 0, 0, 0 };
                Vector3 cam01 = default;
                foreach (int i in chain)
                {
                    var n = b[i];
                    string name = nif.NodeName(i);
                    double[] l = n.Struct("Rotation").Values.Select(v => (double)(float)v).ToArray();
                    var lt = n.Struct("Translation");
                    double[] tl = { lt.Float("x"), lt.Float("y"), lt.Float("z") };
                    if (name != null && anim.Channels.TryGetValue(name, out var ch))
                    {
                        if (ch.R != null) l = ch.R(t).ToMatrix();
                        if (ch.T != null) { var v = ch.T(t); tl = new[] { v.X, v.Y, v.Z }; }
                    }
                    wt = new[]
                    {
                        wt[0] + w[0] * tl[0] + w[1] * tl[1] + w[2] * tl[2],
                        wt[1] + w[3] * tl[0] + w[4] * tl[1] + w[5] * tl[2],
                        wt[2] + w[6] * tl[0] + w[7] * tl[1] + w[8] * tl[2],
                    };
                    if (name == "Camera01") cam01 = new Vector3((float)wt[0], (float)wt[1], (float)wt[2]);
                    w = Mul(w, l);
                }
                var (pos, rot, _) = path.Sample((float)t);
                // compare the bases, not the triples: at the +-90 degree pole x and z trade places
                var got = new double[9];
                CameraMath.FromEuler(rot.X, rot.Y, rot.Z, got);
                var want = CameraMath.ToEuler(w);
                double err = 0;
                for (int k = 0; k < 9; k++) err = Math.Max(err, Math.Abs(got[k] - w[k]));
                if (err > 2e-3 || Vector3.Distance(pos, cam01) > 0.05f)
                    bad.Add($"{e} t={t:0.##}: ours rot {rot} pos {pos}, client rot ({want.X:0.##}, {want.Y:0.##}, {want.Z:0.##}) pos {cam01}");
            }
        }
        Assert.That(bad, Is.Empty, string.Join("\n", bad));
    }
}

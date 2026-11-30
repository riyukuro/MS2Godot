using System.Numerics;

namespace Ms2.Ui;

/// <summary>The cell box of a house's area (CubeMapInformationService p300 / p30c, cubemapinformationservice_3.cpp), in
/// unpacked cell keys. The z range is kept for the walls only; the in-bounds test reads x and y.</summary>
public readonly record struct HomeAreaBounds(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)
{
    /// <summary>IsCellInBounds (@0x1410d2730, :1251-1259) with an owner set (f1c0): x and y inside the box, ends included;
    /// z is not tested.</summary>
    public bool Holds(int x, int y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
}

/// <summary>One of the area's walls (GenerateAreaPhysX): an unrotated box, its centre and full size in MS2 axes (the
/// actor's pose is the given point with z raised by half the size's z), PhysX group 7.</summary>
public readonly record struct HomeAreaWall(Vector3 Centre, Vector3 Size);

/// <summary>
/// The house area rule, FUN_1410c3670 (@0x1410c3670, cubemapinformationservice_3.cpp:4733-4796): the box is
/// ComputeCellBounds (@0x1410b85f0, :543-561, the min and max over the map cube cells f2b8, keys unpacked by FUN_1408a0400),
/// then its low x and y are moved to <c>max - area + 1</c> (f2f8), so an area x area square stays at the high corner and the
/// cells below it leave. Each f2b8 cell's cube (GetCubeByKey, a placed cube when one replaced the map cube) is then shown
/// with its collision (in the box) or hidden with collision group 5 (out of it), and the three walls are rebuilt
/// (GenerateAreaPhysX 1, 0, 2, @0x1410c6100, :4403-4463).
/// </summary>
public static class HomeArea
{
    public const float CellSize = CubeCell.Size;
    /// <summary>The walls' PhysX group (GenerateAreaPhysX, setGroup(7)).</summary>
    public const int WallGroup = 7;

    /// <summary>FUN_1410c3670's box over <paramref name="keys"/> (the f2b8 keys) with <paramref name="area"/> (f2f8).
    /// Null without a key: the client's ComputeCellBounds then keeps its 0x7fffffff / 0x80000000 starts and nothing is in
    /// the box (STILL-OPEN: its walls from those starts are not built here).</summary>
    public static HomeAreaBounds? Bounds(IEnumerable<int> keys, int area)
    {
        int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue;
        int maxX = int.MinValue, maxY = int.MinValue, maxZ = int.MinValue;
        bool any = false;
        foreach (int key in keys)
        {
            var (x, y, z) = CubeCell.Unpack(key);
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (z < minZ) minZ = z;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
            any = true;
        }
        if (!any) return null;
        return new HomeAreaBounds(maxX - area + 1, maxY - area + 1, minZ, maxX, maxY, maxZ);
    }

    /// <summary>GenerateAreaPhysX(1), (0) and (2) in that order, for the box and the height (f2fc): a wall on the low y side,
    /// one on the low x side, and a ceiling. ptLo / ptHi are the box's ends times 150 (FUN_1408a15b0).</summary>
    public static HomeAreaWall[] Walls(HomeAreaBounds b, int height)
    {
        var lo = new Vector3(b.MinX * CellSize, b.MinY * CellSize, b.MinZ * CellSize);
        var hi = new Vector3(b.MaxX * CellSize, b.MaxY * CellSize, b.MaxZ * CellSize);
        return [Wall(1, lo, hi, height), Wall(0, lo, hi, height), Wall(2, lo, hi, height)];
    }

    static HomeAreaWall Wall(int n, Vector3 lo, Vector3 hi, int height)
    {
        Vector3 size, pos = lo;
        switch (n)
        {
            case 0:
                size = new Vector3(150f, hi.Y - lo.Y + 300f, 150f * (height + 3));
                pos.X -= 150f;
                pos.Y = pos.Y + size.Y * 0.5f - 225f;
                pos.Z += 150f;
                break;
            case 1:
                size = new Vector3(hi.X - lo.X + 150f, 150f, 150f * (height + 3));
                pos.X = pos.X + size.X * 0.5f - 75f;
                pos.Y -= 150f;
                pos.Z += 150f;
                break;
            default:
                size = new Vector3(hi.X - lo.X + 150f, hi.Y - lo.Y + 150f, 300f);
                pos.X = pos.X + size.X * 0.5f - 75f;
                pos.Y = pos.Y + size.Y * 0.5f - 75f;
                pos.Z += 150f + 150f * (height + 1);
                break;
        }
        // the actor's pose: globalPose.t.z += dimensions.z (half the size)
        pos.Z += size.Z * 0.5f;
        return new HomeAreaWall(pos, size);
    }
}

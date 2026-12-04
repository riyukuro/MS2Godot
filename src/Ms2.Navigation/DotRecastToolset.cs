/*
Copyright (c) 2009-2010 Mikko Mononen memon@inside.org
recast4j copyright (c) 2015-2019 Piotr Piastucki piotr@jtilia.org
DotRecast Copyright (c) 2023-2024 Choi Ikpil ikpil@naver.com

This software is provided 'as-is', without any express or implied
warranty.  In no event will the authors be held liable for any damages
arising from the use of this software.
Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it
freely, subject to the following restrictions:
1. The origin of this software must not be misrepresented; you must not
 claim that you wrote the original software. If you use this software
 in a product, an acknowledgment in the product documentation would be
 appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be
 misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.
*/

// The three types the navmesh build uses from DotRecast.Recast.Toolset 2024.2.3, copied so the game no longer needs that
// package (and the Crowd, Dynamic, TileCache and Extras libraries it brings): the same names, fields and values (the
// cache key hashes RcNavMeshBuildSettings' field names and values). Altered: only the other DemoNavMeshBuilder method
// is left out.

using DotRecast.Core.Collections;
using DotRecast.Detour;

namespace DotRecast.Recast.Toolset.Builder
{
    public class SampleAreaModifications
    {
        public const int SAMPLE_POLYAREA_TYPE_GROUND = 0x0;
        public const int SAMPLE_POLYAREA_TYPE_WATER = 0x1;
        public const int SAMPLE_POLYAREA_TYPE_ROAD = 0x2;
        public const int SAMPLE_POLYAREA_TYPE_DOOR = 0x3;
        public const int SAMPLE_POLYAREA_TYPE_GRASS = 0x4;
        public const int SAMPLE_POLYAREA_TYPE_JUMP = 0x5;
        public const int SAMPLE_POLYAREA_TYPE_JUMP_AUTO = 0x6;
        public const int SAMPLE_POLYAREA_TYPE_WALKABLE = 0x3f;

        public static readonly int SAMPLE_POLYFLAGS_WALK = 0x01; // Ability to walk (ground, grass, road)
        public static readonly int SAMPLE_POLYFLAGS_SWIM = 0x02; // Ability to swim (water).
        public static readonly int SAMPLE_POLYFLAGS_DOOR = 0x04; // Ability to move through doors.
        public static readonly int SAMPLE_POLYFLAGS_JUMP = 0x08; // Ability to jump.
        public static readonly int SAMPLE_POLYFLAGS_DISABLED = 0x10; // Disabled polygon
        public static readonly int SAMPLE_POLYFLAGS_ALL = 0xffff; // All abilities.

        public static readonly RcAreaModification SAMPLE_AREAMOD_WALKABLE = new RcAreaModification(SAMPLE_POLYAREA_TYPE_WALKABLE);
        public static readonly RcAreaModification SAMPLE_AREAMOD_GROUND = new RcAreaModification(SAMPLE_POLYAREA_TYPE_GROUND);
        public static readonly RcAreaModification SAMPLE_AREAMOD_WATER = new RcAreaModification(SAMPLE_POLYAREA_TYPE_WATER);
        public static readonly RcAreaModification SAMPLE_AREAMOD_ROAD = new RcAreaModification(SAMPLE_POLYAREA_TYPE_ROAD);
        public static readonly RcAreaModification SAMPLE_AREAMOD_GRASS = new RcAreaModification(SAMPLE_POLYAREA_TYPE_GRASS);
        public static readonly RcAreaModification SAMPLE_AREAMOD_DOOR = new RcAreaModification(SAMPLE_POLYAREA_TYPE_DOOR);
        public static readonly RcAreaModification SAMPLE_AREAMOD_JUMP = new RcAreaModification(SAMPLE_POLYAREA_TYPE_JUMP);

        public static readonly RcImmutableArray<RcAreaModification> Values = RcImmutableArray.Create(
            SAMPLE_AREAMOD_WALKABLE,
            SAMPLE_AREAMOD_GROUND,
            SAMPLE_AREAMOD_WATER,
            SAMPLE_AREAMOD_ROAD,
            SAMPLE_AREAMOD_GRASS,
            SAMPLE_AREAMOD_DOOR,
            SAMPLE_AREAMOD_JUMP
        );

        public static RcAreaModification OfValue(int value)
        {
            foreach (var v in Values)
            {
                if (v.Value == value)
                {
                    return v;
                }
            }

            return SAMPLE_AREAMOD_GRASS;
        }
    }
}

namespace DotRecast.Recast.Toolset
{
    public class RcNavMeshBuildSettings
    {
        public float cellSize = 0.3f;
        public float cellHeight = 0.2f;

        public float agentHeight = 2.0f;
        public float agentRadius = 0.6f;
        public float agentMaxClimb = 0.9f;
        public float agentMaxSlope = 45f;

        public float agentMaxAcceleration = 8.0f;
        public float agentMaxSpeed = 3.5f;

        public int minRegionSize = 8;
        public int mergedRegionSize = 20;

        public int partitioning = RcPartitionType.WATERSHED.Value;

        public bool filterLowHangingObstacles = true;
        public bool filterLedgeSpans = true;
        public bool filterWalkableLowHeightSpans = true;

        public float edgeMaxLen = 12f;
        public float edgeMaxError = 1.3f;
        public int vertsPerPoly = 6;

        public float detailSampleDist = 6f;
        public float detailSampleMaxError = 1f;

        public bool tiled = false;
        public int tileSize = 32;
        
        public bool keepInterResults = false;
        public bool buildAll = true;
    }
}

namespace DotRecast.Recast.Toolset.Builder
{
    public static class DemoNavMeshBuilder
    {
        public static DtMeshData UpdateAreaAndFlags(DtMeshData meshData)
        {
            // Update poly flags from areas.
            for (int i = 0; i < meshData.polys.Length; ++i)
            {
                if (meshData.polys[i].GetArea() == SampleAreaModifications.SAMPLE_POLYAREA_TYPE_WALKABLE)
                {
                    meshData.polys[i].SetArea(SampleAreaModifications.SAMPLE_POLYAREA_TYPE_GROUND);
                }

                if (meshData.polys[i].GetArea() == SampleAreaModifications.SAMPLE_POLYAREA_TYPE_GROUND
                    || meshData.polys[i].GetArea() == SampleAreaModifications.SAMPLE_POLYAREA_TYPE_GRASS
                    || meshData.polys[i].GetArea() == SampleAreaModifications.SAMPLE_POLYAREA_TYPE_ROAD)
                {
                    meshData.polys[i].flags = SampleAreaModifications.SAMPLE_POLYFLAGS_WALK;
                }
                else if (meshData.polys[i].GetArea() == SampleAreaModifications.SAMPLE_POLYAREA_TYPE_WATER)
                {
                    meshData.polys[i].flags = SampleAreaModifications.SAMPLE_POLYFLAGS_SWIM;
                }
                else if (meshData.polys[i].GetArea() == SampleAreaModifications.SAMPLE_POLYAREA_TYPE_DOOR)
                {
                    meshData.polys[i].flags = SampleAreaModifications.SAMPLE_POLYFLAGS_DOOR;
                }
            }

            return meshData;
        }
    }
}

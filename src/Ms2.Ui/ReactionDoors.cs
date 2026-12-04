using System;
using System.Collections.Generic;
using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The enter pass of the field's reaction props (the doors and curtains with <c>reactionEnter</c> set; WorldService update
/// FUN_141bd56b0 @0x141bd56b0, worldservice_1.cpp:10684-10776, called every frame from the sub-system updates at :9822). It
/// runs over the entities of the world's MS2Reaction list (model tag 0x2f96eeb2) and, for each one that is due, opens it
/// while a player stands in its box and closes it when none does:
/// <list type="bullet">
/// <item>due: <c>now - lastUpdatedTime >= updateInterval</c> (the stamp is set only on an opening, so the prop is left alone
/// for one interval after it opened);</item>
/// <item>skipped (the client's <c>continue</c>) when one of lastUpdatedTime, updateInterval, ShapeDimensions, reactionEnter,
/// reactionArrow, reactionSequenceName or Enabled is missing, when ShapeDimensions is all zero, when neither reactionEnter
/// nor reactionArrow is set, or when reactionSequenceName is empty;</item>
/// <item>the box: ShapeDimensions about the entity's Position (the centre, not lifted), turned by the Rotation z (NxBox from
/// NxCreateBox with rotZ), tested with NxBoxContainsPoint against the position of every object of the world's player map
/// (m_118, the PCs including the local one; npcs are in m_148 and are not tested). Only reactionEnter tests the players;
/// a prop with only reactionArrow never sees one inside;</item>
/// <item>a player inside and Enabled: Enabled goes false, reactionSequenceName plays (Unk_AnimSvc::PlayAnimation with force
/// false), lastUpdatedTime = now;</item>
/// <item>no player inside and Enabled false: Enabled goes true and InitialSequence plays (when the entity has the property).</item>
/// </list>
/// STILL-OPEN: the reaction list's hash 0x2f96eeb2 is taken to be the MS2Reaction mixin (every reactionEnter entity of both
/// data sets carries it, so the pass reaches the same props whichever mixin the hash names); the property hashes are matched
/// by the names their values show (reactionEnter 0xcb84c946, reactionArrow 0x54adb2fd, reactionSequenceName 0xc9385319,
/// InitialSequence 0x3ff293c8, Enabled 0x2683e9ec, ShapeDimensions 0x9dc22aea, lastUpdatedTime 0xeccd2366, updateInterval
/// 0xbf333fda).
/// </summary>
public sealed class ReactionDoors
{
    /// <summary>The mixin whose entities the pass runs over.</summary>
    public const string Mixin = "MS2Reaction";

    /// <summary>One reaction prop and its runtime state (Enabled and the stamp are the entity's own properties in the client).</summary>
    public sealed class Door
    {
        public FieldEntity Entity { get; init; }
        public Vec3 Position { get; init; }
        public double RotationZ { get; init; }
        public Vec3 Size { get; init; }
        public double Interval { get; init; }
        public bool Enter { get; init; }
        public bool Arrow { get; init; }
        public string OpenSequence { get; init; }
        /// <summary>InitialSequence, the one the prop returns to (null: the entity has none, nothing plays on closing).</summary>
        public string RestSequence { get; init; }
        public bool Enabled { get; internal set; } = true;
        public double LastUpdated { get; internal set; }

        /// <summary>The prop's Sequence now: what it last played (<see cref="RestSequence"/> before the first).</summary>
        public string Playing { get; internal set; }

        /// <summary>NxBoxContainsPoint on the prop's box (the point in the box's frame, inclusive at the faces).</summary>
        public bool Contains(Vec3 p)
        {
            double a = RotationZ * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
            double dx = p.X - Position.X, dy = p.Y - Position.Y, dz = p.Z - Position.Z;
            double lx = c * dx + s * dy, ly = -s * dx + c * dy;   // M^T (p - t), M the z rotation
            return Math.Abs(lx) <= Size.X * 0.5 && Math.Abs(ly) <= Size.Y * 0.5 && Math.Abs(dz) <= Size.Z * 0.5;
        }
    }

    readonly List<Door> doors = new();

    /// <summary>The props the pass runs over, in field order.</summary>
    public IReadOnlyList<Door> Doors => doors;

    /// <summary>The host plays <paramref name="sequence"/> on the door's actor (a name the model lacks changes nothing).</summary>
    public Action<Door, string> Play;

    /// <summary>
    /// The door of an entity as the pass reads it, or null when the pass skips it (see the class text). A property the
    /// entity does not have is a failed GetPropertyValue, so a prop outside the MS2Reaction mixin never runs.
    /// </summary>
    public static Door Read(FieldEntity e)
    {
        if (e == null || !e.HasMixin(Mixin)) return null;
        if (!e.Has("lastUpdatedTime") || !e.Has("updateInterval") || !e.Has("ShapeDimensions") || !e.Has("reactionEnter")
            || !e.Has("reactionArrow") || !e.Has("reactionSequenceName") || !e.Has("Enabled")) return null;
        var size = e.Vector("ShapeDimensions");
        if (size.X == 0 && size.Y == 0 && size.Z == 0) return null;
        bool enter = e.Bool("reactionEnter"), arrow = e.Bool("reactionArrow");
        if (!enter && !arrow) return null;
        string open = e.Get("reactionSequenceName");
        if (string.IsNullOrEmpty(open)) return null;
        string rest = e.Get("InitialSequence");
        return new Door
        {
            Entity = e,
            Position = e.Vector("Position"),
            RotationZ = e.RotationDeg.Z,
            Size = size,
            Interval = e.Number("updateInterval"),
            Enter = enter,
            Arrow = arrow,
            OpenSequence = open,
            RestSequence = rest,
            Enabled = e.Bool("Enabled", true),
            LastUpdated = e.Number("lastUpdatedTime"),
            Playing = rest,
        };
    }

    /// <summary>Adds the field's reaction props (those <see cref="Read"/> accepts); returns how many.</summary>
    public int AttachField(IEnumerable<FieldEntity> entities)
    {
        int n = 0;
        foreach (var e in entities)
            if (Read(e) is { } d) { doors.Add(d); n++; }
        return n;
    }

    public void Clear() => doors.Clear();

    /// <summary>The door of the entity (null: none).</summary>
    public Door Find(FieldEntity e)
    {
        foreach (var d in doors) if (d.Entity == e) return d;
        return null;
    }

    /// <summary>One pass at game time <paramref name="now"/> (seconds) over the players' positions.</summary>
    public void Step(double now, IReadOnlyList<Vec3> players)
    {
        foreach (var d in doors)
        {
            if (now - d.LastUpdated < d.Interval) continue;
            bool inside = false;
            if (d.Enter)
                for (int i = 0; i < players.Count && !inside; i++) inside = d.Contains(players[i]);
            if (inside)
            {
                if (!d.Enabled) continue;
                d.Enabled = false;
                Run(d, d.OpenSequence);
                d.LastUpdated = now;
            }
            else if (!d.Enabled)
            {
                d.Enabled = true;
                if (d.RestSequence != null) Run(d, d.RestSequence);
            }
        }
    }

    void Run(Door d, string sequence)
    {
        d.Playing = sequence;
        Play?.Invoke(d, sequence);
    }
}

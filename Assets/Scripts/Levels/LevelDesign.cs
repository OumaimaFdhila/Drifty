using System;
using System.Collections.Generic;
using UnityEngine;

namespace Drifty
{
    public enum PieceKind
    {
        Straight,
        Turn,
        Gap,
        CutStart,
        CutEnd,
        BoostPad,
        FlexStraight
    }

    /// <summary>
    /// One instruction of a track recipe. The track is "driven" like a turtle:
    /// straights and constant-radius arcs, with height changes spread over each piece.
    /// </summary>
    [Serializable]
    public struct TrackPiece
    {
        public PieceKind kind;
        public float length;  // Straight / Gap length in meters
        public float angle;   // Turn angle in degrees (+ right, - left)
        public float radius;  // Turn radius in meters
        public float rise;    // Height change across the piece in meters
        public float extra;   // Gap: ramp lip height. BoostPad: lateral offset from center.
    }

    /// <summary>
    /// Fluent track description. Reads like a route: Straight(100).Right(90, 40).Jump(16)...
    /// The baker closes the loop automatically, so the last piece does not need to reach the start.
    /// </summary>
    public sealed class TrackRecipe
    {
        public readonly List<TrackPiece> Pieces = new List<TrackPiece>();

        public TrackRecipe Straight(float length, float rise = 0f)
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.Straight, length = length, rise = rise });
            return this;
        }

        public TrackRecipe Right(float angle, float radius, float rise = 0f) => Turn(Mathf.Abs(angle), radius, rise);
        public TrackRecipe Left(float angle, float radius, float rise = 0f) => Turn(-Mathf.Abs(angle), radius, rise);

        public TrackRecipe Turn(float signedAngle, float radius, float rise = 0f)
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.Turn, angle = signedAngle, radius = radius, rise = rise });
            return this;
        }

        /// <summary>
        /// A straight whose length the baker solves so the loop closes exactly. Use exactly two,
        /// pointing in clearly different directions (e.g. one heading east/west and one heading north/south).
        /// </summary>
        public TrackRecipe Flex(float minLength = 10f)
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.FlexStraight, length = minLength });
            return this;
        }

        /// <summary>A kicker ramp followed by an open gap. The road continues 'drop' meters lower.</summary>
        public TrackRecipe Jump(float gap = 16f, float drop = 2f, float kick = 1.4f)
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.Gap, length = gap, rise = -drop, extra = kick });
            return this;
        }

        /// <summary>Places a boost pad at the current position, offset sideways from the center line.</summary>
        public TrackRecipe Boost(float lateral = 0f)
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.BoostPad, extra = lateral });
            return this;
        }

        public TrackRecipe CutStart()
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.CutStart });
            return this;
        }

        public TrackRecipe CutEnd()
        {
            Pieces.Add(new TrackPiece { kind = PieceKind.CutEnd });
            return this;
        }

        // ---------------------------------------------------------------------
        // Set-piece macros
        // ---------------------------------------------------------------------

        /// <summary>
        /// Keyhole detour: the road swings out into a big U-loop and comes back onto the same line, lower.
        /// A shortcut branch keeps going straight and jumps the neck of the keyhole.
        /// </summary>
        public TrackRecipe Keyhole(bool loopLeft, float turnRadius = 22f, float loopRadius = 28f, float legLength = 34f, float drop = 10f)
        {
            float s = loopLeft ? -1f : 1f;
            CutStart();
            Turn(90f * s, turnRadius, -drop * 0.12f);
            Straight(legLength, -drop * 0.22f);
            Turn(-180f * s, loopRadius, -drop * 0.32f);
            Straight(legLength, -drop * 0.22f);
            Turn(90f * s, turnRadius, -drop * 0.12f);
            Straight(45f);
            CutEnd();
            return Straight(30f);
        }

        /// <summary>
        /// Full 360-degree descending spiral that passes under itself.
        /// With a shortcut, a branch continues straight over the spiral and jumps down onto the exit.
        /// </summary>
        public TrackRecipe Helix(bool turnRight, float radius = 34f, float drop = 12f, bool shortcut = true)
        {
            if (shortcut) CutStart();
            Turn(turnRight ? 360f : -360f, radius, -drop);
            Straight(145f);
            if (shortcut) CutEnd();
            return Straight(30f);
        }

        /// <summary>Quick left-right-left (or mirrored) flick sequence for chaining drifts.</summary>
        public TrackRecipe Esses(bool firstRight, int count, float angle, float radius, float risePerTurn = 0f)
        {
            float s = firstRight ? 1f : -1f;
            for (int i = 0; i < count; i++)
            {
                Turn(angle * s, radius, risePerTurn);
                s = -s;
            }
            return this;
        }
    }

    public enum EnvironmentStyle
    {
        SkyIslands,
        SunsetCanyon,
        TropicalSea,
        PineForest,
        DesertDunes,
        SnowPeaks,
        NeonCity,
        Volcano,
        CandyClouds,
        Cosmos
    }

    /// <summary>
    /// Visual identity of a level: sky, light, fog, road palette and prop style.
    /// </summary>
    [Serializable]
    public class EnvironmentTheme
    {
        public EnvironmentStyle style;

        [Header("Sky")]
        public Color skyTop;
        public Color skyMid;
        public Color skyHorizon;
        public Color skyGround;
        public Color sun = new Color(1f, 0.96f, 0.82f);
        public Color cloud = Color.white;
        public Color cloudShadow = new Color(0.72f, 0.86f, 0.98f);
        public float cloudCoverage = 0.56f;

        [Header("Light & Fog")]
        public Color lightColor = Color.white;
        public float lightIntensity = 2f;
        public Vector2 lightAngles = new Vector2(50f, -30f);
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;
        public Color fog;
        public float fogStart = 140f;
        public float fogEnd = 650f;

        [Header("Road")]
        public Color asphalt = new Color(0.18f, 0.20f, 0.26f);
        public Color lane = new Color(0.23f, 0.26f, 0.33f);
        public Color sideWall = new Color(0.90f, 0.94f, 0.99f);
        public Color underside = new Color(0.14f, 0.20f, 0.32f);
        public Color curbA = new Color(0.95f, 0.22f, 0.22f);
        public Color curbB = new Color(0.98f, 0.98f, 1f);
        public Color centerLine = new Color(1f, 0.84f, 0.18f);

        [Header("World")]
        public Color ground;
        public float groundHeight = -45f;
        public Color propA;
        public Color propB;
        public Color propC;
        public Color pillar = new Color(0.86f, 0.90f, 0.97f);
    }

    /// <summary>
    /// Everything needed to bake and run one level.
    /// </summary>
    public sealed class LevelDesign
    {
        public string Name;
        public int Laps = 3;
        public int BotCount = 5;
        [Range(0f, 1f)] public float BotSkill = 0.5f;
        public float RoadWidth = 20f;
        public string PlayerCar = "Sports";
        public string[] BotCars;
        public string[] BotNames;
        public int Seed = 1;
        public EnvironmentTheme Theme;
        public TrackRecipe Track;

        /// <summary>Accent color used by the level-select card.</summary>
        public Color UiColor => Color.Lerp(Theme.skyTop, Theme.propA, 0.35f);
    }
}

using System;
using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Baked centerline of one drivable road (the main loop or a shortcut branch), sampled every ~2 m.
    /// </summary>
    [Serializable]
    public class TrackPath
    {
        public bool closed;
        public float halfWidth = 10f;   // asphalt half width
        public float curbWidth = 1.2f;
        public float curbHeight = 0.14f;
        public float length;

        public Vector3[] points;        // centerline on the road surface
        public Vector3[] forwards;      // 3D tangent (includes slope)
        public Vector3[] rights;        // horizontal right vector (roads are never banked)
        public float[] distances;       // distance along the path from index 0
        public bool[] solid;            // false inside jump gaps (no road there)
        public float[] racingLine;      // AI lateral offset from the centerline

        // Shortcut branches only: where the branch leaves and rejoins the main loop (main-loop distances).
        public float joinStartDistance;
        public float joinEndDistance;

        public int Count => points != null ? points.Length : 0;
        public int SegmentCount => closed ? Count : Count - 1;
        public float DrivableHalfWidth => halfWidth + curbWidth;

        public int Wrap(int index)
        {
            int n = Count;
            if (!closed) return Mathf.Clamp(index, 0, n - 1);
            index %= n;
            return index < 0 ? index + n : index;
        }

        public bool IsSegmentSolid(int index)
        {
            int a = Wrap(index);
            int b = Wrap(index + 1);
            return solid[a] && solid[b];
        }

        /// <summary>Index of the sample at or just before a distance along the path.</summary>
        public int IndexAtDistance(float distance)
        {
            if (Count == 0) return 0;
            if (closed)
            {
                distance = Mathf.Repeat(distance, length);
            }
            else
            {
                distance = Mathf.Clamp(distance, 0f, length);
            }

            float spacing = length / Mathf.Max(1, SegmentCount);
            int guess = Mathf.Clamp(Mathf.FloorToInt(distance / spacing), 0, Count - 1);
            while (guess > 0 && distances[guess] > distance) guess--;
            while (guess < Count - 1 && distances[guess + 1] <= distance) guess++;
            return guess;
        }

        public Vector3 PointAtDistance(float distance, float lateral = 0f)
        {
            distance = closed ? Mathf.Repeat(distance, length) : Mathf.Clamp(distance, 0f, length);
            int i = IndexAtDistance(distance);
            int j = Wrap(i + 1);
            float segLen = SegmentLength(i);
            float t = segLen > 0.0001f ? Mathf.Clamp01((distance - distances[i]) / segLen) : 0f;
            Vector3 center = Vector3.Lerp(points[i], points[j], t);
            Vector3 right = Vector3.Lerp(rights[i], rights[j], t).normalized;
            return center + right * lateral;
        }

        public float SegmentLength(int index)
        {
            int a = Wrap(index);
            int b = Wrap(index + 1);
            if (!closed && a == b) return 0f;
            return Vector3.Distance(points[a], points[b]);
        }

        /// <summary>Signed distance from 'from' to 'to' along a closed loop, in (-length/2, length/2].</summary>
        public float DeltaDistance(float from, float to)
        {
            float d = to - from;
            if (!closed) return d;
            if (d > length * 0.5f) d -= length;
            else if (d <= -length * 0.5f) d += length;
            return d;
        }
    }

    /// <summary>Where a car is on the track. Pass it back into RaceTrack.Locate to keep searches local and fast.</summary>
    public struct TrackHint
    {
        public int path;   // 0 = main loop, 1.. = shortcut branch (index + 1)
        public int index;  // sample index on that path, -1 = unknown (global search)

        public static TrackHint Unknown => new TrackHint { path = 0, index = -1 };
    }

    /// <summary>Result of locating a world position on the track.</summary>
    public struct TrackSample
    {
        public int path;
        public int index;
        public float t;
        public Vector3 center;
        public Vector3 forward;
        public Vector3 right;
        public float lateral;      // signed sideways offset from the centerline (+ right)
        public float surfaceY;     // road surface height under the position (includes curb)
        public bool overDeck;      // horizontally above solid road (not off the edge or over a gap)
        public bool onCurb;
        public float pathDistance; // distance along this path
        public float lapDistance;  // equivalent distance on the main loop (for progress)
        public float halfWidth;
        public float drivableHalfWidth;

        public bool IsBranch => path > 0;
    }

    [Serializable]
    public struct BoostPadInfo
    {
        public float distance;  // main-loop distance
        public float lateral;
        public float length;
        public float width;
    }

    [Serializable]
    public struct GapInfo
    {
        public int path;
        public float start;     // path distance where the road ends (ramp lip)
        public float end;       // path distance where the road resumes
    }
}

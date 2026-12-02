using UnityEngine;

/// <summary>
/// The shape of the road: a smooth centre line with curves and hills.
///
/// Gameplay uses ROAD COORDINATES:
///   s = distance along the road (metres, 0 = start line)
///   d = sideways offset from the road centre (metres, + = right)
/// This class converts (s, d) into a world position and rotation, so all
/// the game rules work exactly the same on a straight or a winding road.
/// </summary>
public class RoadPath
{
    public readonly float Step = 2f;
    public readonly float StartS;
    public readonly float EndS;

    readonly Vector3[] centre;   // world position of the centre line at each sample
    readonly float[] heading;    // radians, 0 = +Z, positive = turning right
    readonly float[] curvature;  // 1/m, positive = right-hand bend

    public int SampleCount => centre.Length;
    public Vector3 SampleCentre(int i) => centre[i];
    public float SampleS(int i) => StartS + i * Step;

    /// <param name="curviness">0 = straight, 1 = lots of tight bends</param>
    /// <param name="hilliness">0 = flat, 1 = strong up/down hills</param>
    public RoadPath(float startS, float endS, int seed, float curviness, float hilliness,
                    float minRadius, float maxRadius)
    {
        StartS = startS;
        EndS = endS;
        int n = Mathf.CeilToInt((endS - startS) / Step) + 1;
        centre = new Vector3[n];
        heading = new float[n];
        curvature = new float[n];

        var rnd = new System.Random(seed);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        // ---- 1. curvature profile: straight, bend (eased in/out), straight, bend ...
        if (curviness > 0.001f)
        {
            float pos = 180f; // the start is always straight
            int dir = rnd.NextDouble() < 0.5 ? -1 : 1;
            float approxHeading = 0f;
            while (pos < endS)
            {
                float radius = Mathf.Lerp(maxRadius, minRadius, curviness) * R(0.8f, 1.25f);
                radius = Mathf.Max(radius, minRadius * 0.8f);
                float arc = R(100f, 280f) * Mathf.Lerp(0.8f, 1.2f, curviness);
                float ramp = 60f;
                float total = arc + 2f * ramp;

                for (int i = 0; i < n; i++)
                {
                    float s = SampleS(i);
                    if (s < pos || s > pos + total) continue;
                    float t = s - pos;
                    float w = t < ramp ? Smooth(t / ramp) : t > ramp + arc ? Smooth((total - t) / ramp) : 1f;
                    curvature[i] = dir / radius * w;
                }
                approxHeading += dir * (arc + ramp) / radius;
                pos += total;

                // straight section before the next bend (shorter when curvier)
                pos += Mathf.Lerp(380f, 70f, curviness) * R(0.6f, 1.4f);

                // keep the road heading roughly forward so it never loops back on itself
                if (Mathf.Abs(approxHeading) > 0.6f) dir = approxHeading > 0f ? -1 : 1;
                else if (rnd.NextDouble() < 0.7) dir = -dir;
            }
        }

        // ---- 2. elevation: gentle rolling hills (flat near the start)
        float p1 = R(0f, 6.28f), p2 = R(0f, 6.28f), p3 = R(0f, 6.28f);
        float Height(float s)
        {
            float h = 7f * Mathf.Sin(s * 6.2832f / 760f + p1)
                    + 3.5f * Mathf.Sin(s * 6.2832f / 340f + p2)
                    + 1.5f * Mathf.Sin(s * 6.2832f / 170f + p3);
            return h * hilliness * Smooth(Mathf.Clamp01((s - 80f) / 250f));
        }

        // ---- 3. integrate heading -> positions
        Vector3 p = Vector3.zero;
        float hd = 0f;
        for (int i = 0; i < n; i++)
        {
            if (i > 0)
            {
                float hMid = hd + curvature[i] * Step * 0.5f;
                p += new Vector3(Mathf.Sin(hMid), 0f, Mathf.Cos(hMid)) * Step;
                hd += curvature[i] * Step;
            }
            heading[i] = hd;
            centre[i] = new Vector3(p.x, Height(SampleS(i)), p.z);
        }

        // shift so that s = 0 is exactly at the world origin
        Vector3 origin = CentreAt(0f);
        origin.y = 0f;
        for (int i = 0; i < n; i++) centre[i] -= origin;
    }

    static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    void Index(float s, out int i0, out int i1, out float t)
    {
        float f = Mathf.Clamp((s - StartS) / Step, 0f, centre.Length - 1.001f);
        i0 = Mathf.FloorToInt(f);
        i1 = i0 + 1;
        t = f - i0;
    }

    public Vector3 CentreAt(float s)
    {
        Index(s, out int a, out int b, out float t);
        return Vector3.Lerp(centre[a], centre[b], t);
    }

    public float HeadingAt(float s)
    {
        Index(s, out int a, out int b, out float t);
        return Mathf.Lerp(heading[a], heading[b], t);
    }

    /// <summary>1/radius in 1/m. Positive = right-hand bend, negative = left-hand bend.</summary>
    public float CurvatureAt(float s)
    {
        Index(s, out int a, out int b, out float t);
        return Mathf.Lerp(curvature[a], curvature[b], t);
    }

    public float SlopeAt(float s)
    {
        Index(s, out int a, out int b, out _);
        return (centre[b].y - centre[a].y) / Step;
    }

    public Vector3 Forward(float s)
    {
        float h = HeadingAt(s);
        return new Vector3(Mathf.Sin(h), 0f, Mathf.Cos(h));
    }

    public Vector3 Right(float s)
    {
        float h = HeadingAt(s);
        return new Vector3(Mathf.Cos(h), 0f, -Mathf.Sin(h));
    }

    /// <summary>World position of road coordinates (s, d), plus an optional height above the road.</summary>
    public Vector3 Point(float s, float d, float up = 0f)
    {
        return CentreAt(s) + Right(s) * d + Vector3.up * up;
    }

    /// <summary>Rotation of something facing along the road at s (includes uphill/downhill pitch).</summary>
    public Quaternion Rotation(float s, float extraYawDeg = 0f)
    {
        float pitch = -Mathf.Atan(SlopeAt(s)) * Mathf.Rad2Deg;
        return Quaternion.Euler(pitch, HeadingAt(s) * Mathf.Rad2Deg + extraYawDeg, 0f);
    }

    /// <summary>Axis-aligned bounds of the whole centre line (world XZ, ignores Y).</summary>
    public void GetBounds(out float minX, out float maxX, out float minZ, out float maxZ, out float minY, out float maxY)
    {
        minX = minZ = minY = float.MaxValue;
        maxX = maxZ = maxY = float.MinValue;
        foreach (var c in centre)
        {
            minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x);
            minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z);
            minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y);
        }
    }
}

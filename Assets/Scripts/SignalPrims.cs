using System.Collections.Generic;
using UnityEngine;

// Shared helpers to build Level 3 objects out of Unity primitives (no assets needed).
public static class SignalPrims
{
    static Material baseMat;
    static readonly Dictionary<Color, Material> cache = new Dictionary<Color, Material>();

    public static Material BrakeOn, BrakeOff, SirenRed, SirenBlue, SirenOff, GuideMat;

    public static void Reset()
    {
        baseMat = null;
        cache.Clear();
    }

    public static void Init()
    {
        if (baseMat != null) return;
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        baseMat = tmp.GetComponent<Renderer>().sharedMaterial;
        Object.DestroyImmediate(tmp);

        // pure hues at a modest glow: a strong glow blows the colour out towards white/peach
        TrafficLight.RedOn = Emissive(new Color(1f, 0f, 0f), 1.5f);
        TrafficLight.RedOff = Mat(new Color(0.18f, 0.02f, 0.02f));
        TrafficLight.AmberOn = Emissive(new Color(1f, 0.85f, 0f), 1.5f);
        TrafficLight.AmberOff = Mat(new Color(0.18f, 0.15f, 0.02f));
        TrafficLight.GreenOn = Emissive(new Color(0f, 1f, 0f), 1.5f);
        TrafficLight.GreenOff = Mat(new Color(0.02f, 0.16f, 0.02f));

        BrakeOn = Emissive(new Color(1f, 0.08f, 0.05f), 3f);
        BrakeOff = Mat(new Color(0.35f, 0.05f, 0.05f));
        SirenRed = Emissive(new Color(1f, 0.08f, 0.08f), 5f);
        SirenBlue = Emissive(new Color(0.15f, 0.35f, 1f), 5f);
        SirenOff = Mat(new Color(0.15f, 0.15f, 0.18f));
        GuideMat = Emissive(new Color(1f, 0.82f, 0.15f), 2.5f);
    }

    public static Material Mat(Color c)
    {
        Material m;
        if (cache.TryGetValue(c, out m) && m != null) return m;
        m = new Material(baseMat) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        cache[c] = m;
        return m;
    }

    public static Material Emissive(Color c, float intensity)
    {
        var m = new Material(baseMat) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * intensity);
        return m;
    }

    public static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale,
                                  Color color, Vector3 euler = default(Vector3))
    {
        return PrimMat(type, parent, name, pos, scale, Mat(color), euler);
    }

    public static GameObject PrimMat(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale,
                                     Material mat, Vector3 euler = default(Vector3))
    {
        var go = GameObject.CreatePrimitive(type);
        var col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    // Simple block car pointing along local +Z. Returns its two brake lamps.
    public static GameObject BuildCar(string name, Color body, out Renderer[] brakeLamps)
    {
        var go = new GameObject(name);
        var t = go.transform;
        Prim(PrimitiveType.Cube, t, "Body", new Vector3(0f, 0.62f, 0f), new Vector3(1.75f, 0.7f, 4.2f), body);
        Prim(PrimitiveType.Cube, t, "Cabin", new Vector3(0f, 1.18f, -0.25f), new Vector3(1.5f, 0.55f, 2.1f),
             new Color(0.16f, 0.2f, 0.26f));
        foreach (float sx in new[] { -0.88f, 0.88f })
            foreach (float sz in new[] { -1.35f, 1.35f })
                Prim(PrimitiveType.Cylinder, t, "Wheel", new Vector3(sx, 0.34f, sz), new Vector3(0.64f, 0.13f, 0.64f),
                     new Color(0.07f, 0.07f, 0.08f), new Vector3(0f, 0f, 90f));
        Prim(PrimitiveType.Cube, t, "HeadL", new Vector3(-0.55f, 0.7f, 2.11f), new Vector3(0.35f, 0.16f, 0.05f), new Color(0.95f, 0.95f, 0.85f));
        Prim(PrimitiveType.Cube, t, "HeadR", new Vector3(0.55f, 0.7f, 2.11f), new Vector3(0.35f, 0.16f, 0.05f), new Color(0.95f, 0.95f, 0.85f));
        brakeLamps = new Renderer[2];
        brakeLamps[0] = PrimMat(PrimitiveType.Cube, t, "BrakeL", new Vector3(-0.6f, 0.75f, -2.11f), new Vector3(0.35f, 0.16f, 0.05f), BrakeOff).GetComponent<Renderer>();
        brakeLamps[1] = PrimMat(PrimitiveType.Cube, t, "BrakeR", new Vector3(0.6f, 0.75f, -2.11f), new Vector3(0.35f, 0.16f, 0.05f), BrakeOff).GetComponent<Renderer>();
        return go;
    }

    // Painted 9 m box in a lane: the ambulance pick-up / drop-off bay
    public static void Bay(Transform parent, Vector3 centre, Vector3 roadDir, float width, Color c)
    {
        Vector3 r = new Vector3(roadDir.z, 0f, -roadDir.x);
        bool ew = Mathf.Abs(roadDir.x) > 0.5f;
        const float len = 9f, t = 0.3f, y = 0.05f;
        foreach (float s in new[] { -1f, 1f })
        {
            Vector3 side = centre + r * s * width * 0.5f; side.y = y;
            Prim(PrimitiveType.Cube, parent, "Bay", side, ew ? new Vector3(len, 0.01f, t) : new Vector3(t, 0.01f, len), c);
            Vector3 end = centre + roadDir * s * len * 0.5f; end.y = y;
            Prim(PrimitiveType.Cube, parent, "Bay", end, ew ? new Vector3(t, 0.01f, width) : new Vector3(width, 0.01f, t), c);
        }
    }
}

// 2D (top-down) overlap tests used for all Level 3 collisions.
public static class SignalPhysics
{
    // half.x = half width, half.y = half length
    public static bool Overlap(Vector3 c1, Vector3 f1, Vector2 half1, Vector3 c2, Vector3 f2, Vector2 half2)
    {
        Vector2 fa = Flat(f1), fb = Flat(f2);
        Vector2 ra = new Vector2(fa.y, -fa.x), rb = new Vector2(fb.y, -fb.x);
        Vector2 d = new Vector2(c2.x - c1.x, c2.z - c1.z);
        Vector2[] axes = { fa, ra, fb, rb };
        for (int i = 0; i < 4; i++)
        {
            Vector2 ax = axes[i];
            float pa = half1.x * Mathf.Abs(Vector2.Dot(ra, ax)) + half1.y * Mathf.Abs(Vector2.Dot(fa, ax));
            float pb = half2.x * Mathf.Abs(Vector2.Dot(rb, ax)) + half2.y * Mathf.Abs(Vector2.Dot(fb, ax));
            if (Mathf.Abs(Vector2.Dot(d, ax)) > pa + pb) return false;
        }
        return true;
    }

    public static bool OverlapCircle(Vector3 c, Vector3 f, Vector2 half, Vector3 point, float radius)
    {
        Vector2 fa = Flat(f);
        Vector2 ra = new Vector2(fa.y, -fa.x);
        Vector2 d = new Vector2(point.x - c.x, point.z - c.z);
        float lx = Mathf.Clamp(Vector2.Dot(d, ra), -half.x, half.x);
        float lz = Mathf.Clamp(Vector2.Dot(d, fa), -half.y, half.y);
        Vector2 closest = ra * lx + fa * lz;
        return (d - closest).sqrMagnitude <= radius * radius;
    }

    public static Vector2 Flat(Vector3 f)
    {
        var v = new Vector2(f.x, f.z);
        if (v.sqrMagnitude < 1e-6f) return new Vector2(0f, 1f);
        return v.normalized;
    }

    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Collects lots of small shapes (trees, posts, lane markings...) into ONE mesh,
/// so thousands of objects cost only a single draw call.
/// </summary>
public class MeshBuilder
{
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Vector3> normals = new List<Vector3>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<int> tris = new List<int>();
    readonly bool recalcNormals;

    public MeshBuilder(bool recalculateNormals = false)
    {
        recalcNormals = recalculateNormals;
    }

    public int VertexCount => verts.Count;

    /// <summary>Copies an existing mesh (e.g. a Unity primitive) into the batch at the given position/rotation/scale.</summary>
    public void AddMesh(Mesh mesh, Matrix4x4 trs)
    {
        int b = verts.Count;
        var v = mesh.vertices;
        var n = mesh.normals;
        var uv = mesh.uv;
        for (int i = 0; i < v.Length; i++)
        {
            verts.Add(trs.MultiplyPoint3x4(v[i]));
            normals.Add(i < n.Length ? trs.MultiplyVector(n[i]).normalized : Vector3.up);
            uvs.Add(i < uv.Length ? uv[i] : Vector2.zero);
        }
        foreach (int t in mesh.triangles) tris.Add(b + t);
    }

    public int AddVertex(Vector3 p, Vector2 uv, Vector3 normal)
    {
        verts.Add(p);
        uvs.Add(uv);
        normals.Add(normal);
        return verts.Count - 1;
    }

    /// <summary>Clockwise triangle (visible from the side where a->b->c is clockwise).</summary>
    public void AddTriangle(int a, int b, int c)
    {
        tris.Add(a); tris.Add(b); tris.Add(c);
    }

    /// <summary>
    /// A strip that follows the road from sFrom to sTo, between edge A (dA, yA) and edge B (dB, yB).
    /// d = sideways offset, y = height above the road surface. A should be LEFT of B to face upwards.
    /// </summary>
    public void AddRibbon(RoadPath path, float sFrom, float sTo, float dA, float yA, float dB, float yB,
                          float vTile, bool doubleSided = false)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt((sTo - sFrom) / path.Step));
        float width = Mathf.Sqrt((dB - dA) * (dB - dA) + (yB - yA) * (yB - yA));
        int start = verts.Count;
        for (int i = 0; i <= steps; i++)
        {
            float s = Mathf.Lerp(sFrom, sTo, i / (float)steps);
            float v = s / vTile;
            verts.Add(path.Point(s, dA, yA)); uvs.Add(new Vector2(0f, v)); normals.Add(Vector3.up);
            verts.Add(path.Point(s, dB, yB)); uvs.Add(new Vector2(width / vTile, v)); normals.Add(Vector3.up);
        }
        for (int i = 0; i < steps; i++)
        {
            int a0 = start + i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
            tris.Add(a0); tris.Add(a1); tris.Add(b1);
            tris.Add(a0); tris.Add(b1); tris.Add(b0);
            if (doubleSided)
            {
                tris.Add(a0); tris.Add(b1); tris.Add(a1);
                tris.Add(a0); tris.Add(b0); tris.Add(b1);
            }
        }
    }

    public GameObject Build(string name, Transform parent, Material material, bool castShadows = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (verts.Count == 0) return go;

        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        if (recalcNormals) mesh.RecalculateNormals();
        else mesh.SetNormals(normals);
        mesh.RecalculateBounds();

        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go;
    }
}

/// <summary>Small procedural textures (no image files needed) and simple meshes.</summary>
public static class ProcAssets
{
    /// <summary>Seamless (tileable) noise texture blending between two colours, with fine speckles.</summary>
    public static Texture2D NoiseTexture(Color a, Color b, int seed, float speckle = 0.08f, int size = 256)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        var rnd = new System.Random(seed);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n = 0f, amp = 0.5f, total = 0f;
                for (int o = 0; o < 4; o++)
                {
                    int period = 4 << o; // 4, 8, 16, 32 cells across the texture
                    n += amp * PeriodicValueNoise(x * period / (float)size, y * period / (float)size, period, seed + o * 31);
                    total += amp;
                    amp *= 0.5f;
                }
                n /= total;
                Color c = Color.Lerp(a, b, Mathf.SmoothStep(0f, 1f, n));
                float sp = ((float)rnd.NextDouble() - 0.5f) * speckle;
                px[y * size + x] = new Color(c.r + sp, c.g + sp, c.b + sp, 1f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1442695041;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7fffffff) / (float)int.MaxValue;
        }
    }

    static float PeriodicValueNoise(float x, float y, int period, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float tx = x - x0, ty = y - y0;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);
        int Wrap(int v) => ((v % period) + period) % period;
        float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
        float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    /// <summary>A clump of grass blades on a transparent background (for terrain grass).</summary>
    public static Texture2D GrassTuftTexture(int seed, int size = 64)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color[size * size];
        for (int i = 0; i < px.Length; i++) px[i] = new Color(0.6f, 0.75f, 0.45f, 0f);
        var rnd = new System.Random(seed);
        for (int b = 0; b < 18; b++)
        {
            float x0 = size * (0.15f + 0.7f * (float)rnd.NextDouble());
            float height = size * (0.45f + 0.55f * (float)rnd.NextDouble());
            float lean = size * 0.25f * ((float)rnd.NextDouble() - 0.5f);
            float width = 1.5f + 1.5f * (float)rnd.NextDouble();
            float shade = 0.75f + 0.25f * (float)rnd.NextDouble();
            for (int y = 0; y < height && y < size; y++)
            {
                float t = y / height;
                float cx = x0 + lean * t * t;
                float half = width * (1f - t) + 0.3f;
                Color c = Color.Lerp(new Color(0.55f, 0.68f, 0.40f), new Color(0.92f, 0.98f, 0.75f), t) * shade;
                for (int x = Mathf.FloorToInt(cx - half); x <= Mathf.CeilToInt(cx + half); x++)
                {
                    if (x < 0 || x >= size) continue;
                    float a = Mathf.Clamp01(half + 0.5f - Mathf.Abs(x - cx));
                    int idx = y * size + x;
                    if (a > px[idx].a) px[idx] = new Color(c.r, c.g, c.b, a);
                }
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// <summary>A cone pointing up, base radius 0.5 at y=0, tip at y=1 (for pine trees).</summary>
    public static Mesh Cone(int segments = 10)
    {
        var mb = new MeshBuilder(false);
        float slope = Mathf.Atan2(0.5f, 1f);
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments, am = (a0 + a1) * 0.5f;
            Vector3 p0 = new Vector3(Mathf.Sin(a0) * 0.5f, 0f, Mathf.Cos(a0) * 0.5f);
            Vector3 p1 = new Vector3(Mathf.Sin(a1) * 0.5f, 0f, Mathf.Cos(a1) * 0.5f);
            Vector3 nrm = new Vector3(Mathf.Sin(am) * Mathf.Cos(slope), Mathf.Sin(slope), Mathf.Cos(am) * Mathf.Cos(slope));
            int v0 = mb.AddVertex(p0, Vector2.zero, nrm);
            int v1 = mb.AddVertex(p1, Vector2.zero, nrm);
            int tip = mb.AddVertex(Vector3.up, Vector2.zero, nrm);
            mb.AddTriangle(v0, v1, tip);
            int c = mb.AddVertex(Vector3.zero, Vector2.zero, Vector3.down);
            int b0 = mb.AddVertex(p0, Vector2.zero, Vector3.down);
            int b1 = mb.AddVertex(p1, Vector2.zero, Vector3.down);
            mb.AddTriangle(c, b1, b0);
        }
        var go = mb.Build("ConeTemp", null, null);
        var mesh = go.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(go);
        return mesh;
    }
}
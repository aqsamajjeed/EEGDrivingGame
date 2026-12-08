using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class TownLevelBuilder : MonoBehaviour
{
    public int gridCount = 5;
    public float spacing = 48f;
    public float roadWidth = 9f;
    public int scenerySeed = 11;

    Material baseMaterial;
    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    readonly List<TownAddress> addresses = new List<TownAddress>();
    readonly List<Vector4> roadLines = new List<Vector4>();
    readonly List<TownMapLabel> mapLabels = new List<TownMapLabel>();
    readonly List<Bounds> obstacles = new List<Bounds>();
    readonly List<Bounds> poles = new List<Bounds>(); // trees and lamp posts: solid, and hitting them hurts more
    readonly string[] streetNames = { "Cedar St", "Maple St", "Oak St", "Pine St" };
    float[] coords;
    Vector4 parkBounds;
    Transform minimapRoot;

    void Awake()
    {
        Build();
    }

    void Build()
    {
        CacheBaseMaterial();
        coords = new float[gridCount];
        for (int i = 0; i < gridCount; i++) coords[i] = (i - (gridCount - 1) / 2f) * spacing;

        BuildTerrain();
        BuildRoads();
        BuildBlocks();
        BuildLight();
        BuildMinimapGeometry();

        Vector3 start = new Vector3(coords[gridCount / 2], 0.5f, coords[1]);
        TownCarController car = BuildCar(start);
        SetupCamera(car.transform);
        TownMinimapCamera minimap = BuildMinimap(car.transform);
        List<Transform> targetMarkers = BuildTargetMarkers();
        List<TownTrafficCar> traffic = BuildTraffic();
        car.Traffic = traffic;
        TownTrafficCar.Player = car.transform;

        var systems = new GameObject("TownSystems");
        var telemetry = systems.AddComponent<TownTelemetryLogger>();
        var manager = systems.AddComponent<TownMissionManager>();
        systems.AddComponent<TownHUD>();
        manager.Initialize(car, telemetry, addresses, roadLines, start, 0f);
        manager.Traffic = traffic;
        manager.TargetMarkers = targetMarkers;
        manager.Minimap = minimap;
        manager.MapLabels = mapLabels;
        manager.ParkBounds = parkBounds;
        manager.RoadCoordinates = coords;
        manager.RoadWidth = roadWidth;
        manager.ApplyDifficulty(1);
    }

    void CacheBaseMaterial()
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        baseMaterial = tmp.GetComponent<Renderer>().sharedMaterial;
        DestroyImmediate(tmp);
    }

    Material Mat(Color c)
    {
        if (materials.TryGetValue(c, out var m)) return m;
        m = new Material(baseMaterial) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        materials[c] = m;
        return m;
    }

    GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        DestroyImmediate(go.GetComponent<Collider>());
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = Mat(color);
        return go;
    }

    GameObject MiniPrim(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color color, Vector3 euler = default)
    {
        var go = Prim(type, minimapRoot, name, pos, scale, color, euler);
        go.layer = TownMinimapCamera.MapLayer;
        return go;
    }

    static readonly Color Pavement = new Color(0.70f, 0.70f, 0.68f);
    static readonly Color Lawn = new Color(0.34f, 0.55f, 0.27f);
    static readonly Color Glass = new Color(0.30f, 0.42f, 0.55f);
    static readonly Color Door = new Color(0.35f, 0.24f, 0.16f);
    static readonly Color RoofGrey = new Color(0.55f, 0.56f, 0.58f);
    static readonly Color Bark = new Color(0.36f, 0.25f, 0.14f);
    static readonly Color PoleCol = new Color(0.25f, 0.27f, 0.30f);
    static readonly Color LampCol = new Color(1f, 0.93f, 0.70f);
    static readonly Color[] Leaves = { new Color(0.18f, 0.42f, 0.16f), new Color(0.24f, 0.50f, 0.20f), new Color(0.30f, 0.46f, 0.16f) };
    Light sun;

    void BuildTerrain()
    {
        // Flat grass ground (the old untextured Terrain rendered as a grey checkerboard).
        float span = spacing * gridCount + 400f;
        Prim(PrimitiveType.Cube, null, "Ground", new Vector3(0f, -0.1f, 0f), new Vector3(span, 0.2f, span), new Color(0.33f, 0.47f, 0.25f));

        // A ring of trees around the town so the edge does not look empty.
        var rng = new System.Random(scenerySeed + 1);
        float edge = coords[gridCount - 1] + roadWidth * 0.5f + 9f;
        for (float d = -edge; d <= edge; d += 9f)
        {
            foreach (var p in new[] { new Vector3(d, 0f, -edge), new Vector3(d, 0f, edge), new Vector3(-edge, 0f, d), new Vector3(edge, 0f, d) })
                AddTree(p + new Vector3((float)rng.NextDouble() * 3f, 0f, (float)rng.NextDouble() * 3f), 4f + (float)rng.NextDouble() * 2.5f, rng);
        }
    }

    void AddTree(Vector3 p, float h, System.Random rng)
    {
        Color leaf = Leaves[rng.Next(Leaves.Length)];
        Prim(PrimitiveType.Cylinder, null, "Tree trunk", p + Vector3.up * (h * 0.35f), new Vector3(0.35f, h * 0.35f, 0.35f), Bark);
        poles.Add(new Bounds(p + Vector3.up * (h * 0.35f), new Vector3(0.5f, h * 0.7f, 0.5f)));
        Prim(PrimitiveType.Sphere, null, "Tree top", p + Vector3.up * (h * 0.8f), new Vector3(3.2f, 2.8f, 3.2f), leaf);
        Prim(PrimitiveType.Sphere, null, "Tree top", p + new Vector3(0.4f, h * 1.08f, -0.3f), new Vector3(2.2f, 2f, 2.2f), leaf);
    }

    void Lamp(Vector3 p, Vector3 toRoad)
    {
        Prim(PrimitiveType.Cylinder, null, "Lamp pole", p + Vector3.up * 2.5f, new Vector3(0.14f, 2.5f, 0.14f), PoleCol);
        poles.Add(new Bounds(p + Vector3.up * 2.5f, new Vector3(0.3f, 5f, 0.3f)));
        Vector3 arm = toRoad.x != 0f ? new Vector3(1.3f, 0.1f, 0.12f) : new Vector3(0.12f, 0.1f, 1.3f);
        Prim(PrimitiveType.Cube, null, "Lamp arm", p + Vector3.up * 4.95f + toRoad * 0.6f, arm, PoleCol);
        Prim(PrimitiveType.Cube, null, "Lamp head", p + Vector3.up * 4.85f + toRoad * 1.2f, new Vector3(0.55f, 0.16f, 0.55f), LampCol);
    }

    void BuildBuilding(string label, float cx, float cz, float w, float h, Color color, bool shop)
    {
        var root = new GameObject(label).transform;
        root.position = new Vector3(cx, 0.15f, cz);
        Color trim = new Color(color.r * 0.65f, color.g * 0.65f, color.b * 0.65f);

        Prim(PrimitiveType.Cube, root, "Walls", new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, w), color);
        Prim(PrimitiveType.Cube, root, "Base", new Vector3(0f, 0.3f, 0f), new Vector3(w + 0.3f, 0.6f, w + 0.3f), trim);
        Prim(PrimitiveType.Cube, root, "Parapet", new Vector3(0f, h + 0.25f, 0f), new Vector3(w + 0.6f, 0.5f, w + 0.6f), trim);
        Prim(PrimitiveType.Cube, root, "Roof unit", new Vector3(w * 0.18f, h + 0.9f, w * 0.12f), new Vector3(3f, 1.4f, 2.2f), RoofGrey);
        Prim(PrimitiveType.Cylinder, root, "Roof tank", new Vector3(-w * 0.22f, h + 1.2f, -w * 0.15f), new Vector3(1.8f, 1f, 1.8f), RoofGrey);

        // Windows on all four faces; face 0 looks south, towards the delivery point.
        const float storey = 3.2f;
        int floors = Mathf.Max(1, Mathf.FloorToInt((h - 0.6f) / storey));
        int cols = Mathf.Max(2, Mathf.FloorToInt(w / 4.5f));
        for (int face = 0; face < 4; face++)
        {
            var rot = Quaternion.Euler(0f, face * 90f, 0f);
            var euler = new Vector3(0f, face * 90f, 0f);
            for (int f = 0; f < floors; f++)
                for (int k = 0; k < cols; k++)
                {
                    if (face == 0 && f == 0 && (shop || k == cols / 2)) continue; // shop front / door go here
                    float x = (k - (cols - 1) * 0.5f) * (w / cols);
                    Prim(PrimitiveType.Cube, root, "Window", rot * new Vector3(x, 1.9f + f * storey, -w * 0.5f - 0.04f),
                        new Vector3(1.6f, 1.5f, 0.12f), Glass, euler);
                }
        }

        Vector3 front = new Vector3(0f, 0f, -w * 0.5f);
        if (shop)
        {
            Prim(PrimitiveType.Cube, root, "Shop window", front + new Vector3(0f, 1.7f, -0.05f), new Vector3(w * 0.8f, 2.4f, 0.12f), Glass);
            Prim(PrimitiveType.Cube, root, "Awning", front + new Vector3(0f, 3.35f, -1.1f), new Vector3(w * 0.86f, 0.18f, 2.2f), trim, new Vector3(-12f, 0f, 0f));
        }
        Prim(PrimitiveType.Cube, root, "Door", front + new Vector3(shop ? w * 0.3f : 0f, 1.25f, -0.07f), new Vector3(1.6f, 2.5f, 0.15f), Door);
        Prim(PrimitiveType.Cube, root, "Step", front + new Vector3(shop ? w * 0.3f : 0f, 0.1f, -0.6f), new Vector3(2.4f, 0.2f, 1.1f), Pavement);
    }

    void BuildRoads()
    {
        Color asphalt = new Color(0.22f, 0.23f, 0.25f);
        Color line = new Color(0.86f, 0.84f, 0.62f);
        float min = coords[0] - roadWidth * 0.5f;
        float max = coords[gridCount - 1] + roadWidth * 0.5f;
        float len = max - min;

        for (int i = 0; i < coords.Length; i++)
        {
            float c = coords[i];
            Prim(PrimitiveType.Cube, null, "RoadEW", new Vector3(0f, 0f, c), new Vector3(len, 0.08f, roadWidth), asphalt);
            Prim(PrimitiveType.Cube, null, "RoadNS", new Vector3(c, 0f, 0f), new Vector3(roadWidth, 0.08f, len), asphalt);
            roadLines.Add(new Vector4(c, min, c, max));
            roadLines.Add(new Vector4(min, c, max, c));
            if (i < streetNames.Length)
                mapLabels.Add(new TownMapLabel { Text = streetNames[i], Position = new Vector2(c, min) });

            for (float d = min + 6f; d < max - 4f; d += 12f)
            {
                if (NearJunction(d)) continue; // keep junctions clear of centre dashes
                Prim(PrimitiveType.Cube, null, "Marking", new Vector3(d, 0.06f, c), new Vector3(4f, 0.02f, 0.16f), line);
                Prim(PrimitiveType.Cube, null, "Marking", new Vector3(c, 0.06f, d), new Vector3(0.16f, 0.02f, 4f), line);
            }
        }

        // Zebra crossings on every road leaving every junction.
        Color zebra = new Color(0.92f, 0.92f, 0.90f);
        float off = roadWidth * 0.5f + 1.6f;
        for (int i = 0; i < gridCount; i++)
            for (int j = 0; j < gridCount; j++)
            {
                float jx = coords[i], jz = coords[j];
                for (float k = -roadWidth * 0.5f + 0.9f; k <= roadWidth * 0.5f - 0.9f; k += 1.1f)
                {
                    if (i > 0) Prim(PrimitiveType.Cube, null, "Zebra", new Vector3(jx - off, 0.06f, jz + k), new Vector3(2.4f, 0.02f, 0.55f), zebra);
                    if (i < gridCount - 1) Prim(PrimitiveType.Cube, null, "Zebra", new Vector3(jx + off, 0.06f, jz + k), new Vector3(2.4f, 0.02f, 0.55f), zebra);
                    if (j > 0) Prim(PrimitiveType.Cube, null, "Zebra", new Vector3(jx + k, 0.06f, jz - off), new Vector3(0.55f, 0.02f, 2.4f), zebra);
                    if (j < gridCount - 1) Prim(PrimitiveType.Cube, null, "Zebra", new Vector3(jx + k, 0.06f, jz + off), new Vector3(0.55f, 0.02f, 2.4f), zebra);
                }
            }
    }

    bool NearJunction(float d)
    {
        foreach (float c in coords)
            if (Mathf.Abs(d - c) < roadWidth * 0.5f + 4.5f) return true;
        return false;
    }

    void BuildBlocks()
    {
        string[] names = { "Red", "Blue", "Green", "Yellow", "Purple", "Orange", "Cyan", "White" };
        Color[] colors =
        {
            new Color(0.78f, 0.22f, 0.22f), new Color(0.20f, 0.35f, 0.82f),
            new Color(0.22f, 0.68f, 0.32f), new Color(0.92f, 0.78f, 0.18f),
            new Color(0.57f, 0.29f, 0.72f), new Color(0.92f, 0.48f, 0.16f),
            new Color(0.20f, 0.72f, 0.76f), new Color(0.82f, 0.84f, 0.86f)
        };
        float bs = spacing - roadWidth;
        var rng = new System.Random(scenerySeed + 2);

        for (int i = 0; i < gridCount - 1; i++)
        {
            for (int j = 0; j < gridCount - 1; j++)
            {
                float cx = (coords[i] + coords[i + 1]) * 0.5f;
                float cz = (coords[j] + coords[j + 1]) * 0.5f;

                // Raised pavement with a lawn inside, street trees on the corners, lamps along the front and back.
                Prim(PrimitiveType.Cube, null, "Pavement", new Vector3(cx, 0.07f, cz), new Vector3(bs, 0.14f, bs), Pavement);
                Prim(PrimitiveType.Cube, null, "Lawn", new Vector3(cx, 0.15f, cz), new Vector3(bs - 5f, 0.04f, bs - 5f), Lawn);
                float e = bs * 0.5f - 1.3f;
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                        AddTree(new Vector3(cx + sx * e, 0.14f, cz + sz * e), 3.6f + (float)rng.NextDouble(), rng);
                foreach (float sx in new[] { -0.25f, 0.25f })
                {
                    Lamp(new Vector3(cx + sx * bs, 0.14f, cz - bs * 0.5f + 0.8f), Vector3.back);
                    Lamp(new Vector3(cx + sx * bs, 0.14f, cz + bs * 0.5f - 0.8f), Vector3.forward);
                }

                if (i == 1 && j == 1)
                {
                    BuildPark(cx, cz, bs);
                    continue;
                }

                int idx = (i + j * (gridCount - 1)) % names.Length;
                bool shop = (i + j) % 3 == 0;
                string label = names[idx] + (shop ? " Shop" : " House");
                string street = (i == 2 || j == 2) ? "near the park" : streetNames[j % streetNames.Length];
                Color color = colors[idx];
                float height = shop ? 5f : ((i * 7 + j) % 3 == 0 ? 10.4f : 7.2f); // shops 1 floor, houses 2-3
                Vector3 size = new Vector3(bs * 0.72f, height, bs * 0.72f);
                BuildBuilding(label, cx, cz, size.x, height, color, shop);

                Vector3 point = new Vector3(cx, 0.5f, cz - bs * 0.5f - 1f);
                addresses.Add(new TownAddress
                {
                    Label = label,
                    Street = street,
                    Color = color,
                    Point = point,
                    IsShop = shop
                });
                obstacles.Add(new Bounds(new Vector3(cx, height * 0.5f, cz), size));
            }
        }
    }

    void BuildPark(float cx, float cz, float bs)
    {
        parkBounds = new Vector4(cx - bs * 0.47f, cz - bs * 0.47f, cx + bs * 0.47f, cz + bs * 0.47f);
        Color path = new Color(0.80f, 0.74f, 0.60f);
        float inner = bs - 5f;
        Prim(PrimitiveType.Cube, null, "Park path", new Vector3(cx, 0.18f, cz), new Vector3(inner, 0.04f, 2.6f), path);
        Prim(PrimitiveType.Cube, null, "Park path", new Vector3(cx, 0.18f, cz), new Vector3(2.6f, 0.04f, inner), path);
        Vector3 pond = new Vector3(cx + bs * 0.2f, 0.19f, cz + bs * 0.2f);
        Prim(PrimitiveType.Cylinder, null, "Pond edge", pond, new Vector3(9.5f, 0.05f, 9.5f), path);
        Prim(PrimitiveType.Cylinder, null, "Pond", pond + Vector3.up * 0.03f, new Vector3(8.5f, 0.05f, 8.5f), new Color(0.25f, 0.50f, 0.68f));
        foreach (float s in new[] { -1f, 1f })
        {
            Vector3 bench = new Vector3(cx + s * 6f, 0.2f, cz - 2.4f);
            Prim(PrimitiveType.Cube, null, "Bench seat", bench + Vector3.up * 0.45f, new Vector3(2.2f, 0.12f, 0.6f), Door);
            Prim(PrimitiveType.Cube, null, "Bench back", bench + new Vector3(0f, 0.8f, -0.28f), new Vector3(2.2f, 0.5f, 0.1f), Door);
        }

        var rng = new System.Random(scenerySeed);
        for (int placed = 0, tries = 0; placed < 12 && tries < 200; tries++)
        {
            float x = cx + (float)(rng.NextDouble() - 0.5) * inner * 0.9f;
            float z = cz + (float)(rng.NextDouble() - 0.5) * inner * 0.9f;
            if (Mathf.Abs(x - cx) < 3f || Mathf.Abs(z - cz) < 3f) continue;                 // keep paths clear
            if (new Vector2(x - pond.x, z - pond.z).sqrMagnitude < 7f * 7f) continue;         // and the pond
            AddTree(new Vector3(x, 0.17f, z), 3f + (float)rng.NextDouble() * 2.5f, rng);
            placed++;
        }
    }

    void BuildMinimapGeometry()
    {
        minimapRoot = new GameObject("MinimapGeometry").transform;
        float span = spacing * gridCount + 140f;
        Color offRoad = new Color(0.16f, 0.19f, 0.16f);
        Color road = new Color(0.78f, 0.80f, 0.82f);
        Color hatch = new Color(0.42f, 0.10f, 0.10f);

        MiniPrim(PrimitiveType.Cube, "MapGround", new Vector3(0f, 20f, 0f),
            new Vector3(span, 0.2f, span), offRoad);

        float min = coords[0] - roadWidth * 0.5f;
        float max = coords[gridCount - 1] + roadWidth * 0.5f;
        float len = max - min;
        foreach (float c in coords)
        {
            MiniPrim(PrimitiveType.Cube, "MapRoadEW", new Vector3(0f, 21f, c),
                new Vector3(len, 0.1f, roadWidth), road);
            MiniPrim(PrimitiveType.Cube, "MapRoadNS", new Vector3(c, 21f, 0f),
                new Vector3(roadWidth, 0.1f, len), road);
        }

        Color[] colors =
        {
            new Color(0.78f, 0.22f, 0.22f), new Color(0.20f, 0.35f, 0.82f),
            new Color(0.22f, 0.68f, 0.32f), new Color(0.92f, 0.78f, 0.18f),
            new Color(0.57f, 0.29f, 0.72f), new Color(0.92f, 0.48f, 0.16f),
            new Color(0.20f, 0.72f, 0.76f), new Color(0.82f, 0.84f, 0.86f)
        };
        float bs = spacing - roadWidth;
        for (int i = 0; i < gridCount - 1; i++)
        {
            for (int j = 0; j < gridCount - 1; j++)
            {
                float cx = (coords[i] + coords[i + 1]) * 0.5f;
                float cz = (coords[j] + coords[j + 1]) * 0.5f;
                int idx = (i + j * (gridCount - 1)) % colors.Length;
                Color footprint = new Color(colors[idx].r * 0.72f, colors[idx].g * 0.72f, colors[idx].b * 0.72f);
                MiniPrim(PrimitiveType.Cube, "MapBlock", new Vector3(cx, 20.6f, cz),
                    new Vector3(bs, 0.1f, bs), new Color(0.23f, 0.26f, 0.23f));
                MiniPrim(PrimitiveType.Cube, "MapBuilding", new Vector3(cx, 21.2f, cz),
                    new Vector3(bs * 0.72f, 0.1f, bs * 0.72f), footprint);
                for (int h = -1; h <= 1; h++)
                    MiniPrim(PrimitiveType.Cube, "MapRestricted", new Vector3(cx + h * bs * 0.28f, 21.6f, cz),
                        new Vector3(bs * 0.62f, 0.05f, 0.35f), hatch, new Vector3(0f, 45f, 0f));
            }
        }
    }

    TownMinimapCamera BuildMinimap(Transform target)
    {
        var go = new GameObject("MinimapCamera");
        go.transform.position = new Vector3(target.position.x, 120f, target.position.z);
        var cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 110f;
        cam.cullingMask = 1 << TownMinimapCamera.MapLayer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.10f, 0.12f, 0.14f, 1f);
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 400f;
        cam.aspect = 1f;
        var minimap = go.AddComponent<TownMinimapCamera>();
        minimap.Follow = target;
        minimap.MapCamera = cam;
        return minimap;
    }

    void BuildLight()
    {
        var go = new GameObject("Sun");
        var light = go.AddComponent<Light>();
        sun = light;
        light.type = LightType.Directional;
        light.intensity = 1.45f;
        light.color = new Color(1f, 0.96f, 0.88f);
        light.useColorTemperature = false;
        light.shadows = LightShadows.Soft;
        light.shadowResolution = LightShadowResolution.High;
        QualitySettings.shadowDistance = 160f;
        go.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        RenderSettings.ambientLight = new Color(0.6f, 0.64f, 0.7f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.62f, 0.7f, 0.78f);
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 220f;
    }

    TownCarController BuildCar(Vector3 start)
    {
        var go = new GameObject("PlayerVan");
        go.transform.position = start;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.7f, 0f);
        col.size = new Vector3(1.9f, 1.4f, 3.9f);

        Color body = new Color(0.93f, 0.93f, 0.95f);
        Prim(PrimitiveType.Cube, go.transform, "Body", new Vector3(0f, 0.7f, 0f), new Vector3(1.8f, 0.85f, 3.8f), body);
        Prim(PrimitiveType.Cube, go.transform, "Cabin", new Vector3(0f, 1.35f, -0.35f), new Vector3(1.6f, 0.6f, 2.1f), new Color(0.20f, 0.26f, 0.34f));
        Prim(PrimitiveType.Cube, go.transform, "Parcel", new Vector3(0f, 1.75f, 0.2f), new Vector3(0.8f, 0.5f, 0.8f), new Color(0.95f, 0.60f, 0.15f));
        foreach (float sx in new[] { -1f, 1f })
        {
            foreach (float sz in new[] { -1.3f, 1.3f })
                Prim(PrimitiveType.Cylinder, go.transform, "Wheel", new Vector3(sx * 0.92f, 0.38f, sz),
                    new Vector3(0.7f, 0.14f, 0.7f), new Color(0.08f, 0.08f, 0.09f), new Vector3(0f, 0f, 90f));
        }

        var car = go.AddComponent<TownCarController>();
        car.Obstacles = obstacles;
        car.Poles = poles;
        car.RoadCheck = OnRoad;
        car.ResetCar(start, 0f);
        return car;
    }

    List<TownTrafficCar> BuildTraffic()
    {
        var list = new List<TownTrafficCar>();
        int last = gridCount - 1, mid = gridCount / 2;
        // Rectangular loops (x0, z0, x1, z1 as road indices) covering the whole town.
        int[,] loops = { { 1, 1, 3, 3 }, { 0, 0, last, last }, { 0, 0, mid, mid }, { mid, mid, last, last }, { mid, 0, last, mid }, { 0, mid, mid, last } };
        float lane = roadWidth * 0.25f; // centre of the right-hand lane
        Color[] bodies =
        {
            new Color(0.86f, 0.28f, 0.24f), new Color(0.24f, 0.44f, 0.82f),
            new Color(0.92f, 0.72f, 0.20f), new Color(0.36f, 0.70f, 0.42f),
            new Color(0.62f, 0.36f, 0.78f), new Color(0.95f, 0.95f, 0.95f)
        };
        const int carCount = 12; // Hard uses all of them; Easy/Medium show fewer (TownMissionManager.trafficCount)
        for (int i = 0; i < carCount; i++)
        {
            int l = i % loops.GetLength(0);
            bool clockwise = (i / loops.GetLength(0)) % 2 == 1;
            // Counter-clockwise loops keep right by driving on the outside, clockwise loops on the inside.
            float o = clockwise ? lane : -lane;
            float x0 = coords[loops[l, 0]] + o, z0 = coords[loops[l, 1]] + o;
            float x1 = coords[loops[l, 2]] - o, z1 = coords[loops[l, 3]] - o;
            var waypoints = new[]
            {
                // y = road surface (roads are 0.08 thick, centred on 0), so the wheels touch the asphalt.
                new Vector3(x0, 0.04f, z0), new Vector3(x1, 0.04f, z0),
                new Vector3(x1, 0.04f, z1), new Vector3(x0, 0.04f, z1)
            };
            if (clockwise) System.Array.Reverse(waypoints);

            var go = new GameObject("TrafficVan");
            Prim(PrimitiveType.Cube, go.transform, "Body", new Vector3(0f, 0.65f, 0f),
                new Vector3(1.7f, 0.8f, 3.5f), bodies[i % bodies.Length]);
            Prim(PrimitiveType.Cube, go.transform, "Cabin", new Vector3(0f, 1.25f, -0.3f),
                new Vector3(1.5f, 0.55f, 1.9f), new Color(0.22f, 0.27f, 0.34f));
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float sz in new[] { -1.3f, 1.3f })
                    Prim(PrimitiveType.Cylinder, go.transform, "Wheel", new Vector3(sx * 0.88f, 0.38f, sz),
                        new Vector3(0.7f, 0.14f, 0.7f), new Color(0.08f, 0.08f, 0.09f), new Vector3(0f, 0f, 90f));
            }
            var car = go.AddComponent<TownTrafficCar>();
            car.Configure(waypoints, 6.5f + (i % 4) * 0.8f, i * 37f);
            list.Add(car);
        }
        return list;
    }

    bool OnRoad(Vector3 p)
    {
        foreach (float c in coords)
            if (Mathf.Abs(p.x - c) <= roadWidth * 0.5f || Mathf.Abs(p.z - c) <= roadWidth * 0.5f)
                return true;
        return false;
    }

    void SetupCamera(Transform target)
    {
        var go = new GameObject("TownCamera");
        go.tag = "MainCamera";
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = 62f;
        cam.cullingMask = ~(1 << TownMinimapCamera.MapLayer);
        go.AddComponent<AudioListener>();
        var follow = go.AddComponent<CameraFollow>();
        follow.target = target;
        follow.offset = new Vector3(0f, 4.6f, -10f);
        follow.lookAhead = 8f;
        follow.lookHeight = 1.2f;
        follow.baseFov = 62f;
        follow.maxSpeedFov = 68f;
        follow.Snap();
        RealisticLook.Apply(cam, sun, false); // same sunlight, sky ambient and colour grading as Level 1; keeps this level's own fog
    }

    List<Transform> BuildTargetMarkers()
    {
        var markers = new List<Transform>();
        for (int i = 0; i < 8; i++)
        {
            var root = new GameObject("TargetMarker");
            Prim(PrimitiveType.Cylinder, root.transform, "Disc", new Vector3(0f, 0.08f, 0f),
                new Vector3(2.2f, 0.16f, 2.2f), Color.white);
            root.SetActive(false);
            markers.Add(root.transform);
        }
        return markers;
    }
}

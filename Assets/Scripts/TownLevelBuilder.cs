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

    void BuildTerrain()
    {
        float span = spacing * gridCount + 140f;
        var go = Terrain.CreateTerrainGameObject(new TerrainData());
        go.name = "Terrain";
        var terrain = go.GetComponent<Terrain>();
        var terrainMat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
        if (terrainMat != null)
        {
            terrainMat.color = new Color(0.27f, 0.36f, 0.23f);
            if (terrainMat.HasProperty("_BaseColor")) terrainMat.SetColor("_BaseColor", new Color(0.27f, 0.36f, 0.23f));
            terrain.materialTemplate = terrainMat;
        }
        var data = terrain.terrainData;
        data.size = new Vector3(span, 1f, span);
        data.heightmapResolution = 33;
        var heights = new float[33, 33];
        for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++)
                heights[z, x] = 0.5f;
        data.SetHeights(0, 0, heights);
        go.transform.position = new Vector3(-span * 0.5f, -0.5f, -span * 0.5f);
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
                Prim(PrimitiveType.Cube, null, "Marking", new Vector3(d, 0.06f, c), new Vector3(4f, 0.02f, 0.16f), line);
                Prim(PrimitiveType.Cube, null, "Marking", new Vector3(c, 0.06f, d), new Vector3(0.16f, 0.02f, 4f), line);
            }
        }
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

        for (int i = 0; i < gridCount - 1; i++)
        {
            for (int j = 0; j < gridCount - 1; j++)
            {
                float cx = (coords[i] + coords[i + 1]) * 0.5f;
                float cz = (coords[j] + coords[j + 1]) * 0.5f;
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
                Vector3 size = new Vector3(bs * 0.72f, 4.4f, bs * 0.72f);

                Prim(PrimitiveType.Cube, null, label, new Vector3(cx, 2.2f, cz), size, color);
                Prim(PrimitiveType.Cube, null, label + " roof", new Vector3(cx, 4.55f, cz),
                    new Vector3(size.x * 1.08f, 0.4f, size.z * 1.08f),
                    new Color(color.r * 0.65f, color.g * 0.65f, color.b * 0.65f));

                Vector3 point = new Vector3(cx, 0.5f, cz - bs * 0.5f - 1f);
                addresses.Add(new TownAddress
                {
                    Label = label,
                    Street = street,
                    Color = color,
                    Point = point,
                    IsShop = shop
                });
                obstacles.Add(new Bounds(new Vector3(cx, 2.2f, cz), size));
            }
        }
    }

    void BuildPark(float cx, float cz, float bs)
    {
        parkBounds = new Vector4(cx - bs * 0.47f, cz - bs * 0.47f, cx + bs * 0.47f, cz + bs * 0.47f);
        Prim(PrimitiveType.Cube, null, "Park", new Vector3(cx, 0.04f, cz),
            new Vector3(bs * 0.94f, 0.08f, bs * 0.94f), new Color(0.20f, 0.45f, 0.20f));
        var rng = new System.Random(scenerySeed);
        for (int i = 0; i < 9; i++)
        {
            float x = cx + (float)(rng.NextDouble() - 0.5) * bs * 0.7f;
            float z = cz + (float)(rng.NextDouble() - 0.5) * bs * 0.7f;
            float h = 2.5f + (float)rng.NextDouble() * 2f;
            Prim(PrimitiveType.Cylinder, null, "Tree trunk", new Vector3(x, h * 0.4f, z),
                new Vector3(0.35f, h * 0.4f, 0.35f), new Color(0.36f, 0.25f, 0.14f));
            Prim(PrimitiveType.Sphere, null, "Tree top", new Vector3(x, h, z),
                new Vector3(2.6f, 2.8f, 2.6f), new Color(0.16f, 0.40f, 0.18f));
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
                new Vector3(x0, 0.5f, z0), new Vector3(x1, 0.5f, z0),
                new Vector3(x1, 0.5f, z1), new Vector3(x0, 0.5f, z1)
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

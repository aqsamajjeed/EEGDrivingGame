using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ONE-CLICK LEVEL: put this on an empty GameObject in a scene and press Play.
/// It builds the highway, scenery, checkpoint, player car, camera, traffic
/// system, game manager, HUD and data logger automatically.
///
/// Optional: drag your own car models into "Player Car Model" / "Traffic Car Models".
/// </summary>
public class HighwayLevelBuilder : MonoBehaviour
{
    [Header("Road")]
    public int laneCount = 3;
    public float laneWidth = 3.6f;
    public float shoulderWidth = 1.2f;
    [Tooltip("Total road length in metres. Must be longer than the checkpoint distance + ~350 m.")]
    public float roadLength = 3000f;

    [Header("Road shape (same seed = same road every time)")]
    public int roadSeed = 7;
    [Range(0f, 1f), Tooltip("0 = dead straight, 1 = lots of tight bends")]
    public float curviness = 0.6f;
    [Range(0f, 1f), Tooltip("0 = flat, 1 = strong uphill/downhill sections")]
    public float hilliness = 0.5f;
    [Tooltip("Tightest bend radius in metres (smaller = sharper bends)")]
    public float minCurveRadius = 180f;
    public float maxCurveRadius = 500f;

    [Header("Environment")]
    [Tooltip("Hills, valleys and mountains around the road (Unity Terrain)")]
    public bool buildTerrain = true;
    [Tooltip("Height of the hills next to the road (mountains in the distance are ~3x this)")]
    public float hillHeight = 35f;
    [Tooltip("Trees, rocks and road signs")]
    public bool buildScenery = true;
    [Range(0f, 2f)] public float treeDensity = 1f;
    public bool useFog = true;
    [Tooltip("Warm sunlight, soft shadows, haze and film-like colour grading (URP)")]
    public bool realisticLighting = true;
    [Tooltip("Grass tufts on the ground near the road")]
    public bool grassDetails = true;

    [Header("Optional: real photo textures & tree models (leave empty = built-in ones)")]
    [Tooltip("Free CC0 textures: polyhaven.com/textures (download the 'Diffuse' / 'Color' JPG, 1K or 2K)")]
    public Texture2D grassTexture;
    public Texture2D dryGrassTexture;
    public Texture2D gravelTexture;
    public Texture2D rockTexture;
    public Texture2D asphaltTexture;
    [Tooltip("Tree prefabs from any tree pack (e.g. Unity's free 'Terrain Sample Asset Pack'). Placed as terrain trees.")]
    public GameObject[] treePrefabs;
    public Color roadColor = new Color(0.22f, 0.22f, 0.24f);
    public Color grassColor = new Color(0.32f, 0.52f, 0.26f);
    public Color playerColor = new Color(0.10f, 0.45f, 0.95f);

    [Header("Optional: your own car models (leave empty for simple block cars)")]
    public GameObject playerCarModel;
    public GameObject[] trafficCarModels;
    [Tooltip("Set to 180 if your models face backwards")]
    public float modelYawOffset = 0f;
    [Tooltip("Resize models to a normal car length automatically")]
    public bool autoScaleModels = true;

    [Header("Session defaults")]
    public DifficultyLevel startingDifficulty = DifficultyLevel.Medium;
    public string defaultParticipantId = "P01";
    [Tooltip("Used when the Custom difficulty is selected. Edit these values to test settings without touching code.")]
    public DifficultySettings customSettings = new DifficultySettings { label = "Custom" };
    [Tooltip("0 = different traffic every attempt. Any other number = the same traffic pattern every attempt.")]
    public int trafficSeed = 0;
    [Tooltip("F1/F2/F3 switch difficulty live during a mission (to demo the adaptive hook)")]
    public bool debugHotkeys = true;

    // ---- geometry helpers used by other scripts (all in ROAD coordinates: d = sideways, s = along the road)
    public RoadPath Path { get; private set; }
    public float LanesHalfWidth => laneCount * laneWidth * 0.5f;
    public float RoadHalfWidth => LanesHalfWidth + shoulderWidth;
    public float RoadStartZ => -60f;
    public float RoadEndZ => roadLength;
    public float LaneCenterX(int lane) => -LanesHalfWidth + laneWidth * (lane + 0.5f);
    public int LaneAtX(float x) => Mathf.Clamp(Mathf.FloorToInt((x + LanesHalfWidth) / laneWidth), 0, laneCount - 1);

    /// <summary>Puts an object on the road centre at distance s, facing along the road.</summary>
    public void PlaceOnRoad(Transform t, float s)
    {
        t.SetPositionAndRotation(Path.Point(s, 0f), Path.Rotation(s));
    }

    static readonly Vector3 SpawnHoldPosition = new Vector3(0f, -100f, 0f);

    static readonly Color[] CarColors =
    {
        new Color(0.85f, 0.15f, 0.15f), new Color(0.95f, 0.95f, 0.95f), new Color(0.15f, 0.15f, 0.17f),
        new Color(0.70f, 0.72f, 0.75f), new Color(0.95f, 0.75f, 0.15f), new Color(0.20f, 0.55f, 0.30f),
        new Color(0.55f, 0.25f, 0.60f), new Color(0.90f, 0.45f, 0.15f), new Color(0.35f, 0.30f, 0.25f),
    };
    static readonly Color Glass = new Color(0.12f, 0.16f, 0.22f);
    static readonly Color Tyre = new Color(0.08f, 0.08f, 0.08f);
    static readonly Color TailLight = new Color(0.9f, 0.05f, 0.05f);

    Material baseMaterial;
    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();

    // terrain data kept for placing trees
    Terrain terrain;
    float[] roadDist;
    int gridRes;
    float gridOX, gridOZ, gridCell;

    void Awake()
    {
        Build();
    }

    void Build()
    {
        CacheBaseMaterial();
        Path = new RoadPath(-100f, roadLength + 300f, roadSeed, curviness, hilliness, minCurveRadius, maxCurveRadius);

        if (useFog)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 220f;
            RenderSettings.fogEndDistance = 1100f;
            RenderSettings.fogColor = new Color(0.72f, 0.79f, 0.86f);
        }
        if (Object.FindAnyObjectByType<Light>() == null)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        }

        Transform scenery = new GameObject("Scenery").transform;
        if (buildTerrain) BuildTerrain(scenery);
        else BuildFlatGround(scenery);
        BuildRoad(scenery);
        if (buildScenery)
        {
            BuildVegetation(scenery);
            BuildCurveSigns(scenery);
        }

        Transform checkpoint = BuildCheckpoint();
        PlaceOnRoad(checkpoint, 2000f);

        // start position in road coordinates: x = sideways (d), z = distance along the road (s)
        Vector3 start = new Vector3(LaneCenterX(laneCount / 2), 0f, 0f);
        PlayerCarController player = BuildPlayer(start);
        CameraFollow cam = SetupCamera(player);
        if (realisticLighting)
        {
            Light sunLight = RenderSettings.sun;
            if (sunLight == null) sunLight = Object.FindAnyObjectByType<Light>();
            RealisticLook.Apply(cam.GetComponent<Camera>(), sunLight, useFog);
        }

        var systems = new GameObject("GameSystems");
        var telemetry = systems.AddComponent<TelemetryLogger>();
        var spawner = systems.AddComponent<TrafficSpawner>();
        var gm = systems.AddComponent<GameManager>();
        systems.AddComponent<HUD>();

        spawner.Initialize(this, player);
        gm.selectedLevel = startingDifficulty;
        gm.participantId = defaultParticipantId;
        gm.customSettings = customSettings;
        gm.trafficSeed = trafficSeed;
        gm.debugHotkeys = debugHotkeys;
        gm.Initialize(this, player, spawner, telemetry, checkpoint, cam, start);
    }

    // ------------------------------------------------------------- materials

    void CacheBaseMaterial()
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        baseMaterial = tmp.GetComponent<Renderer>().sharedMaterial; // the render pipeline's default material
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

    Material TexMat(Texture2D tex, Color tint)
    {
        var m = new Material(baseMaterial) { color = tint, mainTexture = tex };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        return m;
    }

    Mesh PrimitiveMesh(PrimitiveType type)
    {
        var tmp = GameObject.CreatePrimitive(type);
        var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(tmp);
        return mesh;
    }

    GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 scale, Color color,
                    Vector3 euler = default(Vector3))
    {
        var go = GameObject.CreatePrimitive(type);
        DestroyImmediate(go.GetComponent<Collider>()); // visuals only; gameplay uses its own colliders
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = Mat(color);
        return go;
    }

    // ------------------------------------------------------------------ world

    static float SmoothRange(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    void BuildFlatGround(Transform root)
    {
        Path.GetBounds(out float minX, out float maxX, out float minZ, out float maxZ, out _, out _);
        float size = Mathf.Max(maxX - minX, maxZ - minZ) + 1500f;
        Prim(PrimitiveType.Cube, root, "Ground", new Vector3((minX + maxX) * 0.5f, -0.6f, (minZ + maxZ) * 0.5f),
             new Vector3(size, 0.4f, size), grassColor);
    }

    /// <summary>Unity Terrain: flat next to the road, rolling hills further out, mountains in the distance.</summary>
    void BuildTerrain(Transform root)
    {
        Path.GetBounds(out float minX, out float maxX, out float minZ, out float maxZ, out _, out _);
        float size = Mathf.Max(maxX - minX, maxZ - minZ) + 1600f;
        int res = 1025;
        float cell = size / (res - 1);
        float ox = (minX + maxX) * 0.5f - size * 0.5f;
        float oz = (minZ + maxZ) * 0.5f - size * 0.5f;
        float hw = RoadHalfWidth;

        // 1. distance from every terrain point to the road centre line (+ road height there)
        var dist = new float[res * res];
        var roadY = new float[res * res];
        for (int i = 0; i < dist.Length; i++) dist[i] = 1e9f;
        const float reach = 110f;
        int rc = Mathf.CeilToInt(reach / cell);
        float meanY = 0f;
        for (int k = 0; k < Path.SampleCount; k++)
        {
            Vector3 c = Path.SampleCentre(k);
            meanY += c.y;
            int ci = Mathf.RoundToInt((c.x - ox) / cell), cj = Mathf.RoundToInt((c.z - oz) / cell);
            for (int j = Mathf.Max(0, cj - rc); j <= Mathf.Min(res - 1, cj + rc); j++)
            {
                float dz = oz + j * cell - c.z;
                for (int i = Mathf.Max(0, ci - rc); i <= Mathf.Min(res - 1, ci + rc); i++)
                {
                    float dx = ox + i * cell - c.x;
                    float dd = dx * dx + dz * dz;
                    if (dd > reach * reach) continue;
                    int idx = j * res + i;
                    float d = Mathf.Sqrt(dd);
                    if (d < dist[idx]) { dist[idx] = d; roadY[idx] = c.y; }
                }
            }
        }
        meanY /= Path.SampleCount;

        // 2. heights
        var rnd = new System.Random(roadSeed * 17 + 3);
        float nx = (float)rnd.NextDouble() * 1000f, nz = (float)rnd.NextDouble() * 1000f;
        var h = new float[res * res];
        float hMin = float.MaxValue, hMax = float.MinValue;
        for (int j = 0; j < res; j++)
        {
            for (int i = 0; i < res; i++)
            {
                int idx = j * res + i;
                float x = ox + i * cell, z = oz + j * cell, dd = dist[idx];
                float ry = dd < 1e8f ? roadY[idx] : meanY;
                float baseH = Mathf.Lerp(ry, meanY, SmoothRange(40f, 105f, dd));
                float hillW = SmoothRange(hw + 2.5f, hw + 55f, dd);
                float farW = SmoothRange(120f, 650f, dd);

                float n = 0f, amp = 1f, fq = 0.0045f, tot = 0f;
                for (int o = 0; o < 4; o++)
                {
                    n += amp * Mathf.PerlinNoise(x * fq + nx, z * fq + nz);
                    tot += amp; amp *= 0.5f; fq *= 2.1f;
                }
                n /= tot;
                float hills = (n - 0.42f) * hillHeight * 1.6f;
                if (hills < 0f) hills *= 0.4f;
                float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.0016f + nx * 0.5f, z * 0.0016f + nz * 0.5f) * 2f - 1f);
                float mountains = farW * ridge * ridge * hillHeight * 3.2f;

                float v = baseH - 0.35f + hillW * hills + mountains;
                h[idx] = v;
                if (v < hMin) hMin = v;
                if (v > hMax) hMax = v;
            }
        }
        hMin -= 1f;
        float range = Mathf.Max(5f, hMax - hMin + 1f);

        var data = new TerrainData();
        data.heightmapResolution = res;
        data.size = new Vector3(size, range, size);
        var hm = new float[res, res];
        for (int j = 0; j < res; j++)
            for (int i = 0; i < res; i++)
                hm[j, i] = (h[j * res + i] - hMin) / range;
        data.SetHeights(0, 0, hm);

        // 3. ground textures: grass, dry grass, gravel shoulder, rock on steep slopes
        Texture2D grass = grassTexture != null ? grassTexture : ProcAssets.NoiseTexture(new Color(0.26f, 0.42f, 0.17f), new Color(0.36f, 0.52f, 0.22f), 11, 0.07f);
        Texture2D dry = dryGrassTexture != null ? dryGrassTexture : ProcAssets.NoiseTexture(new Color(0.48f, 0.47f, 0.25f), new Color(0.38f, 0.44f, 0.20f), 12, 0.07f);
        Texture2D gravel = gravelTexture != null ? gravelTexture : ProcAssets.NoiseTexture(new Color(0.42f, 0.39f, 0.34f), new Color(0.55f, 0.52f, 0.46f), 13, 0.12f);
        Texture2D rock = rockTexture != null ? rockTexture : ProcAssets.NoiseTexture(new Color(0.40f, 0.39f, 0.38f), new Color(0.56f, 0.55f, 0.53f), 14, 0.10f);
        TerrainLayer Layer(Texture2D t, float tile) => new TerrainLayer { diffuseTexture = t, tileSize = new Vector2(tile, tile) };
        data.terrainLayers = new[] { Layer(grass, 8f), Layer(dry, 11f), Layer(gravel, 4f), Layer(rock, 9f) };

        data.alphamapResolution = 512;
        int ar = data.alphamapResolution;
        var alpha = new float[ar, ar, 4];
        for (int aj = 0; aj < ar; aj++)
        {
            for (int ai = 0; ai < ar; ai++)
            {
                float u = ai / (float)(ar - 1), w = aj / (float)(ar - 1);
                int hi = Mathf.RoundToInt(u * (res - 1)), hj = Mathf.RoundToInt(w * (res - 1));
                float dd = dist[hj * res + hi];
                float steep = data.GetSteepness(u, w);
                float gv = 1f - SmoothRange(hw + 0.5f, hw + 6f, dd);
                float rk = SmoothRange(24f, 36f, steep) * (1f - gv);
                float dr = SmoothRange(0.45f, 0.7f, Mathf.PerlinNoise(ai * 0.025f + nx, aj * 0.025f + nz));
                float rest = Mathf.Max(0f, 1f - gv - rk);
                alpha[aj, ai, 0] = rest * (1f - dr);
                alpha[aj, ai, 1] = rest * dr;
                alpha[aj, ai, 2] = gv;
                alpha[aj, ai, 3] = rk;
            }
        }
        data.SetAlphamaps(0, 0, alpha);

        // 4. grass tufts on grassy ground (not on gravel, rock or the road)
        if (grassDetails)
        {
            int dres = 1024;
            data.SetDetailResolution(dres, 16);
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = ProcAssets.GrassTuftTexture(5),
                    renderMode = DetailRenderMode.GrassBillboard,
                    usePrototypeMesh = false,
                    minWidth = 0.6f, maxWidth = 1.2f, minHeight = 0.35f, maxHeight = 0.85f,
                    noiseSpread = 0.35f,
                    healthyColor = new Color(0.55f, 0.70f, 0.35f),
                    dryColor = new Color(0.75f, 0.70f, 0.42f)
                }
            };
            var grassLayer = new int[dres, dres];
            for (int dj = 0; dj < dres; dj++)
            {
                for (int di = 0; di < dres; di++)
                {
                    float u = di / (float)(dres - 1), w = dj / (float)(dres - 1);
                    float dd = dist[Mathf.RoundToInt(w * (res - 1)) * res + Mathf.RoundToInt(u * (res - 1))];
                    if (dd < hw + 2.5f) continue;
                    int ai = Mathf.RoundToInt(u * (ar - 1)), aj = Mathf.RoundToInt(w * (ar - 1));
                    float g = alpha[aj, ai, 0] + alpha[aj, ai, 1] * 0.7f;
                    float patch = Mathf.PerlinNoise(di * 0.05f + nx, dj * 0.05f + nz);
                    grassLayer[dj, di] = Mathf.RoundToInt(g * Mathf.Lerp(2f, 14f, patch));
                }
            }
            data.SetDetailLayer(0, 0, 0, grassLayer);
        }

        var tgo = Terrain.CreateTerrainGameObject(data);
        tgo.name = "Terrain";
        tgo.transform.SetParent(root, true);
        tgo.transform.position = new Vector3(ox, hMin, oz);
        terrain = tgo.GetComponent<Terrain>();
        terrain.heightmapPixelError = 2f;
        terrain.basemapDistance = 600f;
        terrain.drawTreesAndFoliage = true;
        terrain.detailObjectDistance = 110f;
        terrain.detailObjectDensity = 1f;
        terrain.treeDistance = 2000f;
        terrain.treeBillboardDistance = 250f;
        Shader ts = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (ts == null) ts = Shader.Find("Nature/Terrain/Standard");
        if (ts != null) terrain.materialTemplate = new Material(ts);

        roadDist = dist; gridRes = res; gridOX = ox; gridOZ = oz; gridCell = cell;
    }

    /// <summary>Horizontal distance from a world point to the road centre line (large if far away / unknown).</summary>
    float DistanceToRoad(Vector3 p)
    {
        if (roadDist == null) return 1e9f;
        int i = Mathf.RoundToInt((p.x - gridOX) / gridCell), j = Mathf.RoundToInt((p.z - gridOZ) / gridCell);
        if (i < 0 || j < 0 || i >= gridRes || j >= gridRes) return 1e9f;
        return roadDist[j * gridRes + i];
    }

    float GroundY(Vector3 p)
    {
        if (terrain != null) return terrain.SampleHeight(p) + terrain.transform.position.y;
        return -0.4f;
    }

    void BuildRoad(Transform root)
    {
        float s0 = Path.StartS, s1 = Path.EndS;
        float hw = RoadHalfWidth;
        Color white = new Color(0.93f, 0.93f, 0.90f);
        Color barrier = new Color(0.66f, 0.68f, 0.70f);

        // asphalt
        var asphalt = new MeshBuilder(true);
        asphalt.AddRibbon(Path, s0, s1, -hw, 0f, hw, 0f, 7f);
        Texture2D asphaltTex = asphaltTexture != null ? asphaltTexture : ProcAssets.NoiseTexture(new Color(0.19f, 0.19f, 0.20f), new Color(0.27f, 0.27f, 0.28f), 21, 0.09f);
        asphalt.Build("Road", root, TexMat(asphaltTex, Color.white));

        // gravel shoulder + embankment sloping down into the terrain
        var bank = new MeshBuilder(true);
        foreach (float side in new[] { -1f, 1f })
        {
            if (side < 0f)
            {
                bank.AddRibbon(Path, s0, s1, -hw - 2.2f, -1.4f, -hw - 0.7f, -0.03f, 4f);
                bank.AddRibbon(Path, s0, s1, -hw - 0.7f, -0.03f, -hw, -0.01f, 4f);
            }
            else
            {
                bank.AddRibbon(Path, s0, s1, hw, -0.01f, hw + 0.7f, -0.03f, 4f);
                bank.AddRibbon(Path, s0, s1, hw + 0.7f, -0.03f, hw + 2.2f, -1.4f, 4f);
            }
        }
        Texture2D gravelTex = ProcAssets.NoiseTexture(new Color(0.40f, 0.37f, 0.32f), new Color(0.52f, 0.49f, 0.43f), 22, 0.12f);
        bank.Build("Shoulder", root, TexMat(gravelTex, Color.white));

        // road markings: solid edge lines + dashed lane lines
        var lines = new MeshBuilder(true);
        float e = LanesHalfWidth + 0.1f;
        lines.AddRibbon(Path, s0, s1, -e - 0.075f, 0.015f, -e + 0.075f, 0.015f, 4f);
        lines.AddRibbon(Path, s0, s1, e - 0.075f, 0.015f, e + 0.075f, 0.015f, 4f);
        for (int i = 1; i < laneCount; i++)
        {
            float d = -LanesHalfWidth + i * laneWidth;
            for (float s = s0; s < s1 - 4f; s += 12f)
                lines.AddRibbon(Path, s, s + 4f, d - 0.075f, 0.015f, d + 0.075f, 0.015f, 4f);
        }
        lines.Build("RoadLines", root, Mat(white), false);

        // crash barriers: a rail (thin box) + posts every 4 m
        var rail = new MeshBuilder(true);
        const float lo = 0.45f, hi = 0.8f, th = 0.08f;
        float D = hw + 0.35f;
        // right side (inner face looks towards the road)
        rail.AddRibbon(Path, s0, s1, D, lo, D, hi, 4f);
        rail.AddRibbon(Path, s0, s1, D + th, hi, D + th, lo, 4f);
        rail.AddRibbon(Path, s0, s1, D, hi, D + th, hi, 4f);
        // left side
        rail.AddRibbon(Path, s0, s1, -D, hi, -D, lo, 4f);
        rail.AddRibbon(Path, s0, s1, -D - th, lo, -D - th, hi, 4f);
        rail.AddRibbon(Path, s0, s1, -D - th, hi, -D, hi, 4f);
        Mesh cube = PrimitiveMesh(PrimitiveType.Cube);
        for (float s = s0; s < s1; s += 4f)
        {
            Quaternion r = Path.Rotation(s);
            foreach (float side in new[] { -1f, 1f })
                rail.AddMesh(cube, Matrix4x4.TRS(Path.Point(s, side * (D + th + 0.07f), 0.05f), r, new Vector3(0.12f, 1.7f, 0.12f)));
        }
        rail.Build("CrashBarriers", root, Mat(barrier));
    }

    void BuildVegetation(Transform root)
    {
        var rnd = new System.Random(roadSeed * 31 + 5);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        float hw = RoadHalfWidth;

        Mesh cyl = PrimitiveMesh(PrimitiveType.Cylinder);
        Mesh sphere = PrimitiveMesh(PrimitiveType.Sphere);
        Mesh cone = ProcAssets.Cone(9);

        var trunks = new MeshBuilder();
        var pinesA = new MeshBuilder();
        var pinesB = new MeshBuilder();
        var leafy = new MeshBuilder();
        var rocks = new MeshBuilder();

        // Real tree models (if provided) are placed as Terrain trees (fast, with automatic billboards far away)
        GameObject[] prefabs = System.Array.FindAll(treePrefabs ?? new GameObject[0], g => g != null);
        bool usePrefabs = prefabs.Length > 0 && terrain != null;
        var instances = new List<TreeInstance>();
        Vector3 tPos = terrain != null ? terrain.transform.position : Vector3.zero;
        Vector3 tSize = terrain != null ? terrain.terrainData.size : Vector3.one;

        void Tree(Vector3 p)
        {
            if (DistanceToRoad(p) < hw + 9f) return;
            if (usePrefabs)
            {
                float sc = R(0.8f, 1.3f);
                instances.Add(new TreeInstance
                {
                    position = new Vector3((p.x - tPos.x) / tSize.x, 0f, (p.z - tPos.z) / tSize.z),
                    prototypeIndex = rnd.Next(prefabs.Length),
                    widthScale = sc, heightScale = sc,
                    rotation = R(0f, Mathf.PI * 2f),
                    color = new Color32(255, 255, 255, 255),
                    lightmapColor = new Color32(255, 255, 255, 255)
                });
                return;
            }
            p.y = GroundY(p) - 0.2f;
            Quaternion yaw = Quaternion.Euler(0f, R(0f, 360f), 0f);
            if (rnd.NextDouble() < 0.7)
            {
                float h = R(7f, 15f);
                trunks.AddMesh(cyl, Matrix4x4.TRS(p + Vector3.up * h * 0.15f, yaw, new Vector3(0.4f, h * 0.15f, 0.4f)));
                var pine = rnd.NextDouble() < 0.5 ? pinesA : pinesB;
                for (int t = 0; t < 3; t++)
                {
                    float y0 = h * (0.18f + t * 0.22f);
                    float th = h * (0.48f - t * 0.08f);
                    float wd = h * (0.42f - t * 0.1f);
                    pine.AddMesh(cone, Matrix4x4.TRS(p + Vector3.up * y0, yaw, new Vector3(wd, th, wd)));
                }
            }
            else
            {
                float h = R(3f, 5f), c = R(4f, 7f);
                trunks.AddMesh(cyl, Matrix4x4.TRS(p + Vector3.up * h * 0.5f, yaw, new Vector3(0.45f, h * 0.5f, 0.45f)));
                leafy.AddMesh(sphere, Matrix4x4.TRS(p + Vector3.up * (h + c * 0.3f), yaw, new Vector3(c, c * 0.85f, c)));
            }
        }

        // forest strips along the road (what the player actually sees)
        for (float s = Path.StartS; s < Path.EndS; s += 7f / Mathf.Max(0.1f, treeDensity))
        {
            foreach (float side in new[] { -1f, 1f })
            {
                if (rnd.NextDouble() < 0.25) continue;
                float off = hw + 11f + Mathf.Pow((float)rnd.NextDouble(), 1.6f) * 170f;
                Tree(Path.Point(s + R(-3f, 3f), side * off));
            }
        }

        // scattered trees further away
        Path.GetBounds(out float minX, out float maxX, out float minZ, out float maxZ, out _, out _);
        int far = Mathf.RoundToInt(1400 * treeDensity);
        for (int k = 0; k < far; k++)
            Tree(new Vector3(R(minX - 600f, maxX + 600f), 0f, R(minZ - 400f, maxZ + 400f)));

        // rocks near the road
        for (int k = 0; k < 160; k++)
        {
            float s = R(Path.StartS, Path.EndS);
            float d = (rnd.NextDouble() < 0.5 ? -1f : 1f) * (hw + R(6f, 40f));
            Vector3 p = Path.Point(s, d);
            if (DistanceToRoad(p) < hw + 5f) continue;
            p.y = GroundY(p);
            float sc = R(0.8f, 3.2f);
            rocks.AddMesh(sphere, Matrix4x4.TRS(p, Quaternion.Euler(R(0, 360), R(0, 360), R(0, 360)), new Vector3(sc * 1.3f, sc * 0.7f, sc)));
        }

        if (usePrefabs)
        {
            var protos = new TreePrototype[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++) protos[i] = new TreePrototype { prefab = prefabs[i] };
            terrain.terrainData.treePrototypes = protos;
            terrain.terrainData.SetTreeInstances(instances.ToArray(), true);
        }

        trunks.Build("TreeTrunks", root, Mat(new Color(0.36f, 0.25f, 0.16f)));
        pinesA.Build("PineTrees", root, Mat(new Color(0.12f, 0.30f, 0.16f)));
        pinesB.Build("PineTrees2", root, Mat(new Color(0.16f, 0.36f, 0.18f)));
        leafy.Build("LeafyTrees", root, Mat(new Color(0.27f, 0.47f, 0.20f)));
        rocks.Build("Rocks", root, Mat(new Color(0.47f, 0.46f, 0.44f)));
    }

    /// <summary>Yellow chevron warning signs on the outside of every bend.</summary>
    void BuildCurveSigns(Transform root)
    {
        Mesh cube = PrimitiveMesh(PrimitiveType.Cube);
        var posts = new MeshBuilder();
        var boards = new MeshBuilder();
        var arrows = new MeshBuilder();
        float D = RoadHalfWidth + 1.6f;
        float last = -1000f;
        for (float s = Path.StartS + 50f; s < Path.EndS; s += 2f)
        {
            float k = Path.CurvatureAt(s);
            if (Mathf.Abs(k) < 1f / 900f || s - last < 32f) continue;
            last = s;
            float side = k > 0f ? -1f : 1f; // outside of the bend
            Quaternion r = Quaternion.Euler(0f, Path.HeadingAt(s) * Mathf.Rad2Deg, 0f);
            Vector3 b = Path.Point(s, side * D);
            posts.AddMesh(cube, Matrix4x4.TRS(b + Vector3.up * 0.6f, r, new Vector3(0.1f, 2.6f, 0.1f)));
            boards.AddMesh(cube, Matrix4x4.TRS(b + Vector3.up * 1.75f, r, new Vector3(0.9f, 0.75f, 0.05f)));
            // chevron ">" pointing in the direction of the bend
            float dir = k > 0f ? 1f : -1f;
            foreach (float up in new[] { -1f, 1f })
            {
                Quaternion tilt = r * Quaternion.Euler(0f, 0f, up * dir * 40f);
                Vector3 c = b + Vector3.up * (1.75f + up * 0.13f) + r * new Vector3(0f, 0f, -0.04f);
                arrows.AddMesh(cube, Matrix4x4.TRS(c, tilt, new Vector3(0.45f, 0.11f, 0.03f)));
            }
        }
        posts.Build("SignPosts", root, Mat(new Color(0.5f, 0.5f, 0.52f)));
        boards.Build("CurveSigns", root, Mat(new Color(1f, 0.82f, 0.1f)));
        arrows.Build("CurveSignArrows", root, Mat(new Color(0.06f, 0.06f, 0.06f)), false);
    }

    Transform BuildCheckpoint()
    {
        var root = new GameObject("Checkpoint").transform;
        float hw = RoadHalfWidth;
        Color yellow = new Color(1f, 0.8f, 0.1f);
        Color black = new Color(0.08f, 0.08f, 0.08f);
        Color white = Color.white;

        Prim(PrimitiveType.Cube, root, "PostL", new Vector3(-hw - 0.8f, 3.5f, 0f), new Vector3(0.6f, 7f, 0.6f), yellow);
        Prim(PrimitiveType.Cube, root, "PostR", new Vector3(hw + 0.8f, 3.5f, 0f), new Vector3(0.6f, 7f, 0.6f), yellow);

        int n = 12;
        float span = hw * 2f + 2.2f;
        float bw = span / n;
        for (int i = 0; i < n; i++)
            for (int row = 0; row < 2; row++)
                Prim(PrimitiveType.Cube, root, "Banner", new Vector3(-span * 0.5f + bw * (i + 0.5f), 6.2f + row * 0.6f, 0f),
                     new Vector3(bw, 0.6f, 0.3f), (i + row) % 2 == 0 ? black : white);

        int m = Mathf.CeilToInt(hw * 2f);
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < m; i++)
                Prim(PrimitiveType.Cube, root, "FinishLine", new Vector3(-hw + 0.5f + i, 0.01f, row - 0.5f),
                     new Vector3(1f, 0.02f, 1f), (i + row) % 2 == 0 ? white : black);

        return root;
    }

    // ------------------------------------------------------------------- cars

    PlayerCarController BuildPlayer(Vector3 start)
    {
        var go = new GameObject("PlayerCar");
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var col = go.AddComponent<BoxCollider>();

        Bounds b = playerCarModel != null
            ? AttachModel(playerCarModel, go.transform, 4.4f)
            : BuildBlockCar(go.transform, playerColor);
        col.center = b.center;
        col.size = new Vector3(b.size.x * 0.92f, b.size.y, b.size.z * 0.96f);

        var car = go.AddComponent<PlayerCarController>();
        car.Path = Path;
        car.roadHalfWidth = RoadHalfWidth;
        car.carHalfWidth = b.size.x * 0.5f;
        car.CacheRenderers();
        car.ResetCar(start);
        return car;
    }

    /// <summary>Creates one traffic vehicle (called by TrafficSpawner).</summary>
    public TrafficCar CreateTrafficCar(bool truck, int randomValue)
    {
        var go = new GameObject(truck ? "Truck" : "Car");
        go.transform.position = SpawnHoldPosition;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var col = go.AddComponent<BoxCollider>();
        col.isTrigger = true;
        var tc = go.AddComponent<TrafficCar>();

        int r = Mathf.Abs(randomValue);
        Bounds b;
        if (truck)
            b = BuildBlockTruck(go.transform, CarColors[r % CarColors.Length]);
        else if (trafficCarModels != null && trafficCarModels.Length > 0 && trafficCarModels[r % trafficCarModels.Length] != null)
            b = AttachModel(trafficCarModels[r % trafficCarModels.Length], go.transform, 4.4f);
        else
            b = BuildBlockCar(go.transform, CarColors[r % CarColors.Length]);

        col.center = b.center;
        col.size = new Vector3(b.size.x * 0.92f, b.size.y, b.size.z * 0.96f);
        tc.indicatorLeft = BuildIndicator(go.transform, b, -1f);
        tc.indicatorRight = BuildIndicator(go.transform, b, 1f);
        tc.Length = b.size.z;
        tc.Width = b.size.x;
        tc.IsTruck = truck;
        return tc;
    }

    /// <summary>Orange blinker lights (rear, front and side) on one side of a vehicle. Starts switched off.</summary>
    GameObject BuildIndicator(Transform root, Bounds b, float side)
    {
        Color amber = new Color(1f, 0.6f, 0.05f);
        var group = new GameObject(side < 0f ? "IndicatorL" : "IndicatorR");
        group.transform.SetParent(root, false);
        float x = b.center.x + side * (b.size.x * 0.5f - 0.12f);
        float y = Mathf.Min(b.min.y + 0.8f, b.center.y + b.size.y * 0.5f - 0.1f);
        Vector3 big = new Vector3(0.35f, 0.25f, 0.08f);
        Prim(PrimitiveType.Cube, group.transform, "Rear", new Vector3(x, y, b.center.z - b.size.z * 0.5f - 0.05f), big, amber);
        Prim(PrimitiveType.Cube, group.transform, "Front", new Vector3(x, y, b.center.z + b.size.z * 0.5f + 0.05f), big, amber);
        Prim(PrimitiveType.Cube, group.transform, "Side",
             new Vector3(b.center.x + side * (b.size.x * 0.5f + 0.03f), y, b.center.z), new Vector3(0.06f, 0.2f, 0.6f), amber);
        group.SetActive(false);
        return group;
    }

    Bounds BuildBlockCar(Transform root, Color body)
    {
        Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0.6f, 0f), new Vector3(1.8f, 0.6f, 4.3f), body);
        Prim(PrimitiveType.Cube, root, "Cabin", new Vector3(0f, 1.12f, -0.25f), new Vector3(1.55f, 0.5f, 2.2f), Glass);
        foreach (float sx in new[] { -1f, 1f })
        {
            foreach (float sz in new[] { -1f, 1f })
                Prim(PrimitiveType.Cylinder, root, "Wheel", new Vector3(sx * 0.88f, 0.35f, sz * 1.35f),
                     new Vector3(0.7f, 0.12f, 0.7f), Tyre, new Vector3(0f, 0f, 90f));
            Prim(PrimitiveType.Cube, root, "TailLight", new Vector3(sx * 0.6f, 0.72f, -2.16f), new Vector3(0.38f, 0.15f, 0.05f), TailLight);
        }
        return new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 1.5f, 4.4f));
    }

    Bounds BuildBlockTruck(Transform root, Color cab)
    {
        Color trailer = new Color(0.88f, 0.88f, 0.86f);
        Prim(PrimitiveType.Cube, root, "Cab", new Vector3(0f, 1.5f, 3.4f), new Vector3(2.3f, 2.2f, 2.2f), cab);
        Prim(PrimitiveType.Cube, root, "Windscreen", new Vector3(0f, 2.0f, 4.51f), new Vector3(2.0f, 0.8f, 0.05f), Glass);
        Prim(PrimitiveType.Cube, root, "Trailer", new Vector3(0f, 2.0f, -1.2f), new Vector3(2.45f, 3.0f, 7.2f), trailer);
        foreach (float sx in new[] { -1f, 1f })
        {
            foreach (float z in new[] { 3.3f, -2.9f, -4.0f })
                Prim(PrimitiveType.Cylinder, root, "Wheel", new Vector3(sx * 1.1f, 0.45f, z),
                     new Vector3(0.9f, 0.15f, 0.9f), Tyre, new Vector3(0f, 0f, 90f));
            Prim(PrimitiveType.Cube, root, "TailLight", new Vector3(sx * 0.95f, 0.75f, -4.82f), new Vector3(0.3f, 0.2f, 0.05f), TailLight);
        }
        return new Bounds(new Vector3(0f, 1.75f, -0.15f), new Vector3(2.45f, 3.5f, 9.3f));
    }

    /// <summary>Instantiates a user-provided model as pure visuals and returns its bounds (local to root).</summary>
    Bounds AttachModel(GameObject prefab, Transform root, float targetLength)
    {
        var model = Instantiate(prefab, root);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(0f, modelYawOffset, 0f);

        // Strip anything that could fight with our simple driving code
        foreach (var c in model.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(c);
        foreach (var c in model.GetComponentsInChildren<Joint>(true)) DestroyImmediate(c);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (var c in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(c);

        Bounds b = LocalBounds(root, model);
        if (autoScaleModels && b.size.z > 0.01f)
        {
            model.transform.localScale *= targetLength / b.size.z;
            b = LocalBounds(root, model);
        }
        model.transform.localPosition += new Vector3(-b.center.x, -b.min.y, -b.center.z);
        return LocalBounds(root, model);
    }

    static Bounds LocalBounds(Transform root, GameObject model)
    {
        var rs = model.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 1.5f, 4.4f));
        Bounds wb = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) wb.Encapsulate(rs[i].bounds);
        return new Bounds(root.InverseTransformPoint(wb.center), wb.size);
    }

    CameraFollow SetupCamera(PlayerCarController player)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            cam = go.AddComponent<Camera>();
            go.AddComponent<AudioListener>();
        }
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 2500f;

        var follow = cam.GetComponent<CameraFollow>();
        if (follow == null) follow = cam.gameObject.AddComponent<CameraFollow>();
        follow.target = player.transform;
        follow.car = player;
        follow.Snap();
        return follow;
    }
}
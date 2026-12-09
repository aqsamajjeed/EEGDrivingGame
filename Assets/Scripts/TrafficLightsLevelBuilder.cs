using System.Collections.Generic;
using UnityEngine;

// Level 3 - Ambulance Run. Add this ONE component to an empty GameObject and press Play:
// it builds the city grid, signals, traffic, player car, camera, HUD and data logging.
public class TrafficLightsLevelBuilder : MonoBehaviour
{
    [Header("City layout")]
    [Tooltip("Intersections per side (6 = 36 signalised intersections)")]
    public int gridSize = 6;
    [Tooltip("Distance between intersections (m)")]
    public float blockSpacing = 75f;
    [Tooltip("Road width (m), two lanes")]
    public float roadWidthM = 10f;
    [Tooltip("Pakistan / UK: traffic keeps to the LEFT. Untick for right-hand traffic.")]
    public bool driveOnLeft = true;
    public int scenerySeed = 21;

    [Header("Mission")]
    public string defaultParticipantId = "P01";
    [Tooltip("0 Easy, 1 Medium, 2 Hard")]
    public int startDifficulty = 1;
    [Tooltip("0 = new random route each attempt. Any other number = same route for every participant")]
    public int routeSeed = 0;
    [Tooltip("0 = random signal timings at start. Any other number = identical every time")]
    public int signalSeed = 0;

    SignalCityGrid grid;
    Transform staticRoot, signalRoot;
    readonly List<TrafficLight> allLights = new List<TrafficLight>();
    System.Random rng;

    static readonly Color Asphalt = new Color(0.20f, 0.21f, 0.23f);
    static readonly Color Pavement = new Color(0.58f, 0.57f, 0.54f);
    static readonly Color Kerb = new Color(0.72f, 0.71f, 0.68f);
    static readonly Color Paint = new Color(0.92f, 0.92f, 0.88f);
    static readonly Color Grass = new Color(0.30f, 0.42f, 0.24f);
    static readonly Color PoleCol = new Color(0.16f, 0.17f, 0.19f);
    static readonly Color HousingCol = new Color(0.07f, 0.07f, 0.08f);

    void Awake()
    {
        Build();
    }

    void Build()
    {
        SignalPrims.Reset();
        SignalPrims.Init();
        rng = new System.Random(scenerySeed);
        grid = new SignalCityGrid(gridSize, blockSpacing, roadWidthM, driveOnLeft);
        SignalCityGrid.Current = grid;

        DisableSceneSunlight();
        staticRoot = new GameObject("City_Static").transform;
        signalRoot = new GameObject("City_Signals").transform;

        BuildGround();
        BuildRoads();
        BuildMarkings();
        BuildBlocks();
        BuildRoadEnds();
        BuildSignals();
        Transform guide = BuildGuideArrow();
        StaticBatchingUtility.Combine(staticRoot.gameObject);

        var startNode = new Vector2Int(0, grid.count / 2);
        Vector3 start = grid.NodePos(startNode) + SignalCityGrid.DirVec(0) * (grid.HalfRoad + 6f) + grid.LaneOffsetVec(0);
        start.y = 0.5f;
        var player = BuildPlayerCar(start);
        var follow = SetupCamera(player.transform);
        BuildSun();

        var systems = new GameObject("TrafficLightsSystems");
        var lightMgr = systems.AddComponent<TrafficLightManager>();
        lightMgr.Init(grid, allLights, signalSeed);
        var traffic = systems.AddComponent<SignalTrafficSystem>();
        traffic.Init(grid, lightMgr, player.transform, scenerySeed + 5);
        var telemetry = systems.AddComponent<SignalTelemetryLogger>();
        var manager = systems.AddComponent<TrafficLightsMissionManager>();
        systems.AddComponent<TrafficLightsHUD>();

        manager.participantId = defaultParticipantId;
        manager.routeSeed = routeSeed;
        manager.Initialize(player, grid, lightMgr, traffic, telemetry, follow, guide, startDifficulty);
    }

    void DisableSceneSunlight()
    {
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) l.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ ground, roads, markings

    void BuildGround()
    {
        float span = (grid.RoadEnd + grid.spacing * 2f) * 2f + 400f;
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Ground", new Vector3(0f, -0.08f, 0f), new Vector3(span, 0.1f, span), Grass);
    }

    void BuildRoads()
    {
        float len = grid.RoadEnd * 2f;
        foreach (float c in grid.coords)
        {
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoadEW", new Vector3(0f, 0f, c), new Vector3(len, 0.08f, grid.roadWidth), Asphalt);
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoadNS", new Vector3(c, 0.001f, 0f), new Vector3(grid.roadWidth, 0.08f, len), Asphalt);
        }
    }

    bool NearNode(float along)
    {
        foreach (float c in grid.coords)
            if (Mathf.Abs(along - c) < grid.stopLineOffset + 0.6f) return true;
        return false;
    }

    bool NearMidZebra(float along)
    {
        for (int i = 0; i < grid.count - 1; i++)
            if (Mathf.Abs(along - (grid.coords[i] + grid.coords[i + 1]) * 0.5f) < 3f) return true;
        return false;
    }

    void BuildMarkings()
    {
        float y = 0.045f;
        // dashed centre lines
        foreach (float c in grid.coords)
        {
            for (float a = -grid.RoadEnd + 2f; a < grid.RoadEnd - 2f; a += 9f)
            {
                if (NearNode(a) || NearMidZebra(a)) continue;
                SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Dash", new Vector3(a, y, c), new Vector3(4f, 0.01f, 0.15f), Paint);
                SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Dash", new Vector3(c, y, a), new Vector3(0.15f, 0.01f, 4f), Paint);
            }
        }

        for (int x = 0; x < grid.count; x++)
            for (int z = 0; z < grid.count; z++)
            {
                var n = new Vector2Int(x, z);
                for (int d = 0; d < 4; d++)
                {
                    Vector3 f = SignalCityGrid.DirVec(d);
                    Vector3 r = SignalCityGrid.RightOf(f);
                    bool ew = SignalCityGrid.IsEW(d);
                    // stop line across the approaching lane
                    Vector3 stop = grid.StopLine(n, d) + r * (grid.LaneSign * grid.HalfRoad * 0.5f);
                    stop.y = y;
                    SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "StopLine", stop,
                                     ew ? new Vector3(0.45f, 0.01f, grid.HalfRoad) : new Vector3(grid.HalfRoad, 0.01f, 0.45f), Paint);
                    // solid centre line on the approach
                    Vector3 sc = grid.NodePos(n) - f * (grid.stopLineOffset + 6f);
                    sc.y = y;
                    SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "CentreSolid", sc,
                                     ew ? new Vector3(12f, 0.01f, 0.18f) : new Vector3(0.18f, 0.01f, 12f), Paint);
                    // zebra crossing on every arm
                    Vector3 zc = grid.NodePos(n) - f * (grid.HalfRoad + 0.6f + grid.crosswalkWidth * 0.5f);
                    Zebra(zc, f);
                }
            }

        // mid-block zebra crossings (pedestrians appear here)
        for (int i = 0; i < grid.count; i++)
            for (int j = 0; j < grid.count - 1; j++)
            {
                float mid = (grid.coords[j] + grid.coords[j + 1]) * 0.5f;
                Zebra(new Vector3(mid, 0f, grid.coords[i]), SignalCityGrid.DirVec(0));
                Zebra(new Vector3(grid.coords[i], 0f, mid), SignalCityGrid.DirVec(2));
            }
    }

    // Zebra stripes across a road that runs along 'roadDir'
    void Zebra(Vector3 centre, Vector3 roadDir)
    {
        Vector3 r = SignalCityGrid.RightOf(roadDir);
        bool ew = Mathf.Abs(roadDir.x) > 0.5f;
        for (float o = -grid.HalfRoad + 0.7f; o <= grid.HalfRoad - 0.5f; o += 1.2f)
        {
            Vector3 p = centre + r * o;
            p.y = 0.046f;
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Zebra", p,
                             ew ? new Vector3(grid.crosswalkWidth, 0.01f, 0.6f) : new Vector3(0.6f, 0.01f, grid.crosswalkWidth), Paint);
        }
    }

    // ------------------------------------------------------------------ city blocks

    void BuildBlocks()
    {
        // grid coordinates plus one ring outside the city
        var ext = new List<float>();
        ext.Add(grid.Min - grid.spacing);
        ext.AddRange(grid.coords);
        ext.Add(grid.Max + grid.spacing);
        float h = grid.HalfRoad;
        // the hospital takes the block on the bay's side of the road HospitalA -> HospitalB (ext[k] = coords[k - 1])
        bool bayNorth = grid.LaneOffsetVec(0).z > 0f;
        int hospI = grid.HospitalA.x + 1, hospJ = bayNorth ? grid.HospitalA.y + 1 : grid.HospitalA.y;

        for (int i = 0; i < ext.Count - 1; i++)
            for (int j = 0; j < ext.Count - 1; j++)
            {
                float x0 = ext[i] + h, x1 = ext[i + 1] - h;
                float z0 = ext[j] + h, z1 = ext[j + 1] - h;
                bool outer = i == 0 || j == 0 || i == ext.Count - 2 || j == ext.Count - 2;
                if (i == hospI && j == hospJ) BuildHospital(x0, x1, z0, z1, bayNorth ? -1f : 1f);
                else BuildBlock(x0, x1, z0, z1, outer);
            }
    }

    void BuildBlock(float x0, float x1, float z0, float z1, bool outer)
    {
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        float w = x1 - x0, d = z1 - z0;
        // pavement slab with a kerb edge
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Pavement", new Vector3(cx, 0.07f, cz), new Vector3(w, 0.14f, d), Pavement);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Kerb", new Vector3(cx, 0.065f, cz), new Vector3(w + 0.12f, 0.13f, d + 0.12f), Kerb);

        float inset = 4f;
        float lw = (w - inset * 2f) * 0.5f, ld = (d - inset * 2f) * 0.5f;
        for (int a = 0; a < 2; a++)
            for (int b = 0; b < 2; b++)
            {
                float lx = x0 + inset + lw * (a + 0.5f);
                float lz = z0 + inset + ld * (b + 0.5f);
                if (!outer && rng.NextDouble() < 0.14) { BuildPark(lx, lz, lw, ld); continue; }
                BuildBuilding(lx, lz, lw - 2f, ld - 2f, outer);
            }
    }

    // roadSide: +1 / -1 = the bay road is on the +Z / -Z side of this block
    void BuildHospital(float x0, float x1, float z0, float z1, float roadSide)
    {
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        float w = x1 - x0, d = z1 - z0;
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Pavement", new Vector3(cx, 0.07f, cz), new Vector3(w, 0.14f, d), Pavement);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Kerb", new Vector3(cx, 0.065f, cz), new Vector3(w + 0.12f, 0.13f, d + 0.12f), Kerb);

        Color white = new Color(0.94f, 0.95f, 0.96f), red = new Color(0.85f, 0.1f, 0.1f), glass = new Color(0.25f, 0.4f, 0.5f);
        float bw = w - 10f, bd = d - 10f, hgt = 16f;
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Hospital", new Vector3(cx, hgt * 0.5f, cz), new Vector3(bw, hgt, bd), white);
        for (int f = 0; f < 4; f++)
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Windows", new Vector3(cx, 2f + f * 3.4f, cz), new Vector3(bw + 0.06f, 1.2f, bd + 0.06f), glass);
        float fz = cz + roadSide * (bd * 0.5f + 0.1f);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "CrossV", new Vector3(cx, hgt - 3f, fz), new Vector3(1.6f, 5f, 0.12f), red);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "CrossH", new Vector3(cx, hgt - 3f, fz), new Vector3(5f, 1.6f, 0.12f), red);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoofCrossV", new Vector3(cx, hgt + 0.05f, cz), new Vector3(2f, 0.1f, 7f), red);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoofCrossH", new Vector3(cx, hgt + 0.05f, cz), new Vector3(7f, 0.1f, 2f), red);

        // drop-off bay on the road, with a red-cross sign on the pavement beside it
        Vector3 bay = grid.BayPos(grid.HospitalA, grid.HospitalB);
        SignalPrims.Bay(staticRoot, bay, SignalCityGrid.DirVec(SignalCityGrid.DirFromStep(grid.HospitalB - grid.HospitalA)), grid.laneOffset * 2f - 0.4f, red);
        float roadZ = grid.coords[grid.HospitalA.y];
        Vector3 sign = new Vector3(bay.x, 0f, roadZ - roadSide * (grid.HalfRoad + 1.5f));
        SignalPrims.Prim(PrimitiveType.Cylinder, staticRoot, "SignPole", sign + Vector3.up * 1.8f, new Vector3(0.15f, 1.8f, 0.15f), PoleCol);
        // panel faces along the road so drivers see it coming
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Sign", sign + Vector3.up * 4.1f, new Vector3(0.12f, 2.2f, 2.2f), white);
        foreach (float sx in new[] { -0.08f, 0.08f })
        {
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "SignCrossV", sign + new Vector3(sx, 4.1f, 0f), new Vector3(0.06f, 1.6f, 0.5f), red);
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "SignCrossH", sign + new Vector3(sx, 4.1f, 0f), new Vector3(0.06f, 0.5f, 1.6f), red);
        }
    }

    static readonly Color[] Facades =
    {
        new Color(0.78f, 0.74f, 0.66f), new Color(0.66f, 0.68f, 0.72f), new Color(0.82f, 0.80f, 0.76f),
        new Color(0.70f, 0.55f, 0.45f), new Color(0.55f, 0.6f, 0.62f), new Color(0.86f, 0.82f, 0.70f),
        new Color(0.62f, 0.66f, 0.58f), new Color(0.74f, 0.64f, 0.58f)
    };

    void BuildBuilding(float cx, float cz, float w, float d, bool outer)
    {
        float hgt = outer ? 18f + (float)rng.NextDouble() * 26f : 7f + (float)rng.NextDouble() * 22f;
        Color c = Facades[rng.Next(Facades.Length)];
        Color dark = new Color(c.r * 0.55f, c.g * 0.55f, c.b * 0.6f);
        Color glass = new Color(0.22f, 0.3f, 0.38f);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Building", new Vector3(cx, hgt * 0.5f, cz), new Vector3(w, hgt, d), c);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Roof", new Vector3(cx, hgt + 0.2f, cz), new Vector3(w * 1.03f, 0.4f, d * 1.03f), dark);
        int floors = Mathf.Min(6, Mathf.FloorToInt(hgt / 3.4f));
        for (int f = 0; f < floors; f++)
        {
            float y = 2f + f * 3.4f;
            SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Windows", new Vector3(cx, y, cz), new Vector3(w + 0.06f, 1.2f, d + 0.06f), glass);
        }
    }

    void BuildPark(float cx, float cz, float w, float d)
    {
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "Park", new Vector3(cx, 0.15f, cz), new Vector3(w - 1f, 0.05f, d - 1f), Grass);
        int trees = 3 + rng.Next(4);
        for (int i = 0; i < trees; i++)
        {
            float tx = cx + ((float)rng.NextDouble() - 0.5f) * (w - 6f);
            float tz = cz + ((float)rng.NextDouble() - 0.5f) * (d - 6f);
            float th = 2.5f + (float)rng.NextDouble() * 2f;
            SignalPrims.Prim(PrimitiveType.Cylinder, staticRoot, "Trunk", new Vector3(tx, th * 0.5f, tz), new Vector3(0.35f, th * 0.5f, 0.35f), new Color(0.38f, 0.27f, 0.18f));
            float cr = 2.5f + (float)rng.NextDouble() * 2f;
            SignalPrims.Prim(PrimitiveType.Sphere, staticRoot, "Crown", new Vector3(tx, th + cr * 0.35f, tz), Vector3.one * cr,
                             new Color(0.16f + (float)rng.NextDouble() * 0.08f, 0.38f + (float)rng.NextDouble() * 0.1f, 0.18f));
        }
    }

    void BuildRoadEnds()
    {
        Color red = new Color(0.85f, 0.12f, 0.1f);
        float e = grid.RoadEnd;
        foreach (float c in grid.coords)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoadEnd", new Vector3(s * (e + 0.5f), 0.6f, c), new Vector3(0.4f, 1.2f, grid.roadWidth + 1f), red);
                SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoadEnd", new Vector3(c, 0.6f, s * (e + 0.5f)), new Vector3(grid.roadWidth + 1f, 1.2f, 0.4f), red);
                SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoadEndStripe", new Vector3(s * (e + 0.25f), 0.6f, c), new Vector3(0.1f, 0.35f, grid.roadWidth + 1.02f), Color.white);
                SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "RoadEndStripe", new Vector3(c, 0.6f, s * (e + 0.25f)), new Vector3(grid.roadWidth + 1.02f, 0.35f, 0.1f), Color.white);
            }
        }
    }

    // ------------------------------------------------------------------ signals

    void BuildSignals()
    {
        int id = 0;
        for (int x = 0; x < grid.count; x++)
            for (int z = 0; z < grid.count; z++)
                for (int d = 0; d < 4; d++)
                    BuildSignal(id++, new Vector2Int(x, z), d);
    }

    void BuildSignal(int id, Vector2Int n, int d)
    {
        Vector3 f = SignalCityGrid.DirVec(d);
        Vector3 r = SignalCityGrid.RightOf(f);
        float side = grid.LaneSign;
        Vector3 stop = grid.StopLine(n, d);
        bool ew = SignalCityGrid.IsEW(d);

        // pole on the pavement beside the driver's lane, just before the stop line
        Vector3 kerb = stop + r * side * (grid.HalfRoad + 1.1f) - f * 0.4f;
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "SignalPole", kerb + Vector3.up * 3f, new Vector3(0.22f, 6f, 0.22f), PoleCol);
        // mast arm over the lane
        float armLen = grid.HalfRoad + 1.4f;
        Vector3 armC = kerb - r * side * (armLen * 0.5f) + Vector3.up * 5.9f;
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "SignalArm", armC,
                         ew ? new Vector3(0.14f, 0.14f, armLen) : new Vector3(armLen, 0.14f, 0.14f), PoleCol);

        var go = new GameObject("Signal_" + n.x + "_" + n.y + "_" + SignalCityGrid.DirNames[d]);
        go.transform.SetParent(signalRoot, false);
        go.transform.position = stop;
        var light = go.AddComponent<TrafficLight>();
        light.id = id;
        light.node = n;
        light.dir = d;
        light.stopLinePosition = stop;

        Vector3 overhead = stop + grid.LaneOffsetVec(d) - f * 0.4f + Vector3.up * 5.2f;
        BuildHead(light, overhead, f, d, 1.15f);
        BuildHead(light, kerb + Vector3.up * 3.1f - f * 0.2f, f, d, 0.85f);
        allLights.Add(light);
    }

    void BuildHead(TrafficLight light, Vector3 pos, Vector3 f, int d, float scale)
    {
        float yaw = SignalCityGrid.YawOf(d);
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "SignalHousing", pos, new Vector3(0.5f, 1.35f, 0.3f) * scale, HousingCol, new Vector3(0f, yaw, 0f));
        SignalPrims.Prim(PrimitiveType.Cube, staticRoot, "SignalBackplate", pos + f * 0.12f * scale, new Vector3(0.8f, 1.65f, 0.04f) * scale,
                         new Color(0.12f, 0.12f, 0.12f), new Vector3(0f, yaw, 0f));
        float step = 0.4f * scale;
        Vector3 front = pos - f * 0.17f * scale;
        light.redLamps.Add(Lamp(front + Vector3.up * step, scale, TrafficLight.RedOff));
        light.amberLamps.Add(Lamp(front, scale, TrafficLight.AmberOff));
        light.greenLamps.Add(Lamp(front - Vector3.up * step, scale, TrafficLight.GreenOff));
    }

    Renderer Lamp(Vector3 pos, float scale, Material m)
    {
        return SignalPrims.PrimMat(PrimitiveType.Sphere, signalRoot, "Lamp", pos, Vector3.one * 0.32f * scale, m).GetComponent<Renderer>();
    }

    // ------------------------------------------------------------------ guidance

    Transform BuildGuideArrow()
    {
        var root = new GameObject("RouteArrow").transform;
        var m = SignalPrims.GuideMat;
        // drawn pointing along local +Z, flat in the local XZ plane (the manager turns it to face the driver)
        SignalPrims.PrimMat(PrimitiveType.Cube, root, "Shaft", new Vector3(0f, 0f, -0.7f), new Vector3(0.7f, 0.2f, 2.4f), m);
        SignalPrims.PrimMat(PrimitiveType.Cube, root, "HeadL", new Vector3(-0.55f, 0f, 0.55f), new Vector3(0.6f, 0.2f, 2f), m, new Vector3(0f, 45f, 0f));
        SignalPrims.PrimMat(PrimitiveType.Cube, root, "HeadR", new Vector3(0.55f, 0f, 0.55f), new Vector3(0.6f, 0.2f, 2f), m, new Vector3(0f, -45f, 0f));
        root.localScale = Vector3.one * 1.6f;
        root.gameObject.SetActive(false);
        return root;
    }

    // ------------------------------------------------------------------ player, camera, light

    TownCarController BuildPlayerCar(Vector3 start)
    {
        var go = new GameObject("PlayerCar");
        go.transform.position = start;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.7f, 0f);
        col.size = new Vector3(1.7f, 1.3f, 3.6f);

        // ambulance: white with a red stripe and a roof light bar (flashed by the mission manager)
        Color body = new Color(0.95f, 0.95f, 0.97f), red = new Color(0.85f, 0.1f, 0.1f);
        SignalPrims.Prim(PrimitiveType.Cube, go.transform, "Body", new Vector3(0f, 0.7f, 0f), new Vector3(1.6f, 0.8f, 3.4f), body);
        SignalPrims.Prim(PrimitiveType.Cube, go.transform, "StripeL", new Vector3(-0.81f, 0.75f, 0f), new Vector3(0.03f, 0.22f, 3.4f), red);
        SignalPrims.Prim(PrimitiveType.Cube, go.transform, "StripeR", new Vector3(0.81f, 0.75f, 0f), new Vector3(0.03f, 0.22f, 3.4f), red);
        SignalPrims.PrimMat(PrimitiveType.Cube, go.transform, "SirenA", new Vector3(-0.35f, 1.68f, 0.3f), new Vector3(0.5f, 0.18f, 0.3f), SignalPrims.SirenOff);
        SignalPrims.PrimMat(PrimitiveType.Cube, go.transform, "SirenB", new Vector3(0.35f, 1.68f, 0.3f), new Vector3(0.5f, 0.18f, 0.3f), SignalPrims.SirenOff);
        SignalPrims.Prim(PrimitiveType.Cube, go.transform, "Cabin", new Vector3(0f, 1.3f, -0.3f), new Vector3(1.4f, 0.6f, 2f), new Color(0.16f, 0.2f, 0.28f));
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1.2f, 1.2f })
                SignalPrims.Prim(PrimitiveType.Cylinder, go.transform, "Wheel", new Vector3(sx * 0.9f, 0.35f, sz),
                                 new Vector3(0.65f, 0.14f, 0.65f), new Color(0.08f, 0.08f, 0.09f), new Vector3(0f, 0f, 90f));

        var car = go.AddComponent<TownCarController>();
        car.ResetCar(start, 90f);
        return car;
    }

    void BuildSun()
    {
        var go = new GameObject("Sun");
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.35f;
        light.color = new Color(1f, 0.95f, 0.86f);
        light.shadows = LightShadows.Soft;
        QualitySettings.shadowDistance = 140f;
        go.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
        RenderSettings.ambientLight = new Color(0.58f, 0.62f, 0.68f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.68f, 0.74f, 0.8f);
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 35f;
        RenderSettings.fogEndDistance = 130f;
        var cam = Camera.main;
        if (cam != null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
        }
    }

    CameraFollow SetupCamera(Transform target)
    {
        var camObj = GameObject.FindWithTag("MainCamera");
        if (camObj == null)
        {
            camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.AddComponent<Camera>();
        }
        var cam = camObj.GetComponent<Camera>();
        cam.fieldOfView = 62f;
        cam.farClipPlane = 600f;
        if (camObj.GetComponent<AudioListener>() == null) camObj.AddComponent<AudioListener>();

        var follow = camObj.GetComponent<CameraFollow>();
        if (follow == null) follow = camObj.AddComponent<CameraFollow>();
        follow.target = target;
        follow.offset = new Vector3(0f, 4.2f, -9f);
        follow.lookAhead = 10f;
        follow.lookHeight = 1.6f;
        follow.baseFov = 62f;
        follow.maxSpeedFov = 66f;
        follow.Snap();
        return follow;
    }
}

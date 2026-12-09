using UnityEngine;

// Geometry of the Level 3 city: a square grid of signalised intersections.
// Directions: 0 = east (+X), 1 = west (-X), 2 = north (+Z), 3 = south (-Z).
// A light / approach is identified by (node, direction the car is TRAVELLING).
public class SignalCityGrid
{
    public static SignalCityGrid Current;

    public readonly int count;
    public readonly float spacing, roadWidth, laneOffset, crosswalkWidth, stopLineOffset, stubLength;
    public readonly bool driveOnLeft;
    public readonly float[] coords;

    public static readonly Vector2Int[] Steps =
    {
        new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1)
    };
    public static readonly string[] DirNames = { "east", "west", "north", "south" };

    public SignalCityGrid(int count, float spacing, float roadWidth, bool driveOnLeft)
    {
        this.count = Mathf.Max(3, count);
        this.spacing = Mathf.Max(50f, spacing);
        this.roadWidth = Mathf.Clamp(roadWidth, 7f, 16f);
        this.driveOnLeft = driveOnLeft;
        laneOffset = this.roadWidth * 0.25f;
        crosswalkWidth = 3f;
        stopLineOffset = HalfRoad + 0.6f + crosswalkWidth + 0.8f;
        stubLength = this.spacing * 0.8f;
        coords = new float[this.count];
        for (int i = 0; i < this.count; i++) coords[i] = (i - (this.count - 1) * 0.5f) * this.spacing;
    }

    public float HalfRoad => roadWidth * 0.5f;
    public float Min => coords[0];
    public float Max => coords[count - 1];
    public float RoadEnd => Max + HalfRoad + stubLength;
    public float LaneSign => driveOnLeft ? -1f : 1f;

    public static Vector3 DirVec(int d) { var s = Steps[d]; return new Vector3(s.x, 0f, s.y); }
    public static int Opposite(int d) => d ^ 1;
    public static bool IsEW(int d) => d < 2;
    public static Vector3 RightOf(Vector3 f) => new Vector3(f.z, 0f, -f.x);
    public static float YawOf(int d) { var v = DirVec(d); return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }

    public static int DirFromStep(Vector2Int s)
    {
        for (int i = 0; i < 4; i++) if (Steps[i] == s) return i;
        return -1;
    }

    public static int DirFromVector(Vector3 v)
    {
        if (Mathf.Abs(v.x) >= Mathf.Abs(v.z)) return v.x >= 0f ? 0 : 1;
        return v.z >= 0f ? 2 : 3;
    }

    // "LEFT", "RIGHT", "STRAIGHT" or "U-TURN" when travelling inDir and leaving towards outDir
    public static string TurnName(int inDir, int outDir)
    {
        if (inDir < 0 || outDir < 0) return "";
        if (outDir == inDir) return "STRAIGHT";
        if (outDir == Opposite(inDir)) return "U-TURN";
        return Vector3.Dot(DirVec(outDir), RightOf(DirVec(inDir))) > 0.5f ? "RIGHT" : "LEFT";
    }

    public Vector3 LaneOffsetVec(int d) => RightOf(DirVec(d)) * (LaneSign * laneOffset);
    public Vector3 NodePos(Vector2Int n) => new Vector3(coords[n.x], 0f, coords[n.y]);
    public bool InGrid(Vector2Int n) => n.x >= 0 && n.y >= 0 && n.x < count && n.y < count;
    public static string NodeName(Vector2Int n) => n.x + "_" + n.y;

    public int NearestIndex(float v)
    {
        int best = 0; float bd = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            float d = Mathf.Abs(v - coords[i]);
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    public Vector2Int NearestNode(Vector3 p) => new Vector2Int(NearestIndex(p.x), NearestIndex(p.z));

    public bool InBox(Vector2Int n, Vector3 p, float margin)
    {
        Vector3 c = NodePos(n);
        float h = HalfRoad + margin;
        return Mathf.Abs(p.x - c.x) <= h && Mathf.Abs(p.z - c.z) <= h;
    }

    // Centre of the stop line for cars travelling in direction d into node n
    public Vector3 StopLine(Vector2Int n, int d) => NodePos(n) - DirVec(d) * stopLineOffset;

    // Negative before the stop line, positive after it
    public float AlongStopLine(Vector2Int n, int d, Vector3 p) => Vector3.Dot(p - StopLine(n, d), DirVec(d));

    public float LateralToRoad(Vector2Int n, int d, Vector3 p) => Vector3.Dot(p - NodePos(n), RightOf(DirVec(d)));

    public bool OnRoad(Vector3 p, float margin)
    {
        float lim = RoadEnd;
        if (Mathf.Abs(p.x) > lim || Mathf.Abs(p.z) > lim) return false;
        float h = HalfRoad + margin;
        for (int i = 0; i < count; i++)
        {
            if (Mathf.Abs(p.z - coords[i]) <= h) return true;
            if (Mathf.Abs(p.x - coords[i]) <= h) return true;
        }
        // Junction corners count as road: the van's turn circle (~9.5 m+) can't fit a square corner, so turns cut it.
        Vector3 c = NodePos(NearestNode(p));
        float j = h + JunctionCornerCut;
        return Mathf.Abs(p.x - c.x) <= j && Mathf.Abs(p.z - c.z) <= j;
    }

    public const float JunctionCornerCut = 4f;

    // Hospital: on the road from HospitalA to HospitalB, building on the block beside it.
    public Vector2Int HospitalA => new Vector2Int(count / 2 - 1, count / 2);
    public Vector2Int HospitalB => new Vector2Int(count / 2, count / 2);

    // Pick-up / drop-off bay on the road a -> b, in the driving lane, clear of the junction and the mid-block zebra.
    public Vector3 BayPos(Vector2Int a, Vector2Int b)
    {
        int d = DirFromStep(b - a);
        return NodePos(a) + DirVec(d) * (spacing * 0.3f) + LaneOffsetVec(d);
    }

    // Nearest legal lane position + heading, used to put the car back after it leaves the road
    public void NearestRoadPose(Vector3 p, Vector3 fwd, out Vector3 pos, out float yaw)
    {
        int bestEW = 0, bestNS = 0; float dEW = float.MaxValue, dNS = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            float a = Mathf.Abs(p.z - coords[i]); if (a < dEW) { dEW = a; bestEW = i; }
            float b = Mathf.Abs(p.x - coords[i]); if (b < dNS) { dNS = b; bestNS = i; }
        }
        float lim = RoadEnd - 3f;
        int d;
        Vector3 basePos;
        if (dEW <= dNS)
        {
            float x = Mathf.Clamp(p.x, -lim, lim);
            d = fwd.x >= 0f ? 0 : 1;
            if (x >= lim - 0.5f && d == 0) d = 1;
            if (x <= -lim + 0.5f && d == 1) d = 0;
            basePos = new Vector3(x, 0f, coords[bestEW]);
        }
        else
        {
            float z = Mathf.Clamp(p.z, -lim, lim);
            d = fwd.z >= 0f ? 2 : 3;
            if (z >= lim - 0.5f && d == 2) d = 3;
            if (z <= -lim + 0.5f && d == 3) d = 2;
            basePos = new Vector3(coords[bestNS], 0f, z);
        }
        pos = basePos + LaneOffsetVec(d);
        pos.y = p.y;
        yaw = YawOf(d);
    }
}

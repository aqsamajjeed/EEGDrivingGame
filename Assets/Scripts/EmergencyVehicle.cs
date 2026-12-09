using UnityEngine;

// A fire engine that crosses one intersection with flashing lights, ignoring the signals.
// Traffic must give way to it (AI cars hold at their stop lines; the player is checked by the mission manager).
public class EmergencyVehicle : MonoBehaviour
{
    public int id;
    public Vector2Int node;
    public Vector3 nodePos;
    public int dir;
    public Vector3 startPoint;
    public Vector3 endPoint;
    public float speedMs = 15f;

    [HideInInspector] public bool yieldLogged, violationLogged, nearMissLogged;

    public bool IsActive { get; private set; }
    public Vector3 Forward => SignalCityGrid.DirVec(dir);
    // Positive while the vehicle is still before the intersection centre
    public float AlongToNode => Vector3.Dot(nodePos - transform.position, Forward);

    public bool Approaching(float range)
    {
        return IsActive && AlongToNode > -4f && SignalPhysics.FlatDistance(transform.position, nodePos) < range;
    }

    Renderer[] lampsA, lampsB;
    float travelled, total, flash;

    public void Begin(Vector2Int n, Vector3 nPos, int d, Vector3 start, Vector3 end, float speed)
    {
        node = n; nodePos = nPos; dir = d;
        startPoint = start; endPoint = end; speedMs = speed;
        travelled = 0f;
        total = Vector3.Distance(start, end);
        transform.position = start;
        transform.rotation = Quaternion.Euler(0f, SignalCityGrid.YawOf(d), 0f);
        IsActive = true;
    }

    void Update()
    {
        if (!IsActive) return;
        float dt = Time.deltaTime;
        travelled += speedMs * dt;
        transform.position = startPoint + Forward * travelled;
        if (travelled >= total)
        {
            IsActive = false;
            gameObject.SetActive(false);
            return;
        }
        flash += dt;
        bool phase = Mathf.Repeat(flash, 0.5f) < 0.25f;
        SetLamps(lampsA, phase ? SignalPrims.SirenRed : SignalPrims.SirenOff);
        SetLamps(lampsB, phase ? SignalPrims.SirenOff : SignalPrims.SirenBlue);
    }

    static void SetLamps(Renderer[] lamps, Material m)
    {
        if (lamps == null || m == null) return;
        foreach (var r in lamps) if (r != null) r.sharedMaterial = m;
    }

    public static EmergencyVehicle Create(int id)
    {
        var go = new GameObject("FireEngine_" + id);
        var ev = go.AddComponent<EmergencyVehicle>();
        ev.id = id;
        var t = go.transform;
        Color white = new Color(0.8f, 0.08f, 0.06f);   // body (fire-engine red)
        Color red = new Color(0.95f, 0.95f, 0.9f);     // stripe
        SignalPrims.Prim(PrimitiveType.Cube, t, "Box", new Vector3(0f, 1.25f, -0.6f), new Vector3(2.0f, 1.9f, 3.6f), white);
        SignalPrims.Prim(PrimitiveType.Cube, t, "Cab", new Vector3(0f, 0.85f, 1.85f), new Vector3(1.95f, 1.1f, 1.5f), white);
        SignalPrims.Prim(PrimitiveType.Cube, t, "Windscreen", new Vector3(0f, 1.2f, 2.45f), new Vector3(1.7f, 0.45f, 0.3f), new Color(0.15f, 0.2f, 0.28f));
        SignalPrims.Prim(PrimitiveType.Cube, t, "StripeL", new Vector3(-1.01f, 1.0f, -0.4f), new Vector3(0.03f, 0.35f, 4.4f), red);
        SignalPrims.Prim(PrimitiveType.Cube, t, "StripeR", new Vector3(1.01f, 1.0f, -0.4f), new Vector3(0.03f, 0.35f, 4.4f), red);
        foreach (float sx in new[] { -0.95f, 0.95f })
            foreach (float sz in new[] { -1.6f, 1.7f })
                SignalPrims.Prim(PrimitiveType.Cylinder, t, "Wheel", new Vector3(sx, 0.38f, sz), new Vector3(0.72f, 0.14f, 0.72f),
                                 new Color(0.07f, 0.07f, 0.08f), new Vector3(0f, 0f, 90f));
        ev.lampsA = new[]
        {
            SignalPrims.PrimMat(PrimitiveType.Cube, t, "SirenA", new Vector3(-0.5f, 2.3f, 1.0f), new Vector3(0.7f, 0.25f, 0.4f), SignalPrims.SirenRed).GetComponent<Renderer>(),
            SignalPrims.PrimMat(PrimitiveType.Cube, t, "SirenA2", new Vector3(0.6f, 2.3f, -2.3f), new Vector3(0.5f, 0.25f, 0.3f), SignalPrims.SirenRed).GetComponent<Renderer>()
        };
        ev.lampsB = new[]
        {
            SignalPrims.PrimMat(PrimitiveType.Cube, t, "SirenB", new Vector3(0.5f, 2.3f, 1.0f), new Vector3(0.7f, 0.25f, 0.4f), SignalPrims.SirenBlue).GetComponent<Renderer>(),
            SignalPrims.PrimMat(PrimitiveType.Cube, t, "SirenB2", new Vector3(-0.6f, 2.3f, -2.3f), new Vector3(0.5f, 0.25f, 0.3f), SignalPrims.SirenBlue).GetComponent<Renderer>()
        };
        return ev;
    }
}

using UnityEngine;

// A pedestrian who walks across a zebra crossing once. Spawned and tracked by TrafficLightsMissionManager.
public class Pedestrian : MonoBehaviour
{
    public enum State { Waiting, Crossing, Finished }

    public int id;
    public Vector3 startPoint;
    public Vector3 endPoint;
    public Vector3 zebraPoint;      // centre of the crossing
    public Vector3 roadDir;         // direction of the road being crossed
    public float roadHalfWidth = 5f;
    public float walkSpeed = 1.4f;

    // bookkeeping for the mission manager
    [HideInInspector] public bool yieldLogged, passLogged;
    [HideInInspector] public float prevAlong = -1f;

    public State CurrentState { get; private set; } = State.Waiting;
    public bool IsCrossing => CurrentState == State.Crossing;

    // True while the pedestrian is actually on the carriageway
    public bool OnRoad
    {
        get
        {
            if (!IsCrossing) return false;
            float lat = Vector3.Dot(transform.position - zebraPoint, SignalCityGrid.RightOf(roadDir));
            return Mathf.Abs(lat) <= roadHalfWidth + 0.4f;
        }
    }

    float delay, walked, total;
    Transform body;

    public void Begin(Vector3 start, Vector3 end, float speed, float startDelay)
    {
        startPoint = start;
        endPoint = end;
        walkSpeed = speed;
        delay = startDelay;
        walked = 0f;
        total = Mathf.Max(0.1f, Vector3.Distance(start, end));
        transform.position = start;
        Vector3 dir = end - start; dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir);
        CurrentState = State.Waiting;
    }

    void Update()
    {
        if (CurrentState == State.Finished) return;
        float dt = Time.deltaTime;
        if (CurrentState == State.Waiting)
        {
            delay -= dt;
            if (delay <= 0f) CurrentState = State.Crossing;
            return;
        }
        walked += walkSpeed * dt;
        float t = Mathf.Clamp01(walked / total);
        transform.position = Vector3.Lerp(startPoint, endPoint, t);
        if (body != null) body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(walked * 4.2f)) * 0.06f, 0f);
        if (t >= 1f) CurrentState = State.Finished;
    }

    public static Pedestrian Create(int id, System.Random rng)
    {
        var go = new GameObject("Pedestrian_" + id);
        var p = go.AddComponent<Pedestrian>();
        p.id = id;
        var b = new GameObject("Body").transform;
        b.SetParent(go.transform, false);
        p.body = b;

        Color[] shirts =
        {
            new Color(0.85f, 0.2f, 0.2f), new Color(0.2f, 0.45f, 0.85f), new Color(0.95f, 0.75f, 0.2f),
            new Color(0.3f, 0.7f, 0.35f), new Color(0.75f, 0.35f, 0.75f), new Color(0.95f, 0.95f, 0.95f)
        };
        Color shirt = shirts[rng.Next(shirts.Length)];
        Color skin = new Color(0.78f, 0.58f, 0.42f);
        Color trousers = new Color(0.15f, 0.17f, 0.22f);

        SignalPrims.Prim(PrimitiveType.Cube, b, "LegL", new Vector3(-0.12f, 0.45f, 0f), new Vector3(0.16f, 0.9f, 0.2f), trousers);
        SignalPrims.Prim(PrimitiveType.Cube, b, "LegR", new Vector3(0.12f, 0.45f, 0f), new Vector3(0.16f, 0.9f, 0.2f), trousers);
        SignalPrims.Prim(PrimitiveType.Capsule, b, "Torso", new Vector3(0f, 1.25f, 0f), new Vector3(0.48f, 0.4f, 0.32f), shirt);
        SignalPrims.Prim(PrimitiveType.Sphere, b, "Head", new Vector3(0f, 1.78f, 0f), new Vector3(0.26f, 0.28f, 0.26f), skin);
        return p;
    }
}

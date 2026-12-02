using System.Collections.Generic;
using UnityEngine;

// Runtime state of one intersection's signal controller.
// Stage cycle: 0 E-W green, 1 E-W amber, 2 all red, 3 N-S green, 4 N-S amber, 5 all red.
public class SignalIntersection
{
    public Vector2Int node;
    public int stage;
    public float timer;
    public readonly TrafficLight[] lights = new TrafficLight[4];
}

// Drives every traffic light in the city. Crossing roads can never be green at the same time.
public class TrafficLightManager : MonoBehaviour
{
    public static TrafficLightManager Instance { get; private set; }

    public float greenDuration = 9f;
    public float amberDuration = 3f;
    public float allRedDuration = 1.5f;

    // (light, previous state) - fired every time a light changes
    public System.Action<TrafficLight, TrafficLightState> OnLightChanged;

    SignalIntersection[,] inters;
    SignalCityGrid grid;
    bool ready;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public void Init(SignalCityGrid g, List<TrafficLight> all, int seed)
    {
        grid = g;
        inters = new SignalIntersection[g.count, g.count];
        for (int x = 0; x < g.count; x++)
            for (int y = 0; y < g.count; y++)
                inters[x, y] = new SignalIntersection { node = new Vector2Int(x, y) };
        foreach (var l in all)
            if (g.InGrid(l.node)) inters[l.node.x, l.node.y].lights[l.dir] = l;
        Randomize(seed);
        ready = true;
    }

    // Random starting phase per intersection so the city is not in sync (no "green wave")
    public void Randomize(int seed)
    {
        if (inters == null) return;
        var rng = seed == 0 ? new System.Random() : new System.Random(seed);
        foreach (var it in inters)
        {
            it.stage = rng.Next(6);
            it.timer = (float)rng.NextDouble() * StageDuration(it.stage);
            Apply(it, false);
            foreach (var l in it.lights) if (l != null) l.StateElapsed = it.timer;
        }
    }

    public void SetDurations(float green, float amber, float allRed)
    {
        greenDuration = Mathf.Max(2f, green);
        amberDuration = Mathf.Max(0.8f, amber);
        allRedDuration = Mathf.Max(0.3f, allRed);
    }

    public float StageDuration(int s)
    {
        if (s == 0 || s == 3) return greenDuration;
        if (s == 1 || s == 4) return amberDuration;
        return allRedDuration;
    }

    public static TrafficLightState StateFor(int stage, int dir)
    {
        bool ew = dir < 2;
        switch (stage)
        {
            case 0: return ew ? TrafficLightState.Green : TrafficLightState.Red;
            case 1: return ew ? TrafficLightState.Amber : TrafficLightState.Red;
            case 3: return ew ? TrafficLightState.Red : TrafficLightState.Green;
            case 4: return ew ? TrafficLightState.Red : TrafficLightState.Amber;
            default: return TrafficLightState.Red;
        }
    }

    public TrafficLight Get(Vector2Int n, int d)
    {
        if (inters == null || grid == null || !grid.InGrid(n) || d < 0 || d > 3) return null;
        return inters[n.x, n.y].lights[d];
    }

    public SignalIntersection GetIntersection(Vector2Int n)
    {
        if (inters == null || grid == null || !grid.InGrid(n)) return null;
        return inters[n.x, n.y];
    }

    // Ends the current green early for one road (dilemma-zone amber). Returns false if that road is not green.
    public bool ForceAmber(Vector2Int n, bool ewAxis)
    {
        var it = GetIntersection(n);
        if (it == null) return false;
        int greenStage = ewAxis ? 0 : 3;
        if (it.stage != greenStage) return false;
        it.stage = greenStage + 1;
        it.timer = 0f;
        Apply(it, true);
        return true;
    }

    void Update()
    {
        if (!ready) return;
        float dt = Time.deltaTime;
        foreach (var it in inters)
        {
            foreach (var l in it.lights) if (l != null) l.StateElapsed += dt;
            it.timer += dt;
            int guard = 0;
            while (it.timer >= StageDuration(it.stage) && guard++ < 6)
            {
                it.timer -= StageDuration(it.stage);
                it.stage = (it.stage + 1) % 6;
                Apply(it, true);
            }
        }
    }

    void Apply(SignalIntersection it, bool notify)
    {
        for (int d = 0; d < 4; d++)
        {
            var l = it.lights[d];
            if (l == null) continue;
            var prev = l.State;
            if (l.SetState(StateFor(it.stage, d)) && notify && OnLightChanged != null)
                OnLightChanged(l, prev);
        }
    }
}

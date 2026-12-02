using System.Collections.Generic;
using UnityEngine;

public enum TrafficLightState { Red, Amber, Green }

// One signal for one approach of one intersection. The state is driven by TrafficLightManager
// (both directions on the same road share a phase; crossing roads are always opposite).
public class TrafficLight : MonoBehaviour
{
    public int id;
    public Vector2Int node;
    [Tooltip("Direction the controlled traffic is travelling: 0 east, 1 west, 2 north, 3 south")]
    public int dir;
    public Vector3 stopLinePosition;

    public readonly List<Renderer> redLamps = new List<Renderer>();
    public readonly List<Renderer> amberLamps = new List<Renderer>();
    public readonly List<Renderer> greenLamps = new List<Renderer>();

    public static Material RedOn, RedOff, AmberOn, AmberOff, GreenOn, GreenOff;

    public TrafficLightState State { get; private set; } = TrafficLightState.Red;
    public float StateElapsed { get; set; }
    public bool IsEW => dir < 2;
    public string Key => node.x + "_" + node.y + "_" + SignalCityGrid.DirNames[dir];

    bool initialised;

    // Returns true if the state actually changed
    public bool SetState(TrafficLightState s)
    {
        if (initialised && s == State) return false;
        initialised = true;
        State = s;
        StateElapsed = 0f;
        Refresh();
        return true;
    }

    public void Refresh()
    {
        Apply(redLamps, State == TrafficLightState.Red ? RedOn : RedOff);
        Apply(amberLamps, State == TrafficLightState.Amber ? AmberOn : AmberOff);
        Apply(greenLamps, State == TrafficLightState.Green ? GreenOn : GreenOff);
    }

    static void Apply(List<Renderer> list, Material m)
    {
        if (m == null) return;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null) list[i].sharedMaterial = m;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = State == TrafficLightState.Red ? Color.red :
                       State == TrafficLightState.Amber ? Color.yellow : Color.green;
        Gizmos.DrawWireSphere(stopLinePosition, 1.5f);
    }
}

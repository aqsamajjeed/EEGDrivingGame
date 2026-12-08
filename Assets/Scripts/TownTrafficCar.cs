using System.Collections.Generic;
using UnityEngine;

public class TownTrafficCar : MonoBehaviour
{
    public Vector3[] Waypoints;
    public float SpeedMs = 8f;
    public static Transform Player;
    static readonly List<TownTrafficCar> All = new List<TownTrafficCar>();
    int index;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // Something (the player or another van) right ahead in our lane: wait instead of driving through it.
    bool PathBlocked()
    {
        if (Player != null && Ahead(Player.position)) return true;
        foreach (var o in All)
            if (o != this && Ahead(o.transform.position)) return true;
        return false;
    }

    bool Ahead(Vector3 p)
    {
        Vector3 l = transform.InverseTransformPoint(p);
        return l.z > 0f && l.z < 5.5f && Mathf.Abs(l.x) < 1.8f;
    }

    public void Configure(Vector3[] waypoints, float speed, float offset)
    {
        Waypoints = waypoints;
        SpeedMs = speed;
        float total = 0f;
        for (int i = 0; i < waypoints.Length; i++)
            total += Vector3.Distance(waypoints[i], waypoints[(i + 1) % waypoints.Length]);
        if (total <= 0f) return;

        float d = Mathf.Repeat(offset, total);
        for (int i = 0; i < waypoints.Length; i++)
        {
            Vector3 a = waypoints[i];
            Vector3 b = waypoints[(i + 1) % waypoints.Length];
            float len = Vector3.Distance(a, b);
            if (d <= len)
            {
                transform.position = Vector3.Lerp(a, b, d / len);
                index = (i + 1) % waypoints.Length;
                transform.rotation = Quaternion.LookRotation((b - a).normalized, Vector3.up);
                return;
            }
            d -= len;
        }
    }

    void Update()
    {
        if (Waypoints == null || Waypoints.Length < 2 || PathBlocked()) return;
        Vector3 target = Waypoints[index];
        Vector3 dir = target - transform.position;
        dir.y = 0f;
        float dist = dir.magnitude;
        if (dist < 0.01f)
        {
            index = (index + 1) % Waypoints.Length;
            return;
        }
        Vector3 forward = dir / dist;
        Vector3 step = forward * SpeedMs * Time.deltaTime;
        if (step.magnitude >= dist)
        {
            transform.position = target;
            index = (index + 1) % Waypoints.Length;
        }
        else transform.position += step;
        transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }
}

using UnityEngine;

public class TownTrafficCar : MonoBehaviour
{
    public Vector3[] Waypoints;
    public float SpeedMs = 8f;
    int index;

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
        if (Waypoints == null || Waypoints.Length < 2) return;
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

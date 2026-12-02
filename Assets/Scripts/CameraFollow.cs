using UnityEngine;

/// <summary>
/// Third-person chase camera. It sits behind the car ON THE ROAD, so it
/// follows bends and hills smoothly, and looks a little way ahead.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public PlayerCarController car;
    [Tooltip("x = sideways, y = height, z = distance behind the car (negative)")]
    public Vector3 offset = new Vector3(0f, 3.2f, -7.5f);
    public float lookAhead = 12f;
    public float lookHeight = 1.0f;
    [Range(0f, 1f), Tooltip("How much the camera follows the car sideways (1 = fully)")]
    public float sideFollow = 0.8f;
    public float sideFollowSharpness = 6f;
    public float baseFov = 60f;
    public float maxSpeedFov = 70f;

    Camera cam;
    float smoothD;

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    public void Snap()
    {
        if (car != null) smoothD = car.VisualRoadD * sideFollow;
        Place();
    }

    void LateUpdate()
    {
        if (target == null) return;
        float dt = Time.deltaTime;
        if (car != null)
            smoothD = Mathf.Lerp(smoothD, car.VisualRoadD * sideFollow, 1f - Mathf.Exp(-sideFollowSharpness * dt));
        Place();

        if (cam != null && car != null)
        {
            float t = Mathf.Clamp01(car.SpeedMs / (car.maxSpeedKmh / 3.6f));
            float fov = Mathf.Lerp(baseFov, maxSpeedFov, t);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-3f * dt));
        }
    }

    void Place()
    {
        if (target == null) return;
        if (car == null || car.Path == null)
        {
            transform.position = target.position + target.rotation * offset;
            transform.rotation = Quaternion.LookRotation(target.position + target.forward * lookAhead - transform.position, Vector3.up);
            return;
        }

        RoadPath path = car.Path;
        float s = car.VisualRoadS;
        Vector3 pos = path.Point(s + offset.z, smoothD + offset.x, offset.y);
        // never dip below the car's own height on a crest
        float minY = target.position.y + offset.y * 0.6f;
        if (pos.y < minY) pos.y = minY;
        Vector3 look = path.Point(s + lookAhead, Mathf.Lerp(smoothD, car.VisualRoadD, 0.5f), lookHeight);

        transform.position = pos;
        transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
    }
}
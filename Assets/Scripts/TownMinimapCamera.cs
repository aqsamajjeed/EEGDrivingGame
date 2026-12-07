using UnityEngine;

[RequireComponent(typeof(Camera))]
public class TownMinimapCamera : MonoBehaviour
{
    public const int MapLayer = 8;

    public Transform Follow;
    public Camera MapCamera;
    public RenderTexture Texture;

    public int textureSize = 512;
    public float normalZoom = 110f;
    public float fullMapZoom = 260f;
    public float zoomStep = 20f;
    public float minZoom = 55f;
    public float maxZoom = 320f;
    public bool northUp = false; // map turns with the car by default; V toggles
    public bool fullMap;

    Camera cam;
    float currentZoom;

    void Awake()
    {
        cam = GetComponent<Camera>();
        if (MapCamera == null) MapCamera = cam;
        cam.orthographic = true;
        cam.cullingMask = 1 << MapLayer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.10f, 0.12f, 0.14f, 1f);
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 400f;
        cam.aspect = 1f;

        if (Texture == null)
        {
            Texture = new RenderTexture(textureSize, textureSize, 16, RenderTextureFormat.ARGB32)
            {
                name = "TownMinimapRT",
                filterMode = FilterMode.Bilinear,
                antiAliasing = 1
            };
            Texture.Create();
        }
        cam.targetTexture = Texture;
        currentZoom = normalZoom;
        cam.orthographicSize = currentZoom;
    }

    void Update()
    {
        if (InputHelper.Pressed(GameKey.Tab)) fullMap = !fullMap;
        if (InputHelper.Pressed(GameKey.ViewMode)) northUp = !northUp;

        float activeZoom = fullMap ? fullMapZoom : normalZoom;
        if (InputHelper.Pressed(GameKey.ZoomIn)) activeZoom -= zoomStep;
        if (InputHelper.Pressed(GameKey.ZoomOut)) activeZoom += zoomStep;
        activeZoom = Mathf.Clamp(activeZoom, minZoom, maxZoom);
        if (fullMap) fullMapZoom = activeZoom;
        else normalZoom = activeZoom;

        float blend = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
        currentZoom = Mathf.Lerp(currentZoom, activeZoom, blend);
        cam.orthographicSize = currentZoom;

        Vector3 focus = new Vector3(0f, 120f, 0f);
        if (!fullMap && Follow != null)
            focus = new Vector3(Follow.position.x, 120f, Follow.position.z);
        transform.position = focus;

        Vector3 up = northUp || Follow == null ? Vector3.forward : Follow.forward;
        up.y = 0f;
        if (up.sqrMagnitude < 0.0001f) up = Vector3.forward;
        transform.rotation = Quaternion.LookRotation(Vector3.down, up.normalized);
    }

    void OnDestroy()
    {
        if (Texture != null) Texture.Release();
    }
}

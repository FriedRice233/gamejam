using UnityEngine;
using UnityEngine.Rendering;

// Switching artwork never replaces the original assets or changes gameplay geometry.
[DisallowMultipleComponent]
public sealed class BackgroundVariant : MonoBehaviour
{
    [SerializeField] private bool useNewBackground = true;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private SpriteRenderer newBackground;
    [SerializeField] private SpriteRenderer[] originalBackgrounds;
    [SerializeField] private bool[] originalEnabled;
    [SerializeField, Range(0f, 1f)] private float parallaxAmount = 0.25f;
    [SerializeField] private Volume pixelRendering;
    private PlayerCamera cameraMovement;
    private bool shuttingDown;

    public bool UsesNewBackground => useNewBackground;
    public Camera TargetCamera => targetCamera;
    public SpriteRenderer NewBackground => newBackground;
    public SpriteRenderer[] OriginalBackgrounds => originalBackgrounds;
    public float ParallaxAmount => parallaxAmount;
    public Volume PixelRendering => pixelRendering;
    public void ConfigurePixelRendering(Volume volume) { pixelRendering = volume; Apply(); }

    public void Configure(Camera camera, SpriteRenderer replacement, SpriteRenderer[] originals)
    {
        targetCamera = camera;
        cameraMovement = camera.GetComponent<PlayerCamera>();
        newBackground = replacement;
        originalBackgrounds = originals;
        originalEnabled = new bool[originals.Length];
        for (int i = 0; i < originals.Length; i++) originalEnabled[i] = originals[i].enabled;
        Apply();
    }

    public void Select(bool useNew) { useNewBackground = useNew; Apply(); }
    private void OnEnable() { shuttingDown = false; if (Application.isPlaying) Apply(); }
    private void OnApplicationQuit() { shuttingDown = true; }
    private void LateUpdate() { Apply(); }
    private void OnDisable()
    {
        if (!Application.isPlaying || shuttingDown) return;
        if (newBackground != null && newBackground.enabled) newBackground.enabled = false;
        if (pixelRendering != null && pixelRendering.enabled) pixelRendering.enabled = false;
        RestoreOriginalVisibility();
    }

    private void RestoreOriginalVisibility()
    {
        if (originalBackgrounds == null || originalEnabled == null) return;
        for (int i = 0; i < originalBackgrounds.Length && i < originalEnabled.Length; i++)
            if (originalBackgrounds[i] != null && originalBackgrounds[i].enabled != originalEnabled[i])
                originalBackgrounds[i].enabled = originalEnabled[i];
    }

    public void Apply()
    {
        if (newBackground == null) return;
        bool ready = isActiveAndEnabled && useNewBackground && targetCamera != null &&
                     targetCamera.orthographic && newBackground.sprite != null;
        if (newBackground.enabled != ready) newBackground.enabled = ready;
        if (pixelRendering != null && pixelRendering.enabled != ready) pixelRendering.enabled = ready;
        if (!ready) { RestoreOriginalVisibility(); return; }

        if (cameraMovement == null) cameraMovement = targetCamera.GetComponent<PlayerCamera>();
        Vector2 center = targetCamera.transform.position;
        Vector2 travel = Vector2.zero;
        if (cameraMovement != null && cameraMovement.bounds)
        {
            Vector2 minimum = Vector2.Min(cameraMovement.minCameraPos, cameraMovement.maxCameraPos);
            Vector2 maximum = Vector2.Max(cameraMovement.minCameraPos, cameraMovement.maxCameraPos);
            center = (minimum + maximum) * 0.5f;
            travel = maximum - minimum;
        }

        // Leave enough image beyond the viewport for the entire camera travel range.
        // A fixed scale prevents zooming/popping as the camera moves across the level.
        Vector3 size = newBackground.sprite.bounds.size;
        float height = targetCamera.orthographicSize * 2f;
        float parallax = Mathf.Clamp01(parallaxAmount);
        float scale = Mathf.Max((height + travel.y * parallax) / size.y,
            (height * targetCamera.aspect + travel.x * parallax) / size.x) * 1.01f;
        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        Vector3 localScale = new Vector3(scale / Mathf.Max(Mathf.Abs(parentScale.x), 0.0001f),
            scale / Mathf.Max(Mathf.Abs(parentScale.y), 0.0001f), 1f);
        if (transform.localScale != localScale) transform.localScale = localScale;

        // Move more slowly than the camera in world space so the ruins scroll on screen.
        Vector3 cameraPosition = targetCamera.transform.position;
        Vector2 offset = (center - (Vector2)cameraPosition) * parallax;
        offset.x = Mathf.Clamp(offset.x, -travel.x * parallax * 0.5f, travel.x * parallax * 0.5f);
        offset.y = Mathf.Clamp(offset.y, -travel.y * parallax * 0.5f, travel.y * parallax * 0.5f);
        transform.position = cameraPosition + new Vector3(offset.x, offset.y,
            Mathf.Max(1f, targetCamera.nearClipPlane + 0.1f));

        if (originalBackgrounds == null) return;
        foreach (SpriteRenderer original in originalBackgrounds)
            if (original != null && original.enabled) original.enabled = false;
    }
}

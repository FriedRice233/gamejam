using UnityEngine;
using UnityEngine.Sprites;

// Quantize artwork only. Never round the actor transform, camera or physics position.
[ExecuteAlways, DefaultExecutionOrder(850), DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class FishPixelStyle : MonoBehaviour
{
    public Material pixelMaterial;
    public float pixelsPerWorldUnit = 32f;
    [Tooltip("Largest opaque body width in this atlas, in sprite-local units. Stable across animation frames.")]
    public float referenceBodyWidth = 1f;
    private SpriteRenderer target;
    private Sprite lastSprite;
    private Vector3 lastScale;
    private float lastDensity;
    private MaterialPropertyBlock properties;

    private void OnEnable() { Refresh(true); }
    private void OnValidate() { Refresh(true); }
    private void LateUpdate() { Refresh(); }

    public void Refresh(bool force = false)
    {
        if (target == null) target = GetComponent<SpriteRenderer>();
        if (target == null || pixelMaterial == null || target.sprite == null) return;
        Sprite sprite = target.sprite;
        Vector3 scale = transform.lossyScale;
        if (!force && sprite == lastSprite && scale == lastScale && pixelsPerWorldUnit == lastDensity &&
            target.sharedMaterial == pixelMaterial) return;
        target.sharedMaterial = pixelMaterial;
        Vector4 uv = DataUtility.GetOuterUV(sprite);
        float body = Mathf.Max(referenceBodyWidth, 0.01f);
        float density = Mathf.Clamp(pixelsPerWorldUnit * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)),
            26f / body, 96f / body);
        // Atlas UVs are normalized to the current frame before quantization. The grid is
        // anchored to the common object pivot, so an animated frame cannot shift its phase.
        if (properties == null) properties = new MaterialPropertyBlock();
        target.GetPropertyBlock(properties);
        properties.SetVector("_FrameUV", new Vector4(uv.x, uv.y, uv.z - uv.x, uv.w - uv.y));
        properties.SetVector("_FrameLocal", new Vector4(-sprite.pivot.x / sprite.pixelsPerUnit,
            -sprite.pivot.y / sprite.pixelsPerUnit, sprite.rect.width / sprite.pixelsPerUnit,
            sprite.rect.height / sprite.pixelsPerUnit));
        properties.SetFloat("_GridDensity", density);
        target.SetPropertyBlock(properties);
        lastSprite = sprite; lastScale = scale; lastDensity = pixelsPerWorldUnit;
    }
}

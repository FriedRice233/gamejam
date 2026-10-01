using UnityEngine;
using UnityEngine.UI;

// A brief startup cue; the map keeps the cue visible because the fish is tiny there.
[DefaultExecutionOrder(600)]
[RequireComponent(typeof(ReferenceReefWorld))]
public sealed class ReferenceReefPlayerLocator : MonoBehaviour
{
    private ReferenceReefWorld world;
    private Text label;
    private RectTransform marker;
    private GameObject canvasObject;
    private float showUntil;

    private void Start()
    {
        world = GetComponent<ReferenceReefWorld>();
        canvasObject = new GameObject("Player location cue", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1672, 941);
        var cue = new GameObject("You", typeof(RectTransform), typeof(Text), typeof(Outline));
        cue.transform.SetParent(canvasObject.transform, false);
        marker = cue.GetComponent<RectTransform>();
        marker.sizeDelta = new Vector2(120, 60);
        marker.pivot = new Vector2(0.5f, 0);
        label = cue.GetComponent<Text>();
        label.font = RegrowthLocalization.Font;
        label.text = RegrowthLocalization.Text("legacy.you");
        label.fontSize = 19;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color(1f, 0.87f, 0.43f, 1f);
        label.raycastTarget = false;
        var outline = cue.GetComponent<Outline>();
        outline.effectColor = new Color(0.01f, 0.025f, 0.07f, 0.95f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        ShowFor(7f);
    }

    public void ShowFor(float seconds) { showUntil = Time.unscaledTime + seconds; }

    private void LateUpdate()
    {
        if (label == null || world == null) return;
        label.text = RegrowthLocalization.Text("legacy.you");
        bool visible = world.targetCamera != null && world.playerMovement != null &&
            world.playerMovement.gameObject.activeInHierarchy && (world.overview || Time.unscaledTime < showUntil);
        label.enabled = visible;
        if (!visible) return;
        Vector3 point = world.targetCamera.WorldToViewportPoint(world.playerMovement.transform.position);
        marker.anchorMin = marker.anchorMax = new Vector2(Mathf.Clamp(point.x, 0.04f, 0.96f), Mathf.Clamp(point.y, 0.03f, 0.85f));
        marker.anchoredPosition = new Vector2(0, world.overview ? 10 : 25);
        Color color = label.color;
        color.a = world.overview ? 1f : Mathf.Clamp01((showUntil - Time.unscaledTime) / 0.6f);
        label.color = color;
    }

    private void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
    }
}

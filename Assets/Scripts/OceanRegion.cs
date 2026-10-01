using UnityEngine;

// Shared navigable volume for the expanded level. Dimensions are editable.
[DefaultExecutionOrder(100)]
public class OceanRegion : MonoBehaviour
{
    public Transform swimmer;
    public Rect waterBounds = new Rect(-60, -80, 120, 100);
    public float deepWaterLine = -30;
    private Camera view;
    private PlayerCamera follow;
    private GUIStyle depthStyle;

    private void Start()
    {
        view = Camera.main;
        if (view != null) follow = view.GetComponent<PlayerCamera>();
    }

    private void LateUpdate()
    {
        if (swimmer == null) return;
        Vector3 p = swimmer.position;
        p.x = Mathf.Clamp(p.x, waterBounds.xMin + 1, waterBounds.xMax - 1);
        p.y = Mathf.Clamp(p.y, waterBounds.yMin + 1, waterBounds.yMax - 1);
        swimmer.position = p;
        if (follow == null || view == null) return;
        float halfHeight = view.orthographicSize;
        float halfWidth = Mathf.Min(halfHeight * view.aspect, waterBounds.width / 2);
        follow.bounds = true;
        follow.minCameraPos = new Vector3(waterBounds.xMin + halfWidth, waterBounds.yMin + halfHeight, -10);
        follow.maxCameraPos = new Vector3(waterBounds.xMax - halfWidth, waterBounds.yMax - halfHeight, -10);
        Vector3 c = view.transform.position;
        c.x = Mathf.Clamp(c.x, follow.minCameraPos.x, follow.maxCameraPos.x);
        c.y = Mathf.Clamp(c.y, follow.minCameraPos.y, follow.maxCameraPos.y);
        view.transform.position = c;
    }

    private void OnGUI()
    {
        if (swimmer == null) return;
        float y = swimmer.position.y;
        string zone = y > -12 ? "SHALLOWS" : y > deepWaterLine ? "TWILIGHT SLOPE" : "DEEP WATER";
        if (depthStyle == null) depthStyle = new GUIStyle(GUI.skin.box) { fontSize = 14 };
        RegrowthPixelText.Box(new Rect(Screen.width - 215, 18, 195, 55),
            zone + "\nDepth  " + Mathf.Max(0, Mathf.RoundToInt(waterBounds.yMax - y)) + " m", depthStyle);
    }
}

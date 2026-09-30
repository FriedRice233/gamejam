using UnityEngine;

public class OceanHabitat : MonoBehaviour
{
    public Rect area = new Rect(-55, -75, 110, 90);

    public Vector2 Constrain(Vector2 point)
    {
        return new Vector2(Mathf.Clamp(point.x, area.xMin, area.xMax),
            Mathf.Clamp(point.y, area.yMin, area.yMax));
    }
}

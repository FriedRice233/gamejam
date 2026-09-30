using UnityEngine;

public class RegrowthDepthAtmosphere:MonoBehaviour
{
    public RegrowthGame game;
    public SpriteRenderer cameraBackground;
    Color original;
    void Start(){if(cameraBackground!=null)original=cameraBackground.color;}
    void LateUpdate()
    {
        if(cameraBackground==null||game==null)return;
        float height=game.gameCamera.orthographicSize*2;
        Vector3 size=cameraBackground.bounds.size;
        float fit=Mathf.Max(height*game.gameCamera.aspect/size.x,height/size.y)*1.002f;
        cameraBackground.transform.localScale*=fit;
        float depth=Mathf.InverseLerp(game.deepBoundaryY+8,game.deepBoundaryY-24,game.actor.position.y);
        cameraBackground.color=Color.Lerp(original,new Color(.2f,.32f,.56f,original.a),depth);
    }
}

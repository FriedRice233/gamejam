using UnityEngine;

// Original user-supplied frames, with point-filtered fill masks confined to
// their existing interiors. Ratios clip the fill without stretching its pixels.
public sealed class RegrowthHealthBarSkin
{
    public readonly Texture2D healthFrame, experienceFrame, enemyFrame;
    public readonly Texture2D healthFill, experienceFill, enemyFill;
    public readonly Rect healthWell=new Rect(108,62,275,37);
    public readonly Rect experienceWell=new Rect(108,62,282,37);
    public readonly Rect enemyWell=new Rect(76,51,935,62);
    public bool IsComplete { get { return healthFrame!=null&&experienceFrame!=null&&enemyFrame!=null&&healthFill!=null&&experienceFill!=null&&enemyFill!=null; } }
    public RegrowthHealthBarSkin()
    {
        healthFrame=Load("health-frame"); experienceFrame=Load("experience-frame"); enemyFrame=Load("enemy-frame");
        healthFill=Load("health-fill"); experienceFill=Load("experience-fill"); enemyFill=Load("enemy-fill");
    }
    static Texture2D Load(string name)
    {
        var texture=Resources.Load<Texture2D>("RegrowthHealthBars/"+name);
        if(texture!=null){texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;}
        return texture;
    }
    public static float Ratio(float value,float maximum) { return maximum>0?Mathf.Clamp01(value/maximum):0; }
    public static Rect WellRect(Rect frame,Texture2D texture,Rect well)
    {
        return new Rect(frame.x+well.x*frame.width/texture.width,frame.y+well.y*frame.height/texture.height,
            well.width*frame.width/texture.width,well.height*frame.height/texture.height);
    }
    public static Rect FilledRect(Rect well,float ratio)
    {
        return new Rect(well.x,well.y,well.width*Mathf.Clamp01(ratio),well.height);
    }
    public static Rect Draw(Rect rect,Texture2D frame,Texture2D fill,Rect well,float ratio,bool transparentWell=false)
    {
        Rect interior=WellRect(rect,frame,well);
        Color previous=GUI.color;
        if(transparentWell)
        {
            GUI.color=new Color(.015f,.04f,.085f,.97f);
            GUI.DrawTexture(interior,Texture2D.whiteTexture);
        }
        GUI.color=Color.white;
        GUI.DrawTexture(rect,frame,ScaleMode.StretchToFill,true);
        float amount=Mathf.Clamp01(ratio);
        if(amount>0)GUI.DrawTextureWithTexCoords(FilledRect(interior,amount),fill,new Rect(0,0,amount,1),true);
        GUI.color=previous;
        return interior;
    }
}

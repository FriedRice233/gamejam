using UnityEngine;

// English names on the supplied cards, indexed by the existing ability IDs.
public static class RegrowthSkillCardArt
{
    public static readonly string[] CardNames={"SWEEP","PROPEL","LONGARM","SPEED","INKMIST","SUCTION","CAMO","ABSORB","VENOM","SHIELD"};
    public const float Width=61*1.5f,Height=82*1.5f,PassiveScale=.75f,Gap=12;
    // Ignore transparent export padding; include the complete card, side
    // letters and its shadow. All ten source PNGs remain byte-for-byte intact.
    public static readonly Rect UV=new Rect(35f/128,27f/128,61f/128,82f/128);
    static Texture2D[] textures=new Texture2D[RegrowthAbilities.Count];
    public static Texture2D TextureFor(int ability)
    {
        if(ability<0||ability>=textures.Length)return null;
        if(textures[ability]==null)textures[ability]=Resources.Load<Texture2D>("RegrowthSkillCards/"+CardNames[ability]);
        return textures[ability];
    }
    public static void Draw(Rect rect,int ability,float cooldownFraction=0)
    {
        var texture=TextureFor(ability);if(texture==null)return;
        // Cards always use their original lettering; only the HUD row headings
        // switch language in RegrowthUI.SkillHUD.
        GUI.DrawTextureWithTexCoords(rect,texture,UV,true);
        if(cooldownFraction<=0)return;
        float fraction=Mathf.Clamp01(cooldownFraction);
        Rect mask=RegrowthUI.CooldownMaskRect(rect,fraction);
        Rect uv=new Rect(UV.x,UV.y+UV.height*(1-fraction),UV.width,UV.height*fraction);
        // Tint the same alpha silhouette black so the mask follows the rounded
        // card edges, instead of painting an opaque rectangle over the reef.
        Color previous=GUI.color;GUI.color=new Color(0,0,0,.65f);
        GUI.DrawTextureWithTexCoords(mask,texture,uv,true);GUI.color=previous;
    }
}

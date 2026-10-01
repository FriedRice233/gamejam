using UnityEngine;

// v0.9 pixel effects; status and reward logic are kept in their owners.
public sealed partial class RegrowthSkillEffect
{
    void DrawExpanded()
    {
        switch(Kind)
        {
            case RegrowthSkillEffectKind.SalivaJet: DrawSalivaJet(); break;
            case RegrowthSkillEffectKind.Paralysis: DrawParalysis(); break;
            case RegrowthSkillEffectKind.ParalysisField: DrawParalysisField(); break;
            case RegrowthSkillEffectKind.WaterBarrier: DrawBarrier(); break;
            case RegrowthSkillEffectKind.BarrierBreak: DrawBarrierBreak(); break;
            case RegrowthSkillEffectKind.BarrierField: DrawBarrierField(); break;
            case RegrowthSkillEffectKind.NutrientPull: DrawNutrientPull(); break;
            case RegrowthSkillEffectKind.StickyTrail:
                pixels.Dot(Vector2.zero,.09f,new Color(.69f,.92f,.3f,.55f*Fade));
                pixels.Dot(new Vector2(.1f,-.08f),.045f,new Color(.84f,1,.53f,.45f*Fade));break;
        }
    }
    void DrawSalivaJet()
    {
        Vector2 side=new Vector2(-direction.y,direction.x);
        float extension=Mathf.SmoothStep(0,1,Mathf.Clamp01((age-.05f)/.09f));
        if(age<.08f)
        {
            for(int i=0;i<3;i++)pixels.Dot(direction*.6f+side*(i-1)*.12f,.0625f,new Color(.86f,1,.53f,.8f));
        }
        for(int lane=-1;lane<=1;lane++)
        {
            Vector2 last=direction*.55f;
            for(int i=1;i<=18;i++)
            {
                float u=i/18f;Vector2 p=direction*Mathf.Lerp(.55f,radius*extension,u)+side*(lane*.055f+Mathf.Sin(u*10-age*14)*.035f);
                pixels.Line(last,p,lane==0?.055f:.03125f,new Color(.72f+.1f*u,.94f,.32f+.3f*u,Fade*(lane==0?.9f:.45f)));last=p;
            }
        }
        for(int i=0;i<9;i++)
        {
            float u=Mathf.Repeat(age*2.2f+i*.113f,1);
            pixels.Dot(direction*radius*extension*u+side*Mathf.Sin(i*2+age*6)*.13f,.05f,new Color(.88f,1,.66f,.65f*Fade));
        }
    }
    void DrawParalysis()
    {
        for(int i=0;i<6;i++)
        {
            float a=i*60+Mathf.Sin(age*7)*4;Vector2 d=RegrowthSkillMesh.Direction(a),side=new Vector2(-d.y,d.x);
            Vector2 p=d*radius;Color c=new Color(.86f,.98f,.35f,(.55f+.25f*Mathf.Sin(age*12+i))*Fade);
            pixels.Line(p-side*.1f-d*.08f,p+d*.02f,.04f,c);pixels.Line(p+d*.02f,p+side*.08f-d*.06f,.04f,c);
        }
        pixels.Arc(Vector2.zero,radius*.82f,20,140,.035f,new Color(.7f,1,.47f,.28f*Fade));
        if(sticky)
        {
            // The cyan chevrons identify the back of a paralyzed crustacean.
            Vector2 side=new Vector2(-direction.y,direction.x),p=-direction*(radius+.35f);
            pixels.Line(p-direction*.17f-side*.12f,p,.05f,new Color(.56f,1,.9f,Fade));
            pixels.Line(p-direction*.17f+side*.12f,p,.05f,new Color(.56f,1,.9f,Fade));
        }
    }
    void DrawParalysisField()
    {
        float grow=Mathf.SmoothStep(0,1,Mathf.Clamp01(age/.18f));
        for(int i=0;i<8;i++)
        {
            Vector2 p=RegrowthSkillMesh.Direction(i*137.5f)*radius*.53f*grow;
            pixels.Ellipse(p,new Vector2(.5f,.32f)*grow,new Color(.4f,.55f,.09f,.23f*Fade));
            pixels.Dot(p+Vector2.up*Mathf.Repeat(age*.3f+i*.1f,.35f),.05f,new Color(.84f,1,.4f,.65f*Fade));
        }
        for(int i=0;i<4;i++)pixels.Arc(Vector2.zero,radius*.94f,i*90+5,i*90+45,.035f,new Color(.78f,.96f,.32f,.4f*Fade));
    }
    void DrawBarrier()
    {
        float grow=Mathf.Lerp(.75f,1,Mathf.SmoothStep(0,1,Mathf.Clamp01(age/.16f))),r=radius*grow;
        pixels.Arc(Vector2.zero,r,0,360,.055f,new Color(.24f,.72f,1,.78f*Fade));
        pixels.Arc(Vector2.zero,r-.07f,35,140,.035f,new Color(.81f,.98f,1,.92f*Fade));
        pixels.Arc(Vector2.zero,r+.045f,200+age*35,275+age*35,.035f,new Color(.42f,.89f,1,.5f*Fade));
        for(int i=0;i<8;i++)
        {
            Vector2 p=RegrowthSkillMesh.Direction(i*45+age*32)*r;
            pixels.Dot(p,i%2==0?.0625f:.03125f,new Color(.77f,.96f,1,.8f*Fade));
        }
        // Two small inward water streaks accompany formation, no opaque fill.
        if(age<.2f)for(int i=0;i<2;i++)pixels.Arc(Vector2.zero,r*.82f,age*480+i*180,age*480+i*180+55,.055f,new Color(.7f,.95f,1,(1-age/.2f)*.7f));
    }
    void DrawBarrierBreak()
    {
        float t=age/lifetime;
        for(int i=0;i<18;i++)
        {
            Vector2 d=RegrowthSkillMesh.Direction(i*137.508f),p=d*radius*(.75f+t*.7f)+Vector2.down*t*t*.18f;
            pixels.Line(p,p+d*(.1f*(1-t)),.035f+(i%3)*.012f,new Color(.53f,.89f,1,Fade*.85f));
        }
    }
    void DrawBarrierField()
    {
        pixels.Arc(Vector2.zero,radius,0,360,.04f,new Color(.36f,.82f,1,.4f*Fade));
        Vector2 center=Vector2.up*(.15f+Mathf.Sin(age*3)*.08f);
        pixels.Arc(center,.27f,0,360,.04f,new Color(.37f,.84f,1,.85f*Fade));
        pixels.Arc(center,.19f,35,130,.035f,new Color(.86f,.98f,1,Fade));
        for(int i=0;i<4;i++)pixels.Dot(RegrowthSkillMesh.Direction(i*90+age*30)*radius*.8f,.04f,new Color(.52f,.87f,1,.6f*Fade));
    }
    void DrawNutrientPull()
    {
        for(int i=0;i<8;i++)
        {
            float a=i*45,t=Mathf.Repeat(age*.6f+i*.11f,1);
            Vector2 d=RegrowthSkillMesh.Direction(a+age*12),p=d*radius*(1-t);
            pixels.Line(d*radius*.18f,d*radius*.92f,.03125f,new Color(.38f,.82f,.49f,.18f*Fade));
            pixels.Dot(p,.045f,new Color(.7f,1,.67f,.75f*Fade));
        }
        pixels.Arc(Vector2.zero,.16f,0,360,.035f,new Color(.7f,1,.72f,.6f*Fade));
    }
}

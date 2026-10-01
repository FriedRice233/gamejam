using UnityEngine;

public class RegrowthEffect : MonoBehaviour
{
    Material material;LineRenderer line;Mesh fillMesh;Color tint;float expires,lifetime;
    public void Initialize(Color color,float radius,float life)
    {
        tint=color;lifetime=life;expires=Time.time+life;
        material=new Material(Shader.Find("Sprites/Default"));line=gameObject.AddComponent<LineRenderer>();line.sharedMaterial=material;
        line.useWorldSpace=false;line.loop=true;line.positionCount=48;line.startWidth=line.endWidth=.08f;line.sortingOrder=12;
        for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;line.SetPosition(i,new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*radius);}
        line.startColor=line.endColor=color;
        if(life>1&&radius>1)
        {
            fillMesh=new Mesh();var vertices=new Vector3[49];var colors=new Color[49];var triangles=new int[48*3];
            Color fill=color;fill.a=.18f;colors[0]=fill;
            for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;vertices[i+1]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*radius;colors[i+1]=fill;triangles[i*3]=0;triangles[i*3+1]=i+1;triangles[i*3+2]=(i+1)%48+1;}
            fillMesh.vertices=vertices;fillMesh.colors=colors;fillMesh.uv=new Vector2[49];fillMesh.triangles=triangles;fillMesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh=fillMesh;var renderer=gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=11;
        }
    }
    void Update(){if(Time.time>=expires){Destroy(gameObject);return;}Color c=tint;c.a*=Mathf.Clamp01((expires-Time.time)/Mathf.Min(lifetime,.4f));line.startColor=line.endColor=c;}
    void OnDestroy(){if(material!=null)Destroy(material);if(fillMesh!=null)Destroy(fillMesh);}
}

public class RegrowthNutrient : MonoBehaviour
{
    RegrowthGame game;int heal,xp;float expires,revealAt;bool visible;
    RegrowthSkillMesh trail;
    public RegrowthGame Owner { get { return game; } }
    public void Initialize(RegrowthGame owner,int health,int experience,bool showVisual=true)
    {
        game=owner;heal=health;xp=experience;expires=Time.time+30;revealAt=Time.time+.6f;visible=showVisual;if(showVisual)ShowVisual();
    }
    void ShowVisual()
    {
        var fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.NutritionPickup,transform.position,.2f,Mathf.Max(.01f,expires-Time.time),Vector2.zero,transform);fx.transform.SetParent(transform,true);
    }
    void Update(){Advance(Time.deltaTime);}
    public void Advance(float seconds)
    {
        if(game==null||game.actor==null){Destroy(gameObject);return;}
        if(Time.timeScale==0||game.MenuOpen||game.Phase!=RegrowthPhase.Playing)return;
        if(!visible&&Time.time>=revealAt){visible=true;ShowVisual();}
        float d=Vector2.Distance(transform.position,game.actor.position);
        if(d<.9f){game.Nutrition(heal,xp);Destroy(gameObject);return;}
        Vector3 target=game.actor.position;bool pulling=d<(game.SiphonActive?6:4),fieldPull=false;
        foreach(var remnant in game.remnants)
            if(remnant!=null&&remnant.slot==7&&remnant.FieldActive&&Vector2.Distance(transform.position,remnant.transform.position)<3)
            {target=remnant.transform.position;pulling=true;fieldPull=true;break;}
        if(pulling&&Physics2D.Linecast(transform.position,target,game.terrainLayers).collider!=null)pulling=false;
        if(pulling)transform.position=Vector3.MoveTowards(transform.position,target,(fieldPull?2:3)*Mathf.Max(0,seconds));
        if(trail==null&&(fieldPull||game.SiphonActive))trail=RegrowthSkillMesh.Create(transform,"Nutrient attraction thread",21);
        if(trail!=null)
        {
            trail.Begin();
            if(pulling&&(fieldPull||game.SiphonActive))
            {
                Vector2 towards=target-transform.position;float length=Mathf.Min(towards.magnitude,1.1f);
                trail.Line(Vector2.zero,towards.normalized*length,.03125f,new Color(.51f,1,.65f,.45f));
                trail.Dot(towards.normalized*length,.045f,new Color(.81f,1,.76f,.75f));
            }
            trail.End();
        }
        if(Time.time>expires)Destroy(gameObject);
    }
}

public class RegrowthRemnant : MonoBehaviour
{
    public int slot;public float expires;RegrowthGame game;float activates,fieldUntil;bool used;
    public bool FieldActive { get { return Time.time<fieldUntil; } }
    public void Initialize(RegrowthGame owner,int index,bool longSweep,bool sticky)
    {
        game=owner;slot=index;expires=Time.time+6;activates=Time.time+.15f;
        float fieldLife=index==4?1:index==5||index==7||index==8?2:index==9?3:6;
        fieldUntil=Time.time+fieldLife;RegrowthSkillEffect fx=null;
        if(index==1)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.RadialJet,transform.position,3,.45f);
        if(index==3)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.WaterField,transform.position,2,fieldLife);
        if(index==4)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.Ink,transform.position,2,fieldLife);
        if(index==5)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.SlimeField,transform.position,2,fieldLife);
        if(index==6)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.CamoField,transform.position,2,fieldLife);
        if(index==7)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.NutrientPull,transform.position,3,fieldLife);
        if(index==8)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.ParalysisField,transform.position,1.8f,fieldLife);
        if(index==9)fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.BarrierField,transform.position,1,fieldLife);
        if(fx!=null)fx.transform.SetParent(transform,true);
        if(slot==0||slot==2)game.Sweep(transform.position,slot==2||longSweep?4.3f:2.8f,sticky,true,true);
        if(slot==1)foreach(var e in game.enemies.ToArray())if(e!=null){Vector2 d=e.transform.position-transform.position;if(d.magnitude<3)e.Push(d.normalized*2);}
    }
    void Update()
    {
        if(game==null||game.actor==null){Destroy(gameObject);return;}
        if(Time.time>=expires){Destroy(gameObject);return;}
        if(Time.timeScale==0||game.MenuOpen||game.Phase!=RegrowthPhase.Playing||!FieldActive)return;
        float distance=Vector2.Distance(transform.position,game.actor.position);
        if(slot==3&&distance<2)game.fastWaterUntil=Time.time+.5f;
        if(slot==5)foreach(var e in game.enemies)if(e!=null&&Vector2.Distance(transform.position,e.transform.position)<2)e.slowedUntil=Time.time+.5f;
        if(!used&&Time.time>=activates&&slot==6&&distance<2){used=true;game.GrantCamo(1);}
        if(!used&&Time.time>=activates&&slot==8)
        {
            used=true;
            foreach(var e in game.enemies.ToArray())if(e!=null&&!e.IsDefeated&&Vector2.Distance(transform.position,e.transform.position)<1.8f&&Physics2D.Linecast(transform.position,e.transform.position,game.terrainLayers).collider==null)e.Paralyze(1);
        }
        if(!used&&Time.time>=activates&&slot==9&&distance<1){used=true;game.GrantShield(.25f,2);if(transform.childCount>0){var fx=GetComponentInChildren<RegrowthSkillEffect>();if(fx!=null)fx.Stop();}}
    }
    void OnDestroy(){if(game!=null)game.remnants.Remove(this);}
}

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
    public void Initialize(RegrowthGame owner,int health,int experience,bool showVisual=true){game=owner;heal=health;xp=experience;expires=Time.time+30;revealAt=Time.time+.6f;visible=showVisual;if(showVisual)gameObject.AddComponent<RegrowthEffect>().Initialize(new Color(.6f,1,.45f),.2f,30);}
    void Update()
    {
        if(game==null||game.actor==null){Destroy(gameObject);return;}
        if(Time.timeScale==0)return;
        // The feeding sprite supplies the visual during a whip kill. If the
        // player swims away before collection, the ordinary pickup reappears.
        if(!visible&&Time.time>=revealAt){visible=true;gameObject.AddComponent<RegrowthEffect>().Initialize(new Color(.6f,1,.45f),.2f,Mathf.Max(.01f,expires-Time.time));}
        float d=Vector2.Distance(transform.position,game.actor.position);
        if(d<.9f){game.Nutrition(heal,xp);Destroy(gameObject);return;}
        if(d<(game.Has(7)?6:4))transform.position=Vector3.MoveTowards(transform.position,game.actor.position,5*Time.deltaTime);
        if(Time.time>expires)Destroy(gameObject);
    }
    public void PullTo(Vector3 center)
    {
        if(Time.timeScale==0||Vector2.Distance(transform.position,center)>2)return;
        transform.position=Vector3.MoveTowards(transform.position,center,3*Time.deltaTime);
    }
}

public class RegrowthRemnant : MonoBehaviour
{
    public int slot;public float expires;RegrowthGame game;float activates;bool used;
    public void Initialize(RegrowthGame owner,int index,bool longSweep,bool sticky)
    {
        game=owner;slot=index;expires=Time.time+(index==7||index==5?2:index==4?1:6);activates=Time.time+.35f;
        GameObject field=gameObject;
        if(index==5){field=new GameObject("Short-lived slime field");field.transform.SetParent(transform,false);}
        field.AddComponent<RegrowthEffect>().Initialize(index==4?new Color(.5f,.3f,.8f):index==7?new Color(.35f,1,.45f):new Color(.35f,1,.8f),2,expires-Time.time);
        if(slot==0||slot==2)game.Sweep(transform.position,slot==2||longSweep?4.3f:2.8f,sticky,true,true);
        if(slot==1)foreach(var e in game.enemies.ToArray())if(e!=null){Vector2 d=e.transform.position-transform.position;if(d.magnitude<3)e.Push(d.normalized*2);}
    }
    void Update()
    {
        if(game==null||game.actor==null){Destroy(gameObject);return;}
        if(Time.time>=expires){Destroy(gameObject);return;}
        if(Time.timeScale==0)return;
        float distance=Vector2.Distance(transform.position,game.actor.position);
        if(slot==3&&distance<2)game.fastWaterUntil=Time.time+.5f;
        if(slot==5&&Time.time<activates-.35f+2)foreach(var e in game.enemies)if(e!=null&&Vector2.Distance(transform.position,e.transform.position)<2)e.slowedUntil=Time.time+.5f;
        if(!used&&Time.time>=activates&&slot==6&&distance<2){used=true;game.GrantCamo(1);}
        if(slot==7)foreach(var nutrient in FindObjectsOfType<RegrowthNutrient>())nutrient.PullTo(transform.position);
    }
    void OnDestroy(){if(game!=null)game.remnants.Remove(this);}
}

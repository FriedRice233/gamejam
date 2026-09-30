using UnityEngine;

public class RegrowthEnemy : MonoBehaviour
{
    public RegrowthGame game;
    public int kind, sizeTier, health, maxHealth;
    public string state="游弋";
    public float slowedUntil;
    SpriteRenderer visual;
    public Collider2D BodyCollider { get; private set; }
    Vector2 heading, committedDirection;
    float nextDecision, stateUntil, nextAttack;
    bool dead, alternate;
    Material crabMaterial;
    public void Initialize(RegrowthGame owner,int type,Sprite sprite)
    {
        game=owner;kind=type;sizeTier=kind<4?4:9;
        health=maxHealth=kind<4?game.tuning.normalHealth:kind==6?game.tuning.bossHealth:game.tuning.eliteHealth;
        visual=gameObject.AddComponent<SpriteRenderer>();visual.sprite=sprite;visual.sortingLayerName="GameObjects";visual.sortingOrder=8;
        BodyCollider=RegrowthContact.AddBody(visual);
        float size=kind<4?1.3f:kind==6?5:3;
        transform.localScale=Vector3.one*(size/Mathf.Max(sprite.bounds.size.x,sprite.bounds.size.y));
        if(game.fishPixelMaterial!=null){var pixels=gameObject.AddComponent<FishPixelStyle>();pixels.pixelMaterial=game.fishPixelMaterial;pixels.referenceBodyWidth=sprite.bounds.size.x;pixels.Refresh(true);}
        visual.color=kind==1?new Color(1,.62f,.4f):kind==4?new Color(1,.65f,.8f):kind==5?new Color(.7f,.75f,1):Color.white;
        heading=Random.insideUnitCircle.normalized;nextAttack=Time.time+2;
        if(kind==1&&game.fishPixelMaterial==null)
        {
            crabMaterial=new Material(Shader.Find("Sprites/Default"));float unit=1/transform.localScale.x;
            for(int side=-1;side<=1;side+=2)for(int leg=0;leg<3;leg++)
            {
                var child=new GameObject("Crab leg");child.transform.SetParent(transform,false);var line=child.AddComponent<LineRenderer>();
                line.sharedMaterial=crabMaterial;line.useWorldSpace=false;line.positionCount=3;line.sortingLayerName="GameObjects";line.sortingOrder=7;line.startWidth=.09f*unit;line.endWidth=.03f*unit;
                line.startColor=line.endColor=new Color(.95f,.5f,.25f);
                line.SetPosition(0,new Vector3(side*.25f,-.05f,0)*unit);
                line.SetPosition(1,new Vector3(side*.6f,(leg-1)*.22f,0)*unit);
                line.SetPosition(2,new Vector3(side*.76f,(leg-1)*.34f-.12f,0)*unit);
            }
        }
    }
    void OnDestroy(){if(crabMaterial!=null)Destroy(crabMaterial);}
    void Update()
    {
        if(game.Phase!=RegrowthPhase.Playing||Time.timeScale==0||dead)return;
        Vector2 delta=(Vector2)game.actor.position-(Vector2)transform.position;
        float distance=delta.magnitude;
        if(state=="蓄力")
        {
            if(Time.time>=stateUntil){state="冲锋";stateUntil=Time.time+(kind==6?1.1f:.8f);}
        }
        else if(state=="冲锋")
        {
            if(!Move(committedDirection*(kind==6?15:12)*Time.deltaTime)){state="撞墙眩晕";stateUntil=Time.time+1.8f;game.Flash(transform.position,Color.yellow,1,.35f);}
            else if(Time.time>=stateUntil){state="恢复";stateUntil=Time.time+1;}
            if(RegrowthContact.Touching(BodyCollider,game.BodyCollider))game.Damage(kind==6?game.tuning.bossDamage:game.tuning.chargeEliteDamage);
        }
        else if(state=="撞墙眩晕"||state=="恢复") {if(Time.time>=stateUntil)state="游弋";}
        else
        {
            bool detected=distance<(kind<4?5:12)&&!game.HiddenFrom(transform.position);
            if(detected)
            {
                heading=delta.normalized;
                if((kind==4||kind==6)&&Time.time>=nextAttack)
                {
                    nextAttack=Time.time+(kind==6?3.5f:4);
                    if(kind==6&&alternate){Shoot();alternate=false;state="恢复";stateUntil=Time.time+.7f;}
                    else{alternate=true;committedDirection=heading;state="蓄力";stateUntil=Time.time+.9f;game.Flash(transform.position,new Color(1,.3f,.35f),kind==6?2.5f:1.6f,.9f);}
                }
            }
            else if(Time.time>=nextDecision){heading=Random.insideUnitCircle.normalized;nextDecision=Time.time+Random.Range(1.5f,3.5f);}
            if(state=="游弋")
            {
                float speed=kind==5?1.5f:kind==1?1.1f:kind==3?2.8f:kind>=4?2.2f:2;
                if(!Move(heading*speed*(Time.time<slowedUntil?.35f:1)*Time.deltaTime)){heading=-heading;nextDecision=Time.time+1;}
                if(RegrowthContact.Touching(BodyCollider,game.BodyCollider))game.Damage(kind==5?game.tuning.slowEliteDamage:kind==6?game.tuning.bossDamage:kind==4?game.tuning.chargeEliteDamage:game.tuning.normalDamage);
            }
        }
        visual.flipX=heading.x<0;
    }
    bool Move(Vector2 step)
    {
        float radius=kind==6?1.3f:kind>=4?.7f:.35f;
        var hit=Physics2D.CircleCast(transform.position,radius,step.normalized,step.magnitude,game.terrainLayers);
        if(hit.collider!=null)return false;
        Vector2 target=(Vector2)transform.position+step;
        if(!game.world.Contains(target))return false;
        transform.position=target;return true;
    }
    public void Push(Vector2 step){Move(step);}
    public void Hit(int damage,Vector2 push,bool slow)
    {
        if(dead)return;health-=damage;Push(push);if(slow)slowedUntil=Time.time+2;
        game.Flash(transform.position,new Color(1,.6f,.4f),.6f,.18f);
        if(health<=0)Defeat(false);
    }
    public void Defeat(bool eaten){if(dead)return;dead=true;game.EnemyDefeated(this,eaten);Destroy(gameObject);}
    void Shoot()
    {
        for(int i=-2;i<=2;i++)
        {
            var go=new GameObject("Boss bubble");go.transform.position=transform.position;
            Vector2 direction=Quaternion.Euler(0,0,i*18)*heading;
            go.AddComponent<RegrowthBubble>().Initialize(game,direction);
        }
    }
}

public class RegrowthBubble : MonoBehaviour
{
    RegrowthGame game;Vector2 direction;float expires;CircleCollider2D bodyCollider;
    public void Initialize(RegrowthGame owner,Vector2 move){game=owner;direction=move;expires=Time.time+5;gameObject.AddComponent<RegrowthEffect>().Initialize(new Color(.8f,.4f,1),.38f,5);bodyCollider=gameObject.AddComponent<CircleCollider2D>();bodyCollider.radius=.38f;bodyCollider.isTrigger=true;}
    void Update(){if(Time.timeScale==0)return;transform.position+=(Vector3)(direction*6*Time.deltaTime);if(RegrowthContact.Touching(bodyCollider,game.BodyCollider)){game.Damage(game.tuning.bossDamage);Destroy(gameObject);}else if(Time.time>expires||Physics2D.OverlapCircle(transform.position,.3f,game.terrainLayers)!=null)Destroy(gameObject);}
}

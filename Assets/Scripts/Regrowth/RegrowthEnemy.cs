using UnityEngine;

public class RegrowthEnemy : MonoBehaviour
{
    public RegrowthGame game;
    public int kind, sizeTier, health, maxHealth;
    public string state="游弋";
    public float slowedUntil;
    public float paralyzedUntil;
    public bool IsCrustacean { get { return kind==1||kind==5; } }
    public bool IsParalyzed { get { return Time.time<paralyzedUntil; } }
    Vector2 paralysisFacing=Vector2.right;
    RegrowthSkillEffect paralysisVisual;
    public void Paralyze(float seconds)
    {
        if(dead)return;
        if(!IsParalyzed)paralysisFacing=enemyVisual!=null?(enemyVisual.FacingLeft?Vector2.left:Vector2.right):heading.sqrMagnitude>.01f?heading.normalized:Vector2.right;
        paralyzedUntil=Time.time+seconds;
        if(paralysisVisual!=null)paralysisVisual.Stop();
        paralysisVisual=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.Paralysis,transform.position,
            Mathf.Clamp(BodyCollider.bounds.extents.magnitude,.65f,1.9f),seconds,paralysisFacing,transform,IsCrustacean);
    }
    public bool PlayerIsBehind(Vector2 playerPosition)
    {
        Vector2 toPlayer=playerPosition-(Vector2)transform.position;
        return toPlayer.sqrMagnitude>.01f&&Vector2.Dot(toPlayer.normalized,paralysisFacing)<-.35f;
    }
    public RegrowthEnemy schoolLeader;
    public int schoolIndex;
    [SerializeField] int bossAttack;
    [SerializeField] Vector2 attackCenter;
    [SerializeField] SpriteRenderer visual;
    [SerializeField] Collider2D bodyCollider;
    public Collider2D BodyCollider { get { return bodyCollider; } }
    public RegrowthEnemyVisual EnemyVisual { get { return enemyVisual; } }
    public RegrowthPrismShark PrismShark { get { return prismShark; } }
    [SerializeField] RegrowthPrismShark prismShark;
    public Vector2 CommittedDirection { get { return committedDirection; } }
    public Vector2 AttackCenter { get { return attackCenter; } }
    public float StateTimeRemaining { get { return Mathf.Max(0,stateUntil-Time.time); } }
    public bool IsHostile { get { return kind>=4; } }
    public bool IsDefeated { get { return dead; } }
    bool CanTargetPlayer { get { return IsHostile&&game!=null&&game.actor!=null&&game.actor.position.y<game.deepBoundaryY; } }
    public float DetectionRange { get { return kind==RegrowthPrismShark.Kind&&game!=null&&game.tuning!=null?game.tuning.prismCastRange+2:12; } }
    public bool PlayerInDetectionRange
    {
        get { return gameObject.activeInHierarchy&&!dead&&health>0&&CanTargetPlayer&&((Vector2)game.actor.position-(Vector2)transform.position).sqrMagnitude<DetectionRange*DetectionRange; }
    }
    public bool DetectsPlayer { get { return PlayerInDetectionRange&&!game.HiddenFrom(transform.position); } }
    // Concealment does not end an established fight. Leaving the actual
    // detection radius (or returning to shallow water) always hides the bar.
    [SerializeField] bool combatEngaged;
    public bool CombatHealthBarVisible { get { return game!=null&&game.Phase==RegrowthPhase.Playing&&PlayerInDetectionRange&&(DetectsPlayer||combatEngaged); } }
    public Vector3 HealthBarWorldAnchor
    {
        get
        {
            Bounds bounds=visual!=null?visual.bounds:bodyCollider!=null?bodyCollider.bounds:new Bounds(transform.position,Vector3.one);
            return new Vector3(bounds.center.x,bounds.max.y+.35f,transform.position.z);
        }
    }
    void RefreshCombatPresence()
    {
        if(!PlayerInDetectionRange)combatEngaged=false;
        else if(DetectsPlayer)combatEngaged=true;
    }
    [SerializeField] Vector2 heading, committedDirection;
    [SerializeField] Vector2 swimVelocity;
    [SerializeField] RegrowthSwimFrames frames;
    [SerializeField] RegrowthEnemyVisual enemyVisual;
    [SerializeField] float animationTime,bodyHeight;
    [SerializeField] bool faceLeft;
    [SerializeField] float nextDecision, stateUntil, nextAttack;
    [SerializeField] bool dead;
    [SerializeField] Material crabMaterial;
    public void Initialize(RegrowthGame owner,int type,Sprite sprite)
    {
        game=owner;kind=type;sizeTier=kind<4?4:9;
        health=maxHealth=kind<4?game.tuning.normalHealth:kind==6?game.tuning.bossHealth:kind==RegrowthPrismShark.Kind?game.tuning.prismEliteHealth:game.tuning.eliteHealth;
        RegrowthEnemyArt art=owner.enemyArt!=null&&type<owner.enemyArt.Length?owner.enemyArt[type]:null;
        bool hasArt=art!=null&&art.IsComplete;
        if(hasArt)sprite=art.poses[0];
        visual=gameObject.AddComponent<SpriteRenderer>();visual.sprite=sprite;visual.sortingLayerName="GameObjects";visual.sortingOrder=8;
        if(hasArt)
        {
            var capsule=gameObject.AddComponent<CapsuleCollider2D>();
            capsule.size=Vector2.Scale(art.bodySize,sprite.bounds.size);
            capsule.offset=Vector2.Scale(art.bodyOffset,sprite.bounds.size);
            capsule.direction=capsule.size.x>capsule.size.y?CapsuleDirection2D.Horizontal:CapsuleDirection2D.Vertical;
            capsule.isTrigger=true;bodyCollider=capsule;
        }
        else bodyCollider=RegrowthContact.AddBody(visual);
        float size=hasArt?art.worldSize:kind<4?game.normalEnemyWorldSize:kind==6?5:3;
        transform.localScale=Vector3.one*(size/Mathf.Max(sprite.bounds.size.x,sprite.bounds.size.y));
        bodyHeight=sprite.bounds.size.y*transform.localScale.y;
        if(hasArt&&kind==5)bodyHeight*=Mathf.Clamp(art.groundOffset,.05f,.5f)*2;
        if(kind==5)
        {
            var floor=Physics2D.Raycast(transform.position,Vector2.down,15,game.terrainLayers);
            if(floor.collider!=null&&floor.normal.y>.65f)transform.position=floor.point+Vector2.up*(bodyHeight*.5f+.035f);
        }
        if(owner.swimFrames!=null&&type<owner.swimFrames.Length)frames=owner.swimFrames[type];
        animationTime=Random.value*5;
        // These are already authored pixel sprites; the preserved crab frames
        // also keep their original palette rather than being tinted a second time.
        if(!hasArt&&kind!=1&&game.fishPixelMaterial!=null){var pixels=gameObject.AddComponent<FishPixelStyle>();pixels.pixelMaterial=game.fishPixelMaterial;pixels.referenceBodyWidth=sprite.bounds.size.x;pixels.Refresh(true);}
        visual.color=Color.white;
        if(hasArt){enemyVisual=gameObject.AddComponent<RegrowthEnemyVisual>();enemyVisual.Initialize(this,art,visual);}
        heading=Random.insideUnitCircle.normalized;nextAttack=Time.time+2;
        if(kind==RegrowthPrismShark.Kind){prismShark=gameObject.AddComponent<RegrowthPrismShark>();prismShark.Initialize(this);}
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
    void OnDestroy(){if(crabMaterial!=null)Destroy(crabMaterial);if(paralysisVisual!=null)paralysisVisual.Stop();}
    void Update()
    {
        if(game==null||game.actor==null||game.Phase!=RegrowthPhase.Playing||dead)return;
        RefreshCombatPresence();
        if(Time.timeScale==0)return;
        if(IsParalyzed){stateUntil+=Time.deltaTime;nextAttack+=Time.deltaTime;nextDecision+=Time.deltaTime;return;}
        if(prismShark!=null){prismShark.Tick(Time.deltaTime);return;}
        Vector2 before=transform.position;
        Vector2 delta=(Vector2)game.actor.position-(Vector2)transform.position;
        float distance=delta.magnitude;
        // All shallow-water species are passive, including the crawling crab.
        // Also clear any combat state retained across an editor domain reload.
        if(!IsHostile&&state!="游弋")state="游弋";
        if(state=="巨蟹预警")
        {
            if(Time.time>=stateUntil)
            {
                if(enemyVisual==null)game.Flash(attackCenter,new Color(1,.35f,.15f),3,.3f);
                if(CanTargetPlayer&&Vector2.Distance(game.actor.position,attackCenter)<3)game.Damage(game.tuning.slowEliteDamage);
                state="恢复";stateUntil=Time.time+1.3f;
            }
        }
        else if(state=="巨浪预警")
        {if(Time.time>=stateUntil){ShootRing();state="恢复";stateUntil=Time.time+1;}}
        else if(state=="巨口预警")
        {if(Time.time>=stateUntil){state="深渊巨口";stateUntil=Time.time+3;}}
        else if(state=="深渊巨口")
        {
            Vector2 mouth=enemyVisual!=null?enemyVisual.MouthWorldPosition:(Vector2)transform.position;
            Vector2 towardMouth=mouth-(Vector2)game.actor.position;
            if(CanTargetPlayer&&towardMouth.magnitude<9&&towardMouth.sqrMagnitude>.01f)game.MoveActor(towardMouth.normalized*3.5f*Time.deltaTime);
            if(CanTargetPlayer&&RegrowthContact.Touching(BodyCollider,game.BodyCollider))game.Damage(game.tuning.bossDamage);
            if(Time.time>=stateUntil){state="恢复";stateUntil=Time.time+1;}
        }
        else if(state=="蓄力")
        {
            if(Time.time>=stateUntil){state="冲锋";stateUntil=Time.time+(kind==6?1.1f:.8f);}
        }
        else if(state=="冲锋")
        {
            if(!Move(committedDirection*(kind==6?7:12)*Time.deltaTime)){state="撞墙眩晕";stateUntil=Time.time+1.8f;if(enemyVisual==null)game.Flash(transform.position,Color.yellow,1,.35f);}
            else if(Time.time>=stateUntil){state="恢复";stateUntil=Time.time+1;}
            if(CanTargetPlayer&&RegrowthContact.Touching(BodyCollider,game.BodyCollider))game.Damage(kind==6?game.tuning.bossDamage:game.tuning.chargeEliteDamage);
        }
        else if(state=="撞墙眩晕"||state=="恢复") {if(Time.time>=stateUntil)state="游弋";}
        else
        {
            bool detected=DetectsPlayer;
            if(detected)
            {
                heading=delta.normalized;
                if(kind>=4&&Time.time>=nextAttack)
                {
                    nextAttack=Time.time+(kind==6?3.5f:4);
                    if(enemyVisual!=null)enemyVisual.FaceToward(heading);
                    if(kind==5){attackCenter=transform.position;state="巨蟹预警";stateUntil=Time.time+1.2f;if(enemyVisual==null)game.Flash(attackCenter,new Color(1,.6f,.15f),3,1.2f);}
                    else if(kind==6&&bossAttack%3==0){bossAttack++;state="巨浪预警";stateUntil=Time.time+1.2f;if(enemyVisual==null)game.Flash(transform.position,Color.cyan,3,1.2f);}
                    else if(kind==6&&bossAttack%3==1){bossAttack++;state="巨口预警";stateUntil=Time.time+1.3f;if(enemyVisual==null)game.Flash(transform.position,new Color(.7f,.2f,.9f),9,4.3f);}
                    else{bossAttack++;committedDirection=heading;state="蓄力";stateUntil=Time.time+(kind==6?1.8f:.9f);if(enemyVisual==null)game.Flash(transform.position,new Color(1,.3f,.35f),kind==6?2.5f:1.6f,kind==6?1.8f:.9f);}
                }
            }
            else if(Time.time>=nextDecision){heading=kind==0||kind==3?new Vector2(Random.value<.5f?-1:1,0):Random.insideUnitCircle.normalized;nextDecision=Time.time+Random.Range(3f,6f);}
            if(kind==3&&schoolLeader!=null)
            {
                Vector2 forward=schoolLeader.swimVelocity.sqrMagnitude>.05f?schoolLeader.swimVelocity.normalized:Vector2.right;
                heading=((Vector2)schoolLeader.transform.position-forward*(schoolIndex*1.5f)-(Vector2)transform.position).normalized;
            }
            if(state=="游弋")
            {
                float speed=kind==5?.65f:kind==1?1.1f:kind==2?.45f:kind==3?1.5f:kind==0?2.6f:2.2f;
                Vector2 desired=heading*speed*(Time.time<slowedUntil?.35f:1);
                swimVelocity=Vector2.MoveTowards(swimVelocity,desired,speed*3*Time.deltaTime);
                if(!Move(swimVelocity*Time.deltaTime)){heading=-heading;swimVelocity=Vector2.zero;nextDecision=Time.time+.6f;}
                if(CanTargetPlayer&&(kind==4||kind==6)&&RegrowthContact.Touching(BodyCollider,game.BodyCollider))game.Damage(kind==6?game.tuning.bossDamage:game.tuning.chargeEliteDamage);
            }
        }
        Vector2 actualVelocity=Time.deltaTime>0?((Vector2)transform.position-before)/Time.deltaTime:Vector2.zero;
        if(enemyVisual!=null){enemyVisual.TickVisual(Time.deltaTime,actualVelocity);return;}
        Vector2 facingMotion=state=="冲锋"||state=="蓄力"?committedDirection:state=="游弋"?actualVelocity:Vector2.zero;
        if(Mathf.Abs(facingMotion.x)>.18f)faceLeft=facingMotion.x<0;
        if(frames!=null&&frames.right.Length>0)
        {
            animationTime+=Time.deltaTime*(kind==1&&swimVelocity.sqrMagnitude<.01f?0:1);
            var sequence=faceLeft&&frames.left.Length>0?frames.left:frames.right;
            visual.sprite=sequence[Mathf.FloorToInt(Mathf.Repeat(animationTime/frames.duration,1)*sequence.Length)];
            visual.flipX=faceLeft&&frames.left.Length==0;
        }
        else visual.flipX=faceLeft;
    }
    bool Move(Vector2 step)
    {
        if(kind==1||kind==5)return Crawl(step.x);
        float radius=kind==6?1.3f:kind>=4?.7f:.35f;
        RaycastHit2D hit;
        var capsule=kind==6||kind==RegrowthPrismShark.Kind?bodyCollider as CapsuleCollider2D:null;
        if(capsule!=null)
        {
            // Cover the whale's long torso and its offset in either facing.
            // The old 1.3-radius sweep allowed its head to enter cavern walls.
            Vector2 scale=new Vector2(Mathf.Abs(transform.lossyScale.x),Mathf.Abs(transform.lossyScale.y));
            Vector2 size=Vector2.Scale(capsule.size+new Vector2(Mathf.Abs(capsule.offset.x)*2,Mathf.Abs(capsule.offset.y)*2),scale);
            hit=Physics2D.CapsuleCast(transform.position,size,capsule.direction,0,step.normalized,step.magnitude,game.terrainLayers);
        }
        else hit=Physics2D.CircleCast(transform.position,radius,step.normalized,step.magnitude,game.terrainLayers);
        if(hit.collider!=null)return false;
        Vector2 target=(Vector2)transform.position+step;
        if(!IsWithinHabitat(target))return false;
        transform.position=target;return true;
    }
    bool Crawl(float step)
    {
        Vector2 pos=transform.position;
        Vector2 ahead=pos+Vector2.right*step;
        var ground=Physics2D.Raycast(ahead+Vector2.up*.3f,Vector2.down,bodyHeight*.5f+.65f,game.terrainLayers);
        // A crab turns at a ledge instead of swimming across a gap or chasing vertically.
        if(ground.collider==null||ground.normal.y<.65f)return false;
        Vector2 target=new Vector2(ahead.x,ground.point.y+bodyHeight*.5f+.035f);
        if(!IsWithinHabitat(target)||Mathf.Abs(target.y-pos.y)>.35f)return false;
        if(Physics2D.CircleCast(pos,.18f,(target-pos).normalized,Vector2.Distance(pos,target),game.terrainLayers).collider!=null)return false;
        transform.position=target;return true;
    }
    public bool IsWithinHabitat(Vector2 point)
    {
        if(game==null||!game.world.Contains(point))return false;
        if(IsHostile?point.y>=game.deepBoundaryY:point.y<game.deepBoundaryY)return false;
        // Keep the whale encounter in its authored bottom-left cavern even
        // during a chase or a committed charge. Terrain still resolves first.
        if(kind==6)
        {
            Vector2 fromHome=point-game.bossPosition;
            if(Mathf.Abs(fromHome.x)>9||Mathf.Abs(fromHome.y)>6)return false;
        }
        return true;
    }
    public void Push(Vector2 step){Move(step);}
    public bool TryMove(Vector2 step){return Move(step);}
    public void Hit(int damage,Vector2 push,bool slow,bool showRing=true)
    {
        if(dead)return;
        if(damage>0&&PlayerInDetectionRange)combatEngaged=true;
        health-=damage;Push(push);if(slow)slowedUntil=Time.time+2;
        if(showRing)RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.Impact,transform.position,.6f,IsHostile?.3f:.18f);
        if(health<=0)Defeat(false);
    }
    public void Defeat(bool eaten){if(dead)return;dead=true;game.EnemyDefeated(this,eaten);Destroy(gameObject);}
    void ShootRing()
    {
        for(int i=0;i<24;i++)
        {
            if(i%8<2)continue; // Three fixed 30-degree safe lanes in each ring.
            var go=new GameObject("Boss bubble");go.transform.position=transform.position;
            Vector2 direction=Quaternion.Euler(0,0,i*15)*Vector2.right;
            go.AddComponent<RegrowthBubble>().Initialize(game,direction);
        }
    }
}

public class RegrowthBubble : MonoBehaviour
{
    RegrowthGame game;Vector2 direction;float expires;CircleCollider2D bodyCollider;
    public void Initialize(RegrowthGame owner,Vector2 move){game=owner;direction=move;expires=Time.time+5;var fx=RegrowthSkillEffect.Spawn(game,RegrowthSkillEffectKind.WaveBubble,transform.position,.38f,5,move,transform);fx.transform.SetParent(transform,true);bodyCollider=gameObject.AddComponent<CircleCollider2D>();bodyCollider.radius=.38f;bodyCollider.isTrigger=true;}
    void Update()
    {
        if(Time.timeScale==0||game==null||game.Phase!=RegrowthPhase.Playing)return;
        transform.position+=(Vector3)(direction*6*Time.deltaTime);
        // A lingering wave must not turn the shallow feeding area into combat.
        if(transform.position.y>=game.deepBoundaryY||!game.world.Contains(transform.position)) {Destroy(gameObject);return;}
        if(game.actor.position.y<game.deepBoundaryY&&RegrowthContact.Touching(bodyCollider,game.BodyCollider)) {game.Damage(game.tuning.bossDamage);Destroy(gameObject);}
        else if(Time.time>expires||Physics2D.OverlapCircle(transform.position,.3f,game.terrainLayers)!=null)Destroy(gameObject);
    }
}

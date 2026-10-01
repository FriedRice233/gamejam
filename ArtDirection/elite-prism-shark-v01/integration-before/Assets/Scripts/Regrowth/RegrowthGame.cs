using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RegrowthPhase { Playing, Dead, Won }

public class RegrowthGame : MonoBehaviour
{
    public RegrowthTuning tuning;
    public Sprite bodySprite;
    public RegrowthPlayerArt playerArt;
    public RegrowthPlayerVisual PlayerVisual { get; private set; }
    public RegrowthMeleeAttack MeleeAttack { get; private set; }
    public RegrowthSkillVisual SkillVisual { get; private set; }
    public Sprite[] fishSprites;
    public RegrowthEnemyArt[] enemyArt = new RegrowthEnemyArt[7];
    [Min(.1f)] public float normalEnemyWorldSize = 2.1f;
    public RegrowthSwimFrames[] swimFrames;
    public Transform actor;
    public Camera gameCamera;
    public Collider2D BodyCollider { get; private set; }
    public Rect world = new Rect(-35, -45, 70, 65);
    public LayerMask terrainLayers=1<<8;
    public Material fishPixelMaterial;
    public bool allowMapOverview;
    public bool MapOverview { get; private set; }
    float playCameraSize;
    [Header("Scene layout")]
    public Rect shallowSpawnArea = new Rect(-29,-5,58,21);
    public Rect[] shallowSpawnZones=new Rect[0];
    public Vector2[] shallowSpawnPoints=new Vector2[0],deepSpawnPoints=new Vector2[0];
    public Rect deepSpawnArea = new Rect(-29,-38,58,20);
    public float deepBoundaryY=-12;
    public Vector2 chargeElitePosition=new Vector2(-21,-22), slowElitePosition=new Vector2(23,-18), bossPosition=new Vector2(13,-35);
    public string explorationHint="向海底下潜，探索深水区";
    public readonly bool[] unlocked = new bool[8];
    public readonly bool[] intact = new bool[8];
    public readonly int[] abilities = {0,1,2,3,4,5,6,7};
    public static bool ActiveAbility(int id){return id==0||id==1||id==4||id==6;}
    public bool SlotAlive(int slot){return unlocked[slot]&&intact[slot];}
    public int AbilityAt(int slot){return abilities[slot];}
    public string SlotName(int slot){return Names[abilities[slot]];}
    public readonly float[] readyAt = new float[8];
    public readonly float[] regrewAt = new float[8];
    public readonly List<RegrowthEnemy> enemies = new List<RegrowthEnemy>();
    public readonly List<RegrowthRemnant> remnants = new List<RegrowthRemnant>();
    public readonly List<string> upgrades = new List<string>();
    public int Health { get; private set; }
    public int Experience { get; private set; }
    public int UnlockedCount { get; private set; }
    public int MaxHealth { get { return UnlockedCount * 3; } }
    public int LivingCount { get { int n=0;foreach(bool b in intact)if(b)n++;return n; } }
    public float CurrentBodyScale { get { return Mathf.Max(.48f,1+(LivingCount-4)*.13f); } }
    public RegrowthPhase Phase { get; private set; }
    public bool MenuOpen { get; private set; }
    public int PendingUpgrades { get; private set; }
    public int ElitesDefeated { get; private set; }
    public int selectedSlot;
    public Vector2 facing = Vector2.right;
    // Kept for existing editor integrations; manual severing has no runtime path.
    [HideInInspector] public float cutReadyAt;
    public string notice;
    public float noticeUntil;
    public float CamoUntil { get; private set; }
    public float fastWaterUntil;
    public float InkUntil { get; private set; }
    public Vector2 inkCenter;
    public float speedBonus, damageBonus, cooldownBonus;
    float nextBite, nextHit, dashUntil, nextRespawn;
    Vector2 dashDirection;
    SpriteRenderer body;
    public static readonly string[] Names = {"触腕横扫","喷射推进","更长的触腕","快速游动","墨雾","具黏性的触腕","伪装","高效消化"};
    public static readonly string[] Keys = {"H","J","被动","被动","K","被动","L","被动"};
    public static readonly string[] Effects = {
        "前方扇形攻击并击退敌人。", "沿最后移动方向冲刺，不提供无敌。", "横扫攻击距离增加。", "基础游动速度提高 25%。",
        "在当前位置释放墨云，干扰敌人的追踪。", "横扫命中的敌人减速 2 秒。", "降低敌人发现能力；攻击或受击立即解除。", "吞食或拾取营养时额外回复 1 生命。"};
    public static readonly string[] RemnantEffects = {
        "原地进行一次短暂横扫。", "水流推开附近敌人。", "长触腕在原地扫过一次。", "经过水流区短暂加速。",
        "留下短时墨云。", "留下减速黏液。", "首次进入隐蔽区获得短暂伪装。", "拾取一次回复 1 生命，不提供经验或额外治疗。"};

    void Awake()
    {
        Time.timeScale=1;Phase=RegrowthPhase.Playing;UnlockedCount=4;Health=12;
        playCameraSize=gameCamera.orthographicSize;
        for(int i=0;i<4;i++){unlocked[i]=true;intact[i]=true;regrewAt[i]=-10;}
        if(playerArt!=null&&playerArt.IsComplete)bodySprite=playerArt.bodyForms[4];
        body=actor.GetComponent<SpriteRenderer>();body.sprite=bodySprite;
        if(playerArt!=null&&playerArt.IsComplete)
        {
            var collider=actor.gameObject.AddComponent<CapsuleCollider2D>();
            collider.size=playerArt.colliderSize;collider.offset=playerArt.colliderOffset;
            collider.direction=playerArt.colliderSize.x>playerArt.colliderSize.y?CapsuleDirection2D.Horizontal:CapsuleDirection2D.Vertical;
            collider.isTrigger=true;BodyCollider=collider;
            PlayerVisual=actor.GetComponent<RegrowthPlayerVisual>();
            if(PlayerVisual==null)PlayerVisual=actor.gameObject.AddComponent<RegrowthPlayerVisual>();
            PlayerVisual.Initialize(this,body);
        }
        else BodyCollider=RegrowthContact.AddBody(body);
        SkillVisual=actor.GetComponent<RegrowthSkillVisual>();
        if(SkillVisual==null)SkillVisual=actor.gameObject.AddComponent<RegrowthSkillVisual>();
        SkillVisual.Initialize(this);
        for(int i=0;enemies.Count<tuning.shallowPopulation&&i<tuning.shallowPopulation*3;i++)SpawnNormal(false,i%4);
        SpawnEnemy(4,chargeElitePosition);SpawnEnemy(5,slowElitePosition);SpawnEnemy(6,bossPosition);
        nextRespawn=Time.time+tuning.respawnSeconds;
        Say("浅水生物不会攻击。捕食成长，TAB 查看技能；鲸鱼位于地图左下角。",8);
    }
    void OnDestroy(){Time.timeScale=1;}
    void Update()
    {
        if(Phase!=RegrowthPhase.Playing){if(Input.GetKeyDown(KeyCode.R))Restart();return;}
        if(Input.GetKeyDown(KeyCode.Tab))ToggleMenu();
        if(Input.GetKeyDown(KeyCode.Escape)&&MenuOpen)ToggleMenu();
        if(MenuOpen||PendingUpgrades>0)return;
        if(allowMapOverview&&Input.GetKeyDown(KeyCode.M))MapOverview=!MapOverview;
        if(Input.GetKeyDown(KeyCode.F))MapOverview=false;
        Vector2 movement=new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical")).normalized;
        if(movement.sqrMagnitude>.01f)facing=movement;
        float speed=tuning.swimSpeed*(Has(3)?1.25f:1)*(1+speedBonus)*(Time.time<fastWaterUntil?1.4f:1);
        Vector2 step=Time.time<dashUntil?dashDirection*14:movement*speed;
        MoveActor(step*Time.deltaTime);
        if(Input.GetKey(KeyCode.Space))Bite();
        if(Input.GetKeyDown(KeyCode.H))UseSkill(0);
        if(Input.GetKeyDown(KeyCode.J))UseSkill(1);
        if(Input.GetKeyDown(KeyCode.K))UseSkill(4);
        if(Input.GetKeyDown(KeyCode.L))UseSkill(6);
        if(Time.time>=nextRespawn)
        {
            int shallow=0;foreach(var e in enemies)if(e!=null&&e.kind<4)shallow++;
            if(shallow<tuning.shallowPopulation)SpawnNormal(false,Random.Range(0,4));
            nextRespawn=Time.time+tuning.respawnSeconds;
        }
    }
    public void MoveActor(Vector2 delta)
    {
        Vector2 pos=actor.position;
        var hit=Physics2D.CircleCast(pos,.42f,delta.normalized,delta.magnitude,terrainLayers);
        if(hit.collider!=null)delta=delta.normalized*Mathf.Max(0,hit.distance-.05f);
        pos+=delta;pos.x=Mathf.Clamp(pos.x,world.xMin+.8f,world.xMax-.8f);pos.y=Mathf.Clamp(pos.y,world.yMin+.8f,world.yMax-.8f);
        actor.position=new Vector3(pos.x,pos.y,0);
    }
    void LateUpdate()
    {
        if(actor==null)return;
        actor.localScale=Vector3.one*CurrentBodyScale;
        if(PlayerVisual!=null)PlayerVisual.RefreshVisual(Time.time);
        else
        {
            body.flipX=facing.x<0;
            body.color=Time.time<CamoUntil?new Color(.5f,1,1,.4f):Time.time<nextHit?new Color(1,.5f,.7f):Color.white;
        }
        gameCamera.orthographicSize=MapOverview?Mathf.Max(world.height*.5f,world.width*.5f/gameCamera.aspect):playCameraSize;
        if(MapOverview){gameCamera.transform.position=new Vector3(world.center.x,world.center.y,-10);return;}
        float h=gameCamera.orthographicSize,w=h*gameCamera.aspect;
        Vector3 target=new Vector3(Mathf.Clamp(actor.position.x,world.xMin+w,world.xMax-w),Mathf.Clamp(actor.position.y,world.yMin+h,world.yMax-h),-10);
        gameCamera.transform.position=Vector3.Lerp(gameCamera.transform.position,target,1-Mathf.Exp(-8*Time.unscaledDeltaTime));
    }
    public bool Has(int ability){for(int i=0;i<8;i++)if(SlotAlive(i)&&abilities[i]==ability)return true;return false;}
    void AssignAbility(int slot,bool preferDefault)
    {
        var choices=new List<int>();
        for(int id=0;id<8;id++)if(ActiveAbility(id)==ActiveAbility(slot)&&!Has(id))choices.Add(id);
        abilities[slot]=preferDefault&&choices.Contains(slot)?slot:choices[Random.Range(0,choices.Count)];
        readyAt[slot]=0;
    }
    public void Say(string text,float seconds=3){notice=text;noticeUntil=Time.unscaledTime+seconds;}
    public void ToggleMenu(){if(Phase!=RegrowthPhase.Playing||PendingUpgrades>0)return;MenuOpen=!MenuOpen;PauseState();}
    void PauseState(){Time.timeScale=MenuOpen||PendingUpgrades>0||Phase!=RegrowthPhase.Playing?0:1;}
    public bool Damage(int amount,bool bypassCooldown=false)
    {
        if(Phase!=RegrowthPhase.Playing||MenuOpen||PendingUpgrades>0||amount<=0||(!bypassCooldown&&Time.time<nextHit))return false;
        CamoUntil=0;Health=Mathf.Max(0,Health-amount);nextHit=Time.time+.7f;
        if(PlayerVisual!=null)PlayerVisual.PlayHurt();
        int target=Mathf.CeilToInt(Health/3f);
        int broken=0;
        while(LivingCount>target){var choices=new List<int>();for(int i=0;i<8;i++)if(SlotAlive(i))choices.Add(i);if(choices.Count==0)break;Break(choices[Random.Range(0,choices.Count)]);broken++;}
        if(broken>0)Say("受伤随机断裂 "+broken+" 条触手；捕食回血可再生。");
        if(LivingCount<4){Phase=RegrowthPhase.Dead;MenuOpen=false;Say("现存触手少于四条，本局结束。",100);PauseState();}
        return true;
    }
    void Break(int slot)
    {
        bool longSweep=Has(2),sticky=Has(5);intact[slot]=false;
        int ability=abilities[slot];if(ability==6)CamoUntil=0;
        var obj=new GameObject("Remnant - "+Names[ability]);obj.transform.position=actor.position;
        var rem=obj.AddComponent<RegrowthRemnant>();rem.Initialize(this,ability,longSweep,sticky);remnants.Add(rem);
        if(PlayerVisual!=null)PlayerVisual.AddDetachedVisual(obj.transform,slot);
        while(remnants.Count>2){var old=remnants[0];remnants.RemoveAt(0);if(old!=null)Destroy(old.gameObject);}
    }
    public bool Detach(int slot)
    {
        // Compatibility entry point only: damage thresholds are the sole way to sever a limb.
        return false;
    }
    public void Heal(int amount)
    {
        if(Phase!=RegrowthPhase.Playing||amount<=0)return;
        Health=Mathf.Min(MaxHealth,Health+amount);
        int target=Mathf.CeilToInt(Health/3f);
        while(LivingCount<target)
        {
            var choices=new List<int>();for(int i=0;i<8;i++)if(unlocked[i]&&!intact[i])choices.Add(i);
            if(choices.Count==0)break;int slot=choices[Random.Range(0,choices.Count)];AssignAbility(slot,false);intact[slot]=true;regrewAt[slot]=Time.time;
            if(remnants.Count>0){var oldest=remnants[0];remnants.RemoveAt(0);if(oldest!=null)Destroy(oldest.gameObject);}
            Say("新生触手获得："+SlotName(slot)+"。");
        }
    }
    public void Nutrition(int heal,int xp)
    {
        if(Phase!=RegrowthPhase.Playing)return;
        if(SkillVisual!=null)SkillVisual.PlayNutrition(Has(7));
        Heal(heal+(Has(7)?1:0));
        if(UnlockedCount==8){Experience=0;return;}
        Experience+=xp;
        while(Experience>=20&&UnlockedCount<8)
        {
            Experience-=20;int slot=UnlockedCount++;AssignAbility(slot,true);unlocked[slot]=true;intact[slot]=true;regrewAt[slot]=Time.time;Health+=3;
            Say("新触手："+SlotName(slot)+"。生命与上限 +3。",6);
        }
        if(UnlockedCount==8)Experience=0;
        PauseState();
    }
    public void ChooseUpgrade(int index)
    {
        if(PendingUpgrades<=0||index<0||index>2)return;
        if(index==0){damageBonus+=.2f;upgrades.Add("强力横扫 +20%");}
        if(index==1){speedBonus+=.1f;upgrades.Add("游动效率 +10%");}
        if(index==2){cooldownBonus+=.1f;upgrades.Add("技能冷却 -10%");}
        PendingUpgrades--;PauseState();
    }
    public void Bite()
    {
        if(Time.time<nextBite||Phase!=RegrowthPhase.Playing||MenuOpen||PendingUpgrades>0)return;
        if(MeleeAttack==null)MeleeAttack=actor.GetComponent<RegrowthMeleeAttack>();
        if(MeleeAttack==null)MeleeAttack=actor.gameObject.AddComponent<RegrowthMeleeAttack>();
        if(!MeleeAttack.Begin(this,facing))return;
        nextBite=Time.time+tuning.biteCooldown;CamoUntil=0;
    }
    public RegrowthEnemy MeleeTarget(Vector2 direction)
    {
        RegrowthEnemy nearest=null;float closest=RegrowthMeleeAttack.Reach;
        foreach(var enemy in enemies)
        {
            if(enemy==null||enemy.IsDefeated)continue;
            Vector2 d=(Vector2)enemy.transform.position-(Vector2)actor.position;
            float distance=d.magnitude;
            if(distance>=closest||Vector2.Dot(d.normalized,direction)<=.2f)continue;
            if(Physics2D.Linecast(actor.position,enemy.transform.position,terrainLayers).collider!=null)continue;
            nearest=enemy;closest=distance;
        }
        return nearest;
    }
    public bool CanSwallowEnemy(RegrowthEnemy enemy){return enemy!=null&&enemy.kind<4&&LivingCount>enemy.sizeTier;}
    public bool UseSkill(int slot)
    {
        if(Phase!=RegrowthPhase.Playing||MenuOpen||PendingUpgrades>0)return false;
        if(!SlotAlive(slot)){Say(unlocked[slot]?"这条触手已断裂，先捕食回血再生。":"尚未解锁这条触手。");return false;}
        if(Time.time<readyAt[slot])return false;
        float cooldown;
        int ability=abilities[slot];
        if(ability==0){cooldown=tuning.sweepCooldown;CamoUntil=0;Sweep(actor.position,Has(2)?4.3f:2.8f,Has(5),false);}
        else if(ability==1){cooldown=tuning.dashCooldown;dashDirection=facing;dashUntil=Time.time+.24f;if(PlayerVisual!=null)PlayerVisual.PlayDash();if(SkillVisual!=null)SkillVisual.PlayDash(dashDirection);}
        else if(ability==4){cooldown=tuning.inkCooldown;inkCenter=actor.position;InkUntil=Time.time+3.5f;if(SkillVisual!=null)SkillVisual.PlayInk(inkCenter,4,3.5f);}
        else if(ability==6){cooldown=tuning.camouflageCooldown;CamoUntil=Time.time+5;}
        else return false;
        readyAt[slot]=Time.time+cooldown*Mathf.Max(.5f,1-cooldownBonus);return true;
    }
    public void Sweep(Vector2 center,float radius,bool sticky,bool allDirections,bool remnant=false)
    {
        int damage=Mathf.RoundToInt((remnant?tuning.remnantSweepDamage:tuning.sweepDamage)*(1+damageBonus));
        var copy=enemies.ToArray();foreach(var e in copy)if(e!=null)
        {
            Vector2 d=(Vector2)e.transform.position-center;
            if(d.magnitude<radius&&(allDirections||Vector2.Dot(d.normalized,facing)>.15f))
            {
                e.Hit(damage,d.normalized*.8f,sticky,false);
                RegrowthSkillEffect.Spawn(this,RegrowthSkillEffectKind.Impact,e.transform.position,.6f,.2f);
                if(sticky&&!e.IsDefeated)RegrowthSkillEffect.Spawn(this,RegrowthSkillEffectKind.Sticky,e.transform.position,.8f,2,Vector2.zero,e.transform);
            }
        }
        if(SkillVisual!=null)SkillVisual.PlaySweep(center,facing,radius,sticky,allDirections,remnant);
    }
    public bool HiddenFrom(Vector2 enemyPosition)
    {
        if(Time.time<CamoUntil)return true;
        if(Time.time<InkUntil&&Vector2.Distance(actor.position,inkCenter)<4)return true;
        foreach(var r in remnants)if(r!=null&&r.slot==4&&Vector2.Distance(actor.position,r.transform.position)<2)return true;
        return false;
    }
    public void GrantCamo(float seconds){CamoUntil=Time.time+seconds;}
    public void EnemyDefeated(RegrowthEnemy e,bool eaten)
    {
        enemies.Remove(e);
        if(e.kind==6){Phase=RegrowthPhase.Won;MenuOpen=false;PauseState();return;}
        if(e.kind>=4)ElitesDefeated++;
        int heal=e.kind>=4?3:1,xp=e.kind>=4?20:5;
        if(eaten)Nutrition(heal,xp);
        else {var go=new GameObject("Nutrition");go.transform.position=e.transform.position;go.AddComponent<RegrowthNutrient>().Initialize(this,heal,xp,MeleeAttack==null||!MeleeAttack.ResolvingHit);}
    }
    void SpawnNormal(bool deep,int kind)
    {
        if(deep)return;
        int ordinary=0;foreach(var e in enemies)if(e!=null&&e.kind<4)ordinary++;
        if(ordinary>=tuning.shallowPopulation)return;
        if(kind==3&&tuning.shallowPopulation-ordinary<3)kind=0;
        Rect area=deep?deepSpawnArea:shallowSpawnArea;
        if(!deep&&shallowSpawnZones!=null&&shallowSpawnZones.Length>0)area=shallowSpawnZones[Random.Range(0,shallowSpawnZones.Length)];
        for(int attempt=0;attempt<100;attempt++)
        {
            Vector2[] points=deep?deepSpawnPoints:shallowSpawnPoints;
            Vector2 pos=points!=null&&points.Length>0?points[Random.Range(0,points.Length)]:new Vector2(Random.Range(area.xMin,area.xMax),Random.Range(area.yMin,area.yMax));
            if(!world.Contains(pos)||pos.y<deepBoundaryY+.75f)continue;
            if(kind==1)
            {
                float height=normalEnemyWorldSize*fishSprites[1].bounds.size.y/Mathf.Max(fishSprites[1].bounds.size.x,fishSprites[1].bounds.size.y);
                var floor=Physics2D.Raycast(pos,Vector2.down,12,terrainLayers);
                if(floor.collider==null||floor.normal.y<.65f)continue;
                pos=floor.point+Vector2.up*(height*.5f+.035f);
                if((pos.y<deepBoundaryY)!=deep||Physics2D.OverlapCircle(pos,.2f,terrainLayers)!=null||Vector2.Distance(pos,actor.position)<4)continue;
                SpawnEnemy(kind,pos);return;
            }
            if(Vector2.Distance(pos,actor.position)<4||Physics2D.OverlapCircle(pos,.7f,terrainLayers)!=null)continue;
            if(kind==3)
            {
                if(!world.Contains(pos+Vector2.left*3))continue;
                if(Physics2D.CircleCast(pos,.7f,Vector2.left,3,terrainLayers).collider!=null)continue;
                var leader=SpawnEnemy(3,pos);
                var second=SpawnEnemy(3,pos+Vector2.left*1.5f);second.schoolLeader=leader;second.schoolIndex=1;
                var third=SpawnEnemy(3,pos+Vector2.left*3);third.schoolLeader=leader;third.schoolIndex=2;return;
            }
            SpawnEnemy(kind,pos);return;
        }
    }
    public RegrowthEnemy SpawnEnemy(int kind,Vector2 position)
    {
        var go=new GameObject(kind<4?new[]{"尖嘴鱼","螃蟹","海星","海马"}[kind]:kind==4?"冲锋鱼 · 精英":kind==5?"深水巨蟹 · 精英":"鲸鱼 · BOSS");
        go.transform.position=position;go.transform.SetParent(transform);
        var e=go.AddComponent<RegrowthEnemy>();e.Initialize(this,kind,fishSprites[Mathf.Min(kind,fishSprites.Length-1)]);enemies.Add(e);return e;
    }
    public void Flash(Vector2 pos,Color color,float radius,float life)
    {
        var go=new GameObject("Ability effect");go.transform.position=pos;var fx=go.AddComponent<RegrowthEffect>();fx.Initialize(color,radius,life);
    }
    public void Restart(){Time.timeScale=1;SceneManager.LoadScene(gameObject.scene.name);}
}

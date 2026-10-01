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
    public RegrowthPlayerAudio playerAudio;
    public Sprite[] fishSprites;
    public RegrowthEnemyArt[] enemyArt = new RegrowthEnemyArt[8];
    public bool PrismSharkEnabled { get { return enemyArt!=null&&enemyArt.Length>RegrowthPrismShark.Kind&&enemyArt[RegrowthPrismShark.Kind]!=null&&enemyArt[RegrowthPrismShark.Kind].IsComplete; } }
    public int EliteTotal { get { return PrismSharkEnabled?3:2; } }
    public Vector2 prismElitePosition = new Vector2(41,-28);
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
    public bool[] unlocked = new bool[8];
    public bool[] intact = new bool[8];
    public int[] abilities = {0,1,2,3,4,5,6,7};
    public int[] runAbilityPool = new int[RegrowthAbilities.Count];
    public int[] abilityKeys = new int[RegrowthAbilities.Count];
    public static bool ActiveAbility(int id){return RegrowthAbilities.IsActive(id);}
    public bool SlotAlive(int slot){return slot>=0&&slot<8&&unlocked[slot]&&intact[slot];}
    public int AbilityAt(int slot){return abilities[slot];}
    public string SlotName(int slot){return slot<0||slot>=8||!unlocked[slot]?"随机词条":SlotAlive(slot)?Names[abilities[slot]]:"待再生";}
    public string SlotKey(int slot)
    {
        if(!SlotAlive(slot))return "—";
        int ability=abilities[slot];if(!ActiveAbility(ability))return "被动";
        int key=abilityKeys[ability];return key>=0&&key<KeyNames.Length?KeyNames[key]:"—";
    }
    public int SlotForKey(int key)
    {
        if(key<0||key>=KeyNames.Length)return -1;
        for(int i=0;i<8;i++)if(SlotAlive(i)&&ActiveAbility(abilities[i])&&abilityKeys[abilities[i]]==key)return i;
        return -1;
    }
    public bool InRunPool(int id){return System.Array.IndexOf(runAbilityPool,id)>=0;}
    public static readonly string[] KeyNames={"H","J","K","L"};
    // Unity must serialize live slot state and actor references across script
    // reloads; readonly collections silently reset during editor hot reload.
    public float[] readyAt = new float[8];
    public float[] regrewAt = new float[8];
    public List<RegrowthEnemy> enemies = new List<RegrowthEnemy>();
    public List<RegrowthRemnant> remnants = new List<RegrowthRemnant>();
    public List<string> upgrades = new List<string>();
    public int Health { get; private set; }
    public int Experience { get; private set; }
    public int UnlockedCount { get; private set; }
    public int MaxHealth { get { return 20+Mathf.Max(0,UnlockedCount-4)*9; } }
    public static int LimbCountForHealth(int hp){return Mathf.Clamp(4+Mathf.FloorToInt((hp-20)/9f),4,8);}
    public int LivingCount { get { int n=0;foreach(bool b in intact)if(b)n++;return n; } }
    public float CurrentBodyScale { get { return Mathf.Max(.48f,1+(LivingCount-4)*.13f); } }
    public RegrowthPhase Phase { get; private set; }
    public bool MenuOpen { get; private set; }
    public bool PauseScreen { get; private set; }
    public int Score { get; private set; }
    public int PendingUpgrades { get; private set; }
    public int ElitesDefeated { get; private set; }
    public int selectedSlot;
    public Vector2 facing = Vector2.right;
    [HideInInspector] public float cutReadyAt;
    public string notice;
    public string newSkillName;
    public float newSkillAt=-10;
    public float noticeUntil;
    public float CamoUntil { get; private set; }
    public float fastWaterUntil;
    public bool SiphonActive { get { return Has(RegrowthAbilities.Siphon); } }
    public float ShieldReduction { get { return Time.time<shieldUntil&&(shieldAbility<0||Has(shieldAbility))?shieldReduction:0; } }
    float shieldReduction;
    int shieldAbility=-1;
    float shieldUntil;
    RegrowthSkillEffect shieldVisual;
    public float InkUntil { get; private set; }
    public Vector2 inkCenter;
    public float speedBonus, damageBonus, cooldownBonus;
    float nextBite, nextHit, dashUntil, nextRespawn;
    Vector2 dashDirection;
    SpriteRenderer body;
    public static readonly string[] Names = RegrowthAbilities.Names;
    public static readonly string[] Keys = {"H","J","被动","被动","K","被动","L","被动"};
    public static readonly string[] Effects = RegrowthAbilities.Effects;
    public static readonly string[] RemnantEffects = RegrowthAbilities.Remnants;

    void Awake()
    {
        Time.timeScale=1;Phase=RegrowthPhase.Playing;UnlockedCount=4;Health=20;
        playCameraSize=gameCamera.orthographicSize;
        for(int i=0;i<8;i++){unlocked[i]=intact[i]=false;readyAt[i]=0;regrewAt[i]=-10;}
        InitializeAbilityPool();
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
        if(PrismSharkEnabled)SpawnEnemy(RegrowthPrismShark.Kind,prismElitePosition);
        nextRespawn=Time.time+tuning.respawnSeconds;
        Say("浅水生物不会攻击。捕食成长，TAB 查看技能；鲸鱼位于地图左下角。",8);
    }
    void OnDestroy(){Time.timeScale=1;}
    void Update()
    {
        if(Phase!=RegrowthPhase.Playing){if(Input.GetKeyDown(KeyCode.R))Restart();return;}
        if(Input.GetKeyDown(KeyCode.Tab))ToggleMenu();
        if(Input.GetKeyDown(KeyCode.Escape))TogglePause();
        if(MenuOpen||PendingUpgrades>0)return;
        if(allowMapOverview&&Input.GetKeyDown(KeyCode.M))MapOverview=!MapOverview;
        if(Input.GetKeyDown(KeyCode.F))MapOverview=false;
        Vector2 movement=new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical")).normalized;
        if(movement.sqrMagnitude>.01f)facing=movement;
        float speed=tuning.swimSpeed*(Has(3)?1.25f:1)*(1+speedBonus)*(Time.time<fastWaterUntil?1.4f:1);
        Vector2 step=Time.time<dashUntil?dashDirection*14:movement*speed;
        MoveActor(step*Time.deltaTime);
        if(Input.GetKey(KeyCode.Space))Bite();
        if(Input.GetKeyDown(KeyCode.H))UseSkill(SlotForKey(0));
        if(Input.GetKeyDown(KeyCode.J))UseSkill(SlotForKey(1));
        if(Input.GetKeyDown(KeyCode.K))UseSkill(SlotForKey(2));
        if(Input.GetKeyDown(KeyCode.L))UseSkill(SlotForKey(3));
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
        if(shieldVisual!=null&&(ShieldReduction==0||Phase!=RegrowthPhase.Playing))ClearShield(false);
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
    static void Shuffle(int[] values){for(int i=values.Length-1;i>0;i--){int j=Random.Range(0,i+1),tmp=values[i];values[i]=values[j];values[j]=tmp;}}
    void InitializeAbilityPool()
    {
        int[] active=(int[])RegrowthAbilities.ActiveCandidates.Clone(),passive=(int[])RegrowthAbilities.PassiveCandidates.Clone();Shuffle(active);Shuffle(passive);
        runAbilityPool=new int[RegrowthAbilities.Count];for(int i=0;i<runAbilityPool.Length;i++)runAbilityPool[i]=i;
        abilityKeys=new int[RegrowthAbilities.Count];for(int i=0;i<abilityKeys.Length;i++)abilityKeys[i]=-1;
        for(int i=0;i<abilities.Length;i++)abilities[i]=-1;
        int[] opening={active[0],active[1],passive[0],passive[1]};Shuffle(opening);
        for(int i=0;i<4;i++){abilities[i]=opening[i];unlocked[i]=intact[i]=true;BindKey(abilities[i]);}
    }
    void BindKey(int ability)
    {
        if(!ActiveAbility(ability))return;
        var occupied=new bool[KeyNames.Length];
        for(int slot=0;slot<8;slot++)
        {
            if(!SlotAlive(slot)||abilities[slot]==ability||!ActiveAbility(abilities[slot]))continue;
            int key=abilityKeys[abilities[slot]];if(key>=0&&key<occupied.Length)occupied[key]=true;
        }
        // Preserve a previous binding when free, and keep every surviving
        // ability on its current key. A replacement can use the freed key.
        int preferred=abilityKeys[ability];
        if(preferred>=0&&preferred<occupied.Length&&!occupied[preferred])return;
        for(int key=0;key<occupied.Length;key++)if(!occupied[key]){abilityKeys[ability]=key;return;}
        throw new System.InvalidOperationException("No free active skill key.");
    }
    void AssignAbility(int slot)
    {
        int active=0,passive=0;
        for(int i=0;i<8;i++)if(SlotAlive(i)){if(ActiveAbility(abilities[i]))active++;else passive++;}
        var choices=new List<int>();
        for(int id=0;id<RegrowthAbilities.Count;id++)
            if(!Has(id)&&(ActiveAbility(id)?active<KeyNames.Length:passive<4))choices.Add(id);
        // Draw from the complete library on every growth event, including
        // eight-slot builds. Avoid immediately repeating the lost entry when
        // another legal choice exists; a sole remaining candidate is valid.
        if(unlocked[slot]&&choices.Count>1)choices.Remove(abilities[slot]);
        if(choices.Count==0)throw new System.InvalidOperationException("No unowned skill available for a new tentacle.");
        abilities[slot]=choices[Random.Range(0,choices.Count)];
        BindKey(abilities[slot]);
        readyAt[slot]=0;
    }
    public void Say(string text,float seconds=3){notice=text;noticeUntil=Time.unscaledTime+seconds;}
    public void ToggleMenu()
    {
        if(Phase!=RegrowthPhase.Playing||PendingUpgrades>0)return;
        MenuOpen=!MenuOpen;PauseScreen=false;PauseState();
        var ui=GetComponent<RegrowthUI>();
        if(ui!=null)ui.PlayTouch();
    }
    public void TogglePause()
    {
        if(Phase!=RegrowthPhase.Playing||PendingUpgrades>0)return;
        bool close=MenuOpen&&PauseScreen;
        MenuOpen=!close;PauseScreen=!close;PauseState();
    }
    void PauseState()
    {
        bool showingMenu=MenuOpen||PendingUpgrades>0||Phase!=RegrowthPhase.Playing;
        Time.timeScale=showingMenu?0:1;
        Cursor.visible=showingMenu;
    }
    public bool Damage(int amount,bool bypassCooldown=false)
    {
        if(Phase!=RegrowthPhase.Playing||MenuOpen||PendingUpgrades>0||amount<=0||(!bypassCooldown&&Time.time<nextHit))return false;
        CamoUntil=0;nextHit=Time.time+.7f;
        if(ShieldReduction>0){amount=Mathf.Max(1,Mathf.CeilToInt(amount*(1-ShieldReduction)));ClearShield(true);}
        Health=Mathf.Max(0,Health-amount);
        if(PlayerVisual!=null)PlayerVisual.PlayHurt();
        int target=LimbCountForHealth(Health);
        int broken=0;
        while(LivingCount>target){var choices=new List<int>();for(int i=0;i<8;i++)if(SlotAlive(i))choices.Add(i);if(choices.Count==0)break;Break(choices[Random.Range(0,choices.Count)]);broken++;}
        if(broken>0)Say("受伤随机断裂 "+broken+" 条触手；捕食回血可再生。");
        if(Health<=0){Phase=RegrowthPhase.Dead;MenuOpen=false;Say("生命归零，本局结束。",100);PauseState();}
        return true;
    }
    void Break(int slot)
    {
        bool longSweep=Has(2),sticky=Has(5);intact[slot]=false;
        int ability=abilities[slot];if(ability==6)CamoUntil=0;
        if(ability==RegrowthAbilities.Barrier&&shieldAbility==ability)ClearShield(false);
        var obj=new GameObject("Remnant - "+Names[ability]);obj.transform.position=actor.position;
        var rem=obj.AddComponent<RegrowthRemnant>();rem.Initialize(this,ability,longSweep,sticky);remnants.Add(rem);
        if(PlayerVisual!=null)PlayerVisual.AddDetachedVisual(obj.transform,slot);
        while(remnants.Count>2){var old=remnants[0];remnants.RemoveAt(0);if(old!=null)Destroy(old.gameObject);}
    }
    public bool Detach(int slot)
    {
        // v0.9 triggers limb loss exclusively through health thresholds.
        return false;
    }
    public void GrantShield(float reduction,float seconds,bool tiedToAbility=false)
    {
        if(ShieldReduction>reduction)return;
        ClearShield(false);shieldReduction=Mathf.Clamp01(reduction);shieldUntil=Time.time+seconds;
        shieldAbility=tiedToAbility?RegrowthAbilities.Barrier:-1;
        shieldVisual=RegrowthSkillEffect.Spawn(this,RegrowthSkillEffectKind.WaterBarrier,actor.position,1.15f*CurrentBodyScale,seconds,Vector2.zero,actor);
    }
    void ClearShield(bool shattered)
    {
        shieldReduction=0;shieldUntil=0;shieldAbility=-1;
        if(shieldVisual!=null)shieldVisual.Stop();shieldVisual=null;
        if(shattered)RegrowthSkillEffect.Spawn(this,RegrowthSkillEffectKind.BarrierBreak,actor.position,1.3f*CurrentBodyScale,.35f);
    }
    public void Heal(int amount)
    {
        if(Phase!=RegrowthPhase.Playing||amount<=0)return;
        Health=Mathf.Min(MaxHealth,Health+amount);
        int target=Mathf.Min(UnlockedCount,LimbCountForHealth(Health));
        while(LivingCount<target)
        {
            var choices=new List<int>();for(int i=0;i<8;i++)if(unlocked[i]&&!intact[i])choices.Add(i);
            if(choices.Count==0)break;int slot=choices[Random.Range(0,choices.Count)];AssignAbility(slot);intact[slot]=true;regrewAt[slot]=Time.time;
            if(remnants.Count>0){var oldest=remnants[0];remnants.RemoveAt(0);if(oldest!=null)Destroy(oldest.gameObject);}
            Say("新生触手获得："+SlotName(slot)+"。");
            newSkillName=SlotName(slot);newSkillAt=Time.time;
        }
    }
    public void Nutrition(int heal,int xp)
    {
        if(Phase!=RegrowthPhase.Playing)return;
        if(SkillVisual!=null)SkillVisual.PlayNutrition(false);
        Heal(heal);
        if(UnlockedCount==8&&LivingCount==8){Experience=0;return;}
        Experience+=xp;
        while(Experience>=20)
        {
            Experience-=20;
            if(UnlockedCount<8)
            {
                int slot=UnlockedCount++;unlocked[slot]=true;Health+=9;
                if(LimbCountForHealth(Health)>LivingCount)
                {
                    AssignAbility(slot);intact[slot]=true;regrewAt[slot]=Time.time;
                    Say("新技能："+SlotName(slot)+"。生命与上限 +9。",3);
                    newSkillName=SlotName(slot);newSkillAt=Time.time;
                }
                else Say("新触手槽位已解锁。生命与上限 +9，回血生长时抽取技能。",3);
            }
            else Heal(9);
            if(UnlockedCount==8&&LivingCount==8){Experience=0;break;}
        }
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
    public bool CanSwallowEnemy(RegrowthEnemy enemy)
    {
        if(enemy==null||enemy.kind==6)return false;
        if(enemy.kind<4&&LivingCount>enemy.sizeTier)return true;
        return enemy.IsCrustacean&&enemy.IsParalyzed&&enemy.sizeTier<=LivingCount+tuning.salivaSizeAdvantage&&enemy.PlayerIsBehind(actor.position);
    }
    public bool UseSkill(int slot)
    {
        if(Phase!=RegrowthPhase.Playing||MenuOpen||PendingUpgrades>0)return false;
        if(slot<0||slot>=8)return false;
        if(!SlotAlive(slot)){Say(unlocked[slot]?"这条触手已断裂，先捕食回血再生。":"尚未解锁这条触手。");return false;}
        if(Time.time<readyAt[slot])return false;
        float cooldown;
        int ability=abilities[slot];
        if(ability==0){cooldown=tuning.sweepCooldown;CamoUntil=0;Sweep(actor.position,Has(2)?4.3f:2.8f,Has(5),false);}
        else if(ability==1){cooldown=tuning.dashCooldown;dashDirection=facing;dashUntil=Time.time+.24f;if(PlayerVisual!=null)PlayerVisual.PlayDash();if(SkillVisual!=null)SkillVisual.PlayDash(dashDirection);}
        else if(ability==4){cooldown=tuning.inkCooldown;inkCenter=actor.position;InkUntil=Time.time+2;if(SkillVisual!=null)SkillVisual.PlayInk(inkCenter,4,2);}
        else if(ability==6){cooldown=tuning.camouflageCooldown;CamoUntil=Time.time+3;}
        else if(ability==RegrowthAbilities.Saliva)
        {
            cooldown=tuning.salivaCooldown;CamoUntil=0;RegrowthAbilityCast.Spawn(this,actor.position,facing);
        }
        else if(ability==RegrowthAbilities.Barrier){cooldown=tuning.barrierCooldown;GrantShield(.5f,3,true);}
        else return false;
        readyAt[slot]=Time.time+cooldown*Mathf.Max(.5f,1-cooldownBonus);
        if(playerAudio!=null)playerAudio.PlayAbility(ability);
        return true;
    }
    public void Sweep(Vector2 center,float radius,bool sticky,bool allDirections,bool remnant=false)
    {
        int damage=Mathf.Max(1,Mathf.RoundToInt(tuning.sweepDamage*(remnant?.3f:1)*(1+damageBonus)));
        var copy=enemies.ToArray();foreach(var e in copy)if(e!=null)
        {
            Vector2 d=(Vector2)e.transform.position-center;
            if(!e.IsDefeated&&d.magnitude<radius&&(allDirections||Vector2.Dot(d.normalized,facing)>.15f)&&Physics2D.Linecast(center,e.transform.position,terrainLayers).collider==null)
            {
                e.Hit(damage,d.normalized*.8f,sticky,false);
                RegrowthSkillEffect.Spawn(this,RegrowthSkillEffectKind.Impact,e.transform.position,.6f,.3f);
                if(sticky&&!e.IsDefeated)RegrowthSkillEffect.Spawn(this,RegrowthSkillEffectKind.Sticky,e.transform.position,.8f,2,Vector2.zero,e.transform);
            }
        }
        if(SkillVisual!=null)SkillVisual.PlaySweep(center,facing,radius,sticky,allDirections,remnant);
    }
    public bool HiddenFrom(Vector2 enemyPosition)
    {
        if(Time.time<CamoUntil)return true;
        if(Time.time<InkUntil&&Vector2.Distance(actor.position,inkCenter)<4)return true;
        foreach(var r in remnants)if(r!=null&&r.slot==4&&r.FieldActive&&Vector2.Distance(actor.position,r.transform.position)<2)return true;
        return false;
    }
    public void GrantCamo(float seconds){CamoUntil=Time.time+seconds;}
    public void EnemyDefeated(RegrowthEnemy e,bool eaten)
    {
        enemies.Remove(e);
        Score+=e.kind==6?200:e.kind>=4?50:10;
        if(e.kind==6){Phase=RegrowthPhase.Won;MenuOpen=false;PauseState();return;}
        if(e.kind>=4)ElitesDefeated++;
        int heal=e.kind>=4?9:1,xp=e.kind>=4?20:5;
        if(eaten)
        {
            // Melee meals play at the visible swallow, never at the hit. Other
            // confirmed fish consumption has no meal animation to defer to.
            if(e.kind<4&&(MeleeAttack==null||!MeleeAttack.ResolvingHit)&&playerAudio!=null)playerAudio.PlayEat();
            Nutrition(heal,xp);
        }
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
        var go=new GameObject(kind<4?new[]{"尖嘴鱼","螃蟹","海星","海马"}[kind]:kind==4?"冲锋鱼 · 精英":kind==5?"深水巨蟹 · 精英":kind==RegrowthPrismShark.Kind?"棱光猎鲨 · 精英":"鲸鱼 · BOSS");
        go.transform.position=position;go.transform.SetParent(transform);
        var e=go.AddComponent<RegrowthEnemy>();e.Initialize(this,kind,fishSprites[Mathf.Min(kind,fishSprites.Length-1)]);enemies.Add(e);return e;
    }
    public void Flash(Vector2 pos,Color color,float radius,float life)
    {
        var go=new GameObject("Ability effect");go.transform.position=pos;var fx=go.AddComponent<RegrowthEffect>();fx.Initialize(color,radius,life);
    }
    public void Restart(){Time.timeScale=1;SceneManager.LoadScene(gameObject.scene.name);}
}

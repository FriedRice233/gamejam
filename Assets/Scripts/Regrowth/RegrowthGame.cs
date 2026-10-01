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
    [SerializeField, HideInInspector] CircleCollider2D playerBodyCollider;
    public Collider2D BodyCollider
    {
        get
        {
            if(playerBodyCollider==null&&actor!=null)playerBodyCollider=actor.GetComponent<CircleCollider2D>();
            return playerBodyCollider;
        }
    }
    const float CollisionSkin=.025f;
    readonly RaycastHit2D[] playerCastHits=new RaycastHit2D[32];
    readonly Collider2D[] playerOverlaps=new Collider2D[32];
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
    public string explorationHint="Dive towards the seafloor and explore the abyss.";
    public bool[] unlocked = new bool[8];
    public bool[] intact = new bool[8];
    public int[] abilities = {0,1,2,3,4,5,6,7};
    public int[] runAbilityPool = new int[RegrowthAbilities.Count];
    public int[] abilityKeys = new int[RegrowthAbilities.Count];
    [SerializeField] int[] skillAcquiredOrder = new int[8];
    [SerializeField] int skillAcquisitionCounter;
    public static bool ActiveAbility(int id){return RegrowthAbilities.IsActive(id);}
    public bool SlotAlive(int slot){return slot>=0&&slot<8&&unlocked[slot]&&intact[slot];}
    public int AbilityAt(int slot){return abilities[slot];}
    public string SlotName(int slot){return slot<0||slot>=8||!unlocked[slot]?RegrowthLocalization.Text("status.random"):SlotAlive(slot)?Names[abilities[slot]]:RegrowthLocalization.Text("status.regrowing");}
    public string SlotKey(int slot)
    {
        if(!SlotAlive(slot))return "—";
        int ability=abilities[slot];if(!ActiveAbility(ability))return RegrowthLocalization.Text("status.passive");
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
    public int SkillAcquisitionOrder(int slot){return slot>=0&&slot<8?skillAcquiredOrder[slot]:0;}
    public int[] HeldSkillSlots(bool active)
    {
        var slots=new List<int>(4);
        for(int slot=0;slot<8;slot++)
            if(SlotAlive(slot)&&ActiveAbility(abilities[slot])==active)slots.Add(slot);
        slots.Sort((a,b)=>{int order=skillAcquiredOrder[a].CompareTo(skillAcquiredOrder[b]);return order!=0?order:a.CompareTo(b);});
        return slots.ToArray();
    }
    // Restore acquisition order when an older running game reloads these scripts.
    void OnEnable()
    {
        if(skillAcquiredOrder==null||skillAcquiredOrder.Length!=8)skillAcquiredOrder=new int[8];
        if(cooldownDuration==null||cooldownDuration.Length!=8)cooldownDuration=new float[8];
        for(int slot=0;slot<8;slot++)skillAcquisitionCounter=Mathf.Max(skillAcquisitionCounter,skillAcquiredOrder[slot]);
        var missing=new List<int>();for(int slot=0;slot<8;slot++)if(SlotAlive(slot)&&skillAcquiredOrder[slot]==0)missing.Add(slot);
        missing.Sort((a,b)=>
        {
            bool aa=ActiveAbility(abilities[a]),ba=ActiveAbility(abilities[b]);
            if(aa!=ba)return aa?-1:1;
            if(aa&&ba&&abilityKeys!=null&&abilityKeys.Length==RegrowthAbilities.Count)
            {int order=abilityKeys[abilities[a]].CompareTo(abilityKeys[abilities[b]]);if(order!=0)return order;}
            return a.CompareTo(b);
        });
        foreach(int slot in missing)skillAcquiredOrder[slot]=++skillAcquisitionCounter;
        RebuildSkillKeys();
    }
    void RebuildSkillKeys(int pendingSlot=-1)
    {
        if(abilityKeys==null||abilityKeys.Length!=RegrowthAbilities.Count)abilityKeys=new int[RegrowthAbilities.Count];
        for(int id=0;id<abilityKeys.Length;id++)abilityKeys[id]=-1;
        var slots=new List<int>(HeldSkillSlots(true));
        if(pendingSlot>=0&&ActiveAbility(abilities[pendingSlot])&&!slots.Contains(pendingSlot))slots.Add(pendingSlot);
        slots.Sort((a,b)=>skillAcquiredOrder[a].CompareTo(skillAcquiredOrder[b]));
        for(int key=0;key<slots.Count;key++)abilityKeys[abilities[slots[key]]]=key;
    }
    // Unity must serialize live slot state and actor references across script
    // reloads; readonly collections silently reset during editor hot reload.
    public float[] readyAt = new float[8];
    public float[] cooldownDuration = new float[8];
    public float SkillCooldownFraction(int slot)
    {
        if(!SlotAlive(slot)||!ActiveAbility(abilities[slot]))return 0;
        float duration=cooldownDuration[slot];
        if(duration<=0)duration=AbilityCooldown(abilities[slot]);
        return duration>0?Mathf.Clamp01((readyAt[slot]-Time.time)/duration):0;
    }
    float AbilityCooldown(int ability)
    {
        float value=ability==0?tuning.sweepCooldown:ability==1?tuning.dashCooldown:ability==4?tuning.inkCooldown:
            ability==6?tuning.camouflageCooldown:ability==RegrowthAbilities.Saliva?tuning.salivaCooldown:
            ability==RegrowthAbilities.Barrier?tuning.barrierCooldown:0;
        return value*Mathf.Max(.5f,1-cooldownBonus);
    }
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
    [SerializeField] string noticeKey;
    [SerializeField] string[] noticeArguments = new string[0];
    public string newSkillName;
    public int newSkillAbilityId=-1;
    public string NewSkillDisplayName { get { return newSkillAbilityId>=0&&newSkillAbilityId<RegrowthAbilities.Count?Names[newSkillAbilityId]:RegrowthLocalization.TranslateKnown(newSkillName); } }
    public string CurrentNotice
    {
        get
        {
            if(string.IsNullOrEmpty(noticeKey))return RegrowthLocalization.TranslateKnown(notice);
            var arguments=new object[noticeArguments.Length];
            for(int i=0;i<arguments.Length;i++)arguments[i]=RegrowthLocalization.ResolveArgument(noticeArguments[i]);
            return RegrowthLocalization.Text(noticeKey,arguments);
        }
    }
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
    public static string[] Names { get { return RegrowthAbilities.Names; } }
    public static string[] Keys { get { string passive=RegrowthLocalization.Text("status.passive");return new[]{"H","J",passive,passive,"K",passive,"L",passive}; } }
    public static string[] Effects { get { return RegrowthAbilities.Effects; } }
    public static string[] RemnantEffects { get { return RegrowthAbilities.Remnants; } }

    void Awake()
    {
        Time.timeScale=1;Phase=RegrowthPhase.Playing;UnlockedCount=4;Health=20;
        playCameraSize=gameCamera.orthographicSize;
        skillAcquiredOrder=new int[8];skillAcquisitionCounter=0;cooldownDuration=new float[8];
        for(int i=0;i<8;i++){unlocked[i]=intact[i]=false;readyAt[i]=0;regrewAt[i]=-10;}
        InitializeAbilityPool();
        if(playerArt!=null&&playerArt.IsComplete)bodySprite=playerArt.bodyForms[4];
        body=actor.GetComponent<SpriteRenderer>();body.sprite=bodySprite;
        EnsurePlayerCollider();
        if(playerArt!=null&&playerArt.IsComplete)
        {
            PlayerVisual=actor.GetComponent<RegrowthPlayerVisual>();
            if(PlayerVisual==null)PlayerVisual=actor.gameObject.AddComponent<RegrowthPlayerVisual>();
            PlayerVisual.Initialize(this,body);
        }
        SkillVisual=actor.GetComponent<RegrowthSkillVisual>();
        if(SkillVisual==null)SkillVisual=actor.gameObject.AddComponent<RegrowthSkillVisual>();
        SkillVisual.Initialize(this);
        for(int i=0;enemies.Count<tuning.shallowPopulation&&i<tuning.shallowPopulation*3;i++)SpawnNormal(false,i%4);
        SpawnEnemy(4,chargeElitePosition);SpawnEnemy(5,slowElitePosition);SpawnEnemy(6,bossPosition);
        if(PrismSharkEnabled)SpawnEnemy(RegrowthPrismShark.Kind,prismElitePosition);
        nextRespawn=Time.time+tuning.respawnSeconds;
        SayLocalized("notice.start",8);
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
    public CircleCollider2D EnsurePlayerCollider()
    {
        if(actor==null)return null;
        playerBodyCollider=actor.GetComponent<CircleCollider2D>();
        if(playerBodyCollider==null)
        {
            playerBodyCollider=actor.gameObject.AddComponent<CircleCollider2D>();
            playerBodyCollider.radius=.42f;
            playerBodyCollider.offset=playerArt!=null?playerArt.colliderOffset:Vector2.zero;
        }
        // Reuse the authored circle: Radius and Offset belong to the Inspector.
        playerBodyCollider.enabled=true;
        playerBodyCollider.isTrigger=true;
        foreach(Collider2D legacy in actor.GetComponents<Collider2D>())
        {
            if(legacy==playerBodyCollider)continue;
            legacy.enabled=false;
            if(Application.isPlaying)Destroy(legacy);else DestroyImmediate(legacy);
        }
        return playerBodyCollider;
    }

    public void MoveActor(Vector2 delta)
    {
        if(actor==null||float.IsNaN(delta.x)||float.IsNaN(delta.y)||float.IsInfinity(delta.x)||float.IsInfinity(delta.y))return;
        var circle=BodyCollider as CircleCollider2D;
        if(circle==null)circle=EnsurePlayerCollider();
        if(circle==null)return;
        Vector3 scale=actor.lossyScale;
        float radius=Mathf.Max(.001f,circle.radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y)));
        Vector2 offset=actor.TransformVector(circle.offset);
        var filter=new ContactFilter2D();filter.SetLayerMask(terrainLayers);filter.useTriggers=false;
        Vector2 position=ClampActorPosition(actor.position,offset,radius);
        SetActorPosition(position);
        // A larger edited radius or a growing body can start inside a wall.
        ResolvePlayerOverlap(ref position,filter,offset,radius);
        Vector2 remaining=delta;
        for(int iteration=0;iteration<6&&remaining.sqrMagnitude>.0000001f;iteration++)
        {
            float distance=remaining.magnitude;
            Vector2 direction=remaining/distance;
            int count=Physics2D.CircleCast(position+offset,radius,direction,filter,playerCastHits,distance+CollisionSkin);
            RaycastHit2D nearest=new RaycastHit2D();float nearestDistance=float.PositiveInfinity;
            for(int index=0;index<count;index++)
            {
                RaycastHit2D hit=playerCastHits[index];
                if(hit.collider!=null&&hit.collider!=circle&&hit.distance<nearestDistance&&Vector2.Dot(direction,hit.normal)<-.0001f)
                {nearest=hit;nearestDistance=hit.distance;}
            }
            if(nearest.collider==null){position+=remaining;break;}
            float travel=Mathf.Clamp(nearestDistance-CollisionSkin,0,distance);
            position+=direction*travel;
            remaining-=direction*travel;
            // Keep the tangent movement so diagonal swimming slides along walls.
            float inward=Vector2.Dot(remaining,nearest.normal);
            if(inward<0)remaining-=nearest.normal*inward;
        }
        position=ClampActorPosition(position,offset,radius);
        SetActorPosition(position);
        ResolvePlayerOverlap(ref position,filter,offset,radius);
    }

    Vector2 ClampActorPosition(Vector2 position,Vector2 offset,float radius)
    {
        float margin=radius+CollisionSkin;
        float minX=world.xMin+margin-offset.x,maxX=world.xMax-margin-offset.x;
        float minY=world.yMin+margin-offset.y,maxY=world.yMax-margin-offset.y;
        position.x=minX<=maxX?Mathf.Clamp(position.x,minX,maxX):world.center.x-offset.x;
        position.y=minY<=maxY?Mathf.Clamp(position.y,minY,maxY):world.center.y-offset.y;
        return position;
    }

    void SetActorPosition(Vector2 position)
    {
        actor.position=new Vector3(position.x,position.y,actor.position.z);
        Physics2D.SyncTransforms();
    }

    void ResolvePlayerOverlap(ref Vector2 position,ContactFilter2D filter,Vector2 offset,float radius)
    {
        for(int iteration=0;iteration<6;iteration++)
        {
            int count=Physics2D.OverlapCircle(position+offset,radius,filter,playerOverlaps);
            bool corrected=false;
            for(int index=0;index<count;index++)
            {
                Collider2D wall=playerOverlaps[index];
                if(wall==null||wall==playerBodyCollider)continue;
                ColliderDistance2D separation=playerBodyCollider.Distance(wall);
                if(!separation.isValid||separation.distance>=-.0001f)continue;
                position+=separation.normal*(separation.distance-CollisionSkin);
                position=ClampActorPosition(position,offset,radius);
                SetActorPosition(position);corrected=true;
            }
            if(!corrected)break;
        }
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
        for(int i=0;i<4;i++){abilities[i]=opening[i];unlocked[i]=intact[i]=true;skillAcquiredOrder[i]=++skillAcquisitionCounter;}
        RebuildSkillKeys();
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
        skillAcquiredOrder[slot]=++skillAcquisitionCounter;
        RebuildSkillKeys(slot);
        readyAt[slot]=0;cooldownDuration[slot]=0;
    }
    public void Say(string text,float seconds=3){noticeKey=null;noticeArguments=new string[0];notice=text;noticeUntil=Time.unscaledTime+seconds;}
    public void SayLocalized(string key,float seconds=3,params string[] arguments)
    {
        noticeKey=key;noticeArguments=arguments;noticeUntil=Time.unscaledTime+seconds;notice=CurrentNotice;
    }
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
        if(broken>0)SayLocalized("notice.broken",3,broken.ToString());
        if(Health<=0){Phase=RegrowthPhase.Dead;MenuOpen=false;SayLocalized("notice.dead",100);PauseState();}
        return true;
    }
    void Break(int slot)
    {
        bool longSweep=Has(2),sticky=Has(5);intact[slot]=false;
        RebuildSkillKeys();readyAt[slot]=0;cooldownDuration[slot]=0;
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
            SayLocalized("notice.regrown",3,RegrowthLocalization.AbilityArgument(abilities[slot]));
            newSkillAbilityId=abilities[slot];newSkillName=SlotName(slot);newSkillAt=Time.time;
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
                    SayLocalized("notice.newSkill",3,RegrowthLocalization.AbilityArgument(abilities[slot]));
                    newSkillAbilityId=abilities[slot];newSkillName=SlotName(slot);newSkillAt=Time.time;
                }
                else SayLocalized("notice.slotUnlocked",3);
            }
            else Heal(9);
            if(UnlockedCount==8&&LivingCount==8){Experience=0;break;}
        }
        PauseState();
    }
    public void ChooseUpgrade(int index)
    {
        if(PendingUpgrades<=0||index<0||index>2)return;
        if(index==0){damageBonus+=.2f;upgrades.Add("Sweep damage +20%");}
        if(index==1){speedBonus+=.1f;upgrades.Add("Swim speed +10%");}
        if(index==2){cooldownBonus+=.1f;upgrades.Add("Skill cooldown -10%");}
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
        if(!SlotAlive(slot)){SayLocalized(unlocked[slot]?"notice.brokenArm":"notice.lockedArm");return false;}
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
        cooldownDuration[slot]=cooldown*Mathf.Max(.5f,1-cooldownBonus);
        readyAt[slot]=Time.time+cooldownDuration[slot];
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
        var go=new GameObject(RegrowthLocalization.EnemyName(kind)+(kind==6?" · BOSS":kind>=4?" · ELITE":""));
        go.transform.position=position;go.transform.SetParent(transform);
        var e=go.AddComponent<RegrowthEnemy>();e.Initialize(this,kind,fishSprites[Mathf.Min(kind,fishSprites.Length-1)]);enemies.Add(e);return e;
    }
    public void Flash(Vector2 pos,Color color,float radius,float life)
    {
        var go=new GameObject("Ability effect");go.transform.position=pos;var fx=go.AddComponent<RegrowthEffect>();fx.Initialize(color,radius,life);
    }
    public void Restart(){Time.timeScale=1;SceneManager.LoadScene(gameObject.scene.name);}
}

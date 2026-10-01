using System.Collections.Generic;
using UnityEngine;

public partial class RegrowthUI : MonoBehaviour
{
    public RegrowthGame game;
    [Header("Tab skill artwork")]
    public Sprite mainBody;
    public Sprite selectCardFrame;
    [Tooltip("Index 0 is card 1.png; index 9 is card 10.png.")]
    public Sprite[] skillCards = new Sprite[10];
    [Header("Tab interaction sounds")]
    public AudioClip[] touchSounds = new AudioClip[3];
    AudioSource touchSource;
    int nextTouchSound;
    GUIStyle text,title,small,button,skillName;
    bool showCatalog;
    Vector2 catalogScroll;
    readonly Color cyan=new Color(.36f,.94f,.89f), navy=new Color(.025f,.07f,.12f,.96f);
    // Runtime ability IDs are separate from the numbers printed on the supplied cards.
    static readonly int[] CardNumbers={4,3,1,2,8,6,9,5,7,10};
    string Cooldown(int ability)
    {
        if(!RegrowthGame.ActiveAbility(ability))return "常驻";
        if(game.tuning==null)return "";
        float seconds=ability==0?game.tuning.sweepCooldown:
            ability==1?game.tuning.dashCooldown:
            ability==4?game.tuning.inkCooldown:
            ability==6?game.tuning.camouflageCooldown:
            ability==RegrowthAbilities.Saliva?game.tuning.salivaCooldown:game.tuning.barrierCooldown;
        return seconds.ToString("0.#")+" 秒";
    }
    void Styles()
    {
        if(text!=null)return;
        Font font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei","Arial"},20);
        text=new GUIStyle(GUI.skin.label){font=font,fontSize=18,wordWrap=true};text.normal.textColor=new Color(.85f,.94f,.97f);
        title=new GUIStyle(text){fontSize=32,fontStyle=FontStyle.Bold};
        small=new GUIStyle(text){fontSize=14};small.normal.textColor=new Color(.58f,.72f,.78f);
        skillName=new GUIStyle(text){fontSize=16,wordWrap=false};
        button=new GUIStyle(GUI.skin.button){font=font,fontSize=17,wordWrap=true};
        button.normal.textColor=Color.white;button.padding=new RectOffset(12,12,8,8);
    }
    void Fill(Rect r,Color color){Color old=GUI.color;GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;}
    void Label(float x,float y,float w,float h,string value,GUIStyle style=null){GUI.Label(new Rect(x,y,w,h),value,style??text);}
    bool Button(Rect rect,string value){return GUI.Button(rect,value,button);}
    public void PlayTouch()
    {
        if(!GameAudioSettings.EffectsEnabled||touchSounds==null||touchSounds.Length==0)return;
        if(touchSource==null)
        {
            touchSource=GetComponent<AudioSource>();
            if(touchSource==null)touchSource=gameObject.AddComponent<AudioSource>();
            touchSource.playOnAwake=false;
            touchSource.loop=false;
            touchSource.spatialBlend=0;
        }
        touchSource.mute=false;
        for(int attempt=0;attempt<touchSounds.Length;attempt++)
        {
            int index=nextTouchSound;
            nextTouchSound=(nextTouchSound+1)%touchSounds.Length;
            if(touchSounds[index]==null)continue;
            touchSource.PlayOneShot(touchSounds[index],.7f);
            return;
        }
    }
    void OnGUI()
    {
        if(game==null||game.actor==null)return;Styles();
        Matrix4x4 previous=GUI.matrix;float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)/2,(Screen.height-720*scale)/2,0),Quaternion.identity,Vector3.one*scale);
        HUD();
        if(game.MenuOpen){if(game.PauseScreen)PauseScreen();else if(showCatalog)CatalogScreen();else SkillScreen();}
        if(game.PendingUpgrades>0&&game.Phase==RegrowthPhase.Playing)UpgradeScreen();
        if(game.Phase!=RegrowthPhase.Playing)EndScreen();
        GUI.matrix=previous;
    }
    void HUD()
    {
        PlayerHealthBars();
        Fill(new Rect(946,22,310,100),navy);
        Label(964,30,280,25,game.actor.position.y<game.deepBoundaryY?"深水区  /  THE ABYSS":"浅水区  /  SUNLIT REEF");
        Label(964,61,280,48,"分数  "+game.Score+"   ·   ESC 暂停\n精英击败  "+game.ElitesDefeated+" / "+game.EliteTotal,small);
        SkillHUD();
        if(Button(new Rect(993,136,255,48),"TAB   触手 / 技能"))game.ToggleMenu();
        if(Time.unscaledTime<game.noticeUntil){Fill(new Rect(340,548,600,56),navy);Label(358,557,564,46,game.notice,small);}
        float skillAge=Time.time-game.newSkillAt;
        if(skillAge>=0&&skillAge<2.4f&&NewSkillStillHeld())
        {
            float slide=skillAge<.2f?Mathf.SmoothStep(0,1,skillAge/.2f):skillAge>2.2f?1-Mathf.SmoothStep(0,1,(skillAge-2.2f)/.2f):1;
            float x=Mathf.Lerp(-330,24,slide);Fill(new Rect(x,284,288,74),navy);Fill(new Rect(x,284,4,74),cyan);
            Label(x+18,295,250,22,"新技能！",small);Label(x+18,323,250,28,game.newSkillName);
        }
        EnemyHealthBars();
    }
    // The same owned-slot list drives rendering and validation. Lost and locked
    // limbs never reserve a HUD card; active keys remain attached to their slots.
    public int[] VisibleSkillSlots()
    {
        var slots=new List<int>(8);
        if(game==null)return slots.ToArray();
        for(int key=0;key<RegrowthGame.KeyNames.Length;key++)
        {
            int slot=game.SlotForKey(key);
            if(game.SlotAlive(slot)&&RegrowthGame.ActiveAbility(game.AbilityAt(slot)))slots.Add(slot);
        }
        for(int slot=0;slot<8;slot++)
            if(game.SlotAlive(slot)&&!slots.Contains(slot))slots.Add(slot);
        return slots.ToArray();
    }
    void SkillHUD()
    {
        int[] slots=VisibleSkillSlots();
        const float width=140,gap=8,y=622,height=74;
        float left=(1280-(slots.Length*(width+gap)-gap))*.5f;
        for(int index=0;index<slots.Length;index++)
        {
            int slot=slots[index],ability=game.AbilityAt(slot);float x=left+index*(width+gap);
            Fill(new Rect(x,y,width,height),navy);
            Fill(new Rect(x,y,width,3),RegrowthAbilities.ColorFor(ability));
            Label(x+10,y+10,width-20,25,game.SlotName(slot),skillName);
            Label(x+10,y+43,width-20,25,HeldSkillStatus(slot),small);
        }
    }
    public string HeldSkillStatus(int slot)
    {
        if(game==null||!game.SlotAlive(slot))return "";
        if(!RegrowthGame.ActiveAbility(game.AbilityAt(slot)))return "被动 · 生效";
        return game.SlotKey(slot)+" · "+Status(slot);
    }
    bool NewSkillStillHeld()
    {
        for(int slot=0;slot<8;slot++)
            if(game.SlotAlive(slot)&&game.SlotName(slot)==game.newSkillName)return true;
        return false;
    }
    string ArchiveSlotName(int slot)
    {
        return !game.unlocked[slot]?"未解锁":game.SlotAlive(slot)?game.SlotName(slot):"待再生";
    }
    string Status(int slot)
    {
        if(slot<0)return "未获得 / 暂未持有";
        if(!game.unlocked[slot])return "未解锁  [锁定]";
        if(!game.SlotAlive(slot))return "已失去技能";
        if(!RegrowthGame.ActiveAbility(game.AbilityAt(slot)))return "被动生效";
        float remaining=game.readyAt[slot]-Time.time;
        return remaining>0?"冷却 "+remaining.ToString("0.0")+" 秒":"可使用";
    }
    void SkillScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.98f));
        Label(43,25,780,48,"触手档案  /  TENTACLE CARDS",title);
        if(Button(new Rect(1070,35,165,42),"TAB  返回海洋"))game.ToggleMenu();

        // MainBody is transparent; its tentacle tips meet the card edges directly.
        Sprite portrait=mainBody!=null?mainBody:game.bodySprite;
        if(portrait!=null)DrawSprite(new Rect(195,162,500,500),portrait);

        Rect[] cards={
            new Rect(299,115,94,124),new Rect(532,115,94,124),
            new Rect(176,295,94,124),new Rect(633,276,94,124),
            new Rect(207,459,94,124),new Rect(589,483,94,124),
            new Rect(320,550,94,124),new Rect(447,550,94,124)};
        if(!game.SlotAlive(game.selectedSlot))
            for(int i=0;i<8;i++)if(game.SlotAlive(i)){game.selectedSlot=i;break;}
        for(int i=0;i<8;i++)
        {
            if(!game.SlotAlive(i))continue;
            Rect r=cards[i];
            int number=CardNumbers[game.AbilityAt(i)];
            Sprite card=skillCards!=null&&number<=skillCards.Length?skillCards[number-1]:null;
            if(game.selectedSlot==i&&selectCardFrame!=null)
                DrawSprite(new Rect(r.x-23,r.y-26,140,177),selectCardFrame);
            if(card!=null)DrawCardArt(r,card);
            else Label(r.x+20,r.y+36,56,48,number.ToString(),title);
            if(game.selectedSlot==i&&selectCardFrame==null)
            {
                Fill(new Rect(r.x,r.y,r.width,2),cyan);
                Fill(new Rect(r.x,r.yMax-2,r.width,2),cyan);
                Fill(new Rect(r.x,r.y,2,r.height),cyan);
                Fill(new Rect(r.xMax-2,r.y,2,r.height),cyan);
            }
            if(GUI.Button(r,GUIContent.none,GUIStyle.none)){game.selectedSlot=i;PlayTouch();}
        }

        if(selectCardFrame!=null)DrawSprite(new Rect(795,47,494,693),selectCardFrame);
        else Fill(new Rect(852,126,384,536),new Color(.045f,.10f,.16f));
        int slot=game.selectedSlot,cardNumber=CardNumbers[game.AbilityAt(slot)];
        Label(874,147,335,47,game.SlotName(slot),title);
        Label(875,199,335,28,"卡片 "+cardNumber+"  ·  "+game.SlotKey(slot)+"  ·  "+Status(slot),small);
        Fill(new Rect(873,239,338,2),cyan);
        int ability=game.AbilityAt(slot);
        Label(875,253,330,26,"完整触手效果  /  "+Cooldown(ability),small);
        Label(875,290,329,108,RegrowthGame.Effects[ability]);
        Fill(new Rect(873,409,338,1),new Color(.24f,.48f,.53f));
        Label(875,423,330,26,"断裂残留效果",small);
        Label(875,459,329,115,RegrowthGame.RemnantEffects[ability]);
        Label(875,586,330,56,"每20经验解锁一槽，生命与上限+9。\n满级缺肢时仍可积累经验，升级回血。",small);
        Label(44,667,740,28,"生命 "+game.Health+" / "+game.MaxHealth+"   ·   触手 "+game.LivingCount+" / "+game.UnlockedCount+"   ·   分数 "+game.Score,small);
        if(Button(new Rect(856,35,190,42),"技能图鉴  /  10"))showCatalog=true;
    }
    void DrawSprite(Rect rect,Sprite sprite)
    {
        Rect image=sprite.rect;
        Rect uv=new Rect(image.x/sprite.texture.width,image.y/sprite.texture.height,
            image.width/sprite.texture.width,image.height/sprite.texture.height);
        GUI.DrawTextureWithTexCoords(rect,sprite.texture,uv,true);
    }
    void DrawCardArt(Rect rect,Sprite sprite)
    {
        // Crop to the visible card edge so it can meet the tentacle tip without a transparent gap.
        Rect image=sprite.rect;
        Rect uv=new Rect((image.x+36)/sprite.texture.width,(image.y+28)/sprite.texture.height,
            59f/sprite.texture.width,80f/sprite.texture.height);
        GUI.DrawTextureWithTexCoords(rect,sprite.texture,uv,true);
    }
    void CatalogScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.99f));
        Label(42,28,780,48,"技能图鉴  /  v0.9",title);
        Label(44,82,1135,42,"技能库包含 6 个主动与 4 个被动。开局随机 2 主动 + 2 被动，最多同时持有 4 主动 + 4 被动；再生时重新抽取未持有技能。",small);
        if(Button(new Rect(1020,35,215,42),"返回触手档案"))showCatalog=false;
        catalogScroll=GUI.BeginScrollView(new Rect(38,137,1204,534),catalogScroll,new Rect(0,0,1178,6*146));
        int active=0,passive=0;
        for(int id=0;id<RegrowthAbilities.Count;id++)
        {
            bool isActive=RegrowthGame.ActiveAbility(id);int row=isActive?active++:passive++;
            float x=isActive?0:596,y=row*146;
            Fill(new Rect(x,y,580,134),new Color(.045f,.10f,.16f));
            Fill(new Rect(x,y,4,134),RegrowthAbilities.ColorFor(id));
            Label(x+18,y+11,548,29,RegrowthGame.Names[id]+"   /   "+(isActive?"主动":"被动")+(game.Has(id)?" · 已持有":" · 未持有"));
            Label(x+18,y+47,548,76,RegrowthGame.Effects[id],small);
        }
        GUI.EndScrollView();
        Label(44,680,1160,28,"断肢会立即移除对应技能；升级生长、回血长肢时重新抽取。主动复用空出的按键，被动持续生效。TAB 返回战斗。",small);
    }
    void PauseScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.9f));Fill(new Rect(420,190,440,335),navy);
        Label(495,226,310,58,"游戏暂停",title);
        if(Button(new Rect(475,320,330,58),"返回游戏  /  ESC"))game.TogglePause();
        if(Button(new Rect(475,405,330,58),"重新开始"))game.Restart();
    }
    void UpgradeScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.96f));
        Label(205,137,900,50,"再生，获得新的可能。",title);
        Label(207,203,950,45,"已生长至 "+game.UnlockedCount+" 条触手。选择本次强化，继续下潜。生命 +3 / 上限 +3");
        string[] names={"强力横扫","游动效率","技能循环"};string[] descriptions={"横扫伤害 +20%","游动速度 +10%","主动技能冷却 -10%\n最多降低 50%"};
        for(int i=0;i<3;i++)
        {
            float x=205+i*295;Fill(new Rect(x,283,270,254),new Color(.055f,.14f,.20f));Fill(new Rect(x,283,270,4),cyan);
            Label(x+23,310,230,40,names[i],title);Label(x+23,376,225,70,descriptions[i]);
            if(Button(new Rect(x+23,465,224,48),"选择强化"))game.ChooseUpgrade(i);
        }
    }
    void EndScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.01f,.03f,.06f,.94f));bool won=game.Phase==RegrowthPhase.Won;
        Label(385,215,650,60,won?"深海重生。":"生命的循环，暂时停息。",title);
        Label(385,298,530,80,won?"鲸鱼已被击败，你完成了本次探索。":"生命已归零。及时捕食回血，利用随机技能继续下潜。");
        Label(385,396,530,40,"生长 "+game.UnlockedCount+" / 8   ·   精英击败 "+game.ElitesDefeated+" / "+game.EliteTotal);
        if(Button(new Rect(385,472,510,55),"R   重新开始"))game.Restart();
    }
}

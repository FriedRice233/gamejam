using UnityEngine;

public class RegrowthUI : MonoBehaviour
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
    GUIStyle text,title,small,button;
    readonly Color cyan=new Color(.36f,.94f,.89f), navy=new Color(.025f,.07f,.12f,.96f);
    // Runtime ability IDs are separate from the numbers printed on the supplied cards.
    static readonly int[] CardNumbers={4,3,1,2,8,6,9,5};
    // Card descriptions are indexed by the printed number. Cards 7 and 10 are ready
    // for the shield and venom abilities when those abilities enter the runtime pool.
    static readonly string[] CardEffects={
        "", "增加触腕横扫的攻击距离与范围。", "提高章鱼基础移动速度。",
        "沿移动方向短距离冲刺位移，可穿越普通怪。", "前方扇形范围攻击并击退敌人，造成 1D 伤害。",
        "营养拾取半径 +50%；进入范围后营养缓慢飞向玩家；不吸敌人，不增加营养收益。",
        "横扫命中敌人后使其短暂减速，持续 2 秒。",
        "生成持续 3 秒的屏障，抵挡下一次命中的 50% 伤害后消失；实际伤害向上取整且至少 1；不叠加、不回血。",
        "原地释放墨云，干扰敌人追踪，持续 2 秒。",
        "暂时降低敌人发现与追踪优先级，持续 3 秒；攻击或受击后解除。",
        "向甲壳类动物注射麻痹性唾液；比章鱼大一级的甲壳类被麻痹后，可绕行到后方直接吃掉。"};
    static readonly string[] CardRemnants={
        "", "长触腕原地扫过一次，范围不变。", "经过水流区域时获得短暂加速。",
        "释放水流短暂推开周围敌人，无位移。", "原地短暂横扫，造成 0.3D 小幅伤害。",
        "落点吸附圈存在 2 秒，将周围营养拉向圈心，不自动结算奖励。",
        "落点留下减速黏液，持续 2 秒。",
        "落点防护水泡存在 3 秒；首次进入获得一次 25% 减伤屏障，最多保留 2 秒。",
        "落点留下短时墨云，小幅降低敌人视野，持续 1 秒。",
        "首次进入隐蔽区域获得 1 秒短暂伪装。",
        "落点形成麻痹唾液，短暂麻痹周围敌人。"};
    static readonly string[] Cooldowns={"","常驻","常驻","5 秒","2 秒","常驻","常驻","12 秒","7 秒","10 秒","8 秒"};
    void Styles()
    {
        if(text!=null)return;
        Font font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei","Arial"},20);
        text=new GUIStyle(GUI.skin.label){font=font,fontSize=18,wordWrap=true};text.normal.textColor=new Color(.85f,.94f,.97f);
        title=new GUIStyle(text){fontSize=32,fontStyle=FontStyle.Bold};
        small=new GUIStyle(text){fontSize=14};small.normal.textColor=new Color(.58f,.72f,.78f);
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
        if(game.MenuOpen)SkillScreen();
        if(game.PendingUpgrades>0&&game.Phase==RegrowthPhase.Playing)UpgradeScreen();
        if(game.Phase!=RegrowthPhase.Playing)EndScreen();
        GUI.matrix=previous;
    }
    void HUD()
    {
        Fill(new Rect(24,22,310,132),navy);Fill(new Rect(24,22,4,132),cyan);
        Label(42,30,270,28,"REGROWTH  /  章鱼再生");
        Label(42,65,260,25,"生命  "+game.Health+" / "+game.MaxHealth+"     触手  "+game.LivingCount+" / "+game.UnlockedCount);
        Fill(new Rect(42,97,270,9),new Color(.15f,.23f,.29f));Fill(new Rect(42,97,270f*game.Health/game.MaxHealth,9),cyan);
        Label(42,113,280,26,game.UnlockedCount==8?"已完全生长  ·  营养仍可治疗":"生长经验  "+game.Experience+" / 20   ·   下次生长 +1 触手",small);
        Fill(new Rect(946,22,310,100),navy);
        Label(964,30,280,25,game.actor.position.y<game.deepBoundaryY?"深水区  /  THE ABYSS":"浅水区  /  SUNLIT REEF");
        Label(964,61,280,48,"鲸鱼位于地图左下角\n精英击败  "+game.ElitesDefeated+" / 2",small);
        Label(30,166,440,65,"WASD 游动  ·  空格 触手鞭打\n"+game.explorationHint,small);
        int[] slots={0,1,4,6};
        for(int i=0;i<4;i++)
        {
            int slot=slots[i];float x=345+i*150;
            Fill(new Rect(x,624,140,69),navy);Fill(new Rect(x,624,140,3),game.SlotAlive(slot)?cyan:new Color(.35f,.3f,.4f));
            Label(x+12,632,126,24,RegrowthGame.Keys[slot]+"  "+game.SlotName(slot),small);
            Label(x+12,659,126,25,Status(slot),small);
        }
        if(Button(new Rect(993,639,255,48),"TAB   触手 / 技能"))game.ToggleMenu();
        if(Time.unscaledTime<game.noticeUntil){Fill(new Rect(340,548,600,56),navy);Label(358,557,564,46,game.notice,small);}
        foreach(var e in game.enemies)
        {
            if(e==null||e.kind<4)continue;Vector3 p=game.gameCamera.WorldToViewportPoint(e.transform.position);
            if(p.x<0||p.x>1||p.y<0||p.y>1)continue;
            // Convert the camera viewport to the same letterboxed design coordinates.
            float s=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            float x=(p.x*Screen.width-(Screen.width-1280*s)/2)/s-90;
            float y=((1-p.y)*Screen.height-(Screen.height-720*s)/2)/s-65;
            Fill(new Rect(x,y,180,7),new Color(.16f,.12f,.21f));Fill(new Rect(x,y,180f*Mathf.Max(0,e.health)/e.maxHealth,7),new Color(1,.45f,.58f));
            Label(x,y-25,220,25,e.name+" · "+e.state,small);
        }
    }
    string Status(int slot)
    {
        if(!game.unlocked[slot])return "未解锁  [锁定]";
        if(!game.intact[slot])return "已断裂";
        float remaining=game.readyAt[slot]-Time.time;
        return remaining>0?"冷却 "+remaining.ToString("0.0")+" 秒":RegrowthGame.Keys[slot]=="被动"?"被动生效":"可使用";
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
        Label(875,199,335,28,"卡片 "+cardNumber+"  ·  "+RegrowthGame.Keys[slot]+"  ·  "+Status(slot),small);
        Fill(new Rect(873,239,338,2),cyan);
        Label(875,253,330,26,"完整触手效果  /  "+Cooldowns[cardNumber],small);
        Label(875,290,329,108,CardEffects[cardNumber]);
        Fill(new Rect(873,409,338,1),new Color(.24f,.48f,.53f));
        Label(875,423,330,26,"断裂残留效果",small);
        Label(875,459,329,115,CardRemnants[cardNumber]);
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
        Label(385,298,530,80,won?"鲸鱼已被击败，你完成了本次探索。":"完整触手少于 4 条。下一次，及时捕食并保留生命。");
        Label(385,396,530,40,"生长 "+game.UnlockedCount+" / 8   ·   精英击败 "+game.ElitesDefeated+" / 2");
        if(Button(new Rect(385,472,510,55),"R   重新开始"))game.Restart();
    }
}

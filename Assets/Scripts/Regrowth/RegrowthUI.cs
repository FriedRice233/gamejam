using System.Collections.Generic;
using UnityEngine;

public partial class RegrowthUI : MonoBehaviour
{
    public RegrowthGame game;
    GUIStyle text,title,small,button,skillName;
    bool showCatalog;
    Vector2 catalogScroll;
    readonly Color cyan=new Color(.36f,.94f,.89f), navy=new Color(.025f,.07f,.12f,.96f);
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
        Label(30,207,440,65,"WASD 游动  ·  空格 触手鞭打\n"+game.explorationHint,small);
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
        Label(42,28,760,48,"触手档案  /  REGENERATION",title);
        Label(44,82,790,28,"时间已暂停   ·   当前主动技能绑定 H / J / K / L   ·   被动技能持续生效",small);
        if(Button(new Rect(1070,35,165,42),"TAB  返回海洋"))game.ToggleMenu();
        if(Button(new Rect(861,35,185,42),"技能图鉴  /  10"))showCatalog=true;
        Fill(new Rect(835,125,400,540),new Color(.045f,.10f,.16f));
        // Archive positions represent limbs; the owned-skill HUD is compacted separately.
        Vector2[] points={new Vector2(100,180),new Vector2(570,180),new Vector2(65,285),new Vector2(605,285),new Vector2(65,410),new Vector2(605,410),new Vector2(150,535),new Vector2(515,535)};
        for(int i=0;i<8;i++)
        {
            Vector2 p=points[i];Color color=!game.unlocked[i]?new Color(.15f,.19f,.24f):game.intact[i]?cyan:new Color(.46f,.37f,.46f);
            Vector2 start=new Vector2(417,365),end=p+new Vector2(82,35),last=start;
            for(int j=1;j<=12;j++){float t=j/12f;Vector2 next=Vector2.Lerp(start,end,t)+new Vector2(0,Mathf.Sin(t*Mathf.PI)*35);DrawLine(last,next,new Color(color.r,color.g,color.b,.3f),1.2f);last=next;}
        }
        if(game.PlayerVisual!=null)game.PlayerVisual.DrawPortrait(new Rect(267,202,300,270));
        else
        {
            Sprite sprite=game.bodySprite;Rect uv=new Rect(sprite.rect.x/sprite.texture.width,sprite.rect.y/sprite.texture.height,sprite.rect.width/sprite.texture.width,sprite.rect.height/sprite.texture.height);
            GUI.DrawTextureWithTexCoords(new Rect(307,232,218,250),sprite.texture,uv,true);
        }
        Label(309,481,250,30,"完整触手  "+game.LivingCount+" / "+game.UnlockedCount);
        for(int i=0;i<8;i++)
        {
            Vector2 p=points[i];Rect r=new Rect(p.x,p.y,168,77);
            Fill(r,game.selectedSlot==i?new Color(.12f,.32f,.37f):new Color(.06f,.13f,.2f));
            Fill(new Rect(r.x,r.y,4,r.height),!game.unlocked[i]?Color.gray:game.intact[i]?cyan:new Color(.7f,.4f,.45f));
            if(GUI.Button(r,GUIContent.none,GUIStyle.none))game.selectedSlot=i;
            Color old=GUI.color;if(!game.SlotAlive(i))GUI.color=new Color(.62f,.64f,.68f);
            Fill(new Rect(r.x+10,r.y+16,30,34),new Color(.15f,.28f,.34f));
            if(!game.unlocked[i])
            {
                Fill(new Rect(r.x+17,r.y+29,16,13),Color.gray);
                DrawLine(new Vector2(r.x+20,r.y+29),new Vector2(r.x+20,r.y+23),Color.gray,2);
                DrawLine(new Vector2(r.x+20,r.y+23),new Vector2(r.x+29,r.y+23),Color.gray,2);
                DrawLine(new Vector2(r.x+29,r.y+23),new Vector2(r.x+29,r.y+29),Color.gray,2);
            }
            else Label(r.x+15,r.y+22,25,25,!game.SlotAlive(i)?"—":game.SlotKey(i)=="被动"?(i+1).ToString():game.SlotKey(i));
            Label(r.x+48,r.y+12,116,27,ArchiveSlotName(i),small);
            Label(r.x+48,r.y+43,116,25,Status(i),small);GUI.color=old;
        }
        int slot=game.selectedSlot;
        bool held=game.SlotAlive(slot);
        Label(862,148,347,44,ArchiveSlotName(slot),title);
        Label(864,199,330,30,"槽位 "+(slot+1)+"  ·  "+(held?game.SlotKey(slot):"—")+"  ·  "+Status(slot));
        Label(864,244,337,91,held?RegrowthGame.Effects[game.AbilityAt(slot)]:game.unlocked[slot]?"该槽位当前没有技能。回血再生时，将从本局尚未持有的词条中重新随机抽取。主动 / 被动由新词条决定。":"解锁此槽位时，从本局尚未持有的词条中随机抽取。主动 / 被动由获得的词条决定。",small);
        Label(864,337,330,25,"断肢后的残留  /  最长 6 秒",small);
        Label(864,370,332,65,held?RegrowthGame.RemnantEffects[game.AbilityAt(slot)]:game.unlocked[slot]?"断肢残留会短暂留在海域中，不计为当前持有技能。再次生长的技能将独立重新抽取。":"能力生成后，在此显示对应的断肢残留效果。",small);
        Label(864,445,332,66,"每20经验解锁一槽，生命与上限+9。\n满级缺肢时仍可积累经验，升级回血。",small);
        Fill(new Rect(862,526,347,116),new Color(.065f,.16f,.21f));
        Label(876,537,320,44,"生长档位  20 / 29 / 38 / 47 / 56\n低血量仍保留 4 条触手，生命归零才失败。",small);
        Label(876,587,320,47,game.LivingCount<8?"回血至 "+(20+(game.LivingCount-3)*9)+" 时，可长出下一条触手。":"8 条触手已齐，满血后不再累计经验。",small);
        Label(44,667,1160,28,"生命 "+game.Health+" / "+game.MaxHealth+"   ·   触手 "+game.LivingCount+" / "+game.UnlockedCount+"   ·   分数 "+game.Score,small);
    }
    void DrawLine(Vector2 a,Vector2 b,Color color,float width)
    {
        Matrix4x4 m=GUI.matrix;float angle=Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg;
        GUI.matrix=m*Matrix4x4.TRS(a,Quaternion.Euler(0,0,angle),Vector3.one);
        Fill(new Rect(0,-width*.5f,(b-a).magnitude,width),color);GUI.matrix=m;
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

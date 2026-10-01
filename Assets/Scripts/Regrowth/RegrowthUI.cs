using UnityEngine;

public class RegrowthUI : MonoBehaviour
{
    public RegrowthGame game;
    GUIStyle text,title,small,button;
    readonly Color cyan=new Color(.36f,.94f,.89f), navy=new Color(.025f,.07f,.12f,.96f);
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
        Label(42,28,760,48,"触手档案  /  REGENERATION",title);
        Label(44,82,790,28,"时间已暂停   ·   点击触手槽查看能力   ·   按键固定，再生时随机获得能力",small);
        if(Button(new Rect(1070,35,165,42),"TAB  返回海洋"))game.ToggleMenu();
        Fill(new Rect(835,125,400,540),new Color(.045f,.10f,.16f));
        // Fixed slot positions keep the four active keys stable throughout growth.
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
            else Label(r.x+15,r.y+22,25,25,RegrowthGame.Keys[i]=="被动"?(i+1).ToString():RegrowthGame.Keys[i]);
            Label(r.x+48,r.y+12,116,27,game.SlotName(i),small);
            Label(r.x+48,r.y+43,116,25,Status(i),small);GUI.color=old;
        }
        int slot=game.selectedSlot;
        Label(862,148,347,44,game.SlotName(slot),title);
        Label(864,199,330,30,"槽位 "+(slot+1)+"  ·  "+RegrowthGame.Keys[slot]+"  ·  "+Status(slot));
        Label(864,252,337,73,RegrowthGame.Effects[game.AbilityAt(slot)]);
        Label(864,337,330,25,"受伤断裂后的残留  /  最长 6 秒",small);
        Label(864,370,332,65,RegrowthGame.RemnantEffects[game.AbilityAt(slot)]);
        Label(864,445,332,66,"每20经验新增一条触手，生命与上限+3。\n回血再生随机能力，固定按键不变。",small);
        Fill(new Rect(862,526,347,116),new Color(.065f,.16f,.21f));
        int breakAt=Mathf.Max(0,(game.LivingCount-1)*3);
        Label(876,537,320,44,"生命降至 "+breakAt+" 时，随机断裂一条触手。",small);
        string regrowth=game.LivingCount<game.UnlockedCount
            ?"回血至"+(game.LivingCount*3+1)+"时重长一条触手。\n随机获得未持有的同类能力。"
            :"每3点生命对应一条触手。\n受伤跨过阈值才会断裂。";
        Label(876,582,320,52,regrowth,small);
        Label(44,667,1160,28,"浅水普通怪不会攻击  ·  触手减少时体型缩小  ·  完整触手少于 4 条立即失败",small);
    }
    void DrawLine(Vector2 a,Vector2 b,Color color,float width)
    {
        Matrix4x4 m=GUI.matrix;float angle=Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg;
        GUI.matrix=m*Matrix4x4.TRS(a,Quaternion.Euler(0,0,angle),Vector3.one);
        Fill(new Rect(0,-width*.5f,(b-a).magnitude,width),color);GUI.matrix=m;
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

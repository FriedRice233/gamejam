using System.Collections.Generic;
using UnityEngine;

public partial class RegrowthUI : MonoBehaviour
{
    public RegrowthGame game;
    GUIStyle text,title,small,button,skillName,skillHeading,cardCaption,cardBadge,cardGlyph,cardCooldown;
    Font pixelSkillHeadingFont;
    bool showCatalog;
    Vector2 catalogScroll;
    readonly Color cyan=new Color(.36f,.94f,.89f), navy=new Color(.025f,.07f,.12f,.96f);
    static string T(string key,params object[] arguments){return RegrowthLocalization.Text(key,arguments);}
    void Styles()
    {
        if(text!=null)return;
        Font font=RegrowthLocalization.Font;
        text=new GUIStyle(GUI.skin.label){font=font,fontSize=18,wordWrap=true};text.normal.textColor=new Color(.85f,.94f,.97f);
        title=new GUIStyle(text){fontSize=32,fontStyle=FontStyle.Bold};
        small=new GUIStyle(text){fontSize=14};small.normal.textColor=new Color(.58f,.72f,.78f);
        pixelSkillHeadingFont=Resources.Load<Font>("RegrowthUIFonts/Silkscreen-Regular");
        if(pixelSkillHeadingFont!=null)
        {
            pixelSkillHeadingFont.RequestCharactersInTexture("ACTIVE SKILLS PASSIVE SKILLS",16,FontStyle.Normal);
            pixelSkillHeadingFont.material.mainTexture.filterMode=FilterMode.Point;
        }
        skillHeading=new GUIStyle(small){font=pixelSkillHeadingFont??font,fontSize=16,wordWrap=false,alignment=TextAnchor.UpperRight,padding=new RectOffset(0,0,0,0)};
        skillName=new GUIStyle(text){fontSize=11,wordWrap=false,alignment=TextAnchor.MiddleCenter,clipping=TextClipping.Clip};
        cardCaption=new GUIStyle(small){fontSize=11,wordWrap=false,alignment=TextAnchor.MiddleCenter};
        cardBadge=new GUIStyle(text){fontSize=12,fontStyle=FontStyle.Bold,wordWrap=false,alignment=TextAnchor.MiddleCenter};
        cardGlyph=new GUIStyle(text){fontSize=20,fontStyle=FontStyle.Bold,wordWrap=false,alignment=TextAnchor.MiddleCenter};
        cardCooldown=new GUIStyle(cardBadge){fontSize=21};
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
        SkillHUD();
        EnemyHealthBars();
    }
    // Limb indices remain unchanged. Cards use independent acquisition-ordered
    // rows, so loss compacts one row without changing skill cooldown ownership.
    public int[] VisibleSkillSlots()
    {
        var slots=new List<int>(8);
        if(game==null)return slots.ToArray();
        slots.AddRange(game.HeldSkillSlots(true));slots.AddRange(game.HeldSkillSlots(false));
        return slots.ToArray();
    }
    public static Rect HUDViewport
    {
        get
        {
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            float width=Screen.width/scale,height=Screen.height/scale;
            return new Rect((1280-width)/2,(720-height)/2,width,height);
        }
    }
    public static Rect SkillCardRect(bool active,int index,Rect viewport)
    {
        float scale=active?1:RegrowthSkillCardArt.PassiveScale;
        float width=RegrowthSkillCardArt.Width*scale,height=RegrowthSkillCardArt.Height*scale;
        // Slot 1 is nearest the right edge; new skills fill towards the left.
        return new Rect(viewport.xMax-24-width-index*(width+RegrowthSkillCardArt.Gap),viewport.y+(active?38:211),width,height);
    }
    public static Rect CooldownMaskRect(Rect card,float remainingFraction)
    {
        return new Rect(card.x,card.y,card.width,card.height*Mathf.Clamp01(remainingFraction));
    }
    void SkillHUD()
    {
        // Preserve Chinese glyph coverage when switching the bilingual HUD.
        skillHeading.font=RegrowthLocalization.IsChinese?RegrowthLocalization.Font:pixelSkillHeadingFont??RegrowthLocalization.Font;
        skillHeading.fontSize=RegrowthLocalization.IsChinese?14:16;
        Rect viewport=HUDViewport;
        for(int row=0;row<2;row++)
        {
            bool active=row==0;int[] slots=game.HeldSkillSlots(active);
            Rect first=SkillCardRect(active,0,viewport),last=SkillCardRect(active,3,viewport);
            Label(last.x,first.y-22,first.xMax-last.x,20,T(active?"hud.active":"hud.passive"),skillHeading);
            for(int index=0;index<4;index++)
            {
                Rect card=SkillCardRect(active,index,viewport);
                int slot=index<slots.Length?slots[index]:-1;
                DrawSkillCard(card,active,index,slot);
            }
        }
    }
    void DrawSkillCard(Rect card,bool active,int index,int slot)
    {
        // All eight layout positions stay reserved; empty positions draw nothing.
        if(slot<0)return;
        Matrix4x4 previous=GUI.matrix;
        float scale=active?1:RegrowthSkillCardArt.PassiveScale;
        GUI.matrix=previous*Matrix4x4.TRS(new Vector3(card.x,card.y,0),Quaternion.identity,Vector3.one*scale);
        Rect face=new Rect(0,0,RegrowthSkillCardArt.Width,RegrowthSkillCardArt.Height);
        float remaining=game.SkillCooldownFraction(slot);
        RegrowthSkillCardArt.Draw(face,game.AbilityAt(slot),remaining);
        if(active)
        {
            Label(face.width-27,face.height-26,21,20,RegrowthGame.KeyNames[index],cardBadge);
        }
        if(active&&remaining>0)
        {
            Label(3,46,face.width-6,30,(game.readyAt[slot]-Time.time).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture),cardCooldown);
        }
        GUI.matrix=previous;
    }
    public string HeldSkillStatus(int slot)
    {
        if(game==null||!game.SlotAlive(slot))return "";
        if(!RegrowthGame.ActiveAbility(game.AbilityAt(slot)))return T("status.passiveHeld");
        return game.SlotKey(slot)+" · "+Status(slot);
    }
    string ArchiveSlotName(int slot)
    {
        return !game.unlocked[slot]?T("status.unlockedName"):game.SlotAlive(slot)?game.SlotName(slot):T("status.regrowing");
    }
    string Status(int slot)
    {
        if(slot<0)return T("status.notHeld");
        if(!game.unlocked[slot])return T("status.locked");
        if(!game.SlotAlive(slot))return T("status.lost");
        if(!RegrowthGame.ActiveAbility(game.AbilityAt(slot)))return T("status.passiveActive");
        float remaining=game.readyAt[slot]-Time.time;
        return remaining>0?T("status.cooldown",remaining):T("status.ready");
    }
    void SkillScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.98f));
        Label(42,28,760,48,T("archive.title"),title);
        Label(44,82,790,28,T("archive.subtitle"),small);
        if(Button(new Rect(1070,35,165,42),T("archive.back")))game.ToggleMenu();
        if(Button(new Rect(861,35,185,42),T("archive.catalog")))showCatalog=true;
        RegrowthLanguageSelector.Draw(new Rect(44,120,234,30),14);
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
        Label(309,481,250,30,T("archive.arms",game.LivingCount,game.UnlockedCount));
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
            else Label(r.x+15,r.y+22,25,25,!game.SlotAlive(i)?"—":!RegrowthGame.ActiveAbility(game.AbilityAt(i))?(i+1).ToString():game.SlotKey(i));
            var armName=new GUIStyle(small){fontSize=13};
            Label(r.x+48,r.y+5,116,40,ArchiveSlotName(i),armName);
            Label(r.x+48,r.y+48,116,24,Status(i),new GUIStyle(small){fontSize=11});GUI.color=old;
        }
        int slot=game.selectedSlot;
        bool held=game.SlotAlive(slot);
        Label(862,148,347,44,ArchiveSlotName(slot),new GUIStyle(title){fontSize=25});
        Label(864,199,330,30,T("archive.slot",slot+1,held?game.SlotKey(slot):"—",Status(slot)),small);
        Label(864,244,337,91,held?RegrowthGame.Effects[game.AbilityAt(slot)]:T(game.unlocked[slot]?"archive.lostEffect":"archive.lockedEffect"),small);
        Label(864,337,330,25,T("archive.remnantTitle"),small);
        Label(864,370,332,65,held?RegrowthGame.RemnantEffects[game.AbilityAt(slot)]:T(game.unlocked[slot]?"archive.lostRemnant":"archive.lockedRemnant"),small);
        Label(864,445,332,66,T("archive.growth"),small);
        Fill(new Rect(862,526,347,116),new Color(.065f,.16f,.21f));
        Label(876,537,320,44,T("archive.tiers"),small);
        Label(876,587,320,47,game.LivingCount<8?T("archive.nextArm",20+(game.LivingCount-3)*9):T("archive.fullArms"),small);
        Label(44,667,1160,28,T("archive.footer",game.Health,game.MaxHealth,game.LivingCount,game.UnlockedCount,game.Score),small);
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
        Label(42,28,780,48,T("catalog.title"),title);
        Label(44,82,1135,42,T("catalog.subtitle"),small);
        if(Button(new Rect(1020,35,215,42),T("catalog.back")))showCatalog=false;
        RegrowthLanguageSelector.Draw(new Rect(770,35,226,42));
        catalogScroll=GUI.BeginScrollView(new Rect(38,137,1204,534),catalogScroll,new Rect(0,0,1178,6*146));
        int active=0,passive=0;
        for(int id=0;id<RegrowthAbilities.Count;id++)
        {
            bool isActive=RegrowthGame.ActiveAbility(id);int row=isActive?active++:passive++;
            float x=isActive?0:596,y=row*146;
            Fill(new Rect(x,y,580,134),new Color(.045f,.10f,.16f));
            Fill(new Rect(x,y,4,134),RegrowthAbilities.ColorFor(id));
            Label(x+18,y+11,548,29,RegrowthGame.Names[id]+"   /   "+T(isActive?"catalog.active":"catalog.passive")+" · "+T(game.Has(id)?"catalog.held":"catalog.unheld"));
            Label(x+18,y+47,548,76,RegrowthGame.Effects[id],small);
        }
        GUI.EndScrollView();
        Label(44,680,1160,28,T("catalog.footer"),small);
    }
    void PauseScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.9f));Fill(new Rect(420,148,440,424),navy);
        Label(475,184,330,58,T("pause.title"),title);
        if(Button(new Rect(475,268,330,58),T("pause.resume")))game.TogglePause();
        if(Button(new Rect(475,349,330,58),T("common.restart")))game.Restart();
        Label(475,437,330,27,T("common.language"),small);
        RegrowthLanguageSelector.Draw(new Rect(475,477,330,46));
    }
    void UpgradeScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.96f));
        Label(205,137,900,50,T("upgrade.title"),title);
        Label(207,203,950,45,T("upgrade.subtitle",game.UnlockedCount));
        for(int i=0;i<3;i++)
        {
            float x=205+i*295;Fill(new Rect(x,283,270,254),new Color(.055f,.14f,.20f));Fill(new Rect(x,283,270,4),cyan);
            Label(x+23,310,230,55,T("upgrade."+i+".name"),new GUIStyle(title){fontSize=24});Label(x+23,376,225,70,T("upgrade."+i+".effect"));
            if(Button(new Rect(x+23,465,224,48),T("upgrade.choose")))game.ChooseUpgrade(i);
        }
    }
    void EndScreen()
    {
        Fill(new Rect(0,0,1280,720),new Color(.01f,.03f,.06f,.94f));bool won=game.Phase==RegrowthPhase.Won;
        Label(385,215,650,60,T(won?"end.won":"end.dead"),title);
        Label(385,298,530,80,T(won?"end.wonDescription":"end.deadDescription"));
        Label(385,396,530,40,T("end.stats",game.UnlockedCount,game.ElitesDefeated,game.EliteTotal));
        if(Button(new Rect(385,472,510,55),T("end.restart")))game.Restart();
        RegrowthLanguageSelector.Draw(new Rect(470,555,340,42));
    }
}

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
    GUIStyle text,title,small,button,skillName,skillHeading,cardCaption,cardBadge,cardGlyph,cardCooldown;
    Font pixelSkillHeadingFont;
    bool showCatalog;
    Vector2 catalogScroll;
    readonly Color cyan=new Color(.36f,.94f,.89f), navy=new Color(.025f,.07f,.12f,.96f);
    // Runtime ability IDs are separate from the numbers printed on the supplied cards.
    static readonly int[] CardNumbers={4,3,1,2,8,6,9,5,7,10};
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
        Label(43,25,780,48,T("archive.title"),title);
        Label(44,82,790,28,T("archive.subtitle"),small);
        if(Button(new Rect(1070,35,165,42),T("archive.back")))game.ToggleMenu();

        // MainBody is transparent; its tentacle tips meet the card edges directly.
        Sprite portrait=mainBody!=null?mainBody:game.bodySprite;
        if(portrait!=null)DrawSprite(new Rect(195,162,500,500),portrait);

        Rect[] cards={
            new Rect(299,115,94,124),new Rect(532,115,94,124),
            new Rect(176,295,94,124),new Rect(633,276,94,124),
            new Rect(207,459,94,124),new Rect(589,483,94,124),
            new Rect(320,550,94,124),new Rect(447,550,94,124)};
        if(game.selectedSlot<0||game.selectedSlot>=8)game.selectedSlot=0;
        for(int i=0;i<8;i++)
        {
            Rect r=cards[i];
            bool held=game.SlotAlive(i);
            if(game.selectedSlot==i&&selectCardFrame!=null)
                DrawSprite(new Rect(r.x-23,r.y-26,140,177),selectCardFrame);
            if(held)
            {
                int ability=game.AbilityAt(i);
                int number=CardNumbers[ability];
                Sprite card=skillCards!=null&&number<=skillCards.Length?skillCards[number-1]:null;
                if(RegrowthSkillCardArt.TextureFor(ability)!=null)RegrowthSkillCardArt.Draw(r,ability);
                else if(card!=null)DrawCardArt(r,card);
                else Label(r.x+20,r.y+36,56,48,number.ToString(),title);
            }
            else
            {
                Fill(r,new Color(.06f,.13f,.2f));
                Label(r.x+5,r.y+42,r.width-10,40,ArchiveSlotName(i),cardCaption);
            }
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
        int slot=game.selectedSlot;
        bool selectedHeld=game.SlotAlive(slot);
        Label(874,147,335,47,ArchiveSlotName(slot),new GUIStyle(title){fontSize=25});
        Label(875,199,335,28,T("archive.slot",slot+1,selectedHeld?game.SlotKey(slot):"—",Status(slot)),small);
        Fill(new Rect(873,239,338,2),cyan);
        Label(875,253,329,140,selectedHeld?RegrowthGame.Effects[game.AbilityAt(slot)]:T(game.unlocked[slot]?"archive.lostEffect":"archive.lockedEffect"),small);
        Fill(new Rect(873,409,338,1),new Color(.24f,.48f,.53f));
        Label(875,423,330,26,T("archive.remnantTitle"),small);
        Label(875,459,329,115,selectedHeld?RegrowthGame.RemnantEffects[game.AbilityAt(slot)]:T(game.unlocked[slot]?"archive.lostRemnant":"archive.lockedRemnant"),small);
        Label(875,586,330,56,T("archive.growth"),small);
        Label(44,667,740,28,T("archive.footer",game.Health,game.MaxHealth,game.LivingCount,game.UnlockedCount,game.Score),small);
        if(Button(new Rect(856,35,190,42),T("archive.catalog")))showCatalog=true;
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
        Label(42,28,780,48,T("catalog.title"),title);
        Label(44,82,1135,42,T("catalog.subtitle"),small);
        if(Button(new Rect(1020,35,215,42),T("catalog.back")))showCatalog=false;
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
        Fill(new Rect(0,0,1280,720),new Color(.015f,.035f,.065f,.9f));Fill(new Rect(420,190,440,335),navy);
        Label(475,226,330,58,T("pause.title"),title);
        if(Button(new Rect(475,320,330,58),T("pause.resume")))game.TogglePause();
        if(Button(new Rect(475,405,330,58),T("common.restart")))game.Restart();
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
    }
}

using UnityEngine;

public partial class RegrowthUI
{
    RegrowthHealthBarSkin healthBars;
    GUIStyle barValue,experienceValue,eliteValue,bossValue,enemyCaption;
    void OnEnable()
    {
        // Rebuild native GUIStyle caches after editor script reloads, including
        // newly added styles that Unity can restore as empty style instances.
        healthBars=null;
        text=title=small=button=skillName=skillHeading=cardCaption=cardBadge=cardGlyph=cardCooldown=null;
        barValue=experienceValue=eliteValue=bossValue=enemyCaption=null;
    }
    public static readonly Rect BossHealthBarRect=new Rect(350,44,420,420f*160/1088);
    public float HealthBarRatio { get { return game==null?0:RegrowthHealthBarSkin.Ratio(game.Health,game.MaxHealth); } }
    public bool GrowthComplete { get { return game!=null&&game.UnlockedCount==8&&game.LivingCount==8; } }
    public float ExperienceBarRatio { get { return game==null?0:GrowthComplete?1:RegrowthHealthBarSkin.Ratio(game.Experience,20); } }
    void HealthBarStyles()
    {
        if(healthBars==null)healthBars=new RegrowthHealthBarSkin();
        if(barValue!=null&&experienceValue!=null)return;
        barValue=new GUIStyle(text){fontSize=14,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false,clipping=TextClipping.Clip};
        barValue.normal.textColor=Color.white;
        experienceValue=new GUIStyle(barValue){padding=new RectOffset(0,0,0,0)};
        eliteValue=new GUIStyle(barValue){fontSize=10,padding=new RectOffset(0,0,0,0)};
        bossValue=new GUIStyle(barValue){fontSize=18};
        enemyCaption=new GUIStyle(barValue){fontSize=13};
    }
    void BarLabel(Rect rect,string value,GUIStyle style)
    {
        Color old=style.normal.textColor;
        style.normal.textColor=new Color(.015f,.03f,.06f,.95f);
        RegrowthPixelText.Label(new Rect(rect.x+1,rect.y+1,rect.width,rect.height),value,style);
        style.normal.textColor=old;
        RegrowthPixelText.Label(rect,value,style);
    }
    static string EnemyDisplayName(RegrowthEnemy enemy) { return RegrowthLocalization.EnemyName(enemy.kind); }
    void PlayerHealthBars()
    {
        HealthBarStyles();
        if(!healthBars.IsComplete)return;
        Rect hp=RegrowthHealthBarSkin.Draw(new Rect(18,8,318.5f,101.5f),healthBars.healthFrame,healthBars.healthFill,healthBars.healthWell,HealthBarRatio);
        Rect xp=RegrowthHealthBarSkin.Draw(new Rect(18,100,318.5f*.75f,100.1f*.75f),healthBars.experienceFrame,healthBars.experienceFill,healthBars.experienceWell,ExperienceBarRatio);
        BarLabel(hp,RegrowthLocalization.Text("hud.health",game.Health,game.MaxHealth),barValue);
        BarLabel(new Rect(xp.x,xp.center.y-12,xp.width,24),GrowthComplete?RegrowthLocalization.Text("hud.xpMax"):RegrowthLocalization.Text("hud.xp",game.Experience),experienceValue);
    }
    public RegrowthEnemy ActiveBoss()
    {
        RegrowthEnemy closest=null;float distance=float.PositiveInfinity;
        if(game==null||game.actor==null)return null;
        foreach(var enemy in game.enemies)
        {
            if(enemy==null||enemy.game!=game||enemy.kind!=6||!enemy.CombatHealthBarVisible)continue;
            float current=(enemy.transform.position-game.actor.position).sqrMagnitude;
            if(current<distance){closest=enemy;distance=current;}
        }
        return closest;
    }
    public bool TryGetEliteHealthBarRect(RegrowthEnemy enemy,out Rect rect)
    {
        rect=default(Rect);
        if(game==null||game.gameCamera==null||enemy==null||enemy.game!=game||enemy.kind<4||enemy.kind==6||!enemy.CombatHealthBarVisible)return false;
        Vector3 center=game.gameCamera.WorldToViewportPoint(enemy.transform.position);
        if(center.z<=0||center.x<0||center.x>1||center.y<0||center.y>1)return false;
        Vector3 pixel=game.gameCamera.WorldToScreenPoint(enemy.HealthBarWorldAnchor);
        float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        if(scale<=0)return false;
        float x=(pixel.x-(Screen.width-1280*scale)/2)/scale;
        float y=(Screen.height-pixel.y-(Screen.height-720*scale)/2)/scale;
        const float width=208;
        float height=width*160/1088;
        rect=new Rect(Mathf.Round(Mathf.Clamp(x-width/2,12,1280-width-12)),Mathf.Round(Mathf.Clamp(y-height,29,720-height-12)),width,height);
        return true;
    }
    void EnemyHealthBars()
    {
        HealthBarStyles();
        if(!healthBars.IsComplete)return;
        foreach(var enemy in game.enemies)
        {
            Rect rect;
            if(!TryGetEliteHealthBarRect(enemy,out rect))continue;
            Rect value=RegrowthHealthBarSkin.Draw(rect,healthBars.enemyFrame,healthBars.enemyFill,healthBars.enemyWell,
                RegrowthHealthBarSkin.Ratio(enemy.health,enemy.maxHealth),true);
            BarLabel(new Rect(value.x,value.center.y-10,value.width,20),Mathf.Max(0,enemy.health)+" / "+enemy.maxHealth,eliteValue);
            BarLabel(new Rect(rect.x-45,rect.y-23,rect.width+90,22),EnemyDisplayName(enemy)+" · "+RegrowthLocalization.EnemyState(enemy.state),enemyCaption);
        }
        var boss=ActiveBoss();
        if(boss==null)return;
        Rect bossValueRect=RegrowthHealthBarSkin.Draw(BossHealthBarRect,healthBars.enemyFrame,healthBars.enemyFill,healthBars.enemyWell,
            RegrowthHealthBarSkin.Ratio(boss.health,boss.maxHealth),true);
        BarLabel(new Rect(BossHealthBarRect.x,16,BossHealthBarRect.width,27),RegrowthLocalization.Text("hud.boss",EnemyDisplayName(boss),RegrowthLocalization.EnemyState(boss.state)),bossValue);
        BarLabel(bossValueRect,Mathf.Max(0,boss.health)+" / "+boss.maxHealth,bossValue);
    }
}

#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class RegrowthValidation
{
    static RegrowthValidation(){EditorApplication.update+=Tick;}
    public static void Run()
    {RunCurrent();}
    public static void RunLevel()
    {RunCurrent();}
    public static void RunIntegrated()
    {RunCurrent();}
    static void RunCurrent()
    {
        if(EditorApplication.isPlaying){RegrowthRulesValidation.RunLive();return;}
        if(SceneManager.GetActiveScene().name!="Level")throw new InvalidOperationException("Open the Level scene before checking current gameplay rules.");
        SessionState.SetBool("RegrowthProbe",true);EditorApplication.isPlaying=true;
    }
    static void RunScene(string sceneName,bool originalArt=true)
    {
        if(originalArt){RegrowthLevelBuilder.ValidateFishVisibility();RegrowthLevelBuilder.CaptureFishPreview();}
        EditorSceneManager.OpenScene("Assets/Scenes/"+sceneName+".unity");
        SessionState.SetBool("RegrowthProbe",true);EditorApplication.isPlaying=true;
    }
    static void Tick()
    {
        if(!SessionState.GetBool("RegrowthProbe",false)||!EditorApplication.isPlaying||EditorApplication.isCompiling)return;
        if(UnityEngine.Object.FindObjectOfType<RegrowthGame>()==null)return;
        SessionState.SetBool("RegrowthProbe",false);
        RegrowthRulesValidation.RunLive();
    }
}
public class RegrowthValidationRunner:MonoBehaviour
{
    int checks,errors;RegrowthGame g;string report="";string initialScene;
    // Keep the old probe scenarios below as migration reference. Its component
    // entry point also uses the current, isolated rules and never edits a run.
    void Awake(){try{RegrowthRulesValidation.RunLive();}finally{Destroy(gameObject);}}
    void OnDestroy(){Application.logMessageReceived-=Log;}
    void Log(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception){errors++;report+="ERROR "+message+"\n"+stack+"\n";}}
    IEnumerator Guard(IEnumerator tests)
    {
        while(true){object current;try{if(!tests.MoveNext())break;current=tests.Current;}catch(Exception e){report+="FAIL "+e+"\n";errors++;break;}yield return current;}
        File.WriteAllText("regrowth-validation.txt",report+"\nChecks: "+checks+"; Errors: "+errors);
    }
    void Check(bool condition,string name){if(!condition)throw new Exception(name);checks++;report+="PASS "+name+"\n";}
    void Setup(){g=FindObjectOfType<RegrowthGame>();foreach(var e in g.enemies)e.enabled=false;}
    void Grow(){g.Nutrition(0,20);while(g.PendingUpgrades>0)g.ChooseUpgrade(0);}
    IEnumerator Tests()
    {
        yield return null;Setup();initialScene=g.gameObject.scene.name;
        Check(g.Health==12&&g.LivingCount==4&&g.UnlockedCount==4,"Start 12 HP / four intact tentacles");
        Check(g.enemies.Count==g.tuning.shallowPopulation+g.tuning.deepPopulation+3&&g.enemies.Count(e=>e.kind==6)==1&&g.enemies.Count(e=>e.kind==4||e.kind==5)==2,"Configured ordinary population / two elites / one boss");
        var prey=g.enemies.First(e=>e.kind<4);prey.transform.position=g.actor.position+Vector3.right;g.facing=Vector2.right;g.Bite();
        Check(prey.health==g.tuning.normalHealth-g.tuning.biteDamage&&g.Experience==0,"Equal-size ordinary fish take bite damage instead of instant eating");
        Check(!g.Detach(0),"Manual detach blocked at four");
        g.Damage(2,true);Check(g.Health==10&&g.LivingCount==4,"12 to 10 retains four");
        g.Damage(1,true);Check(g.Health==9&&g.LivingCount==3&&g.Phase==RegrowthPhase.Dead,"10 to 9 immediately defeats");
        g.Nutrition(3,20);Check(g.Health==9&&g.UnlockedCount==4,"Nutrition cannot revive a defeated player");
        g.Restart();yield return null;Setup();
        g.Damage(1,true);g.Nutrition(1,20);Check(g.Health==15&&g.MaxHealth==15&&g.Has(4),"Nutrition heals before upgrade and unlocks K");
        Check(Time.timeScale==0&&g.PendingUpgrades==1,"Upgrade pauses gameplay");g.ChooseUpgrade(0);
        Check(g.Detach(0)&&g.Health==12&&g.LivingCount==4,"Manual detach costs exactly three and removes chosen slot");
        Check(!g.UseSkill(0),"Broken active cannot cast");
        Check(!g.Detach(1),"Detach protected by count and shared cooldown");
        Check(g.remnants.Any(r=>r.slot==0),"Detached slot creates remnant");
        g.Nutrition(0,20);Check(!g.intact[0]&&g.LivingCount==5&&g.Health==15,"Upgrade preserves existing broken slot");g.ChooseUpgrade(1);
        g.Heal(1);Check(g.Has(0)&&g.LivingCount==6&&g.remnants.All(r=>r.slot!=0),"Healing regrows slot and removes same-slot remnant");
        Grow();Grow();Check(g.UnlockedCount==8&&g.MaxHealth==24&&g.Has(6)&&g.Has(7),"All eight slots unlocked with fixed L and digestion");
        foreach(var contactEnemy in g.enemies.Where(e=>e.kind>=0).GroupBy(e=>e.kind).Select(group=>group.First()).ToArray())
        {
            Vector3 original=contactEnemy.transform.position;
            contactEnemy.state="游弋";
            typeof(RegrowthEnemy).GetField("nextAttack",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(contactEnemy,Time.time+100);
            g.Heal(24);Physics2D.SyncTransforms();
            float separation=g.BodyCollider.bounds.extents.y+contactEnemy.BodyCollider.bounds.extents.y+.15f+3*Time.deltaTime;
            contactEnemy.transform.position=g.actor.position+Vector3.up*separation;
            typeof(RegrowthGame).GetField("nextHit",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(g,0f);
            int before=g.Health;contactEnemy.SendMessage("Update");
            Check(g.Health==before,"Enemy kind "+contactEnemy.kind+" cannot damage across a body gap");
            contactEnemy.transform.position=g.actor.position;contactEnemy.SendMessage("Update");
            Check(g.Health<before,"Enemy kind "+contactEnemy.kind+" damages on actual body overlap");
            if(contactEnemy.kind==4||contactEnemy.kind==6)
            {
                g.Heal(24);before=g.Health;
                typeof(RegrowthGame).GetField("nextHit",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(g,0f);
                typeof(RegrowthEnemy).GetField("committedDirection",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(contactEnemy,Vector2.zero);
                typeof(RegrowthEnemy).GetField("stateUntil",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(contactEnemy,Time.time+10);
                contactEnemy.state="冲锋";contactEnemy.transform.position=g.actor.position+Vector3.up*separation;contactEnemy.SendMessage("Update");
                Check(g.Health==before,"Charging kind "+contactEnemy.kind+" cannot damage across a body gap");
                contactEnemy.transform.position=g.actor.position;contactEnemy.SendMessage("Update");
                Check(g.Health<before,"Charging kind "+contactEnemy.kind+" damages on body overlap");contactEnemy.state="游弋";
            }
            contactEnemy.transform.position=original;g.Heal(24);
        }
        var bubbleObject=new GameObject("Contact probe bubble");var contactBubble=bubbleObject.AddComponent<RegrowthBubble>();contactBubble.Initialize(g,Vector2.zero);
        Physics2D.SyncTransforms();bubbleObject.transform.position=g.actor.position+Vector3.right*(g.BodyCollider.bounds.extents.x+.38f+.05f);
        typeof(RegrowthGame).GetField("nextHit",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(g,0f);
        int beforeBubble=g.Health;contactBubble.SendMessage("Update");Check(g.Health==beforeBubble,"Bubble does not damage across a body gap");
        bubbleObject.transform.position=g.actor.position;contactBubble.SendMessage("Update");Check(g.Health==beforeBubble-g.tuning.bossDamage,"Bubble damages on body overlap");g.Heal(24);
        g.Nutrition(1,100);Check(g.Experience==0&&g.UnlockedCount==8,"Maximum growth stops XP");
        g.Damage(2,true);int hp=g.Health;g.Nutrition(1,0);Check(g.Health==hp+2,"Intact digestion grants one additional healing");
        g.Heal(24);g.cutReadyAt=0;g.Detach(0);g.cutReadyAt=0;g.Detach(1);g.cutReadyAt=0;g.Detach(2);
        Check(g.remnants.Count==2&&g.remnants.All(r=>r.slot!=0),"Third remnant evicts oldest");
        g.Heal(24);g.cutReadyAt=0;g.Detach(7);hp=g.Health;
        yield return new WaitForSeconds(.5f);
        Check(g.Health==hp+1,"Digestion remnant heals exactly one without bonus");
        g.Heal(24);g.readyAt[6]=0;g.UseSkill(6);Check(g.CamoUntil>Time.time,"Camouflage activates");g.Bite();Check(g.CamoUntil==0,"Biting cancels camouflage");
        g.readyAt[6]=0;g.UseSkill(6);g.Damage(1,true);Check(g.CamoUntil==0,"Taking damage cancels camouflage");
        g.Heal(24);g.readyAt[1]=0;g.UseSkill(1);hp=g.Health;g.Damage(1,true);Check(g.Health==hp-1,"Jet dash does not grant invulnerability");
        yield return new WaitForSeconds(.3f);g.Heal(24);
        prey=g.enemies.First(e=>e.kind<4);prey.transform.position=g.actor.position+Vector3.right*3.5f;prey.health=100;g.facing=Vector2.right;g.readyAt[0]=0;g.UseSkill(0);
        Check(prey.health<100&&prey.slowedUntil>Time.time,"Long and sticky passives enhance sweep");
        g.cutReadyAt=0;g.Detach(2);prey.transform.position=g.actor.position+Vector3.right*3.5f;int enemyHp=prey.health;g.readyAt[0]=0;g.UseSkill(0);
        Check(prey.health==enemyHp,"Broken long tentacle reduces sweep range");g.Heal(24);
        g.readyAt[4]=0;g.UseSkill(4);Check(g.HiddenFrom(g.actor.position+Vector3.right*5),"Ink hides the player from tracking");
        g.actor.position=new Vector3(0,-20,0);g.gameCamera.transform.position=new Vector3(0,-20,-10);
        var elite=g.enemies.First(e=>e.kind==4);elite.transform.position=g.actor.position+Vector3.right*4;elite.enabled=true;
        typeof(RegrowthEnemy).GetField("nextAttack",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(elite,Time.time);
        yield return null;yield return null;Check(elite.state=="蓄力","Charge elite gives a telegraph before rushing");
        g.GrantCamo(5);var wall=new GameObject("Probe wall");wall.layer=8;wall.transform.position=g.actor.position+Vector3.right*2;wall.AddComponent<BoxCollider2D>().size=new Vector2(.3f,5);Physics2D.SyncTransforms();
        yield return new WaitForSeconds(1.2f);Check(elite.state=="撞墙眩晕","Committed charge survives camouflage and wall impact stuns");elite.enabled=false;Destroy(wall);
        g.Damage(1,true);g.Heal(24);
        // Use the scene's clear boss arena: a fixed legacy coordinate may now be inside terrain.
        var bossAI=g.enemies.First(e=>e.kind==6);bossAI.transform.position=g.bossPosition;g.actor.position=(Vector3)g.bossPosition+Vector3.left*6;bossAI.enabled=true;
        typeof(RegrowthEnemy).GetField("nextAttack",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(bossAI,Time.time);
        typeof(RegrowthEnemy).GetField("alternate",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(bossAI,true);
        yield return null;yield return null;Check(FindObjectsOfType<RegrowthBubble>().Length==5,"Boss fires five directional bubbles");bossAI.enabled=false;
        foreach(var bubble in FindObjectsOfType<RegrowthBubble>())Destroy(bubble.gameObject);
        g.actor.position=Vector3.zero;g.gameCamera.transform.position=new Vector3(0,0,-10);
        g.Heal(24);g.ToggleMenu();Check(g.MenuOpen&&Time.timeScale==0,"TAB screen pauses");
        CaptureWorld("regrowth-world.png");
        ScreenCapture.CaptureScreenshot("regrowth-tab.png");yield return new WaitForSecondsRealtime(.5f);
        g.ToggleMenu();Check(!g.MenuOpen&&Time.timeScale==1,"Closing TAB resumes");
        var boss=g.enemies.First(e=>e.kind==6);boss.Defeat(false);Check(g.Phase==RegrowthPhase.Won&&Time.timeScale==0,"Boss defeat wins and pauses");
        g.Restart();yield return null;Setup();Check(g.Phase==RegrowthPhase.Playing&&g.Health==12&&Time.timeScale==1&&g.gameObject.scene.name==initialScene,"Restart resets the entire run in the same scene");
        foreach(var e in g.enemies)e.enabled=true;
        var animated=g.enemies.GroupBy(e=>e.kind).Select(group=>group.First()).ToArray();
        yield return new WaitForSecondsRealtime(.21f);
        if(g.swimFrames!=null&&g.swimFrames.Length==7)
        {
            foreach(var e in animated)
            {
                var renderer=e.GetComponent<SpriteRenderer>();
                Check(g.swimFrames[e.kind].right.Length>1&&renderer.sprite!=g.fishSprites[e.kind],"Animated visible sprite frames for enemy kind "+e.kind);
            }
        }
        yield return new WaitForSecondsRealtime(2);
        foreach(var crab in g.enemies.Where(e=>e.kind==1))
        {
            Physics2D.SyncTransforms();
            var floor=Physics2D.Raycast(crab.transform.position,Vector2.down,1.5f,g.terrainLayers);
            Check(floor.collider!=null&&floor.normal.y>=.65f,"Crab remains above supporting terrain");
        }
        Check(errors==0,"Live AI simulation has no logged runtime errors");
        Check(Application.CanStreamedLevelBeLoaded(initialScene),"Current gameplay scene available in build settings");
    }
    void CaptureWorld(string path)
    {
        var camera=g.gameCamera;var target=new RenderTexture(1280,720,24);camera.targetTexture=target;camera.Render();RenderTexture.active=target;
        var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1280,720),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=null;Destroy(texture);Destroy(target);
    }
}
#endif

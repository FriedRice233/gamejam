#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
[InitializeOnLoad]
public static class RegrowthV06Validation
{
    static RegrowthV06Validation(){EditorApplication.update+=Tick;}
    public static void Run(){EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");SessionState.SetBool("v06",true);EditorApplication.isPlaying=true;}
    static void Tick(){if(SessionState.GetBool("v06",false)&&EditorApplication.isPlaying&&!EditorApplication.isCompiling&&UnityEngine.Object.FindObjectOfType<RegrowthGame>()!=null){SessionState.SetBool("v06",false);new GameObject("v06 checks").AddComponent<V06Runner>();}}
}
public class V06Runner:MonoBehaviour
{
    RegrowthGame g;int checks,errors;string report="";
    void Awake(){DontDestroyOnLoad(gameObject);Application.logMessageReceived+=Log;StartCoroutine(Guard());}
    void OnDestroy(){Application.logMessageReceived-=Log;}
    void Log(string m,string stack,LogType t){if(t==LogType.Error||t==LogType.Exception){errors++;report+=m+"\n"+stack+"\n";}}
    void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;report+="PASS "+message+"\n";}
    void Field(object target,string name,object value){target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);}
    void Setup(){g=FindObjectOfType<RegrowthGame>();foreach(var e in g.enemies)e.enabled=false;}
    IEnumerator Guard(){var test=Tests();while(true){object current;try{if(!test.MoveNext())break;current=test.Current;}catch(Exception e){errors++;report+="FAIL "+e+"\n";break;}yield return current;}File.WriteAllText("v06-validation.txt",report+"Checks: "+checks+" Errors: "+errors);EditorApplication.Exit(errors==0?0:1);}
    IEnumerator Tests()
    {
        yield return null;Setup();
        Check(g.Health==12&&g.LivingCount==4&&Enumerable.Range(0,4).All(i=>g.abilities[i]==i),"Fixed initial four abilities and 12 HP");
        Check(g.enemies.Count(e=>e.kind<4)==g.tuning.shallowPopulation&&g.enemies.Where(e=>e.kind<4).All(e=>e.transform.position.y>=g.deepBoundaryY),"Ordinary population only in shallow water");
        var horses=g.enemies.Where(e=>e.kind==3).ToArray();
        Check(horses.Length>=3&&horses.Count(e=>e.schoolLeader!=null)*3==horses.Length*2,"Seahorses spawn in groups of three");
        Check(!g.Detach(0),"Cannot detach at four");g.Damage(3,true);Check(g.Phase==RegrowthPhase.Dead,"Below four limbs immediately defeats");g.Nutrition(3,100);Check(g.Health==9,"Nutrition cannot revive");
        g.Restart();yield return null;Setup();g.Nutrition(0,20);
        Check(g.Health==15&&g.UnlockedCount==5&&g.abilities[4]==4&&g.PendingUpgrades==0&&Time.timeScale==1,"First upgrade auto unlocks K without choice screen");
        Check(g.Detach(0)&&!g.UseSkill(0),"Broken H cannot cast");var oldest=g.remnants.First();
        g.Heal(1);Check(g.LivingCount==5&&!g.remnants.Contains(oldest),"Regrowth consumes oldest remnant");
        Check(RegrowthGame.ActiveAbility(g.abilities[0]),"Regrown H remains active type");
        bool changed=g.abilities[0]!=0;
        for(int n=0;n<25;n++){g.Heal(24);g.cutReadyAt=0;g.Detach(0);g.Heal(1);changed|=g.abilities[0]!=0;Check(Enumerable.Range(0,8).Where(g.SlotAlive).Select(i=>g.abilities[i]).Distinct().Count()==g.LivingCount,"No duplicate living ability");}
        Check(changed,"Regrown active can receive a different unused ability");
        g.Heal(24);g.cutReadyAt=0;g.Detach(0);g.Nutrition(0,20);Check(!g.intact[0],"Upgrade preserves a broken old slot");g.Heal(24);
        while(g.UnlockedCount<8)g.Nutrition(0,20);g.Heal(24);
        Check(g.MaxHealth==24&&g.LivingCount==8&&g.abilities.Distinct().Count()==8,"Eight limbs have all unique abilities");
        g.cutReadyAt=0;g.Detach(0);g.cutReadyAt=0;g.Detach(1);var second=g.remnants.Last();g.Heal(1);Check(g.remnants.Count==1&&g.remnants[0]==second,"Residual cleanup is FIFO independent of regrown slot");g.Heal(24);
        foreach(var enemy in g.enemies.GroupBy(e=>e.kind).Select(x=>x.First()))
        {
            var original=enemy.transform.position;enemy.state="游弋";Field(enemy,"nextAttack",Time.time+100);Field(g,"nextHit",0f);enemy.transform.position=g.actor.position;int hp=g.Health;enemy.SendMessage("Update");
            Check(enemy.kind==0||enemy.kind==2||enemy.kind==3||enemy.kind==5?g.Health==hp:g.Health<hp,"Contact damage rules kind "+enemy.kind);
            enemy.transform.position=original;g.Heal(24);
        }
        var crab=g.enemies.First(e=>e.kind==5);g.actor.position=crab.transform.position+Vector3.right*2;crab.state="游弋";Field(crab,"nextAttack",0f);crab.SendMessage("Update");Check(crab.state=="巨蟹预警","Deep crab telegraphs AOE");Field(crab,"stateUntil",0f);Field(g,"nextHit",0f);int before=g.Health;crab.SendMessage("Update");Check(g.Health<before,"Crab AOE damages within telegraphed region");g.Heal(24);
        var boss=g.enemies.First(e=>e.kind==6);g.actor.position=boss.transform.position+Vector3.left*6;boss.state="游弋";Field(boss,"nextAttack",0f);boss.SendMessage("Update");Check(boss.state=="巨浪预警","Whale ring telegraph");Field(boss,"stateUntil",0f);boss.SendMessage("Update");Check(FindObjectsOfType<RegrowthBubble>().Length==18,"Ring emits 18 segments with three fixed gaps");foreach(var b in FindObjectsOfType<RegrowthBubble>())Destroy(b.gameObject);
        boss.state="游弋";Field(boss,"nextAttack",0f);boss.SendMessage("Update");Check(boss.state=="巨口预警","Whale suction telegraph");Field(boss,"stateUntil",0f);boss.SendMessage("Update");Check(boss.state=="深渊巨口","Whale enters sustained suction");
        g.actor.position=boss.transform.position+Vector3.right*2.3f;float distance=Vector2.Distance(g.actor.position,boss.transform.position);boss.SendMessage("Update");Check(Vector2.Distance(g.actor.position,boss.transform.position)<distance,"Suction pulls the player toward the mouth");
        int dash=Enumerable.Range(0,8).First(i=>g.abilities[i]==1);g.facing=Vector2.right;g.readyAt[dash]=0;g.UseSkill(dash);distance=Vector2.Distance(g.actor.position,boss.transform.position);g.SendMessage("Update");boss.SendMessage("Update");Check(Vector2.Distance(g.actor.position,boss.transform.position)>distance,"Jet dash overcomes suction");
        boss.state="游弋";Field(boss,"nextAttack",0f);boss.SendMessage("Update");Check(boss.state=="蓄力","Whale third move is telegraphed charge");
        g.ToggleMenu();Check(g.MenuOpen&&Time.timeScale==0,"TAB pauses");g.ToggleMenu();boss.Defeat(false);Check(g.Phase==RegrowthPhase.Won,"Whale defeat wins");g.Restart();yield return null;Setup();foreach(var e in g.enemies)e.enabled=true;yield return new WaitForSeconds(3);
        Check(errors==0,"Live v0.6 simulation without errors");
    }
}
#endif

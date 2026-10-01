#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

public static class RegrowthSkillCardValidation
{
    const string Output="ArtDirection/skill-cards-v08/";
    static CaptureSession capture;
    [MenuItem("Tools/Codex/Skill Cards/Import Supplied Artwork")]
    public static void InstallArtwork()
    {
        foreach(string name in RegrowthSkillCardArt.CardNames)
        {
            string path="Assets/Resources/RegrowthSkillCards/"+name+".png";
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Default;importer.alphaSource=TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency=true;importer.filterMode=FilterMode.Point;importer.wrapMode=TextureWrapMode.Clamp;
            importer.mipmapEnabled=false;importer.npotScale=TextureImporterNPOTScale.None;importer.maxTextureSize=128;
            importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
        }
        AssetDatabase.SaveAssets();Debug.Log("Imported ten original skill-card images with point filtering and transparency.");
    }
    [MenuItem("Tools/Codex/Skill Cards/Verify Layout and Acquisition Order")]
    public static void Verify()
    {
        var live=Object.FindObjectOfType<RegrowthGame>();
        if(!EditorApplication.isPlaying||live==null)throw new InvalidOperationException("Requires Play Mode.");
        var random=Random.state;float scale=Time.timeScale;
        int checks=0,failures=0;
        var report=new StringBuilder("Top-right skill cards / "+DateTime.UtcNow.ToString("o")+"\n");
        Action<bool,string> check=(valid,label)=>{checks++;if(!valid)failures++;report.AppendLine((valid?"PASS ":"FAIL ")+label);};
        try
        {
            string[] expectedCardNames={"SWEEP","PROPEL","LONGARM","SPEED","INKMIST","SUCTION","CAMO","ABSORB","VENOM","SHIELD"};
            for(int id=0;id<RegrowthAbilities.Count;id++)
            {
                Texture2D texture=RegrowthSkillCardArt.TextureFor(id);
                check(RegrowthSkillCardArt.CardNames[id]==expectedCardNames[id]&&texture!=null&&texture.name==expectedCardNames[id],"Supplied art maps by its English label: "+expectedCardNames[id]+" -> "+RegrowthAbilities.Names[id]);
                var importer=texture==null?null:AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) as TextureImporter;
                check(texture!=null&&texture.width==128&&texture.height==128&&importer!=null&&importer.filterMode==FilterMode.Point&&
                    importer.alphaIsTransparency&&!importer.mipmapEnabled&&importer.textureCompression==TextureImporterCompression.Uncompressed,
                    "Original resolution, transparency and pixel filtering: "+expectedCardNames[id]);
            }
            check(Mathf.Approximately(RegrowthSkillCardArt.Width/RegrowthSkillCardArt.Height,61f/82),"Draw bounds preserve the original cropped artwork aspect ratio");
            foreach(var size in new[]{new Vector2(1280,720),new Vector2(1920,1080),new Vector2(2560,1080),new Vector2(1024,768)})
            {
                float s=Mathf.Min(size.x/1280,size.y/720),w=size.x/s,h=size.y/s;
                Rect viewport=new Rect((1280-w)/2,(720-h)/2,w,h);
                for(int index=0;index<4;index++)
                {
                    Rect active=RegrowthUI.SkillCardRect(true,index,viewport),passive=RegrowthUI.SkillCardRect(false,index,viewport);
                    check(Mathf.Approximately(passive.width/active.width,.75f)&&Mathf.Approximately(passive.height/active.height,.75f)&&
                        passive.y>active.yMax&&viewport.Contains(active.min)&&viewport.Contains(passive.max),
                        "Passive cards uniformly scale width and height to 75 percent and fit viewport "+size+" / slot "+(index+1));
                    if(index>0)check(Mathf.Approximately(RegrowthUI.SkillCardRect(true,index-1,viewport).x-active.xMax,RegrowthSkillCardArt.Gap)&&
                        Mathf.Approximately(RegrowthUI.SkillCardRect(false,index-1,viewport).x-passive.xMax,RegrowthSkillCardArt.Gap),
                        "Increasing slot numbers move right-to-left with a visible gap / "+size+" / "+index);
                }
                check(Mathf.Approximately(viewport.xMax-RegrowthUI.SkillCardRect(true,0,viewport).xMax,24)&&
                    Mathf.Approximately(RegrowthUI.SkillCardRect(true,0,viewport).xMax,RegrowthUI.SkillCardRect(false,0,viewport).xMax)&&
                    Mathf.Approximately(RegrowthUI.SkillCardRect(true,0,viewport).y-viewport.y,38),"HUD stays anchored to actual top-right / "+size);
            }
            check(!RegrowthUI.BossHealthBarRect.Overlaps(RegrowthUI.SkillCardRect(true,3,new Rect(0,0,1280,720))),"Boss health frame does not overlap the leftmost skill card");
            foreach(float fraction in new[]{0f,.25f,.5f,1f,2f,-1f})
            {
                Rect card=new Rect(20,40,112,104),mask=RegrowthUI.CooldownMaskRect(card,fraction);
                check(mask.x==card.x&&mask.y==card.y&&mask.width==card.width&&Mathf.Approximately(mask.height,104*Mathf.Clamp01(fraction)),"Cooldown mask clips vertically from the card top / "+fraction);
            }
            for(int seed=0;seed<12;seed++)
            {
                Random.InitState(41920+seed);
                using(var f=new RegrowthSkillAcquisitionValidation.Fixture(live,80+seed))
                {
                    var g=f.game;
                    check(g.HeldSkillSlots(true).Length==2&&g.HeldSkillSlots(false).Length==2&&Ordered(g),"Opening fills active/passive columns 1 and 2 / seed "+seed);
                    f.GrowAll();
                    check(g.HeldSkillSlots(true).Length==4&&g.HeldSkillSlots(false).Length==4&&Ordered(g),"Growth fills each row in acquisition order / seed "+seed);
                    for(int cycle=0;cycle<4;cycle++)
                    {
                        bool active=cycle%2==0;int index=cycle<2?0:1;
                        int[] before=g.HeldSkillSlots(active),other=g.HeldSkillSlots(!active);
                        int lost=before[index],oldId=g.AbilityAt(lost);
                        int latest=Enumerable.Range(0,8).Max(g.SkillAcquisitionOrder);
                        // Exercise actual casts, reduced cooldowns and actual random damage.
                        g.cooldownBonus=.25f;
                        foreach(int slot in g.HeldSkillSlots(true)){g.readyAt[slot]=0;check(g.UseSkill(slot)&&Mathf.Approximately(g.SkillCooldownFraction(slot),1),"Real cast starts a full cooldown / "+seed+":"+cycle+":"+slot);}
                        var ends=(float[])g.readyAt.Clone();var durations=(float[])g.cooldownDuration.Clone();
                        Lose(f,active,index);
                        int[] expected=before.Where(slot=>slot!=lost).ToArray();
                        check(g.HeldSkillSlots(active).SequenceEqual(expected)&&g.HeldSkillSlots(!active).SequenceEqual(other)&&Ordered(g)&&!g.Has(oldId),
                            "Actual damage moves later cards towards the right, preserving survivor order / "+seed+":"+cycle);
                        check(expected.Concat(other).All(slot=>g.readyAt[slot]==ends[slot]&&g.cooldownDuration[slot]==durations[slot]),
                            "Moving cards preserves every surviving skill cooldown / "+seed+":"+cycle);
                        if(active)check(g.abilityKeys[oldId]==-1&&g.SlotForKey(3)==-1&&Enumerable.Range(0,3).All(key=>g.SlotForKey(key)==expected[key]),
                            "Active key prompts compact to H/J/K and L becomes empty / "+seed+":"+cycle);
                        f.Heal(1);
                        check(g.HeldSkillSlots(active).SequenceEqual(expected.Concat(new[]{lost}))&&g.SkillAcquisitionOrder(lost)>latest&&g.readyAt[lost]==0&&g.SkillCooldownFraction(lost)==0&&Ordered(g),
                            "Regrowth appends the new skill in column 4, ready to use / "+seed+":"+cycle);
                        check(f.ui.VisibleSkillSlots().SequenceEqual(g.HeldSkillSlots(true).Concat(g.HeldSkillSlots(false))),"HUD renders the same ordered active/passive slot lists / "+seed+":"+cycle);
                    }
                    int probe=g.HeldSkillSlots(true)[0];
                    g.readyAt[probe]=Time.time+g.cooldownDuration[probe]*.5f;
                    check(Mathf.Approximately(g.SkillCooldownFraction(probe),.5f),"Reduced cooldown duration produces an exact half-height mask / "+seed);
                    float paused=g.SkillCooldownFraction(probe);g.ToggleMenu();
                    check(Time.timeScale==0&&g.SkillCooldownFraction(probe)==paused,"Pause freezes cooldown mask with gameplay / "+seed);g.ToggleMenu();
                    g.readyAt[probe]=Time.time-1;
                    check(g.SkillCooldownFraction(probe)==0&&g.HeldSkillSlots(false).All(slot=>g.SkillCooldownFraction(slot)==0),"Ready and passive cards have no cooldown mask / "+seed);
                }
            }
        }
        catch(Exception error){failures++;report.AppendLine("FAIL "+error);}
        finally
        {
            Random.state=random;Time.timeScale=scale;
            report.AppendLine(checks+" checks; "+failures+" failures");Directory.CreateDirectory(Output);File.WriteAllText(Output+"validation.txt",report.ToString());
        }
        if(failures>0)throw new InvalidOperationException("Skill-card validation failed; see "+Output+"validation.txt");
        Debug.Log("Skill-card validation: "+checks+" checks passed.");
    }
    static bool Ordered(RegrowthGame g)
    {
        foreach(bool active in new[]{true,false})
        {
            int[] slots=g.HeldSkillSlots(active);
            if(slots.Length>4)return false;
            for(int i=0;i<slots.Length;i++)
                if((i>0&&g.SkillAcquisitionOrder(slots[i])<=g.SkillAcquisitionOrder(slots[i-1]))||(active&&g.SlotForKey(i)!=slots[i]))return false;
        }
        return true;
    }
    static void Lose(RegrowthSkillAcquisitionValidation.Fixture f,bool active,int index)
    {
        // Shield break VFX can consume randomness before limb selection. Clear
        // the fixture's protection while preserving the cast's cooldown.
        typeof(RegrowthGame).GetMethod("ClearShield",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(f.game,new object[]{false});
        int target=f.game.HeldSkillSlots(active)[index];
        int[] held=Enumerable.Range(0,8).Where(f.game.SlotAlive).ToArray();
        for(int seed=0;seed<2048;seed++)
        {
            Random.InitState(771200+seed);
            if(held[Random.Range(0,held.Length)]!=target)continue;
            Random.InitState(771200+seed);f.Damage(1);
            if(f.game.SlotAlive(target))throw new InvalidOperationException("Damage did not lose the requested tentacle.");
            return;
        }
        throw new InvalidOperationException("No matching random loss seed.");
    }
    [MenuItem("Tools/Codex/Skill Cards/Capture HUD States")]
    public static void Capture()
    {
        var live=Object.FindObjectOfType<RegrowthGame>();var ui=Object.FindObjectOfType<RegrowthUI>();
        if(!EditorApplication.isPlaying||live==null||ui==null)throw new InvalidOperationException("Requires Play Mode.");
        if(capture!=null)throw new InvalidOperationException("Capture already running.");
        capture=new CaptureSession(live,ui);capture.Start();
    }
    sealed class CaptureSession
    {
        readonly RegrowthGame live;readonly RegrowthUI ui;readonly Random.State random;readonly float scale;
        readonly Dictionary<Renderer,bool> renderers=new Dictionary<Renderer,bool>();
        readonly string[] names={"opening.png","full-cooldown.png","active-first-lost.png","active-regrown.png","passive-first-lost.png","passive-regrown.png","full-ready.png"};
        readonly StringBuilder report=new StringBuilder();
        RegrowthSkillAcquisitionValidation.Fixture fixture;int stage,frame;bool waiting,finished,locked;DateTime requested;double deadline;
        public CaptureSession(RegrowthGame game,RegrowthUI hud){live=game;ui=hud;random=Random.state;scale=Time.timeScale;}
        public void Start()
        {
            try
            {
                EditorApplication.LockReloadAssemblies();locked=true;Directory.CreateDirectory(Output);Random.InitState(41924);
                fixture=new RegrowthSkillAcquisitionValidation.Fixture(live,99);
                fixture.game.actor.position=live.actor.position;fixture.game.gameCamera=live.gameCamera;
                fixture.game.world=live.world;fixture.game.deepBoundaryY=live.deepBoundaryY;
                foreach(var renderer in live.actor.GetComponentsInChildren<Renderer>(true)){renderers[renderer]=renderer.enabled;renderer.enabled=false;}
                ui.game=fixture.game;EditorApplication.update+=Update;Prepare();
            }
            catch(Exception error){Finish(error);}
        }
        void Prepare()
        {
            var g=fixture.game;
            if(stage==1)
            {
                fixture.GrowAll();int[] slots=g.HeldSkillSlots(true);
                for(int i=0;i<slots.Length;i++){g.cooldownDuration[slots[i]]=10;g.readyAt[slots[i]]=Time.time+10*(1-i*.25f);}
            }
            if(stage==2)Lose(fixture,true,0);
            if(stage==3)fixture.Heal(1);
            if(stage==4)Lose(fixture,false,0);
            if(stage==5)fixture.Heal(1);
            if(stage==6)
            {
                // Include the remaining library art in a ready-to-use example.
                int[] slots=g.HeldSkillSlots(true),ids={0,1,4,9};
                for(int i=0;i<slots.Length;i++){g.abilities[slots[i]]=ids[i];g.readyAt[slots[i]]=0;}
                typeof(RegrowthGame).GetMethod("RebuildSkillKeys",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(g,new object[]{-1});
            }
            foreach(var remnant in g.remnants.ToArray())if(remnant!=null)Object.DestroyImmediate(remnant.gameObject);
            // Keep upgrade and regrowth notices eligible during capture so the
            // HUD proves they stay hidden even when gameplay produces them.
            bool acquired=stage==1||stage==3||stage==5;
            g.noticeUntil=acquired?Time.unscaledTime+30:0;g.newSkillAt=acquired?Time.time-.5f:-10;
            g.actor.localScale=Vector3.one*g.CurrentBodyScale;
            for(int i=0;i<8;i++)if(g.SlotAlive(i))g.regrewAt[i]=Time.time-5;
            if(g.PlayerVisual!=null)g.PlayerVisual.RefreshVisual(Time.time+5);
            Time.timeScale=0;frame=Time.frameCount+3;waiting=false;deadline=EditorApplication.timeSinceStartup+25;
            report.AppendLine(names[stage]+" / active="+string.Join(",",g.HeldSkillSlots(true).Select(g.SlotName))+" / passive="+string.Join(",",g.HeldSkillSlots(false).Select(g.SlotName)));
        }
        void Update()
        {
            try
            {
                if(!EditorApplication.isPlaying||EditorApplication.timeSinceStartup>deadline)throw new InvalidOperationException("HUD capture interrupted or timed out.");
                string path=Path.GetFullPath(Output+names[stage]);
                if(!waiting){if(Time.frameCount<frame)return;requested=DateTime.UtcNow;ScreenCapture.CaptureScreenshot(path);waiting=true;return;}
                if(!File.Exists(path)||File.GetLastWriteTimeUtc(path)<requested)return;
                try {if(new FileInfo(path).Length<32)return;} catch(IOException){return;}
                stage++;if(stage==names.Length)Finish(null);else Prepare();
            }
            catch(Exception error){Finish(error);}
        }
        void Finish(Exception error)
        {
            if(finished)return;finished=true;EditorApplication.update-=Update;
            ui.game=live;foreach(var pair in renderers)if(pair.Key!=null)pair.Key.enabled=pair.Value;
            if(fixture!=null)fixture.Dispose();Random.state=random;Time.timeScale=scale;
            if(locked)EditorApplication.UnlockReloadAssemblies();
            report.AppendLine(error==null?"PASS: seven real Unity HUD captures; live state restored.":"FAIL: "+error);
            File.WriteAllText(Output+"capture.txt",report.ToString());capture=null;
            if(error!=null)Debug.LogException(error);else Debug.Log("Skill-card screenshots saved to "+Output);
        }
    }
}
#endif

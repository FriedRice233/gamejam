#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

public static class RegrowthHealthBarValidation
{
    const string Output="ArtDirection/healthbar-ui-v01/";
    const string AssetsPath="Assets/Resources/RegrowthHealthBars/";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static CaptureSession capture;
    static void Call(object target,string method) { target.GetType().GetMethod(method,Flags).Invoke(target,null); }
    static void Set(object target,string property,object value) { target.GetType().GetProperty(property,Flags).SetValue(target,value); }

    [MenuItem("Tools/Codex/Health Bars/Install Supplied Artwork")]
    public static void Install()
    {
        foreach(string file in Directory.GetFiles(AssetsPath,"*.png"))
        {
            string path=file.Replace('\\','/');
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Default;
            importer.alphaSource=TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency=true;
            importer.filterMode=FilterMode.Point;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.mipmapEnabled=false;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.maxTextureSize=2048;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Supplied health/experience/enemy UI frames imported with point filtering and original transparency.");
    }

    [MenuItem("Tools/Codex/Health Bars/Verify Combat Visibility")]
    public static void Verify()
    {
        var live=Object.FindObjectOfType<RegrowthGame>();
        if(!EditorApplication.isPlaying||live==null)throw new InvalidOperationException("Requires the live game in Play Mode.");
        int hp=live.Health,xp=live.Experience;
        Vector3 position=live.actor.position;
        var random=Random.state;float scale=Time.timeScale;
        int checks=0,failures=0;
        var report=new StringBuilder("Health bar artwork and encounter visibility / "+DateTime.UtcNow.ToString("o")+"\n");
        Action<bool,string> check=(valid,label)=>{checks++;if(!valid)failures++;report.AppendLine((valid?"PASS ":"FAIL ")+label);};
        try
        {
            var skin=new RegrowthHealthBarSkin();
            check(skin.IsComplete,"All six supplied-frame/fill textures load from Resources");
            foreach(var tex in new[]{skin.healthFrame,skin.experienceFrame,skin.enemyFrame,skin.healthFill,skin.experienceFill,skin.enemyFill})
            {
                var importer=tex==null?null:AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex)) as TextureImporter;
                check(importer!=null&&importer.filterMode==FilterMode.Point&&!importer.mipmapEnabled&&importer.npotScale==TextureImporterNPOTScale.None&&
                    importer.textureCompression==TextureImporterCompression.Uncompressed&&importer.alphaIsTransparency,"Pixel import/transparency preserved: "+(tex==null?"missing":tex.name));
            }
            check(skin.healthFrame.width==455&&skin.healthFrame.height==145&&skin.experienceFrame.height==143&&skin.enemyFrame.width==1088&&skin.enemyFrame.height==160,
                "Frames retain the original pixel sizes after splitting transparent padding");
            using(var f=new Fixture(live))
            {
                var g=f.game;var ui=f.ui;
                check(ui.HealthBarRatio==1&&ui.ExperienceBarRatio==0,"Opening shows full health and empty experience");
                f.game.Damage(10,true);
                check(Mathf.Approximately(ui.HealthBarRatio,.5f),"Actual player damage updates health fill to 50 percent");
                f.game.Heal(10);f.game.Nutrition(0,10);
                check(ui.HealthBarRatio==1&&Mathf.Approximately(ui.ExperienceBarRatio,.5f),"Healing and nutrition update separate health and XP fills");
                f.game.Nutrition(0,10);
                check(g.UnlockedCount==5&&g.MaxHealth==29&&ui.HealthBarRatio==1&&ui.ExperienceBarRatio==0,"Growth resets XP and scales health against the new maximum");
                while(g.UnlockedCount<8)g.Nutrition(0,20);
                check(ui.GrowthComplete&&ui.ExperienceBarRatio==1,"Eight intact limbs show a full MAX experience bar");
                g.Damage(1,true);g.Nutrition(0,5);
                check(!ui.GrowthComplete&&Mathf.Approximately(ui.ExperienceBarRatio,.25f),"Lost limb at maximum level resumes the actual nutrition XP meter");
                Rect well=new Rect(40,80,300,24);
                check(RegrowthHealthBarSkin.FilledRect(well,0).width==0&&RegrowthHealthBarSkin.FilledRect(well,.5f).width==150&&
                    RegrowthHealthBarSkin.FilledRect(well,2).width==300&&RegrowthHealthBarSkin.Ratio(-1,20)==0&&RegrowthHealthBarSkin.Ratio(10,0)==0,
                    "Zero, half, full and invalid fill values clip safely");
                g.actor.position=new Vector3(18000,17975);g.deepBoundaryY=17990;
                foreach(int kind in new[]{4,5,7,6})
                {
                    var enemy=f.Enemy(kind);enemy.transform.position=g.actor.position+Vector3.right*4;
                    float radius=enemy.DetectionRange;
                    g.actor.position=enemy.transform.position+Vector3.left*(radius+.01f);
                    Call(enemy,"RefreshCombatPresence");
                    check(!enemy.CombatHealthBarVisible&&!enemy.DetectsPlayer,"Outside detection range hides kind "+kind);
                    g.actor.position=enemy.transform.position+Vector3.left*radius;
                    check(!enemy.CombatHealthBarVisible,"Detection boundary matches AI strict radius for kind "+kind);
                    g.actor.position=enemy.transform.position+Vector3.left*(radius-.01f);
                    check(enemy.DetectsPlayer&&enemy.CombatHealthBarVisible,"Entering the actual AI detection range displays kind "+kind);
                    Call(enemy,"RefreshCombatPresence");
                    g.GrantCamo(3);
                    check(!enemy.DetectsPlayer&&enemy.CombatHealthBarVisible,"Concealment during an established encounter preserves kind "+kind);
                    g.actor.position=enemy.transform.position+Vector3.left*(radius+1);
                    Call(enemy,"RefreshCombatPresence");
                    g.actor.position=enemy.transform.position+Vector3.left*4;
                    check(!enemy.CombatHealthBarVisible,"A concealed player does not start a new encounter with kind "+kind);
                    Set(g,"CamoUntil",0f);
                    g.actor.position=new Vector3(enemy.transform.position.x,g.deepBoundaryY+1);
                    check(!enemy.CombatHealthBarVisible,"Returning to shallow water hides kind "+kind);
                    g.actor.position=enemy.transform.position+Vector3.left*4;
                    Set(g,"Phase",RegrowthPhase.Dead);
                    check(!enemy.CombatHealthBarVisible,"Finished gameplay hides kind "+kind);
                    Set(g,"Phase",RegrowthPhase.Playing);
                    enemy.health=0;
                    check(!enemy.CombatHealthBarVisible,"Zero-health monster has no bar for kind "+kind);
                    enemy.health=enemy.maxHealth;
                    if(kind==6)
                    {
                        check(ui.ActiveBoss()==enemy,"An engaged boss is selected for the fixed screen HUD");
                        Rect ignored;check(!ui.TryGetEliteHealthBarRect(enemy,out ignored),"Boss never gets a duplicate floating elite bar");
                        g.actor.position=enemy.transform.position+Vector3.left*(radius+1);
                        check(ui.ActiveBoss()==null,"Boss HUD disappears immediately outside detection range");
                    }
                    Object.DestroyImmediate(enemy.gameObject);g.enemies.Clear();
                }
                g.actor.position=new Vector3(18000,17975);
                g.gameCamera.transform.position=g.actor.position+new Vector3(0,0,-10);g.gameCamera.aspect=16f/9;g.gameCamera.orthographicSize=8;
                var tracked=f.Enemy(4);tracked.transform.position=g.actor.position+Vector3.right*3;
                Physics2D.SyncTransforms();
                Rect first,second;
                bool initial=ui.TryGetEliteHealthBarRect(tracked,out first);
                tracked.transform.position+=Vector3.right;Physics2D.SyncTransforms();
                check(initial&&ui.TryGetEliteHealthBarRect(tracked,out second)&&second.x>first.x,"Elite frame follows the actual monster above its body");
                tracked.transform.position+=Vector3.right*80;
                check(!ui.TryGetEliteHealthBarRect(tracked,out second),"Offscreen/out-of-range elites do not leave orphan bars");
                var ordinary=f.Enemy(0);ordinary.transform.position=g.actor.position;
                check(!ordinary.CombatHealthBarVisible&&!ui.TryGetEliteHealthBarRect(ordinary,out second),"Passive prey do not acquire elite bars");
                Rect bossRect=RegrowthUI.BossHealthBarRect;
                check(bossRect.x>=340&&bossRect.xMax<RegrowthUI.SkillCardRect(true,3,new Rect(0,0,1280,720)).x&&bossRect.y<100&&
                    Mathf.Approximately(bossRect.height/bossRect.width,160f/1088),"Boss frame fits between player health and skill cards, preserving its artwork aspect ratio");
            }
        }
        finally {Random.state=random;Time.timeScale=scale;}
        check(live.Health==hp&&live.Experience==xp&&live.actor.position==position,"Live progress and position preserved by isolated validation");
        report.AppendLine("RESULT "+checks+" checks / "+failures+" failures");
        Directory.CreateDirectory(Output);File.WriteAllText(Output+"validation.txt",report.ToString());
        if(failures>0)throw new InvalidOperationException(failures+" health bar checks failed. See "+Output+"validation.txt");
        Debug.Log("Health bar validation passed: "+checks+" checks.");
    }

    sealed class Fixture:IDisposable
    {
        public readonly GameObject root;
        public readonly RegrowthGame game;
        public readonly RegrowthUI ui;
        readonly RegrowthTuning tuning;
        public Fixture(RegrowthGame live)
        {
            root=new GameObject("Isolated health UI fixture"){hideFlags=HideFlags.HideAndDontSave};
            var controller=new GameObject("Inactive health UI logic");controller.transform.SetParent(root.transform);controller.SetActive(false);
            game=controller.AddComponent<RegrowthGame>();game.enabled=false;
            tuning=Object.Instantiate(live.tuning);tuning.shallowPopulation=0;game.tuning=tuning;
            game.playerArt=live.playerArt;game.bodySprite=live.bodySprite;game.fishSprites=live.fishSprites;game.enemyArt=live.enemyArt;game.swimFrames=live.swimFrames;
            game.world=new Rect(17900,17800,200,250);game.deepBoundaryY=17990;game.terrainLayers=0;
            var actor=new GameObject("UI probe octopus");actor.transform.SetParent(root.transform);actor.transform.position=new Vector3(18000,17975);
            var renderer=actor.AddComponent<SpriteRenderer>();var original=live.actor.GetComponent<SpriteRenderer>();
            if(original!=null){renderer.sortingLayerID=original.sortingLayerID;renderer.sortingOrder=original.sortingOrder;}
            game.actor=actor.transform;
            var camera=new GameObject("Disabled UI fixture camera");camera.transform.SetParent(root.transform);game.gameCamera=camera.AddComponent<Camera>();game.gameCamera.orthographic=true;game.gameCamera.enabled=false;
            Call(game,"Awake");
            foreach(var enemy in game.enemies.ToArray())Object.DestroyImmediate(enemy.gameObject);game.enemies.Clear();
            ui=root.AddComponent<RegrowthUI>();ui.enabled=false;ui.game=game;
        }
        public RegrowthEnemy Enemy(int kind)
        {
            var node=new GameObject(kind==6?"深渊巨鲸":kind==7?"棱光猎鲨":kind==5?"巨钳蟹":"冲锋猎鱼");
            node.transform.SetParent(root.transform);node.transform.position=game.actor.position+Vector3.right*4;
            var enemy=node.AddComponent<RegrowthEnemy>();enemy.enabled=false;enemy.Initialize(game,kind,game.fishSprites[Mathf.Min(kind,game.fishSprites.Length-1)]);game.enemies.Add(enemy);return enemy;
        }
        public void Dispose()
        {
            foreach(var effect in Resources.FindObjectsOfTypeAll<RegrowthRemnant>())
                if(effect!=null&&ReferenceEquals(typeof(RegrowthRemnant).GetField("game",Flags).GetValue(effect),game))Object.DestroyImmediate(effect.gameObject);
            if(root!=null)Object.DestroyImmediate(root);if(tuning!=null)Object.DestroyImmediate(tuning);
        }
    }

    [MenuItem("Tools/Codex/Health Bars/Capture Actual Battle UI")]
    public static void Capture()
    {
        if(capture!=null)throw new InvalidOperationException("A health UI capture is already running.");
        var live=Object.FindObjectOfType<RegrowthGame>();
        var ui=Object.FindObjectsOfType<RegrowthUI>().FirstOrDefault(candidate=>candidate.game==live&&candidate.enabled);
        if(!EditorApplication.isPlaying||EditorApplication.isPaused||live==null||ui==null)throw new InvalidOperationException("Requires unpaused gameplay and its live HUD.");
        capture=new CaptureSession(live,ui);capture.Start();
    }
    sealed class CaptureSession
    {
        static readonly string[] Files={"player.png","elite.png","boss.png","disengaged.png"};
        readonly RegrowthGame live;readonly RegrowthUI ui;
        readonly bool previousEnabled;readonly Vector3 cameraPosition,actorPosition;readonly float cameraSize,timeScale;
        readonly int hp,xp;readonly Random.State random;
        readonly Dictionary<Renderer,bool> renderers=new Dictionary<Renderer,bool>();
        readonly StringBuilder report=new StringBuilder();
        Fixture fixture;RegrowthEnemy shark,boss;
        int stage,frame;bool requested,finished;double deadline;DateTime requestedAt;
        public CaptureSession(RegrowthGame g,RegrowthUI hud)
        {
            live=g;ui=hud;previousEnabled=g.enabled;cameraPosition=g.gameCamera.transform.position;cameraSize=g.gameCamera.orthographicSize;
            actorPosition=g.actor.position;hp=g.Health;xp=g.Experience;timeScale=Time.timeScale;random=Random.state;
        }
        public void Start()
        {
            try
            {
                Directory.CreateDirectory(Output);fixture=new Fixture(live);var g=fixture.game;
                live.enabled=false;Time.timeScale=0;
                foreach(var r in live.actor.GetComponentsInChildren<Renderer>(true)){renderers[r]=r.enabled;r.enabled=false;}
                foreach(var enemy in live.enemies)if(enemy!=null)foreach(var r in enemy.GetComponentsInChildren<Renderer>(true)){renderers[r]=r.enabled;r.enabled=false;}
                g.world=live.world;g.deepBoundaryY=live.deepBoundaryY;g.gameCamera=live.gameCamera;g.explorationHint=live.explorationHint;
                g.actor.position=(Vector3)(live.prismElitePosition+new Vector2(-3,1.5f));
                live.gameCamera.transform.position=g.actor.position+new Vector3(4,0,-10);live.gameCamera.orthographicSize=7.5f;
                shark=fixture.Enemy(7);boss=fixture.Enemy(6);
                shark.transform.position=g.actor.position+new Vector3(5,0);boss.transform.position=g.actor.position+new Vector3(5,0);
                ui.game=g;g.noticeUntil=0;g.newSkillAt=-10;
                EditorApplication.update+=Update;EditorApplication.playModeStateChanged+=PlayModeChanged;AssemblyReloadEvents.beforeAssemblyReload+=Reload;
                Prepare();
            }
            catch(Exception error){Finish(error);}
        }
        void Prepare()
        {
            var g=fixture.game;
            shark.gameObject.SetActive(stage==1);boss.gameObject.SetActive(stage>=2);
            if(stage==1){g.Damage(6,true);g.Nutrition(0,8);shark.health=shark.maxHealth/2;shark.state="棱镜凝聚";}
            if(stage==2){boss.health=boss.maxHealth/2;boss.state="巨浪预警";}
            if(stage==3){boss.transform.position=g.actor.position+Vector3.right*(boss.DetectionRange+.3f);boss.state="游弋";}
            g.actor.localScale=Vector3.one*g.CurrentBodyScale;
            if(g.PlayerVisual!=null)g.PlayerVisual.RefreshVisual(Time.time);
            Physics2D.SyncTransforms();Time.timeScale=0;
            frame=Time.frameCount+3;requested=false;deadline=EditorApplication.timeSinceStartup+25;
        }
        void Update()
        {
            try
            {
                if(!EditorApplication.isPlaying)throw new InvalidOperationException("Play Mode ended.");
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Timed out capturing "+Files[stage]);
                string path=Path.GetFullPath(Output+Files[stage]);
                if(!requested)
                {
                    if(Time.frameCount<frame)return;
                    requestedAt=DateTime.UtcNow;ScreenCapture.CaptureScreenshot(path);requested=true;return;
                }
                if(!File.Exists(path)||File.GetLastWriteTimeUtc(path)<requestedAt||new FileInfo(path).Length<32)return;
                report.AppendLine("Saved "+Files[stage]+" / boss visible="+(ui.ActiveBoss()!=null));
                if(++stage==Files.Length){Finish(null);return;}Prepare();
            }
            catch(Exception error){Finish(error);}
        }
        void PlayModeChanged(PlayModeStateChange value){if(value==PlayModeStateChange.ExitingPlayMode)Finish(new InvalidOperationException("Play Mode exited."));}
        void Reload(){Finish(new InvalidOperationException("Scripts reloaded during capture."));}
        void Finish(Exception error)
        {
            if(finished)return;finished=true;
            EditorApplication.update-=Update;EditorApplication.playModeStateChanged-=PlayModeChanged;AssemblyReloadEvents.beforeAssemblyReload-=Reload;
            if(ui!=null)ui.game=live;
            foreach(var pair in renderers)if(pair.Key!=null)pair.Key.enabled=pair.Value;
            if(fixture!=null)fixture.Dispose();
            if(live!=null){live.enabled=previousEnabled;live.gameCamera.transform.position=cameraPosition;live.gameCamera.orthographicSize=cameraSize;}
            Random.state=random;Time.timeScale=timeScale;
            report.AppendLine(live!=null&&live.Health==hp&&live.Experience==xp&&live.actor.position==actorPosition?"PASS Live progress preserved":"FAIL Live progress changed");
            report.AppendLine(error==null?"COMPLETE Four actual Unity OnGUI screenshots":"FAIL "+error);
            File.WriteAllText(Output+"capture-report.txt",report.ToString());capture=null;
            if(error!=null)Debug.LogError("Health UI capture failed: "+error);
        }
    }
}
#endif

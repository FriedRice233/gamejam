#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public static class RegrowthAbilityExpansionValidation
{
    const string Output="ArtDirection/skill-expansion-v02/";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static void Set(object target,string name,object value)
    {
        var property=target.GetType().GetProperty(name,Flags);
        if(property!=null)property.SetValue(target,value,null);else target.GetType().GetField(name,Flags).SetValue(target,value);
    }
    static void Call(object target,string name){target.GetType().GetMethod(name,Flags).Invoke(target,null);}
    static RegrowthGame Live()
    {
        if(!EditorApplication.isPlaying||EditorApplication.isPaused)throw new InvalidOperationException("Requires unpaused Play Mode.");
        return Object.FindObjectOfType<RegrowthGame>();
    }
    [MenuItem("Tools/Codex/Skills/Verify v0.9 Abilities")]
    public static void Verify()
    {
        var live=Live();var rng=Random.state;float scale=Time.timeScale;
        Vector3 livePosition=live.actor.position;int liveHP=live.Health,liveXP=live.Experience;
        int[] liveAbilities=(int[])live.abilities.Clone();
        int checks=0,failures=0;var report=new StringBuilder("v0.9 ability and growth verification / "+DateTime.UtcNow.ToString("o")+"\n");
        Action<bool,string> check=(condition,label)=>{checks++;report.AppendLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;};
        try
        {
            Time.timeScale=1;
            var seen=new HashSet<int>();var starts=new HashSet<string>();var activePositions=new HashSet<string>();
            for(int seed=0;seed<48;seed++)
            {
                Random.InitState(8191+seed);
                using(var f=new Fixture(live,0,false))
                {
                    var g=f.game;int[] ids=g.abilities.Take(4).ToArray();foreach(int id in ids)seen.Add(id);starts.Add(string.Join(",",ids));
                    activePositions.Add(string.Join(",",Enumerable.Range(0,4).Where(i=>RegrowthGame.ActiveAbility(ids[i]))));
                    check(g.Health==20&&g.MaxHealth==20&&g.LivingCount==4&&ids.Distinct().Count()==4&&ids.Count(RegrowthGame.ActiveAbility)==2&&g.runAbilityPool.Distinct().Count()==10&&g.runAbilityPool.Count(RegrowthGame.ActiveAbility)==6,"Random opening: 20 HP, two active/two passive; library contains six active/four passive; seed "+seed);
                    int[] firstKeys=(int[])g.abilityKeys.Clone();
                    for(int count=5;count<=8;count++)
                    {
                        g.Nutrition(0,20);
                        check(g.LivingCount==count&&g.UnlockedCount==count&&g.Health==20+(count-4)*9&&g.abilities.Take(count).Distinct().Count()==count&&g.abilities.Take(count).All(g.InRunPool),"Growth adds a random unused run entry and nine HP; count "+count+", seed "+seed);
                    }
                    check(g.abilityKeys.Where(k=>k>=0).OrderBy(k=>k).SequenceEqual(new[]{0,1,2,3})&&Enumerable.Range(0,10).Where(i=>firstKeys[i]>=0).All(i=>g.abilityKeys[i]==firstKeys[i]),"All four keys are unique and first-acquired bindings survive growth; seed "+seed);
                }
            }
            check(seen.Count==10&&starts.Count>35&&activePositions.Count==6,"All ten candidates appear across seeds; initial active slots can occupy any two positions");
            foreach(int hp in new[]{0,1,10,20,28,29,37,38,46,47,55,56})
            using(var f=new Fixture(live,0))
            {
                var g=f.game;g.Damage(56-hp,true);
                int expected=hp<29?4:hp<38?5:hp<47?6:hp<56?7:8;
                check(g.Health==hp&&g.LivingCount==expected&&(g.Phase==RegrowthPhase.Dead)==(hp==0),"HP threshold/death at "+hp);
                if(hp==0){g.Nutrition(9,80);check(g.Health==0&&g.Phase==RegrowthPhase.Dead,"Nutrition cannot revive a zero-HP run");}
                Time.timeScale=1;
            }
            using(var f=new Fixture(live,0,false))
            {
                var g=f.game;g.Damage(19,true);g.Nutrition(0,20);
                check(g.Health==10&&g.MaxHealth==29&&g.LivingCount==4,"Low-HP level-up raises the cap without violating the four-limb band");
                g.Heal(19);check(g.Health==29&&g.LivingCount==5,"Healing to 29 grows the unlocked fifth limb");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;g.Damage(18,true);
                var survivingKeys=Enumerable.Range(0,8).Where(i=>g.SlotAlive(i)&&RegrowthGame.ActiveAbility(g.AbilityAt(i))).ToDictionary(i=>g.AbilityAt(i),i=>g.abilityKeys[g.AbilityAt(i)]);
                check(g.Health==38&&g.LivingCount==6,"Two crossed bands break exactly two limbs");
                g.Nutrition(0,20);check(g.Health==47&&g.LivingCount==7&&g.MaxHealth==56,"Max-level damage permits XP recovery without raising the cap");
                g.Nutrition(0,20);check(g.Health==56&&g.LivingCount==8&&g.Experience==0&&g.abilities.Distinct().Count()==8&&g.abilities.Count(RegrowthGame.ActiveAbility)==4&&survivingKeys.All(pair=>g.Has(pair.Key)&&g.abilityKeys[pair.Key]==pair.Value),"Full recovery rerolls missing entries into a unique four-active/four-passive build, preserves living keys, then stops XP");
                g.Nutrition(0,100);check(g.Experience==0&&g.Health==56,"A full eight-limb build cannot bank XP");
            }
            using(var f=new Fixture(live,0,false))
            {
                var g=f.game;g.Nutrition(0,40);g.Damage(9,true);int lost=Enumerable.Range(0,6).First(i=>!g.intact[i]);g.Nutrition(0,20);
                check(g.UnlockedCount==7&&!g.intact[lost]&&g.LivingCount==6,"Unlocking a new slot preserves an older broken slot");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;f.Equip(8,0);var crab=f.Prey(new Vector2(2,0),1);if(crab.EnemyVisual!=null)crab.EnemyVisual.FaceToward(Vector2.left);else Set(crab,"heading",Vector2.left);g.UseSkill(0);f.Tick(.1f);
                check(!crab.IsParalyzed,"Saliva anticipates before contact");f.Tick(.05f);
                check(crab.IsParalyzed&&f.Effects.Any(e=>e.Kind==RegrowthSkillEffectKind.Paralysis),"Saliva freezes a crustacean and emits status feedback");
                crab.sizeTier=g.LivingCount+1;
                check(!g.CanSwallowEnemy(crab),"Larger paralyzed crustacean cannot be swallowed from the front");
                g.actor.position=crab.transform.position+Vector3.right;
                check(g.CanSwallowEnemy(crab),"Approaching the rear enables swallowing one size tier above the octopus");
                crab.sizeTier=g.LivingCount+2;check(!g.CanSwallowEnemy(crab),"Rear swallow still enforces the adjustable size limit");
                crab.sizeTier=g.LivingCount+1;crab.paralyzedUntil=0;check(!g.CanSwallowEnemy(crab),"Rear vulnerability ends with paralysis");
            }
            using(var f=new Fixture(live,0))
            {
                f.Equip(8,0);var fish=f.Prey(new Vector2(2,0));f.game.UseSkill(0);f.Tick(.2f);check(!fish.IsParalyzed,"Active saliva only targets crustaceans");
            }
            using(var f=new Fixture(live,0))
            {
                f.Equip(8,0);var crab=f.Prey(new Vector2(2,0),1);f.Wall(new Vector2(1,0));f.game.UseSkill(0);f.Tick(.2f);check(!crab.IsParalyzed,"Terrain blocks saliva injection");
            }
            foreach(int incoming in new[]{1,2,3,5,8})using(var f=new Fixture(live,0))
            {
                var g=f.game;f.Equip(9,0);g.UseSkill(0);g.Damage(incoming,true);
                check(g.Health==56-Mathf.Max(1,Mathf.CeilToInt(incoming*.5f))&&g.ShieldReduction==0&&f.Effects.Any(e=>e.Kind==RegrowthSkillEffectKind.BarrierBreak),"One-hit barrier halves damage with ceiling/minimum one; incoming "+incoming);
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;f.Equip(9,0);g.UseSkill(0);g.GrantShield(.25f,2);
                check(g.ShieldReduction==.5f,"Weak residual protection does not overwrite the full barrier");
                Set(g,"shieldUntil",Time.time-1);g.Damage(3,true);check(g.Health==53,"Expired barrier cannot reduce damage");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;f.Equip(9,0);g.UseSkill(0);typeof(RegrowthGame).GetMethod("Break",Flags).Invoke(g,new object[]{0});check(g.ShieldReduction==0,"Breaking the barrier limb immediately removes its buff");
                g.GrantShield(.25f,2);g.Damage(5,true);check(g.Health==52,"Residual barrier reduces one hit by 25 percent");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;var nutrient=f.Nutrient(new Vector2(5.5f,0));float before=nutrient.transform.position.x;nutrient.Advance(.1f);
                check(nutrient.transform.position.x<before,"Nutrient attraction gains exactly 50 percent radius (4 to 6)");
                var far=f.Nutrient(new Vector2(6.1f,0));before=far.transform.position.x;far.Advance(.1f);check(far.transform.position.x==before,"Attraction stops outside the enlarged radius");
                g.intact[7]=false;var ordinary=f.Nutrient(new Vector2(5.5f,1));before=ordinary.transform.position.x;ordinary.Advance(.1f);check(ordinary.transform.position.x==before,"Broken attraction limb restores the base radius");
                int hp=g.Health;g.Nutrition(1,0);check(g.Health==hp,"Attraction grants no extra healing at full HP");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;g.actor.position=f.origin+Vector3.left*8;var field=f.Remnant(7,Vector2.zero);var nutrient=f.Nutrient(new Vector2(2.4f,0));int hp=g.Health,xp=g.Experience;
                nutrient.Advance(.5f);check(nutrient.transform.position.x<f.origin.x+2.4f&&g.Health==hp&&g.Experience==xp,"Residual absorption moves nutrition to its center without settling rewards");
                Set(field,"fieldUntil",Time.time-1);float before=nutrient.transform.position.x;nutrient.Advance(.2f);check(nutrient.transform.position.x==before,"Residual attraction ceases after its two-second field lifetime");
            }
            foreach(int id in Enumerable.Range(0,10))using(var f=new Fixture(live,0))
            {
                var g=f.game;var rem=f.Remnant(id,new Vector2(0,0));f.Tick(.2f);
                check(f.Effects.Any(e=>e.VertexCount>0),"Residual renders visible feedback: "+RegrowthAbilities.Names[id]);
                if(id==4){check(g.HiddenFrom(g.actor.position),"Residual ink conceals inside the field");Set(rem,"fieldUntil",Time.time-1);check(!g.HiddenFrom(g.actor.position),"One-second residual ink cannot conceal after expiry");}
                if(id==9){Set(rem,"activates",Time.time-1);Call(rem,"Update");check(g.ShieldReduction==.25f,"Water bubble pickup grants one residual barrier");g.Damage(4,true);Call(rem,"Update");check(g.ShieldReduction==0,"Residual barrier pickup is consumed, not refreshed repeatedly");}
                if(id==8){var prey=f.Prey(Vector2.right);Set(rem,"activates",Time.time-1);Call(rem,"Update");check(prey.IsParalyzed,"Saliva residue briefly paralyzes nearby enemies");}
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;g.intact[0]=false;g.abilities[4]=0;
                check(g.SlotForKey(0)==4,"A reacquired skill uses its living slot even when a broken slot retains its former label");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;g.UseSkill(4);check(Mathf.Abs(g.InkUntil-Time.time-2)<.01f,"Ink uses the v0.9 two-second duration");
                g.UseSkill(6);check(Mathf.Abs(g.CamoUntil-Time.time-3)<.01f,"Camouflage lasts three seconds");g.Bite();check(g.CamoUntil==0,"Melee breaks camouflage without cancelling the attack");
            }
            using(var f=new Fixture(live,0))
            {
                var g=f.game;f.Equip(8,0);var crab=f.Prey(Vector2.right*2,1);g.UseSkill(0);var cast=f.Casts.Single();var effect=f.Effects.Single();
                g.TogglePause();f.Tick(.5f);check(cast.Age==0&&effect.Age==0&&!crab.IsParalyzed,"ESC freezes cast, visual and status clocks together");g.TogglePause();f.Tick(.15f);check(crab.IsParalyzed,"Resume resolves the injection once");
                Set(g,"Phase",RegrowthPhase.Dead);Time.timeScale=0;f.Tick(1);check(cast.Finished&&f.Effects.Length==0,"Death clears pending effects while time is frozen");Time.timeScale=1;
            }
            check(live.enemies.Count(e=>e!=null&&e.kind==4)==1&&live.enemies.Count(e=>e!=null&&e.kind==5)==1&&live.enemies.Count(e=>e!=null&&e.kind==6)==1&&live.enemies.Count(e=>e!=null&&e.kind==7)==1,"Existing three elites and whale boss remain in the scene");
        }
        catch(Exception error){failures++;report.AppendLine("FAIL "+error);}
        finally
        {
            Random.state=rng;Time.timeScale=scale;
            check(live.actor.position==livePosition&&live.Health==liveHP&&live.Experience==liveXP&&live.abilities.SequenceEqual(liveAbilities),"Verification preserves live progress and loadout");
            check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o=>o!=null&&o.name.StartsWith("Expanded skill fixture")),"Fixture actors and effects are cleaned up");
            report.AppendLine(checks+" checks; "+failures+" failures");Directory.CreateDirectory(Output);File.WriteAllText(Output+"validation.txt",report.ToString());
        }
        if(failures>0)throw new InvalidOperationException("v0.9 validation failed; see "+Output+"validation.txt");
    }

    [MenuItem("Tools/Codex/Skills/Capture v0.9 Abilities")]
    public static void Capture()
    {
        var live=Live();var rng=Random.state;float scale=Time.timeScale;
        const int width=560,height=360,frames=112;
        var rt=RenderTexture.GetTemporary(width,height,24);var previous=RenderTexture.active;
        var tile=new Texture2D(width,height,TextureFormat.RGB24,false);var sheet=new Texture2D(width*2,height*2,TextureFormat.RGB24,false);
        var fixtures=new Fixture[4];
        try
        {
            Time.timeScale=1;Directory.CreateDirectory(Output+"frames");
            for(int i=0;i<4;i++)
            {
                fixtures[i]=new Fixture(live,i);var f=fixtures[i];
                if(i==0){f.Equip(8,0);var crab=f.Prey(new Vector2(2.5f,0),1);crab.sizeTier=9;if(crab.EnemyVisual!=null)crab.EnemyVisual.FaceToward(Vector2.left);else Set(crab,"heading",Vector2.left);f.Caption("麻痹唾液","近身注射 / 黄绿麻痹 / 背后弱点");}
                if(i==1){f.Equip(9,0);f.Caption("水流屏障","蓝色水膜 / 单次减伤 / 碎成水点");}
                if(i==2){f.game.actor.position=f.origin+Vector3.left*3.3f;f.Caption("营养吸附 · 残留","绿色细线收拢 / 不自动结算奖励");for(int n=0;n<7;n++)f.Nutrient(Vector2.right+RegrowthSkillMesh.Direction(n*51)*2.6f);}
                if(i==3)f.Caption("墨雾与伪装","墨团扩散与消散 / 半透明微光");
            }
            for(int frame=0;frame<frames;frame++)
            {
                for(int i=0;i<4;i++)
                {
                    var f=fixtures[i];
                    if(frame==8){if(i<2)f.game.UseSkill(0);if(i==2)f.Remnant(7,Vector2.right);if(i==3)f.game.UseSkill(4);}
                    if(i==1&&frame==57)f.game.Damage(5,true);
                    if(i==2){foreach(var nutrient in f.root.GetComponentsInChildren<RegrowthNutrient>())if(frame>8&&frame<68)nutrient.Advance(1f/30);}
                    if(i==3&&frame==72)f.game.UseSkill(6);
                    if(i==0&&frame==75)foreach(var effect in f.Effects.Where(e=>e.Kind==RegrowthSkillEffectKind.Paralysis).ToArray())effect.Stop();
                    f.Tick(1f/30);CaptureTile(f,rt,tile,width,height);
                    sheet.SetPixels(i%2*width,(1-i/2)*height,width,height,tile.GetPixels());
                    if(frame==(i==0?18:i==1?34:i==2?22:33))File.WriteAllBytes(Output+"v09-skill-"+i+".png",tile.EncodeToPNG());
                }
                sheet.Apply();File.WriteAllBytes(Output+"frames/frame-"+frame.ToString("D4")+".png",sheet.EncodeToPNG());
            }
        }
        finally
        {
            foreach(var fixture in fixtures)if(fixture!=null)fixture.Dispose();RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tile);Object.DestroyImmediate(sheet);Random.state=rng;Time.timeScale=scale;
        }
    }
    static void CaptureTile(Fixture f,RenderTexture rt,Texture2D image,int width,int height)
    {
        var camera=f.game.gameCamera;camera.targetTexture=rt;camera.orthographicSize=4.3f;camera.aspect=width/(float)height;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.045f,.19f,.25f);camera.allowMSAA=camera.allowHDR=false;
        camera.transform.position=f.origin+new Vector3(1,0,-10);camera.Render();RenderTexture.active=rt;
        image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();
    }
    sealed class Fixture:IDisposable
    {
        public readonly GameObject root;
        public readonly RegrowthGame game;
        public readonly Vector3 origin;
        readonly RegrowthTuning tuning;
        float visualClock;
        public RegrowthAbilityCast[] Casts {get{return root.GetComponentsInChildren<RegrowthAbilityCast>(true).Where(c=>!c.Finished).ToArray();}}
        public RegrowthSkillEffect[] Effects {get{return root.GetComponentsInChildren<RegrowthSkillEffect>(true).Where(e=>!e.Finished).ToArray();}}
        public Fixture(RegrowthGame live,int index,bool full=true)
        {
            root=new GameObject("Expanded skill fixture "+index){hideFlags=HideFlags.HideAndDontSave};
            var controller=new GameObject("Inactive isolated logic");controller.transform.SetParent(root.transform);controller.SetActive(false);
            game=controller.AddComponent<RegrowthGame>();game.enabled=false;tuning=Object.Instantiate(live.tuning);tuning.shallowPopulation=0;
            game.tuning=tuning;game.playerArt=live.playerArt;game.bodySprite=live.bodySprite;game.fishSprites=live.fishSprites;game.enemyArt=live.enemyArt;game.swimFrames=live.swimFrames;
            origin=new Vector3(15000+index*200,15000);game.world=new Rect(origin.x-100,origin.y-100,200,200);game.deepBoundaryY=origin.y-10;game.terrainLayers=0;
            var actor=new GameObject("Octopus ability probe");actor.transform.SetParent(root.transform);actor.transform.position=origin;
            var renderer=actor.AddComponent<SpriteRenderer>();renderer.sortingLayerName="GameObjects";renderer.sortingOrder=10;game.actor=actor.transform;
            var camera=new GameObject("Isolated capture camera");camera.transform.SetParent(root.transform);game.gameCamera=camera.AddComponent<Camera>();game.gameCamera.orthographic=true;game.gameCamera.enabled=false;
            Call(game,"Awake");foreach(var enemy in game.enemies.ToArray())Object.DestroyImmediate(enemy.gameObject);game.enemies.Clear();
            if(full)
            {
                for(int i=0;i<8;i++){game.abilities[i]=i;game.unlocked[i]=game.intact[i]=true;game.regrewAt[i]=Time.time-5;}
                Set(game,"Health",56);Set(game,"UnlockedCount",8);
                game.runAbilityPool=Enumerable.Range(0,RegrowthAbilities.Count).ToArray();
                game.abilityKeys=new int[10];for(int i=0;i<10;i++)game.abilityKeys[i]=-1;
                game.abilityKeys[0]=0;game.abilityKeys[1]=1;game.abilityKeys[4]=2;game.abilityKeys[6]=3;
            }
            visualClock=Time.time;game.actor.localScale=Vector3.one*game.CurrentBodyScale;game.PlayerVisual.RefreshVisual(visualClock);Physics2D.SyncTransforms();
        }
        public RegrowthEnemy Prey(Vector2 offset,int kind=0)
        {
            var enemy=game.SpawnEnemy(kind,(Vector2)origin+offset);enemy.transform.SetParent(root.transform,true);enemy.enabled=false;
            enemy.health=enemy.maxHealth=100;if(enemy.EnemyVisual!=null)enemy.EnemyVisual.enabled=false;Physics2D.SyncTransforms();return enemy;
        }
        public void Equip(int id,int slot)
        {
            int old=game.abilities[slot],key=game.abilityKeys[old];
            game.abilities[slot]=id;
            game.abilityKeys[old]=-1;game.abilityKeys[id]=key;
        }
        public RegrowthRemnant Remnant(int id,Vector2 offset)
        {
            var node=new GameObject("v0.9 residual probe");node.transform.SetParent(root.transform);node.transform.position=(Vector2)origin+offset;
            var rem=node.AddComponent<RegrowthRemnant>();rem.enabled=false;rem.Initialize(game,id,true,true);game.remnants.Add(rem);return rem;
        }
        public RegrowthNutrient Nutrient(Vector2 offset)
        {
            var node=new GameObject("v0.9 nutrient probe");node.transform.SetParent(root.transform);node.transform.position=(Vector2)origin+offset;
            var nutrient=node.AddComponent<RegrowthNutrient>();nutrient.enabled=false;nutrient.Initialize(game,1,5);return nutrient;
        }
        public void Wall(Vector2 offset)
        {
            var wall=new GameObject("Isolated skill barrier");wall.transform.SetParent(root.transform);wall.transform.position=(Vector2)origin+offset;wall.layer=8;
            wall.AddComponent<BoxCollider2D>().size=new Vector2(.3f,10);game.terrainLayers=1<<8;Physics2D.SyncTransforms();
        }
        public void Tick(float dt)
        {
            Physics2D.SyncTransforms();
            // Snapshot existing effects so a newly emitted impact starts at zero,
            // just like a new object created during a real Unity Update frame.
            var effects=Effects;foreach(var cast in Casts)cast.Advance(dt);
            foreach(var effect in effects)if(effect!=null&&!effect.Finished)effect.Advance(dt);
            game.SkillVisual.Advance(dt);
            if(Time.timeScale>0&&!game.MenuOpen)visualClock+=dt;
            game.PlayerVisual.RefreshVisual(visualClock);
            foreach(var enemy in game.enemies)if(enemy!=null&&enemy.EnemyVisual!=null)enemy.EnemyVisual.TickVisual(dt,Vector2.zero);
        }
        public void Caption(string title,string subtitle)
        {
            var font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei","Arial"},44);
            AddLabel(title,origin+new Vector3(-5.1f,3.7f),font,.09f,new Color(.82f,.97f,1));
            AddLabel(subtitle,origin+new Vector3(-5.1f,2.93f),font,.058f,new Color(.64f,.83f,.9f));
        }
        void AddLabel(string value,Vector3 position,Font font,float size,Color color)
        {
            var node=new GameObject("Caption");node.transform.SetParent(root.transform);node.transform.position=position;
            var text=node.AddComponent<TextMesh>();text.font=font;text.fontSize=44;text.characterSize=size;text.text=value;text.color=color;text.anchor=TextAnchor.UpperLeft;
            var renderer=node.GetComponent<MeshRenderer>();renderer.sharedMaterial=font.material;renderer.sortingLayerName="GameObjects";renderer.sortingOrder=100;
        }
        public void Dispose(){if(root!=null)Object.DestroyImmediate(root);if(tuning!=null)Object.DestroyImmediate(tuning);}
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class RegrowthPrismSharkValidation
{
    const string Output = RegrowthPrismSharkSetup.Output;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static StringBuilder report;
    static int checks, failures;
    static void Set(object obj, string field, object value)
    {
        (obj.GetType().GetField(field, Flags) ?? obj.GetType().GetField("<" + field + ">k__BackingField", Flags)).SetValue(obj, value);
    }
    static void Check(bool passed, string message)
    {
        checks++; if (!passed) failures++;
        report.AppendLine((passed ? "PASS " : "FAIL ") + message);
    }
    static RegrowthGame Live()
    {
        var game = Object.FindObjectOfType<RegrowthGame>();
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || game == null || !game.PrismSharkEnabled)
            throw new InvalidOperationException("Run the installed Level, unpaused, before verifying the prism shark.");
        return game;
    }

    [MenuItem("Tools/Codex/Prism Shark/Verify Runtime")]
    public static void Verify()
    {
        var live = Live(); report = new StringBuilder("Prism cross-cut runtime checks - " + DateTime.UtcNow.ToString("o") + "\n");
        checks = failures = 0; float scale = Time.timeScale; var random = UnityEngine.Random.state;
        int health = live.Health, experience = live.Experience; Vector3 position = live.actor.position;
        int enemyCount = live.enemies.Count;
        try
        {
            Check(live.EliteTotal == 3 && live.enemies.Count(e => e != null && e.kind == 7) == 1, "Exactly one prism shark joins the three-elite roster");
            Check(new[] { 4, 5, 6 }.All(kind => live.enemies.Count(e => e != null && e.kind == kind) == 1), "Original charger, deep crab and whale still spawn once each");
            using (var f = new Fixture(live))
            {
                var g = f.game; var shark = f.shark; var cast = shark.PrismShark;
                Check(shark.health == 28 && !g.CanSwallowEnemy(shark) && shark.EnemyVisual.Art == live.enemyArt[7], "Prism elite has its own 28 HP art and cannot be instant-swallowed");
                Check(!cast.TryCast(), "Initial cooldown blocks immediate casting");
                f.Ready(); Check(cast.TryCast(), "Visible deep-water target starts the prism wind-up");
                f.Advance(.9f);
                Check(g.Health == 56 && cast.ActiveBeam == -1 && shark.EnemyVisual.CurrentPose == 1, "Wind-up visibly uses the charged pose and causes no damage");
                f.Advance(.27f);
                Check(g.Health == 54 && cast.ActiveBeam == 0 && cast.HitThisCast, "First visible cut deals two damage on the matching line");
                Check(shark.EnemyVisual.CurrentPose == 2, "The active cut uses the release pose");
                Set(g, "nextHit", 0f); f.Advance(.05f);
                Check(g.Health == 54, "A lingering beam cannot repeat damage even after the global invulnerability is cleared");
                f.Advance(.21f);
                Check(cast.ActiveBeam == -1 && shark.state == "二段预警", "A real no-damage interval separates the two cuts");
                Set(g, "nextHit", 0f); f.Advance(.22f);
                Check(cast.ActiveBeam == 1 && g.Health == 54, "Second cut is distinct but the same cast cannot double-hit a caught player");
                f.Advance(.25f);
                Check(shark.state == "折光虚弱" && shark.EnemyVisual.CurrentPose == 3 && cast.ActiveBeam == -1, "Exhausted pose opens a non-damaging counter window");
                int before = shark.health; shark.Hit(2, Vector2.zero, false, false);
                Check(shark.health == before - 2, "The elite remains vulnerable to player melee during recovery");
                f.Advance(1.4f);
                Check(!cast.Casting && !cast.TryCast(), "Recovery ends into a cooldown instead of immediately casting again");
            }
            using (var f = new Fixture(live))
            {
                f.Ready(); f.shark.PrismShark.TryCast(); var locked = f.shark.PrismShark.LockedTarget;
                f.game.actor.position += Vector3.up * 2.5f; f.Advance(1.2f);
                Check(f.shark.PrismShark.LockedTarget == locked && f.game.Health == 56, "Moving out of the fixed warning cross avoids the first cut; targeting never follows");
                f.Advance(.5f); Check(f.game.Health == 56, "The open space between rays also avoids the second cut");
            }
            using (var f = new Fixture(live))
            {
                f.Ready(); var cast = f.shark.PrismShark; cast.TryCast();
                Vector2 secondDirection = (cast.BeamEnd(1) - cast.BeamStart(1)).normalized;
                f.game.actor.position = cast.LockedTarget + secondDirection * 1.7f;
                f.Advance(1.2f); Check(f.game.Health == 56, "Standing only in the second lane avoids the first cut");
                f.Advance(.46f); Check(f.game.Health == 54, "The second line independently hits at its own visible release time");
            }
            using (var f = new Fixture(live))
            {
                var cast = f.shark.PrismShark; f.Ready(); cast.TryCast(); f.Advance(.4f);
                f.game.ToggleMenu(); float age = cast.Age;
                f.Advance(2); Check(cast.Age == age && f.game.Health == 56, "Menu freezes warning animation and damage together");
                f.game.ToggleMenu(); f.Advance(.78f); Check(f.game.Health == 54, "Unpausing resumes the pending cut once");
                Set(f.game, "Phase", RegrowthPhase.Dead); f.Advance(.1f);
                Check(!cast.Casting && f.MeshVertices == 0, "Player death clears all remaining hostile prism effects");
            }
            using (var f = new Fixture(live))
            {
                var cast = f.shark.PrismShark; f.Ready();
                f.game.GrantCamo(5); Check(!cast.TryCast(), "Camouflage prevents starting a prism cast");
                Set(f.game, "CamoUntil", 0f);
                Vector3 start = f.game.actor.position;
                f.game.actor.position += Vector3.left * 10;
                Check(!cast.TryCast(), "Targets outside the casting range cannot trigger it");
                f.game.actor.position = new Vector3(start.x, f.game.deepBoundaryY + 1);
                Check(!cast.TryCast(), "A player in shallow water cannot be selected");
                f.game.actor.position = start; cast.TryCast();
                f.game.actor.position = new Vector3(start.x, f.game.deepBoundaryY + 1); f.Advance(1.2f);
                Check(f.game.Health == 56, "Moving into shallow water also prevents damage from an already committed cast");
            }
            using (var f = new Fixture(live))
            {
                f.game.terrainLayers = 1 << 8;
                f.Wall((Vector2)f.game.actor.position + Vector2.right * 2.5f, new Vector2(.4f,3)); f.Ready();
                Check(!f.shark.PrismShark.TryCast(), "Terrain between shark and player blocks initial target acquisition");
            }
            using (var f = new Fixture(live))
            {
                f.game.terrainLayers = 1 << 8;
                Vector2 target = f.game.actor.position, ray = new Vector2(-1,-1).normalized;
                f.Wall(target + ray * 1.65f, new Vector2(.5f,.5f)); f.Ready();
                var cast = f.shark.PrismShark; Check(cast.TryCast(), "Off-axis wall leaves the target visible");
                Check(Vector2.Distance(target, cast.BeamEnd(0)) < 1.4f, "Both warning and damage ray end before the wall");
                f.game.actor.position = target + ray * 2.65f; f.Advance(1.2f);
                Check(f.game.Health == 56, "The clipped cut cannot damage a player sheltered behind terrain");
            }
            using (var f = new Fixture(live))
            {
                f.game.deepBoundaryY = f.game.actor.position.y + .5f; f.Ready(); var cast = f.shark.PrismShark; cast.TryCast();
                Check(Enumerable.Range(0, 2).All(i => cast.BeamStart(i).y + RegrowthPrismShark.BeamRadius < f.game.deepBoundaryY &&
                    cast.BeamEnd(i).y + RegrowthPrismShark.BeamRadius < f.game.deepBoundaryY), "The whole beam width is clipped below the shallow-water boundary");
            }
            using (var f = new Fixture(live))
            {
                f.Ready(); var cast = f.shark.PrismShark; cast.TryCast();
                Set(f.game, "Phase", RegrowthPhase.Won); f.Advance(.1f);
                Check(!cast.Casting && f.MeshVertices == 0, "Whale victory clears this elite's unfinished attacks");
            }
            using (var f = new Fixture(live))
            {
                f.Ready(); var cast = f.shark.PrismShark; cast.TryCast();
                f.shark.Defeat(false); cast.Tick(.1f);
                Check(f.game.ElitesDefeated == 1 && f.game.Phase == RegrowthPhase.Playing, "Prism defeat increments the elite counter and never triggers the whale victory");
                Check(!cast.Casting && f.MeshVertices == 0 && !f.game.enemies.Contains(f.shark), "Killing the caster cancels the pending cross and removes it from the roster");
                var nutrient = Resources.FindObjectsOfTypeAll<RegrowthNutrient>().Single(n =>
                    (RegrowthGame)typeof(RegrowthNutrient).GetField("game", Flags).GetValue(n) == f.game);
                Check((int)typeof(RegrowthNutrient).GetField("xp", Flags).GetValue(nutrient) == 20,
                    "The elite drops the existing single 20-XP nutrition reward");
                f.shark.Defeat(false); Check(f.game.ElitesDefeated == 1, "Repeated defeat cannot duplicate rewards or elite count");
            }
        }
        catch (Exception error) { failures++; report.AppendLine("FAIL " + error); }
        finally
        {
            Time.timeScale = scale; UnityEngine.Random.state = random;
            Check(live.Health == health && live.Experience == experience && live.actor.position == position && live.enemies.Count == enemyCount,
                "Live player progress, position and enemy roster are preserved");
            Check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o != null && o.name == "Isolated prism shark checks"), "No test actors remain in the level");
            report.AppendLine("Checks=" + checks + "; failures=" + failures);
            File.WriteAllText(Output + "runtime-validation.txt", report.ToString());
        }
        if (failures != 0) throw new InvalidOperationException("Prism runtime verification failed; see " + Output + "runtime-validation.txt");
    }

    [MenuItem("Tools/Codex/Prism Shark/Capture Skill")]
    public static void Capture()
    {
        var live = Live(); float scale = Time.timeScale; var random = UnityEngine.Random.state;
        var prior = RenderTexture.active;
        const int width = 1120, height = 640, frames = 120, fps = 30;
        var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32); rt.filterMode = FilterMode.Point;
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
        var sheet = new Texture2D(width * 2, height * 2, TextureFormat.RGBA32, false);
        try
        {
            Directory.CreateDirectory(Output + "skill-frames");
            using (var f = new Fixture(live))
            {
                var game = f.game; var cast = f.shark.PrismShark;
                Vector3 origin = game.actor.position;
                var camera = game.gameCamera;
                camera.transform.position = origin + new Vector3(2.2f,0,-10); camera.orthographicSize = 4.2f;
                camera.aspect = width / (float)height; camera.targetTexture = rt;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.018f,.065f,.11f);
                camera.allowHDR = camera.allowMSAA = false;
                var label = new GameObject("Skill phase caption"); label.transform.SetParent(f.root.transform);
                label.transform.position = origin + new Vector3(2.2f,3.45f,-.5f);
                var caption = label.AddComponent<TextMesh>(); caption.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                caption.fontSize = 40; caption.characterSize = .095f; caption.anchor = TextAnchor.MiddleCenter;
                caption.color = new Color(.69f,.93f,1);
                label.GetComponent<MeshRenderer>().sharedMaterial = caption.font.material;
                int[] sampleFrames = { 28, 39, 55, 79 };
                for (int frame = 0; frame < frames; frame++)
                {
                    if (frame == 5) { f.Ready(); cast.TryCast(); }
                    float age = cast.Age;
                    if (cast.Casting && age > .4f && age < 1.1f) game.actor.position = origin + Vector3.up * Mathf.Lerp(0,2.5f,(age-.4f)/.7f);
                    if (age >= RegrowthPrismShark.RecoveryStarts && age < 2.7f)
                        game.actor.position = Vector3.Lerp(origin + Vector3.up * 2.5f, f.shark.transform.position + Vector3.left * 1.7f,
                            (age - RegrowthPrismShark.RecoveryStarts) / .8f);
                    if (frame == 84) game.Bite();
                    if (game.MeleeAttack != null) game.MeleeAttack.Advance(1f/fps);
                    f.Advance(1f/fps);
                    game.PlayerVisual.RefreshVisual(Time.time + frame/(float)fps);
                    caption.text = !cast.Casting ? "PRISM SHARK / TWO-BEAT CROSS CUT" : cast.ActiveBeam == 0 ? "FIRST CUT" :
                        cast.ActiveBeam == 1 ? "SECOND CUT" : cast.Age >= RegrowthPrismShark.RecoveryStarts ? "RECOVERY / COUNTER WINDOW" :
                        cast.Age < RegrowthPrismShark.Windup ? "LOCKED CROSS / STEP INTO THE GAPS" : "SECOND CUT INCOMING";
                    camera.Render(); RenderTexture.active = rt; image.ReadPixels(new Rect(0,0,width,height),0,0); image.Apply();
                    File.WriteAllBytes(Output + "skill-frames/frame-" + frame.ToString("D4") + ".png", image.EncodeToPNG());
                    int cell = Array.IndexOf(sampleFrames,frame);
                    if (cell >= 0) sheet.SetPixels((cell%2)*width,(1-cell/2)*height,width,height,image.GetPixels());
                }
                sheet.Apply(); File.WriteAllBytes(Output + "skill-sequence.png",sheet.EncodeToPNG());
            }
            CaptureEncounter(live, rt, image, width, height);
        }
        finally
        {
            RenderTexture.active = prior; RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image); Object.DestroyImmediate(sheet); Time.timeScale = scale; UnityEngine.Random.state = random;
        }
    }

    static void CaptureEncounter(RegrowthGame game, RenderTexture rt, Texture2D image, int width, int height)
    {
        var shark = game.enemies.First(e => e != null && e.kind == 7);
        var camera = game.gameCamera; Vector3 position = camera.transform.position;
        float size = camera.orthographicSize; var target = camera.targetTexture;
        try
        {
            camera.transform.position = shark.transform.position + new Vector3(0,0,-10); camera.orthographicSize = 5.5f; camera.targetTexture = rt;
            camera.Render(); RenderTexture.active = rt; image.ReadPixels(new Rect(0,0,width,height),0,0); image.Apply();
            File.WriteAllBytes(Output + "installed-encounter.png",image.EncodeToPNG());
        }
        finally { camera.transform.position = position; camera.orthographicSize = size; camera.targetTexture = target; }
    }

    sealed class Fixture : IDisposable
    {
        public readonly GameObject root;
        public readonly RegrowthGame game;
        public readonly RegrowthEnemy shark;
        readonly RegrowthTuning tuning;
        public int MeshVertices { get { return shark.GetComponentsInChildren<RegrowthSkillMesh>(true).Where(m=>m.name=="Prism cross-cut pixels").Sum(m=>m.VertexCount); } }
        public Fixture(RegrowthGame live)
        {
            root = new GameObject("Isolated prism shark checks") { hideFlags = HideFlags.HideAndDontSave };
            var logic = new GameObject("Inactive isolated game"); logic.transform.SetParent(root.transform); logic.SetActive(false);
            game = logic.AddComponent<RegrowthGame>(); game.enabled = false;
            tuning = Object.Instantiate(live.tuning); tuning.shallowPopulation = tuning.deepPopulation = 0;
            game.tuning = tuning; game.playerArt = live.playerArt; game.bodySprite = live.bodySprite;
            game.fishSprites = live.fishSprites; game.enemyArt = live.enemyArt; game.swimFrames = live.swimFrames;
            game.terrainLayers = 0; game.world = new Rect(9900,9900,200,200); game.deepBoundaryY = 10008;
            var actor = new GameObject("Probe octopus"); actor.transform.SetParent(root.transform); actor.transform.position = new Vector3(10000,10000);
            var body = actor.AddComponent<SpriteRenderer>(); body.sortingLayerName = "GameObjects"; body.sortingOrder = 10; game.actor = actor.transform;
            var camera = new GameObject("Probe camera"); camera.transform.SetParent(root.transform); game.gameCamera = camera.AddComponent<Camera>();
            game.gameCamera.enabled = false; game.gameCamera.orthographic = true;
            typeof(RegrowthGame).GetMethod("Awake",Flags).Invoke(game,null);
            foreach(var enemy in game.enemies.ToArray()) Object.DestroyImmediate(enemy.gameObject); game.enemies.Clear();
            for(int i=0;i<8;i++){game.unlocked[i]=game.intact[i]=true;game.abilities[i]=i;game.regrewAt[i]=Time.time-5;}
            Set(game,"Health",56);Set(game,"UnlockedCount",8);
            game.PlayerVisual.RefreshVisual(Time.time);
            shark = game.SpawnEnemy(7,(Vector2)game.actor.position+Vector2.right*5);
            shark.transform.SetParent(root.transform,true); shark.enabled=false;
            Physics2D.SyncTransforms();
        }
        public void Ready(){Set(shark.PrismShark,"cooldown",0f);}
        public void Advance(float seconds)
        {
            // Small deterministic steps also verify sustained active frames.
            while(seconds>.00001f){float step=Mathf.Min(1f/120,seconds);Physics2D.SyncTransforms();shark.PrismShark.Tick(step);seconds-=step;}
        }
        public void Wall(Vector2 position, Vector2 size)
        {
            var wall=new GameObject("Prism occlusion wall");wall.transform.SetParent(root.transform);wall.transform.position=position;
            wall.layer=8;wall.AddComponent<BoxCollider2D>().size=size;Physics2D.SyncTransforms();
        }
        public void Dispose()
        {
            foreach(var nutrient in Resources.FindObjectsOfTypeAll<RegrowthNutrient>())
                if(nutrient!=null&&(RegrowthGame)typeof(RegrowthNutrient).GetField("game",Flags).GetValue(nutrient)==game) Object.DestroyImmediate(nutrient.gameObject);
            if(root!=null)Object.DestroyImmediate(root);Object.DestroyImmediate(tuning);
        }
    }
}
#endif

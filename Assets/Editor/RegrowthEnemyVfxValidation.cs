#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class RegrowthEnemyVfxValidation
{
    const string Output = "ArtDirection/enemy-windup-v03/";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static StringBuilder report;
    static int checks, failures;
    static void Set(object target, string field, object value)
    {
        (target.GetType().GetField(field, Flags) ?? target.GetType().GetField("<" + field + ">k__BackingField", Flags)).SetValue(target, value);
    }
    static void Call(object target, string name) { target.GetType().GetMethod(name, Flags).Invoke(target, null); }
    static void Check(bool passed, string message)
    {
        checks++; if (!passed) failures++;
        report.AppendLine((passed ? "PASS " : "FAIL ") + message);
    }
    static RegrowthGame Live()
    {
        var game = Object.FindObjectOfType<RegrowthGame>();
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || game == null)
            throw new InvalidOperationException("Start the Level before checking enemy effects.");
        return game;
    }
    static Mesh Mesh(RegrowthEnemy enemy)
    {
        return enemy.transform.Find("Enemy skill pixel accents").GetComponent<MeshFilter>().sharedMesh;
    }
    static void Pose(RegrowthEnemy enemy, string state, float elapsed, float remaining)
    {
        enemy.state = state; Set(enemy, "stateUntil", Time.time + remaining);
        Set(enemy.EnemyVisual, "previousState", state); Set(enemy.EnemyVisual, "stateStarted", Time.time - elapsed);
        enemy.EnemyVisual.TickVisual(1f / 24, Vector2.zero);
    }
    static RegrowthEnemy Spawn(RegrowthSkillAcquisitionValidation.Fixture f, int kind)
    {
        var g = f.game; g.deepBoundaryY = g.actor.position.y + 50;
        var e = g.SpawnEnemy(kind, (Vector2)g.actor.position + Vector2.right * 5);
        e.transform.SetParent(f.root.transform, true); e.enabled = false;
        g.bossPosition = e.transform.position;
        Set(e, "committedDirection", Vector2.right); Set(e, "attackCenter", (Vector2)e.transform.position);
        e.EnemyVisual.FaceToward(Vector2.left);
        Physics2D.SyncTransforms(); return e;
    }
    static RegrowthBubble[] OwnWaves(RegrowthSkillAcquisitionValidation.Fixture f)
    {
        var waves = Resources.FindObjectsOfTypeAll<RegrowthBubble>().Where(b => b != null &&
            ReferenceEquals(typeof(RegrowthBubble).GetField("game", Flags).GetValue(b), f.game)).ToArray();
        foreach (var b in waves) { b.transform.SetParent(f.root.transform, true); b.enabled = false; }
        return waves;
    }
    static bool PixelAligned(Mesh mesh)
    {
        return mesh.vertices.All(v => Mathf.Abs(v.x / RegrowthSkillMesh.Pixel - Mathf.Round(v.x / RegrowthSkillMesh.Pixel)) < .002f &&
                                     Mathf.Abs(v.y / RegrowthSkillMesh.Pixel - Mathf.Round(v.y / RegrowthSkillMesh.Pixel)) < .002f);
    }

    static void CheckRenderedTint(RegrowthSkillAcquisitionValidation.Fixture f, RegrowthEnemy enemy)
    {
        var camera = f.game.gameCamera;
        var rt = RenderTexture.GetTemporary(320,180,24,RenderTextureFormat.ARGB32);
        var image = new Texture2D(320,180,TextureFormat.RGBA32,false);
        var previous = RenderTexture.active;
        var body = enemy.EnemyVisual.BodyRenderer;
        var properties = new MaterialPropertyBlock(); body.GetPropertyBlock(properties);
        float amount = properties.GetFloat("_WarningAmount");
        try
        {
            camera.targetTexture=rt; camera.aspect=320f/180;
            camera.transform.position=enemy.transform.position+Vector3.back*10;
            camera.orthographicSize=3; camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.018f,.065f,.11f); camera.allowHDR=camera.allowMSAA=false;
            properties.SetFloat("_WarningAmount",0);body.SetPropertyBlock(properties);
            camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,320,180),0,0);image.Apply();
            var normal=image.GetPixels();
            properties.SetFloat("_WarningAmount",amount);body.SetPropertyBlock(properties);
            camera.Render();image.ReadPixels(new Rect(0,0,320,180),0,0);image.Apply();
            var warning=image.GetPixels();
            Func<Color,bool> red=c=>c.r>.32f&&c.r>c.g*1.25f&&c.r>c.b*1.15f;
            Check(warning.Count(red)>normal.Count(red)+100,"Rendered blue monster visibly turns red during windup");
            Color background=normal[0];int clear=0;bool unchanged=true;
            for(int i=0;i<normal.Length;i++)
            {
                if(Mathf.Abs(normal[i].r-background.r)+Mathf.Abs(normal[i].g-background.g)+Mathf.Abs(normal[i].b-background.b)>.012f)continue;
                clear++;
                if(Mathf.Abs(normal[i].r-warning[i].r)+Mathf.Abs(normal[i].g-warning[i].g)+Mathf.Abs(normal[i].b-warning[i].b)>.012f)unchanged=false;
            }
            Check(clear>1000&&unchanged,"Warning preserves every transparent canvas pixel; it creates no filled sprite rectangle");
            Directory.CreateDirectory(Output);File.WriteAllBytes(Output+"red-warning-render-check.png",image.EncodeToPNG());
        }
        finally
        {
            properties.SetFloat("_WarningAmount",amount);body.SetPropertyBlock(properties);
            camera.targetTexture=null;RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(image);
        }
    }

    [MenuItem("Tools/Codex/Enemy Effects/Verify Runtime")]
    public static void Verify()
    {
        var live = Live(); var random = UnityEngine.Random.state; float scale = Time.timeScale;
        int hp = live.Health, xp = live.Experience, score = live.Score, enemyCount = live.enemies.Count;
        Vector3 actorPosition = live.actor.position;
        report = new StringBuilder("Enemy skill VFX verification - " + DateTime.UtcNow.ToString("o") + "\n");
        checks = failures = 0;
        try
        {
            using (var f = new RegrowthSkillAcquisitionValidation.Fixture(live, 191))
            {
                f.GrowAll(); var g = f.game; var charge = Spawn(f, 4);
                int initialHealth = g.Health;
                var shape = charge.BodyCollider as CapsuleCollider2D; Vector2 size = shape.size;
                Pose(charge, "蓄力", .45f, .45f);
                Check(charge.EnemyVisual.CurrentPose == 1 && charge.EnemyVisual.WarningIntensity > .15f && Mesh(charge).vertexCount > 0,
                    "Charger anticipation combines the authored pose, red sprite pulse and pixel charging accents");
                Check(!charge.EnemyVisual.TelegraphVisible && charge.GetComponentsInChildren<LineRenderer>().All(l=>!l.enabled),
                    "Charger no longer draws a rectangular lane or path arrows");
                Check(charge.EnemyVisual.BodyRenderer.sharedMaterial.shader.isSupported &&
                    charge.EnemyVisual.BodyRenderer.sharedMaterial.shader.name=="Regrowth/Enemy Windup", "Windup tint uses a supported alpha-preserving sprite shader");
                Check(charge.EnemyVisual.BodyRenderer.sharedMaterial.GetColor("_WarningColor").r>.9f,
                    "Copying the original sprite material retains the intended red warning color");
                Pose(charge,"蓄力",0,.9f);float early=charge.EnemyVisual.WarningIntensity;
                Pose(charge,"蓄力",.76f,.14f);
                Check(charge.EnemyVisual.WarningIntensity>early,"Red warning becomes stronger toward the end of the windup");
                CheckRenderedTint(f,charge);
                float tint=charge.EnemyVisual.WarningIntensity;
                Time.timeScale=0;charge.EnemyVisual.TickVisual(.5f,Vector2.zero);
                Check(charge.EnemyVisual.WarningIntensity==tint,"Pause freezes the red windup cue");Time.timeScale=1;
                var peer=Spawn(f,4);Pose(peer,"游弋",0,0);
                Check(peer.EnemyVisual.WarningIntensity==0,"One monster's warning does not tint an idle peer");
                var ordinary=Spawn(f,0);Pose(ordinary,"游弋",0,0);
                Check(ordinary.EnemyVisual.WarningIntensity==0&&ordinary.EnemyVisual.BodyRenderer.sharedMaterial==ordinary.EnemyVisual.Art.material,
                    "Passive marine creatures retain their original material and palette");
                Check(PixelAligned(Mesh(charge)), "Charger accent geometry snaps to the pixel grid");
                Pose(charge, "冲锋", .1f, .7f);
                Check(charge.EnemyVisual.WarningIntensity==0,"Charge release immediately ends the red anticipation tint");
                charge.transform.position += Vector3.right * .8f; Physics2D.SyncTransforms(); Pose(charge, "冲锋", .2f, .6f);
                var wakeMesh = Mesh(charge); var rear = charge.BodyCollider.bounds.min.x;
                Check(wakeMesh.vertices.Any(v => charge.transform.TransformPoint(v).x < rear - .3f), "Charge wake remains behind the moving collider instead of being attached to the torso");
                Pose(charge, "撞墙眩晕", .25f, 1.55f);
                var splash = charge.EnemyVisual.SkillVfx.LastBurst;
                Check(splash != null && splash.Kind == RegrowthEnemyBurstKind.ChargeImpact && splash.VertexCount > 0 && charge.EnemyVisual.CurrentPose == 3,
                    "Collision transitions into a world-space splash and orbiting stun stars");
                Vector3 splashPosition = splash.transform.position; charge.transform.position += Vector3.left;
                Check(splash.transform.position == splashPosition, "Impact remains at the collision location when its attacker moves");
                Time.timeScale = 0; float age = splash.Age;
                splash.Advance(.2f); int beforeVertices = charge.EnemyVisual.SkillVfx.VertexCount;
                charge.EnemyVisual.TickVisual(.5f, Vector2.right);
                Check(splash.Age == age && charge.EnemyVisual.SkillVfx.VertexCount == beforeVertices, "Pause freezes detached impacts and attached warning animation");
                Time.timeScale = 1; splash.Advance(.2f);
                Check(splash.Age > age && splash.VertexCount > 0, "Unpause resumes the same impact");
                splash.Advance(.65f); Check(splash.VertexCount == 0, "Impact clears its mesh at the end of its 0.65-second lifetime");
                Check(shape.size == size && g.Health == initialHealth && charge.GetComponentsInChildren<Collider2D>().Length == 1,
                    "Charger VFX adds no hitboxes and changes neither body size nor player health");
                g.terrainLayers = 1 << 8;
                var wall = new GameObject("VFX warning clip wall"); wall.transform.SetParent(f.root.transform);
                wall.transform.position = charge.transform.position + Vector3.right * 4;
                wall.layer = 8; wall.AddComponent<BoxCollider2D>().size = new Vector2(.4f, 4); Physics2D.SyncTransforms();
                Pose(charge, "蓄力", .4f, .5f);
                Check(charge.EnemyVisual.WarningIntensity>.15f&&charge.GetComponentsInChildren<LineRenderer>().All(l=>!l.enabled),
                    "Terrain does not restore the removed rectangle; the monster itself remains the windup cue");
                Set(g, "Phase", RegrowthPhase.Dead); Call(charge.EnemyVisual, "LateUpdate");
                Check(charge.EnemyVisual.SkillVfx.VertexCount == 0 && !charge.EnemyVisual.TelegraphVisible && charge.EnemyVisual.WarningIntensity==0,
                    "Death clears the charger's pending warning, including during a paused end screen");
            }
            using (var f = new RegrowthSkillAcquisitionValidation.Fixture(live, 192))
            {
                f.GrowAll(); var g = f.game; var crab = Spawn(f, 5); var center = crab.AttackCenter;
                Pose(crab, "巨蟹预警", .6f, .6f);
                Check(crab.EnemyVisual.WarningIntensity>.15f,"Crab turns red while raising its claws");
                Check(crab.EnemyVisual.CurrentPose == 1 && Mesh(crab).vertexCount > 0 && PixelAligned(Mesh(crab)),
                    "Crab raises its claws over an amber pixel warning with a closing countdown ring");
                var border = crab.GetComponentsInChildren<LineRenderer>().First(l => l.enabled);
                Check(Enumerable.Range(0, border.positionCount).All(i => Mathf.Abs(Vector2.Distance(border.GetPosition(i), center) - 3) < .015f),
                    "Crab warning border uses the real three-unit slam radius and committed center");
                g.actor.position = center + Vector2.right * 2.5f; Physics2D.SyncTransforms();
                int health = g.Health; Set(crab, "stateUntil", Time.time - .01f); Call(crab, "Update");
                var slam = crab.EnemyVisual.SkillVfx.LastBurst;
                Check(crab.state == "恢复" && g.Health == health - g.tuning.slowEliteDamage && slam != null && slam.Kind == RegrowthEnemyBurstKind.CrabSlam,
                    "The existing slam damage and pixel shockwave start on the same actual AI transition");
                Check((Vector2)slam.transform.position == center && crab.EnemyVisual.CurrentPose == 2, "Slam water/debris and release pose use the warning's fixed center");
                slam.Advance(.18f); Check(slam.VertexCount > 0 && slam.GetComponentsInChildren<Collider2D>().Length == 0,
                    "Expanding slam splashes remain cosmetic and cannot apply a second hit");
                Pose(crab, "恢复", .8f, .5f);
                Check(crab.EnemyVisual.CurrentPose == 3 && crab.EnemyVisual.SkillVfx.VertexCount == 0 && crab.EnemyVisual.WarningIntensity==0,
                    "Crab's recovery window restores its normal palette after the strike");
                crab.Hit(1, Vector2.zero, false);
                Check(f.root.GetComponentsInChildren<RegrowthSkillEffect>(true).Any(effect => effect.Kind == RegrowthSkillEffectKind.Impact &&
                    Mathf.Abs(effect.Lifetime - .3f) < .001f), "Elite hit feedback uses the document's 0.3-second blue splash");
                Set(g, "Phase", RegrowthPhase.Won); slam.Advance(0);
                Check(slam.VertexCount == 0, "Winning the encounter clears detached impacts");
            }
            using (var f = new RegrowthSkillAcquisitionValidation.Fixture(live, 193))
            {
                f.GrowAll(); var g = f.game; var whale = Spawn(f, 6);
                Pose(whale, "巨浪预警", .7f, .5f);
                Check(whale.EnemyVisual.WarningIntensity>.15f,"Whale wave anticipation tints the boss red");
                Check(whale.EnemyVisual.CurrentPose == 1 && Mesh(whale).vertexCount > 0 && PixelAligned(Mesh(whale)),
                    "Whale wave windup has three white pixel crests and fixed escape-lane markers");
                var arcs = whale.GetComponentsInChildren<LineRenderer>().Where(l => l.enabled).ToArray();
                Check(arcs.Length == 3 && arcs.All(l => l.positionCount == 16), "Wave warning leaves three gaps rather than drawing an unbroken danger circle");
                Set(whale, "stateUntil", Time.time - .01f); Call(whale, "Update"); var waves = OwnWaves(f);
                Check(waves.Length == 18 && whale.state == "恢复", "Existing whale AI emits 18 projectiles after the warning");
                bool lanes = waves.All(b => { var direction = (Vector2)typeof(RegrowthBubble).GetField("direction", Flags).GetValue(b);
                    int lane = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, 360) / 15) % 24;
                    return lane % 8 >= 2; });
                Check(lanes, "All actual projectiles avoid the six skipped lanes shown by the warning");
                Check(waves.All(b => Mathf.Abs(b.GetComponent<CircleCollider2D>().radius - .38f) < .001f &&
                    b.GetComponentInChildren<RegrowthSkillEffect>().Radius == .38f), "White foam retains the original 0.38-unit projectile footprint");
                var waveMesh = waves[0].GetComponentInChildren<MeshFilter>().sharedMesh;
                Check(PixelAligned(waveMesh) && waveMesh.colors.Any(c => c.r > .85f && c.g > .95f && c.a > .8f),
                    "Wave projectiles visibly contain white pixel foam crests");
                Pose(whale, "巨口预警", .7f, .6f); var mouth = whale.EnemyVisual.MouthWorldPosition;
                Check(whale.EnemyVisual.WarningIntensity>.15f,"Whale maw anticipation also tints the boss red");
                var mawBorder = whale.GetComponentsInChildren<LineRenderer>().First(l => l.enabled && l.positionCount > 40);
                Check(Enumerable.Range(0, mawBorder.positionCount).All(i => Mathf.Abs(Vector2.Distance(mawBorder.GetPosition(i), mouth) - 9) < .025f),
                    "Maw warning is centered on the actual mouth and nine-unit suction radius");
                Pose(whale, "深渊巨口", .7f, 2.3f); var maw = Mesh(whale);
                Check(whale.EnemyVisual.WarningIntensity==0,"Active suction restores the normal palette and shows its actual vortex");
                Check(maw.colors.Any(c => c.r < .02f && c.g < .02f && c.a > .85f) && maw.colors.Any(c => c.b > .9f && c.a > .15f),
                    "Active maw combines a black mouth vortex with visible inward water strands");
                Check(maw.vertices.All(v => Vector2.Distance(whale.transform.TransformPoint(v), mouth) < 9.05f),
                    "Suction particles stay within the existing nine-unit range");
                Pose(whale, "蓄力", 1, .8f);
                Check(whale.EnemyVisual.WarningIntensity>.15f&&!whale.EnemyVisual.TelegraphVisible,"Whale charge uses red anticipation without a rectangular lane");
                Pose(whale, "冲锋", .25f, .85f);
                Check(whale.EnemyVisual.CurrentPose == 3 && Mesh(whale).colors.Any(c => c.r > .85f && c.g > .95f),
                    "Whale charge uses a white conical bow wave distinct from the charger's red anticipation");
                Pose(whale, "恢复", .02f, .98f); var impact = whale.EnemyVisual.SkillVfx.LastBurst;
                Check(impact != null && impact.Kind == RegrowthEnemyBurstKind.WhaleImpact, "Whale charge finishes with the large terminal water splash");
                Set(g, "Phase", RegrowthPhase.Won); Call(whale.EnemyVisual, "LateUpdate");
                foreach (var b in waves) b.GetComponentInChildren<RegrowthSkillEffect>().Advance(0);
                Check(whale.EnemyVisual.SkillVfx.VertexCount == 0 && !whale.EnemyVisual.TelegraphVisible &&
                    waves.All(b => b.GetComponentInChildren<RegrowthSkillEffect>().VertexCount == 0), "Victory clears whale telegraphs, vortex and all lingering wave meshes");
            }
            using (var f = new RegrowthSkillAcquisitionValidation.Fixture(live, 194))
            {
                f.GrowAll(); var g = f.game; var shark = Spawn(f, 7); var cast = shark.PrismShark;
                Set(cast, "cooldown", 0f); Check(cast.TryCast(), "Prism hunter starts its existing unique cross-cut");
                cast.Tick(.5f); Vector2 target = cast.LockedTarget; int health = g.Health;
                g.actor.position += Vector3.up * 3; Physics2D.SyncTransforms();
                Check(Mesh(shark).vertexCount == 0 && shark.EnemyVisual.WarningIntensity>.15f, "Prism anticipation uses the red monster cue and removes its target-box brackets");
                cast.Tick(.7f); Check(cast.ActiveBeam == 0 && Mesh(shark).colors.Any(c => c.r > .9f && c.g < .6f) && shark.EnemyVisual.WarningIntensity==0,
                    "First cut gets magenta fracture sparks and ends its red anticipation");
                cast.Tick(.3f); Check(cast.ActiveBeam == -1 && shark.state == "二段预警" && shark.EnemyVisual.WarningIntensity>.15f,
                    "The dodge interval remains free of damaging blades and flashes red before the second cut");
                cast.Tick(.17f); Check(cast.ActiveBeam == 1 && Mesh(shark).colors.Any(c => c.r < .4f && c.g > .9f), "Second cut gets separate cyan fracture sparks");
                Check(cast.LockedTarget == target && g.Health == health, "Prism VFX does not move the committed target or damage a player who dodged");
                cast.Tick(.3f); Check(cast.ActiveBeam == -1 && shark.state == "折光虚弱" && Mesh(shark).vertexCount > 0,
                    "Recovery has falling light fragments during the existing 1.4-second counter window");
                cast.Cancel(); Check(shark.GetComponentsInChildren<RegrowthSkillMesh>().All(m => m.VertexCount == 0) && shark.EnemyVisual.WarningIntensity==0,
                    "Cancel clears both original blades and their new accent meshes immediately");
                Check(shark.GetComponentsInChildren<Collider2D>().Length == 1, "Prism accents do not introduce any extra damage colliders");
            }
        }
        catch (Exception error) { failures++; report.AppendLine("FAIL " + error); }
        finally
        {
            UnityEngine.Random.state = random; Time.timeScale = scale;
            Check(live.Health == hp && live.Experience == xp && live.Score == score && live.actor.position == actorPosition && live.enemies.Count == enemyCount,
                "Verification preserves the live player's progress and enemy roster");
            Check(!Resources.FindObjectsOfTypeAll<GameObject>().Any(o => o != null && Enumerable.Range(191,4).Any(i => o.name == "Skill acquisition fixture " + i)),
                "Temporary verification actors, projectiles and bursts are disposed");
            report.AppendLine(checks + " checks; " + failures + " failures");
            Directory.CreateDirectory(Output); File.WriteAllText(Output + "validation.txt", report.ToString());
        }
        if (failures != 0) throw new InvalidOperationException("Enemy VFX validation failed; see " + Output + "validation.txt");
    }

    [MenuItem("Tools/Codex/Enemy Effects/Capture Sequences")]
    public static void Capture()
    {
        var live = Live(); float scale = Time.timeScale; var random = UnityEngine.Random.state;
        var previous = RenderTexture.active;
        const int width = 800, height = 450, fps = 24;
        var rt = RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32); rt.filterMode = FilterMode.Point;
        var image = new Texture2D(width,height,TextureFormat.RGBA32,false);
        var sheet = new Texture2D(width*2,height*4,TextureFormat.RGBA32,false);
        int cell = 0;
        try
        {
            Directory.CreateDirectory(Output + "frames");
            for (int sequence = 0; sequence < 6; sequence++)
            {
                using (var f = new RegrowthSkillAcquisitionValidation.Fixture(live, 201 + sequence))
                {
                    f.GrowAll(); var g=f.game;
                    foreach(var effect in f.root.GetComponentsInChildren<RegrowthSkillEffect>(true))effect.Stop();
                    int kind=sequence==0?4:sequence==1?5:sequence==2?7:6;
                    var e=Spawn(f,kind); Vector3 start=e.transform.position;
                    var camera=g.gameCamera; camera.targetTexture=rt; camera.aspect=width/(float)height;
                    camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.018f,.065f,.11f);
                    camera.allowHDR=camera.allowMSAA=false;
                    float duration=sequence==0?3.4f:sequence==1?2.8f:sequence==2?3.4f:sequence==3?2.4f:sequence==4?3.7f:3.6f;
                    float size=sequence==0?6.2f:sequence==1?4.5f:sequence==2?4.8f:sequence==3?8.5f:sequence==4?10.3f:6.4f;
                    Vector3 focus=sequence==0?start+Vector3.right*4:sequence==2?start+Vector3.left*2.5f:
                        sequence==4?(Vector3)e.EnemyVisual.MouthWorldPosition:sequence==5?start+Vector3.right*3.7f:start;
                    camera.orthographicSize=size; camera.transform.position=focus+Vector3.back*10;
                    g.actor.position=start+new Vector3(sequence==2?-5:sequence==4?-4:0,sequence==2?0:sequence==4?-2:2.5f);
                    Physics2D.SyncTransforms();
                    var captionNode=new GameObject("Enemy VFX preview caption"); captionNode.transform.SetParent(f.root.transform);
                    captionNode.transform.position=focus+Vector3.up*(size-.6f);
                    var caption=captionNode.AddComponent<TextMesh>(); caption.font=Resources.GetBuiltinResource<Font>("Arial.ttf");
                    caption.fontSize=40; caption.characterSize=size*.018f; caption.anchor=TextAnchor.MiddleCenter;
                    caption.color=new Color(.77f,.95f,1); captionNode.GetComponent<MeshRenderer>().sharedMaterial=caption.font.material;
                    string label=sequence==0?"CHARGER":sequence==1?"ABYSSAL CRAB":sequence==2?"PRISM HUNTER":sequence==3?"WHALE / TIDAL WAVE":sequence==4?"WHALE / ABYSSAL MAW":"WHALE / CHARGE";
                    string folder=Output+"frames/"+new[]{"charger","crab","prism","wave","maw","whale-charge"}[sequence]; Directory.CreateDirectory(folder);
                    RegrowthBubble[] waves=null;
                    if(sequence==2){Set(e.PrismShark,"cooldown",0f);e.PrismShark.TryCast();}
                    float[] samples=sequence==0?new[]{.5f,2f}:sequence==1?new[]{1.35f}:sequence==2?new[]{1.7f}:sequence==3?new[]{1.8f}:sequence==4?new[]{2.1f}:new[]{1.0f,3.1f};
                    int sample=0;
                    for(int frame=0;frame<Mathf.CeilToInt(duration*fps);frame++)
                    {
                        float t=frame/(float)fps;
                        if(sequence==0)
                        {
                            e.transform.position=start+Vector3.right*(12*Mathf.Clamp(t-.9f,0,.8f)); Physics2D.SyncTransforms();
                            Pose(e,t<.9f?"蓄力":t<1.7f?"冲锋":"撞墙眩晕",t<.9f?t:t<1.7f?t-.9f:t-1.7f,t<.9f?.9f-t:t<1.7f?1.7f-t:3.5f-t);
                        }
                        else if(sequence==1) Pose(e,t<1.2f?"巨蟹预警":"恢复",t<1.2f?t:t-1.2f,t<1.2f?1.2f-t:2.5f-t);
                        else if(sequence==2)
                        {
                            if(t>.4f)g.actor.position=start+Vector3.left*5+Vector3.up*Mathf.Clamp01((t-.4f)/.65f)*2.5f;
                            Physics2D.SyncTransforms(); e.PrismShark.Tick(1f/fps);
                        }
                        else if(sequence==3)
                        {
                            Pose(e,t<1.2f?"巨浪预警":"恢复",t<1.2f?t:t-1.2f,t<1.2f?1.2f-t:2.2f-t);
                            if(t>=1.2f)
                            {
                                if(waves==null){Call(e,"ShootRing");waves=OwnWaves(f);}
                                foreach(var b in waves)
                                {
                                    var d=(Vector2)typeof(RegrowthBubble).GetField("direction",Flags).GetValue(b);
                                    b.transform.position=start+(Vector3)(d*6*(t-1.2f));
                                    b.GetComponentInChildren<RegrowthSkillEffect>().Advance(1f/fps);
                                }
                            }
                        }
                        else if(sequence==4) Pose(e,t<1.3f?"巨口预警":"深渊巨口",t<1.3f?t:t-1.3f,t<1.3f?1.3f-t:4.3f-t);
                        else
                        {
                            e.transform.position=start+Vector3.right*(7*Mathf.Clamp(t-1.8f,0,1.1f));Physics2D.SyncTransforms();
                            Pose(e,t<1.8f?"蓄力":t<2.9f?"冲锋":"恢复",t<1.8f?t:t<2.9f?t-1.8f:t-2.9f,t<1.8f?1.8f-t:t<2.9f?2.9f-t:3.9f-t);
                        }
                        var burst=e.EnemyVisual.SkillVfx.LastBurst; if(burst!=null)burst.Advance(1f/fps);
                        g.PlayerVisual.RefreshVisual(Time.time+frame/(float)fps);
                        caption.text=label+"  /  "+RegrowthLocalization.TranslateKnown(e.state);
                        camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();
                        File.WriteAllBytes(folder+"/frame-"+frame.ToString("D4")+".png",image.EncodeToPNG());
                        if(sample<samples.Length&&t>=samples[sample])
                        {
                            sheet.SetPixels((cell%2)*width,(3-cell/2)*height,width,height,image.GetPixels());
                            File.WriteAllBytes(Output+new[]{"charger","crab","prism","wave","maw","whale-charge"}[sequence]+"-"+sample+".png",image.EncodeToPNG());
                            cell++;sample++;
                        }
                    }
                }
            }
            sheet.Apply();File.WriteAllBytes(Output+"effects-overview.png",sheet.EncodeToPNG());
            File.WriteAllText(Output+"capture.txt","PASS: six rendered Unity sequences at 800x450, 24 fps; eight sampled stages. Gameplay, art and global random/time state preserved.\n");
        }
        finally
        {
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(image);Object.DestroyImmediate(sheet);
            Time.timeScale=scale;UnityEngine.Random.state=random;
        }
    }
}
#endif

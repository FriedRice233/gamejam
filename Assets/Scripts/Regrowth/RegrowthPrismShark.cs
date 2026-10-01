using UnityEngine;

// This elite projects a fixed, two-beat cross-cut. It never reuses the charger
// rush or the crab's circular slam. Rendering and collision use the same rays.
[DisallowMultipleComponent]
public sealed class RegrowthPrismShark : MonoBehaviour
{
    public const int Kind = 7;
    public const float Windup = 1.15f, BeamTime = .20f, BetweenBeams = .28f, Recovery = 1.4f;
    public const float SecondStarts = Windup + BeamTime + BetweenBeams;
    public const float RecoveryStarts = SecondStarts + BeamTime;
    public const float CastDuration = RecoveryStarts + Recovery;
    public const float HalfLength = 3.2f, BeamRadius = .14f;
    [SerializeField] RegrowthEnemy enemy;
    [SerializeField] RegrowthSkillMesh pixels;
    [SerializeField] Vector2 home, target, axis;
    [SerializeField] Vector2[] starts = new Vector2[2], ends = new Vector2[2];
    [SerializeField] float age, cooldown = 1.8f, swim;
    [SerializeField] bool casting, hitThisCast;
    public Vector2 Home { get { return home; } }
    public Vector2 LockedTarget { get { return target; } }
    public float Age { get { return age; } }
    public bool Casting { get { return casting; } }
    public bool HitThisCast { get { return hitThisCast; } }
    public int ActiveBeam { get { return !casting ? -1 : age >= Windup && age < Windup + BeamTime ? 0 : age >= SecondStarts && age < RecoveryStarts ? 1 : -1; } }
    public int VisualPose { get { return !casting ? 0 : age >= RecoveryStarts ? 3 : ActiveBeam >= 0 ? 2 : 1; } }
    public Vector2 BeamStart(int index) { return starts[Mathf.Clamp(index, 0, 1)]; }
    public Vector2 BeamEnd(int index) { return ends[Mathf.Clamp(index, 0, 1)]; }

    public void Initialize(RegrowthEnemy owner)
    {
        enemy = owner; home = transform.position;
        EnsurePixels();
    }
    void EnsurePixels()
    {
        if (pixels == null) pixels = RegrowthSkillMesh.Create(transform, "Prism cross-cut pixels", 18);
    }
    bool CanFight()
    {
        return enemy != null && !enemy.IsDefeated && enemy.game != null && enemy.game.actor != null &&
            enemy.game.Phase == RegrowthPhase.Playing;
    }
    bool TargetInDepth { get { return enemy.game.actor.position.y < enemy.game.deepBoundaryY; } }

    public bool TryCast()
    {
        if (!CanFight() || casting || cooldown > 0 || enemy.game.MenuOpen || enemy.game.PendingUpgrades > 0 || Time.timeScale <= 0 || !TargetInDepth) return false;
        var game = enemy.game;
        Vector2 delta = game.actor.position - transform.position;
        if (delta.magnitude > game.tuning.prismCastRange || game.HiddenFrom(transform.position) ||
            Physics2D.Linecast(transform.position, game.actor.position, game.terrainLayers).collider != null) return false;
        target = game.actor.position;
        axis = delta.sqrMagnitude > .001f ? delta.normalized : Vector2.left;
        for (int i = 0; i < 2; i++)
        {
            Vector2 direction = Quaternion.Euler(0, 0, i == 0 ? 45 : -45) * axis;
            starts[i] = ClipRay(target, -direction);
            ends[i] = ClipRay(target, direction);
        }
        casting = true; age = 0; hitThisCast = false;
        enemy.state = "棱镜凝聚";
        if (enemy.EnemyVisual != null) enemy.EnemyVisual.FaceToward(axis);
        Render();
        return true;
    }

    Vector2 ClipRay(Vector2 origin, Vector2 direction)
    {
        var game = enemy.game;
        float distance = HalfLength;
        var wall = Physics2D.CircleCast(origin, BeamRadius, direction, distance, game.terrainLayers);
        if (wall.collider != null) distance = Mathf.Max(0, wall.distance - .04f);
        Rect world = game.world;
        if (direction.x > .001f) distance = Mathf.Min(distance, (world.xMax - .15f - origin.x) / direction.x);
        if (direction.x < -.001f) distance = Mathf.Min(distance, (world.xMin + .15f - origin.x) / direction.x);
        if (direction.y > .001f) distance = Mathf.Min(distance, (game.deepBoundaryY - BeamRadius - .03f - origin.y) / direction.y);
        if (direction.y < -.001f) distance = Mathf.Min(distance, (world.yMin + .15f - origin.y) / direction.y);
        return origin + direction * Mathf.Max(0, distance);
    }

    // Called by RegrowthEnemy.Update; editor fixtures use the identical clock.
    public void Tick(float seconds)
    {
        if (!CanFight()) { Cancel(); return; }
        var game = enemy.game;
        if (Time.timeScale <= 0 || game.MenuOpen || game.PendingUpgrades > 0) return;
        seconds = Mathf.Max(0, seconds); swim += seconds;
        Vector2 before = transform.position;
        if (casting)
        {
            age += seconds;
            if (age >= CastDuration)
            {
                casting = false; cooldown = game.tuning.prismCooldown; enemy.state = "游弋";
            }
            else
            {
                enemy.state = age < Windup ? "棱镜凝聚" : ActiveBeam == 0 ? "第一折光" :
                    age < SecondStarts ? "二段预警" : ActiveBeam == 1 ? "第二折光" : "折光虚弱";
                int beam = ActiveBeam;
                if (beam >= 0 && !hitThisCast && TargetInDepth && IntersectsPlayer(beam))
                    hitThisCast = game.Damage(game.tuning.prismEliteDamage);
            }
        }
        else
        {
            cooldown -= seconds;
            Vector2 delta = game.actor.position - transform.position;
            bool noticed = enemy.DetectsPlayer;
            if (cooldown <= 0 && noticed && TryCast()) { }
            else
            {
                Vector2 desired;
                if (noticed)
                {
                    Vector2 forward = delta.normalized;
                    desired = delta.magnitude > 6 ? forward * 1.65f : delta.magnitude < 3.8f ? -forward * 1.2f :
                        new Vector2(-forward.y, forward.x) * Mathf.Sin(swim * .7f) * .65f;
                }
                else desired = (home + new Vector2(Mathf.Sin(swim * .5f) * 2, Mathf.Sin(swim * .8f) * .6f) - (Vector2)transform.position).normalized * .75f;
                if (Time.time < enemy.slowedUntil) desired *= .35f;
                enemy.TryMove(desired * seconds);
            }
        }
        if (enemy.EnemyVisual != null) enemy.EnemyVisual.TickVisual(seconds, seconds > 0 ? ((Vector2)transform.position - before) / seconds : Vector2.zero);
        Render();
    }

    bool IntersectsPlayer(int beam)
    {
        var collider = enemy.game.BodyCollider;
        if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy) return false;
        Vector2 start = starts[beam], end = ends[beam], line = end - start;
        if (line.sqrMagnitude < .01f) return false;
        Vector2 center = collider.bounds.center;
        Vector2 closest = start + line * Mathf.Clamp01(Vector2.Dot(center - start, line) / line.sqrMagnitude);
        Vector2 bodyPoint = collider.ClosestPoint(closest);
        return Vector2.Distance(bodyPoint, closest) <= BeamRadius &&
            Physics2D.Linecast(closest, bodyPoint, enemy.game.terrainLayers).collider == null;
    }

    public void Cancel()
    {
        casting = false; age = 0; cooldown = 1.8f;
        if (pixels != null) pixels.Clear();
        if(enemy!=null&&enemy.EnemyVisual!=null)enemy.EnemyVisual.ClearAttackVisuals();
        if (enemy != null && !enemy.IsDefeated) enemy.state = "游弋";
    }
    void LateUpdate() { if (!CanFight()) Cancel(); }
    void OnDisable() { Cancel(); }

    Vector2 Local(Vector2 world) { return transform.InverseTransformPoint(world); }
    void Diamond(Vector2 center, float radius, Color shade, float alpha)
    {
        float unit = 1 / Mathf.Max(.01f, transform.lossyScale.x);
        center = Local(center); radius *= unit;
        for (float y = -radius; y <= radius; y += RegrowthSkillMesh.Pixel)
        {
            float width = Mathf.Max(RegrowthSkillMesh.Pixel, (1 - Mathf.Abs(y) / radius) * radius * 1.35f);
            pixels.Quad(center + Vector2.up * y, new Vector2(width, RegrowthSkillMesh.Pixel), RegrowthSkillMesh.Alpha(shade, alpha));
        }
        pixels.Line(center + Vector2.down * radius * .45f, center + Vector2.up * radius * .55f,
            .04f * unit, new Color(.91f, 1, 1, alpha));
    }

    void Render()
    {
        EnsurePixels(); pixels.Begin();
        if (casting)
        {
            float unit = 1 / Mathf.Max(.01f, transform.lossyScale.x);
            float recovery = Mathf.Clamp01((age - RecoveryStarts) / .45f);
            float charge = Mathf.Clamp01(age / Windup);
            for (int beam = 0; beam < 2; beam++)
            {
                Color color = beam == 0 ? new Color(.94f, .51f, .95f, 1) : new Color(.32f, .92f, 1, 1);
                bool spent = beam == 0 ? age >= Windup + BeamTime : age >= RecoveryStarts;
                bool active = ActiveBeam == beam;
                float opacity = spent ? (1 - recovery) * .22f : .4f + charge * .5f;
                Vector2 a = Local(starts[beam]), b = Local(ends[beam]);
                if (!spent && !active)
                {
                    // Thin dashes reveal both attacks for the full anticipation.
                    for (int dash = 0; dash < 20; dash++)
                        pixels.Line(Vector2.Lerp(a, b, dash / 20f), Vector2.Lerp(a, b, (dash + .42f) / 20f),
                            .045f * unit, RegrowthSkillMesh.Alpha(color, opacity));
                }
                if (active)
                {
                    float t = (age - (beam == 0 ? Windup : SecondStarts)) / BeamTime;
                    pixels.Line(a, b, BeamRadius * 2 * unit, RegrowthSkillMesh.Alpha(color, .68f));
                    pixels.Line(a, b, .085f * unit, new Color(.94f, 1, 1, .95f));
                    for (int i = 0; i < 13; i++)
                    {
                        Vector2 normal = new Vector2(-(b - a).normalized.y, (b - a).normalized.x);
                        Vector2 p = Vector2.Lerp(a, b, i / 12f) + normal * ((i % 2 == 0 ? 1 : -1) * t * .36f * unit);
                        pixels.Dot(p, .055f * unit, RegrowthSkillMesh.Alpha(color, 1 - t));
                    }
                }
                if (recovery < 1)
                {
                    float size = Mathf.Lerp(.12f, .28f, charge) * (1 - recovery * .65f);
                    Diamond(starts[beam], size, color, opacity);
                    Diamond(ends[beam], size, color, opacity);
                    // One dot/two dots at each crystal also communicate order
                    // without relying on the magenta-versus-cyan palette alone.
                    for (int mark = 0; mark <= beam && !spent; mark++)
                    {
                        Vector2 offset = new Vector2((mark - beam * .5f) * .12f, .42f) * unit;
                        pixels.Dot(a + offset, .055f * unit, new Color(1, .93f, .69f, opacity));
                        pixels.Dot(b + offset, .055f * unit, new Color(1, .93f, .69f, opacity));
                    }
                }
            }
            if (age < Windup)
            {
                // Short local sparks emerge from the dorsal armor; these have
                // no hurtboxes. The cross remains fixed at the locked target.
                for (int i = 0; i < 7; i++)
                {
                    float t = Mathf.Repeat(age * 1.1f + i / 7f, 1);
                    Vector2 p = new Vector2((i - 3) * .17f, .35f + t * .48f) * unit;
                    pixels.Dot(p, .05f * unit, new Color(.66f, .93f, 1, t * charge));
                }
            }
        }
        pixels.End();
    }
}

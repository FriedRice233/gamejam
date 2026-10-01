using UnityEngine;

// Presentation follows the existing AI clock. This component owns no damage,
// movement, target selection, colliders, or additional random draws.
[DisallowMultipleComponent]
public sealed class RegrowthEnemySkillVfx : MonoBehaviour
{
    [SerializeField] RegrowthEnemy enemy;
    [SerializeField] RegrowthSkillMesh pixels;
    [SerializeField] string previousState;
    [SerializeField] Vector2[] wake = new Vector2[18];
    [SerializeField] int wakeCount;
    public int VertexCount { get { return pixels == null ? 0 : pixels.VertexCount; } }
    public RegrowthEnemyBurstVfx LastBurst { get; private set; }
    static readonly Color Foam = new Color(.88f, 1, 1, .9f);
    static readonly Color Water = new Color(.25f, .77f, 1, .6f);
    float Unit { get { return 1 / Mathf.Max(.01f, transform.lossyScale.x); } }
    Vector2 Local(Vector2 world) { return transform.InverseTransformPoint(world); }
    public void Initialize(RegrowthEnemy owner)
    {
        enemy = owner;
        if (pixels == null) pixels = RegrowthSkillMesh.Create(transform, "Enemy skill pixel accents", 15);
        if (wake == null || wake.Length != 18) wake = new Vector2[18];
        if (previousState == null) previousState = enemy.state;
    }
    public void Render(float elapsed)
    {
        if (enemy == null || enemy.game == null || enemy.IsDefeated || enemy.game.Phase != RegrowthPhase.Playing) { Clear(); return; }
        if (pixels == null) Initialize(enemy);
        if (previousState != enemy.state)
        {
            if (previousState == "巨蟹预警" && enemy.state == "恢复")
                LastBurst = RegrowthEnemyBurstVfx.Spawn(enemy.game, enemy.AttackCenter, 3, RegrowthEnemyBurstKind.CrabSlam);
            if (previousState == "冲锋" && enemy.state != "冲锋")
                LastBurst = RegrowthEnemyBurstVfx.Spawn(enemy.game, Front(), enemy.kind == 6 ? 2.4f : 1.1f,
                    enemy.kind == 6 ? RegrowthEnemyBurstKind.WhaleImpact : RegrowthEnemyBurstKind.ChargeImpact);
            if (enemy.state == "冲锋") wakeCount = 0;
            previousState = enemy.state;
        }
        pixels.Begin();
        if (enemy.kind == 7) Prism(elapsed);
        else if (enemy.state == "蓄力") ChargeWarning();
        else if (enemy.state == "冲锋") ChargeWake(elapsed);
        else if (enemy.state == "撞墙眩晕") Stun(elapsed);
        else if (enemy.kind == 5 && enemy.state == "巨蟹预警") CrabWarning();
        else if (enemy.kind == 6 && enemy.state == "巨浪预警") WaveWarning(elapsed);
        else if (enemy.kind == 6 && (enemy.state == "巨口预警" || enemy.state == "深渊巨口")) Maw(elapsed);
        pixels.End();
    }
    Vector2 Front()
    {
        Vector2 direction = enemy.CommittedDirection.sqrMagnitude > .001f ? enemy.CommittedDirection.normalized : Vector2.right;
        Bounds bounds = enemy.BodyCollider != null ? enemy.BodyCollider.bounds : new Bounds(transform.position, Vector3.one);
        float extent = Mathf.Abs(direction.x) * bounds.extents.x + Mathf.Abs(direction.y) * bounds.extents.y;
        return (Vector2)bounds.center + direction * extent;
    }
    void ChargeWarning()
    {
        Vector2 direction = enemy.CommittedDirection.normalized;
        if (direction.sqrMagnitude < .01f) return;
        float progress = Mathf.Clamp01(1 - enemy.StateTimeRemaining / (enemy.kind == 6 ? 1.8f : .9f));
        Color charge = enemy.kind == 6 ? new Color(.35f, .9f, 1, .6f) : new Color(1, .18f, .22f, .7f);
        Vector2 center = Local(Front()), across = new Vector2(-direction.y, direction.x);
        float size = enemy.kind == 6 ? .8f : .48f;
        pixels.Arc(center, size * Unit, 0, 360, .06f * Unit, RegrowthSkillMesh.Alpha(charge, .5f + progress * .5f));
        for (int i = 0; i < 10; i++)
        {
            float t = Mathf.Repeat(progress * 1.8f + i / 10f, 1);
            Vector2 p = center + (-direction * (1 - t) * .8f + across * Mathf.Sin(i * 2.4f) * size) * Unit;
            pixels.Dot(p, .055f * Unit, RegrowthSkillMesh.Alpha(Foam, t * progress));
        }
    }
    void ChargeWake(float elapsed)
    {
        Vector2 direction = enemy.CommittedDirection.normalized, across = new Vector2(-direction.y, direction.x);
        Bounds bounds = enemy.BodyCollider.bounds;
        float rearExtent = Mathf.Abs(direction.x) * bounds.extents.x + Mathf.Abs(direction.y) * bounds.extents.y;
        Vector2 current = (Vector2)bounds.center - direction * rearExtent;
        if (wakeCount == 0 || Vector2.Distance(wake[wakeCount - 1], current) > .18f)
        {
            if (wakeCount == wake.Length) { for (int i = 1; i < wakeCount; i++) wake[i - 1] = wake[i]; wakeCount--; }
            wake[wakeCount++] = current;
        }
        for (int i = 0; i < wakeCount; i++)
        {
            float fade = (i + 1f) / wakeCount;
            Vector2 point = Local(wake[i] - direction * .10f);
            float width = enemy.kind == 6 ? .45f : .25f;
            for (int side = -1; side <= 1; side += 2)
                pixels.Line(point + across * (width * side) * Unit, point + (across * ((width + .07f) * side) - direction * .25f) * Unit,
                    .065f * Unit, RegrowthSkillMesh.Alpha(Foam, fade * .55f));
        }
        Vector2 front = Local(Front());
        float half = enemy.kind == 6 ? .7f : .4f;
        // A white bow-wave cone is strongest on the whale; the charger uses a
        // narrow red nose flash and a smaller blue wake.
        for (int i = 0; i < 7; i++)
        {
            float t = i / 6f;
            Vector2 a = front + (direction * (.5f * (1 - t)) + across * half * t) * Unit;
            Vector2 b = front + (direction * (.5f * (1 - t)) - across * half * t) * Unit;
            pixels.Line(a, b, .055f * Unit, RegrowthSkillMesh.Alpha(enemy.kind == 6 ? Foam : Water, .35f + t * .5f));
        }
    }
    void Stun(float elapsed)
    {
        Bounds body = enemy.BodyCollider.bounds;
        Vector2 top = (Vector2)body.center + Vector2.up * (body.extents.y + .35f);
        for (int i = 0; i < 3; i++)
        {
            float angle = elapsed * 180 + i * 120;
            Vector2 p = Local(top + new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad) * .45f, Mathf.Sin(angle * Mathf.Deg2Rad) * .13f));
            pixels.Line(p - Vector2.right * .1f * Unit, p + Vector2.right * .1f * Unit, .055f * Unit, new Color(1, .89f, .35f, .95f));
            pixels.Line(p - Vector2.up * .1f * Unit, p + Vector2.up * .1f * Unit, .055f * Unit, new Color(1, .89f, .35f, .95f));
        }
    }
    void CrabWarning()
    {
        Vector2 center = Local(enemy.AttackCenter);
        float progress = Mathf.Clamp01(1 - enemy.StateTimeRemaining / 1.2f);
        Color amber = new Color(1, .38f, .12f, .16f + progress * .10f);
        pixels.Ellipse(center, Vector2.one * (3 * Unit), amber);
        for (int i = 0; i < 12; i++)
        {
            float angle = i * 30;
            pixels.Arc(center, 3 * Unit, angle + 3, angle + 21, .08f * Unit, new Color(1, .57f, .19f, .85f));
            Vector2 d = RegrowthSkillMesh.Direction(angle);
            pixels.Line(center + d * 2.6f * Unit, center + d * (2.6f - progress * .4f) * Unit, .045f * Unit, Foam);
        }
        pixels.Arc(center, (3 - progress * 2.8f) * Unit, 0, 360, .045f * Unit, new Color(1, .77f, .38f, .55f));
    }
    void WaveWarning(float elapsed)
    {
        float progress = Mathf.Clamp01(1 - enemy.StateTimeRemaining / 1.2f);
        Vector2 center = Vector2.zero;
        for (int sector = 0; sector < 3; sector++)
        {
            float begin = 22.5f + sector * 120, end = 112.5f + sector * 120;
            pixels.Arc(center, (1 + progress * 2) * Unit, begin, end, .10f * Unit, RegrowthSkillMesh.Alpha(Foam, .45f + progress * .35f));
            for (int i = 0; i < 6; i++)
                pixels.Dot(RegrowthSkillMesh.Direction(begin + 6 + i * 15) * (1.25f + progress * 1.5f) * Unit,
                    .065f * Unit, RegrowthSkillMesh.Alpha(Water, .7f));
            // These markers use the exact skipped projectile sectors. They
            // never bridge or obscure the three fixed escape gaps.
            Vector2 d = RegrowthSkillMesh.Direction(7.5f + sector * 120), across = new Vector2(-d.y, d.x);
            Vector2 p = d * 3.2f * Unit;
            pixels.Line(p - (d * .28f + across * .18f) * Unit, p, .055f * Unit, new Color(.5f, 1, .77f, .65f));
            pixels.Line(p - (d * .28f - across * .18f) * Unit, p, .055f * Unit, new Color(.5f, 1, .77f, .65f));
        }
    }
    void Maw(float elapsed)
    {
        Vector2 center = Local(enemy.EnemyVisual.MouthWorldPosition);
        bool active = enemy.state == "深渊巨口";
        float strength = active ? 1 : Mathf.Clamp01(1 - enemy.StateTimeRemaining / 1.3f);
        float core = (.32f + strength * .5f) * Unit;
        pixels.Ellipse(center, new Vector2(core, core * .78f), new Color(.005f, .015f, .045f, .88f));
        pixels.Ellipse(center + Vector2.right * .05f * Unit, new Vector2(core * .62f, core * .58f), new Color(.01f, .005f, .03f, .97f));
        pixels.Arc(center, core * 1.05f, elapsed * 100, elapsed * 100 + 260, .08f * Unit, new Color(.42f, .64f, 1, .8f));
        for (int strand = 0; strand < 5; strand++)
        {
            Vector2 last = center;
            for (int i = 0; i < 21; i++)
            {
                float t = Mathf.Repeat(i / 21f - elapsed * (active ? .38f : .15f), 1);
                float radius = Mathf.Lerp(.6f, 8.75f, t);
                Vector2 p = center + RegrowthSkillMesh.Direction(strand * 72 + t * 135 - elapsed * 35) * radius * Unit;
                Color color = RegrowthSkillMesh.Alpha(i % 3 == 0 ? Foam : Water, Mathf.Sin(t * Mathf.PI) * (active ? .9f : .36f));
                pixels.Dot(p, (i % 3 == 0 ? .085f : .055f) * Unit, color);
                if (i > 0 && Vector2.Distance(last, p) < 1.2f * Unit)
                    pixels.Line(last, p, .055f * Unit, RegrowthSkillMesh.Alpha(color, active ? .65f : .38f));
                last = p;
            }
        }
    }
    void Prism(float elapsed)
    {
        var cast = enemy.PrismShark;
        if (cast == null || !cast.Casting) return;
        if (cast.ActiveBeam >= 0)
        {
            int beam = cast.ActiveBeam;
            Color color = beam == 0 ? new Color(1, .42f, .85f, .8f) : new Color(.3f, .96f, 1, .8f);
            float beat = cast.Age - (beam == 0 ? RegrowthPrismShark.Windup : RegrowthPrismShark.SecondStarts);
            Vector2 direction = (cast.BeamEnd(beam) - cast.BeamStart(beam)).normalized;
            Vector2 across = new Vector2(-direction.y, direction.x);
            for (int i = 0; i < 16; i++)
            {
                Vector2 p = Local(Vector2.Lerp(cast.BeamStart(beam), cast.BeamEnd(beam), (i + .5f) / 16)) + across * ((i % 2 == 0 ? 1 : -1) * beat * 2) * Unit;
                pixels.Line(p, p + direction * .09f * Unit, .05f * Unit, RegrowthSkillMesh.Alpha(color, 1 - beat / RegrowthPrismShark.BeamTime));
            }
        }
        if (cast.Age >= RegrowthPrismShark.RecoveryStarts)
        {
            float recoveryElapsed = cast.Age - RegrowthPrismShark.RecoveryStarts;
            float fade = Mathf.Clamp01(1 - recoveryElapsed / RegrowthPrismShark.Recovery);
            for (int i = 0; i < 5; i++)
            {
                Vector2 p = new Vector2((i - 2) * .24f, .6f - recoveryElapsed * .28f) * Unit;
                pixels.Dot(p, .07f * Unit, new Color(.72f, .85f, 1, fade * .7f));
            }
        }
    }
    public void Clear() { if (pixels != null) pixels.Clear(); wakeCount = 0; }
    void OnDisable() { Clear(); }
    void LateUpdate() { if (enemy == null || enemy.game == null || enemy.IsDefeated || enemy.game.Phase != RegrowthPhase.Playing) Clear(); }
}

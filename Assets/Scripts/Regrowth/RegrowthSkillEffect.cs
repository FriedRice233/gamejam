using UnityEngine;

public enum RegrowthSkillEffectKind
{
    Sweep, JetBurst, Ink, Sticky, Heal, Digestion, CamoBreak,
    WaterField, SlimeField, CamoField, NutritionPickup, Impact, WaveBubble, RadialJet,
    SalivaJet, Paralysis, ParalysisField, WaterBarrier, BarrierBreak, BarrierField, NutrientPull, StickyTrail
}

// Rendering only. Damage, healing, concealment, slows and collection remain
// exclusively in the existing game/enemy/remnant controllers.
public sealed partial class RegrowthSkillEffect : MonoBehaviour
{
    [SerializeField] RegrowthGame game;
    [SerializeField] Transform follow;
    [SerializeField] bool attached, sticky, radial, finished;
    [SerializeField] Vector2 direction;
    [SerializeField] RegrowthSkillMesh pixels;
    [SerializeField] RegrowthInkEmitter inkEmitter;
    [SerializeField] float age, radius, lifetime;
    Vector2 lastStickyPosition;
    float stickyEmission;
    [field: SerializeField] public RegrowthSkillEffectKind Kind { get; private set; }
    public float Age { get { return age; } }
    public float Radius { get { return radius; } }
    public float Lifetime { get { return lifetime; } }
    public bool Finished { get { return finished; } }
    public RegrowthInkEmitter InkEmitter { get { return inkEmitter; } }
    public int VertexCount { get { return (pixels != null ? pixels.VertexCount : 0) + (inkEmitter != null ? inkEmitter.ParticleCount * 4 : 0); } }

    public static RegrowthSkillEffect Spawn(RegrowthGame owner, RegrowthSkillEffectKind kind, Vector2 position,
        float size, float life, Vector2 heading = default(Vector2), Transform anchor = null, bool slow = false, bool circular = false)
    {
        var node = new GameObject("Skill VFX - " + kind);
        if (owner != null && owner.actor != null) node.transform.SetParent(owner.actor.parent, true);
        node.transform.position = position;
        var effect = node.AddComponent<RegrowthSkillEffect>();
        effect.game = owner; effect.Kind = kind; effect.radius = size; effect.lifetime = Mathf.Max(.01f, life);
        effect.follow = anchor; effect.attached = anchor != null; effect.sticky = slow; effect.radial = circular;
        effect.lastStickyPosition=position;
        effect.direction = heading.sqrMagnitude > .001f ? heading.normalized : Vector2.right;
        int order = kind == RegrowthSkillEffectKind.Ink || kind == RegrowthSkillEffectKind.SlimeField ||
            kind == RegrowthSkillEffectKind.WaterField || kind == RegrowthSkillEffectKind.CamoField ? 6 : 24;
        effect.pixels = RegrowthSkillMesh.Create(node.transform, kind + " pixel batch", order);
        if (kind == RegrowthSkillEffectKind.Ink)
        {
            effect.inkEmitter = node.AddComponent<RegrowthInkEmitter>();
            effect.inkEmitter.Initialize(effect.direction, size, effect.lifetime, circular);
        }
        effect.Render();
        return effect;
    }

    void Update() { Advance(Time.deltaTime); }
    public void Advance(float seconds)
    {
        if (finished) return;
        if (game != null && game.Phase != RegrowthPhase.Playing) { Finish(); return; }
        if (game != null && (game.MenuOpen || game.PendingUpgrades > 0 || Time.timeScale <= 0)) return;
        if (attached && follow == null) { Finish(); return; }
        age += Mathf.Max(0, seconds);
        if (age >= lifetime) { Finish(); return; }
        if (follow != null) transform.position = follow.position;
        if(Kind==RegrowthSkillEffectKind.Sticky&&follow!=null)
        {
            stickyEmission+=seconds;
            if(stickyEmission>=.08f&&Vector2.Distance(lastStickyPosition,transform.position)>.08f)
            {
                Spawn(game,RegrowthSkillEffectKind.StickyTrail,lastStickyPosition,.18f,.4f);
                stickyEmission=0;lastStickyPosition=transform.position;
            }
        }
        if (inkEmitter != null) inkEmitter.Advance(seconds);
        Render();
    }
    public void Stop() { if (!finished) Finish(); }
    void Finish()
    {
        finished = true; enabled = false; if (pixels != null) pixels.Clear();
        if (inkEmitter != null) inkEmitter.Clear();
        if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
    }
    float Fade { get { return Mathf.Clamp01((lifetime - age) / Mathf.Min(.5f, lifetime * .35f)); } }
    void Render()
    {
        pixels.Begin();
        switch (Kind)
        {
            case RegrowthSkillEffectKind.Sweep: DrawSweep(); break;
            case RegrowthSkillEffectKind.JetBurst: DrawJet(); break;
            case RegrowthSkillEffectKind.Ink: break; // Native drop/speck emitters own the ink rendering.
            case RegrowthSkillEffectKind.Sticky: DrawSticky(); break;
            case RegrowthSkillEffectKind.Heal:
            case RegrowthSkillEffectKind.Digestion: DrawHeal(); break;
            case RegrowthSkillEffectKind.CamoBreak: DrawCamoBreak(); break;
            case RegrowthSkillEffectKind.WaterField: DrawWaterField(); break;
            case RegrowthSkillEffectKind.SlimeField: DrawSlime(); break;
            case RegrowthSkillEffectKind.CamoField: DrawCamoField(); break;
            case RegrowthSkillEffectKind.NutritionPickup: DrawPickup(); break;
            case RegrowthSkillEffectKind.Impact: DrawImpact(); break;
            case RegrowthSkillEffectKind.WaveBubble: DrawWaveBubble(); break;
            case RegrowthSkillEffectKind.RadialJet: DrawRadialJet(); break;
            default: DrawExpanded(); break;
        }
        pixels.End();
    }
    void DrawSweep()
    {
        if (age < RegrowthSweepPose.Windup) return;
        if (radial)
        {
            for (int i = 0; i < 4; i++) DrawFlatSweep(RegrowthSkillMesh.Direction(i * 90), .45f);
        }
        else DrawFlatSweep(direction, 1);
    }
    void DrawFlatSweep(Vector2 heading, float opacity)
    {
        float head = RegrowthSweepPose.Angle(age), fade = Fade * opacity;
        int segments = Mathf.Max(1, Mathf.CeilToInt((head + 135) / 5));
        Vector2 last = RegrowthSweepPose.Point(radius, heading, -135);
        Vector2 lastInner = RegrowthSweepPose.Point(radius * .94f, heading, -135);
        for (int i = 1; i <= segments; i++)
        {
            float angle = Mathf.Lerp(-135, head, i / (float)segments);
            float taper = Mathf.Sin(Mathf.InverseLerp(-135, 135, angle) * Mathf.PI);
            Vector2 p = RegrowthSweepPose.Point(radius, heading, angle);
            Vector2 inner = RegrowthSweepPose.Point(radius * .94f, heading, angle);
            pixels.Line(last, p, .035f + .08f * taper, new Color(.29f, .86f, 1, .48f * fade));
            pixels.Line(lastInner, inner, .032f, new Color(.76f, .99f, 1, .55f * fade));
            if (i % 7 == 0)
            {
                pixels.Dot(p + new Vector2(0, .07f), .04f, new Color(.72f, .97f, 1, .6f * fade));
                if (sticky) pixels.Dot(inner - Vector2.up * .07f, .055f, new Color(.41f, 1, .67f, .6f * fade));
            }
            last = p; lastInner = inner;
        }
    }
    void DrawJet()
    {
        Vector2 backwards = -direction, across = new Vector2(-direction.y, direction.x);
        float t = age / lifetime, length = Mathf.Lerp(.25f, radius, Mathf.Sin(t * Mathf.PI * .5f));
        for (int lane = -1; lane <= 1; lane+=2)
        {
            Vector2 last = backwards * .35f;
            for (int i = 1; i <= 10; i++)
            {
                float u = i / 10f;
                Vector2 p = backwards * (.35f + u * length) + across * (lane * (.04f + u * .19f) + Mathf.Sin(u * 6 + t * 8) * .04f);
                pixels.Line(last, p, lane == 0 ? .065f : .035f, new Color(.64f, .98f, 1, Fade * (1 - u * .5f) * .55f)); last = p;
            }
        }
        for (int i = 0; i < 8; i++)
        {
            Vector2 p = backwards * (.5f + t * (1.1f + i * .08f)) + across * ((i % 3 - 1) * (.12f + t * .2f));
            pixels.Arc(p, .04f + (i % 2) * .02f, 30, 285, .025f, new Color(.69f, .96f, 1, Fade * .65f));
        }
    }
    void DrawRadialJet()
    {
        float t = age / lifetime;
        for (int ray = 0; ray < 8; ray++)
        {
            Vector2 d = RegrowthSkillMesh.Direction(ray * 45);
            Vector2 p = d * Mathf.Lerp(.3f, radius - .1f, t);
            pixels.Line(p - d * .25f, p, .055f, new Color(.49f, .92f, 1, Fade * .6f));
            pixels.Dot(p + new Vector2(-d.y, d.x) * .08f, .04f, new Color(.75f, 1, 1, Fade * .6f));
        }
    }
    void DrawSticky()
    {
        float fade = Fade;
        for (int i = 0; i < 7; i++)
        {
            float angle = i * 360f / 7, drip = Mathf.Repeat(age * .4f + i * .173f, 1);
            Vector2 p = RegrowthSkillMesh.Direction(angle) * radius * .65f + Vector2.down * drip * .22f;
            pixels.Ellipse(p, new Vector2(.08f, .1f + drip * .05f), new Color(.58f, .83f, .24f, .55f * fade));
            pixels.Dot(p + Vector2.up * .04f, .032f, new Color(.86f, 1, .55f, .9f * fade));
        }
        pixels.Arc(Vector2.down * radius * .35f, radius * .72f, 198, 340, .045f, new Color(.49f, 1, .65f, .5f * fade));
    }
    void DrawHeal()
    {
        float t = age / lifetime, fade = Fade;
        bool efficient = Kind == RegrowthSkillEffectKind.Digestion;
        int count = efficient ? 14 : 8;
        for (int i = 0; i < count; i++)
        {
            float a = i * 137.508f;
            float distance = radius * Mathf.Lerp(1, .13f, Mathf.SmoothStep(0, 1, Mathf.Min(1, t * 1.4f)));
            Vector2 p = RegrowthSkillMesh.Direction(a + t * 40) * distance + Vector2.up * t * .18f;
            Color green = new Color(.53f, 1, .68f, fade * .78f);
            pixels.Dot(p, i % 3 == 0 ? .065f : .035f, green);
        }
        if (efficient && t > .32f)
        {
            Vector2 center = Vector2.up * (1.15f + t * .45f);
            pixels.Quad(center, new Vector2(.21f, .0625f), new Color(.68f, 1, .62f, fade));
            pixels.Quad(center, new Vector2(.0625f, .21f), new Color(.68f, 1, .62f, fade));
            pixels.Arc(Vector2.zero, .5f + t * .2f, 205, 335, .035f, new Color(.45f, 1, .7f, .35f * fade));
        }
    }
    void DrawCamoBreak()
    {
        float t = age / lifetime;
        for (int i = 0; i < 10; i++)
        {
            Vector2 p = RegrowthSkillMesh.Direction(i * 36) * radius * (.6f + t * .6f);
            pixels.Dot(p, .04f, new Color(.7f, .78f, 1, Fade * .6f));
        }
    }
    void DrawWaterField()
    {
        for (int lane = -2; lane <= 2; lane++)
        {
            Vector2 last = new Vector2(-radius * .8f, lane * .35f);
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f;
                Vector2 p = new Vector2(Mathf.Lerp(-radius * .8f, radius * .8f, t), lane * .35f + Mathf.Sin(t * 7 - age * 4 + lane) * .12f);
                pixels.Line(last, p, .035f, new Color(.35f, .88f, 1, Fade * .29f)); last = p;
            }
            float x = Mathf.Lerp(-radius * .8f, radius * .8f, Mathf.Repeat(age * .55f + lane * .16f, 1));
            pixels.Dot(new Vector2(x, lane * .35f + Mathf.Sin(age + lane) * .1f), .0625f, new Color(.7f, .98f, 1, Fade * .7f));
        }
    }
    void DrawSlime()
    {
        float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / .2f));
        for (int i = 0; i < 9; i++)
        {
            Vector2 p = RegrowthSkillMesh.Direction(i * 137.508f) * radius * .55f * grow;
            pixels.Ellipse(p, new Vector2(.55f, .38f) * grow, new Color(.11f, .48f, .31f, .25f * Fade));
            Vector2 bubble = p + Vector2.up * Mathf.Repeat(age * .14f + i * .05f, .3f);
            pixels.Arc(bubble, .08f, 30, 295, .035f, new Color(.43f, .96f, .6f, .45f * Fade));
        }
        pixels.Arc(Vector2.zero, radius * .92f, 25, 130, .035f, new Color(.31f, .84f, .49f, .23f * Fade));
        pixels.Arc(Vector2.zero, radius * .92f, 205, 310, .035f, new Color(.31f, .84f, .49f, .23f * Fade));
    }
    void DrawCamoField()
    {
        for (int i = 0; i < 22; i++)
        {
            Vector2 p = RegrowthSkillMesh.Direction(i * 137.508f + age * 6) * radius * (.3f + (i % 4) * .2f);
            pixels.Dot(p, .04f, new Color(.67f, .64f, 1, Fade * (.3f + .18f * Mathf.Sin(age * 3 + i))));
        }
        pixels.Arc(Vector2.zero, radius * .9f, age * 15, age * 15 + 80, .035f, new Color(.48f, .68f, 1, Fade * .23f));
    }
    void DrawPickup()
    {
        Vector2 p = Vector2.up * Mathf.Sin(age * 3) * .07f;
        pixels.Ellipse(p, new Vector2(.12f, .16f), new Color(.32f, .8f, .42f, .92f * Fade));
        pixels.Dot(p + new Vector2(-.032f, .05f), .05f, new Color(.8f, 1, .6f, Fade));
        for (int i = 0; i < 3; i++) pixels.Dot(p + RegrowthSkillMesh.Direction(i * 120 + age * 70) * .24f, .035f, new Color(.65f, 1, .63f, Fade * .65f));
    }
    void DrawImpact()
    {
        float t = age / lifetime;
        for (int i = 0; i < 7; i++)
        {
            Vector2 d = RegrowthSkillMesh.Direction(i * 137.508f);
            Vector2 p = d * radius * (.15f + t * .7f);
            pixels.Line(p, p + d * (.12f * (1 - t)), .035f, new Color(.72f, .97f, 1, Fade * .8f));
        }
    }
    void DrawWaveBubble()
    {
        // Each crest stays inside its existing projectile footprint. The ring's
        // fixed escape gaps, movement, collision, and lifetime remain in the AI.
        float heading = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        Vector2 forward = direction.sqrMagnitude > .001f ? direction.normalized : Vector2.right;
        Vector2 across = new Vector2(-forward.y, forward.x);
        pixels.Ellipse(Vector2.zero, Vector2.one * radius * .72f, new Color(.21f, .69f, .86f, .18f * Fade));
        pixels.Arc(Vector2.zero, radius * .84f, heading - 74, heading + 74, .105f, new Color(.9f, 1, 1, .96f * Fade));
        pixels.Arc(-forward * radius * .16f, radius * .63f, heading - 82, heading + 82, .055f, new Color(.44f, .87f, 1, .78f * Fade));
        for (int i = -2; i <= 2; i++)
        {
            Vector2 p = across * (i * radius * .29f) + forward * (radius * (.65f - Mathf.Abs(i) * .14f));
            pixels.Dot(p, .065f + .01f * Mathf.Sin(age * 8 + i), new Color(1, 1, 1, .95f * Fade));
        }
        for (int i = 0; i < 3; i++)
        {
            Vector2 p = -forward * (radius * (.4f + i * .15f)) + across * Mathf.Sin(age * 5 + i * 2) * radius * .45f;
            pixels.Dot(p, .04f, new Color(.62f, .94f, 1, .48f * Fade));
        }
    }
}

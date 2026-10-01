using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RegrowthSkillVisual : MonoBehaviour
{
    public const float SweepDuration = RegrowthSweepPose.Duration;
    [SerializeField] RegrowthGame game;
    [SerializeField] RegrowthSkillMesh water;
    readonly List<Wake> wakes = new List<Wake>(28);
    struct Wake { public Vector2 position, direction; public float age; public bool jet; }
    [SerializeField] Vector2 lastPosition, sweepDirection;
    [SerializeField] float clock, dashRemaining, emission, camoBlend, sweepAge = SweepDuration;
    [SerializeField] float sweepRadius;
    [SerializeField] int sweepSlot = -1;
    public float SweepAge { get { return sweepAge; } }
    public int SweepSlot { get { return sweepSlot; } }
    public float CamoBlend { get { return camoBlend; } }
    public int WakeCount { get { return wakes.Count; } }
    public Color BodyTint { get { return Color.Lerp(Color.white, new Color(.66f, .86f, 1, .5f), camoBlend); } }

    public void Initialize(RegrowthGame owner)
    {
        game = owner; lastPosition = transform.position;
        water = RegrowthSkillMesh.Create(transform, "Swimming wake and camouflage shimmer", 22);
    }
    void Update() { Advance(Time.deltaTime); }
    public void Advance(float seconds)
    {
        if (game == null || game.actor == null) return;
        if (game.Phase != RegrowthPhase.Playing)
        {
            if (water != null) water.Clear(); wakes.Clear(); sweepAge = SweepDuration; camoBlend = 0; return;
        }
        if (game.MenuOpen || game.PendingUpgrades > 0 || Time.timeScale <= 0) return;
        float dt = Mathf.Max(0, seconds); clock += dt;
        sweepAge = Mathf.Min(SweepDuration, sweepAge + dt);
        bool concealed = Time.time < game.CamoUntil;
        float oldBlend = camoBlend;
        camoBlend = Mathf.MoveTowards(camoBlend, concealed ? 1 : 0, dt / (concealed ? .24f : .14f));
        if (!concealed && oldBlend > .01f && camoBlend <= .01f)
            RegrowthSkillEffect.Spawn(game, RegrowthSkillEffectKind.CamoBreak, transform.position, .8f, .25f);
        Vector2 position = transform.position, travel = position - lastPosition;
        lastPosition = position;
        for (int i = wakes.Count - 1; i >= 0; i--)
        {
            Wake p = wakes[i]; p.age += dt;
            if (p.age >= (p.jet ? .46f : .34f)) wakes.RemoveAt(i); else wakes[i] = p;
        }
        bool moving = dt > 0 && travel.magnitude / dt > .4f && travel.sqrMagnitude < 4;
        bool jet = dashRemaining > 0;
        dashRemaining = Mathf.Max(0, dashRemaining - dt);
        emission += dt;
        if (moving && (jet || game.Has(3) || Time.time < game.fastWaterUntil) && emission >= .035f)
        {
            emission = 0;
            Vector2 direction = travel.normalized;
            wakes.Add(new Wake { position = position - direction * .95f * game.CurrentBodyScale, direction = direction, jet = jet });
            if (wakes.Count > 28) wakes.RemoveAt(0);
        }
        Render();
    }
    public void PlayDash(Vector2 direction)
    {
        dashRemaining = .24f;
        RegrowthSkillEffect.Spawn(game, RegrowthSkillEffectKind.JetBurst, transform.position, 1.5f, .2f, direction);
    }
    public void PlaySweep(Vector2 center, Vector2 direction, float radius, bool sticky, bool radial, bool remnant)
    {
        RegrowthSkillEffect.Spawn(game, RegrowthSkillEffectKind.Sweep, center, radius, SweepDuration, direction, remnant ? null : transform, sticky, radial);
        if (!remnant)
        {
            sweepAge = 0; sweepRadius = radius; sweepSlot = -1;
            sweepDirection = direction.sqrMagnitude > .001f ? direction.normalized : Vector2.right;
        }
    }
    public void PlayInk(Vector2 position, float radius, float duration)
    {
        RegrowthSkillEffect.Spawn(game, RegrowthSkillEffectKind.Ink, position, radius, duration, game.facing);
    }
    public void PlayNutrition(bool efficient)
    {
        RegrowthSkillEffect.Spawn(game, efficient ? RegrowthSkillEffectKind.Digestion : RegrowthSkillEffectKind.Heal,
            transform.position, efficient ? 1.05f : .72f, .65f, Vector2.zero, transform);
    }

    // Enlarge and extend just one existing painted branch. Logical slot identity
    // keeps that arm selected through a turn or a change in the live arm count.
    public Vector3 DeformArm(Vector3 point, Vector3 rest, int ordinal, RegrowthPlayerLimbRig rig, bool flip, float growth = 1,
        float freeDistance = -1, Vector2 growthAxis = default(Vector2))
    {
        if (sweepAge >= SweepDuration || rig == null || ordinal < 0 || ordinal >= rig.roots.Length || ordinal >= rig.tips.Length) return point;
        Vector2 direction = new Vector2(sweepDirection.x * (flip ? -1 : 1), sweepDirection.y);
        if (sweepSlot < 0)
        {
            int selected = -1; float best = float.NegativeInfinity;
            for (int i = 0; i < Mathf.Min(rig.roots.Length, rig.tips.Length); i++)
            {
                float score = Vector2.Dot((rig.tips[i] - rig.roots[i]).normalized, direction);
                if (score > best) { best = score; selected = i; }
            }
            if (selected >= 0) sweepSlot = game.PlayerVisual.GetPaintedLimbSlot(selected);
        }
        if (game.PlayerVisual.GetPaintedLimbSlot(ordinal) != sweepSlot) return point;
        Vector2 root = rig.roots[ordinal], tip = rig.tips[ordinal], axis = tip - root;
        Vector2 forward = growthAxis.sqrMagnitude > .5f ? growthAxis.normalized : axis.normalized;
        float freeLength = freeDistance + Vector2.Dot(tip - (Vector2)rest, forward);
        float along = freeDistance >= 0 ? Mathf.Clamp01(freeDistance / Mathf.Max(.1f, freeLength)) :
            Mathf.Clamp01(Vector2.Dot((Vector2)rest - root, axis) / Mathf.Max(.001f, axis.sqrMagnitude));
        float collar = Mathf.SmoothStep(0, 1, along);
        float strength = RegrowthSweepPose.Strength(sweepAge) * growth * growth;
        if (sweepAge < RegrowthSweepPose.Windup)
        {
            Vector2 coil = -forward * .025f * Mathf.Sin(sweepAge / RegrowthSweepPose.Windup * Mathf.PI) * collar * growth * growth;
            point.x += coil.x; point.y += coil.y; return point;
        }
        float scale = Mathf.Max(.1f, transform.lossyScale.x);
        Vector2 target = RegrowthSweepPose.Point(sweepRadius, sweepDirection, RegrowthSweepPose.Angle(sweepAge)) / scale;
        if (flip) target.x = -target.x;
        Vector2 normal = new Vector2(-forward.y, forward.x);
        Vector2 local = (Vector2)point - root;
        Vector2 reach = target - tip;
        // Keep axial coordinates monotone through the collar. A blended large
        // rotation can invert the painted pixels; stretching plus a lateral
        // bend retains their orientation even for an upward sweep.
        // A curled side arm must open away from the head. Keep each extension
        // component in its root-to-tip quadrant rather than dragging a root
        // pixel back across a protected head pixel during a vertical strike.
        if (reach.x * forward.x < 0) reach.x = 0;
        if (reach.y * forward.y < 0) reach.y = 0;
        Vector2 offset = (reach + normal * (Vector2.Dot(local, normal) * .85f)) * strength * collar;
        point.x += offset.x; point.y += offset.y;
        return point;
    }
    void Render()
    {
        if (water == null) return;
        water.Begin();
        foreach (Wake p in wakes)
        {
            float t = p.age / (p.jet ? .46f : .34f), fade = (1 - t) * (1 - t);
            Vector2 center = transform.InverseTransformPoint(p.position - p.direction * p.age * (p.jet ? 1.5f : .25f));
            Vector2 across = transform.InverseTransformVector(new Vector3(-p.direction.y, p.direction.x));
            float scale = 1 / Mathf.Max(.1f, transform.lossyScale.x);
            Color color = p.jet ? new Color(.52f, .96f, 1, .64f) : new Color(.4f, .91f, 1, .52f);
            for (int lane = -1; lane <= 1; lane += 2)
            {
                Vector2 pos = center + across * lane * (.16f + t * .3f);
                water.Dot(pos, (p.jet ? .08f : .06f) * scale, RegrowthSkillMesh.Alpha(color, fade));
            }
            if (p.jet) water.Line(center - (Vector2)transform.InverseTransformVector(p.direction) * .13f,
                center + (Vector2)transform.InverseTransformVector(p.direction) * .12f, .035f * scale, RegrowthSkillMesh.Alpha(color, fade));
        }
        if (camoBlend > .01f)
        {
            for (int i = 0; i < 14; i++)
            {
                float a = i * 360f / 14 + clock * 24;
                Vector2 p = RegrowthSkillMesh.Direction(a) * (1.0f + Mathf.Sin(clock * 2 + i) * .08f);
                float pulse = .35f + .3f * Mathf.Sin(clock * 4 + i * 1.7f);
                water.Dot(p, i % 3 == 0 ? .05f : .03125f, new Color(.68f, .78f, 1, camoBlend * pulse));
            }
            if (camoBlend < .95f) water.Arc(Vector2.zero, .75f + .3f * camoBlend, clock * 40, clock * 40 + 105, .035f,
                new Color(.58f, .89f, 1, Mathf.Sin(camoBlend * Mathf.PI) * .45f));
        }
        water.End();
    }
}

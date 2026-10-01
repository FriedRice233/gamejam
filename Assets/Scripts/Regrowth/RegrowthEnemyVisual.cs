using UnityEngine;

// The painted poses share a canvas and pivot. Changing a pose never changes the
// actor's transform, hurtbox dimensions or scale, including when it is paused.
[DisallowMultipleComponent]
public sealed class RegrowthEnemyVisual : MonoBehaviour
{
    const int TelegraphCount = 6;
    [SerializeField] RegrowthEnemy enemy;
    [SerializeField] RegrowthEnemyArt art;
    [SerializeField] SpriteRenderer body;
    [SerializeField] LineRenderer[] telegraphs;
    [SerializeField] Material lineMaterial;
    [SerializeField] bool facingLeft;
    [SerializeField] float swimTime, stateStarted;
    [SerializeField] string previousState;
    [SerializeField] int currentPose;
    [SerializeField] RegrowthSkillMesh attackPixels;
    [SerializeField] RegrowthEnemySkillVfx skillVfx;
    [SerializeField] Material warningMaterial;
    [SerializeField] float warningIntensity;
    MaterialPropertyBlock warningProperties;
    static readonly int WarningAmount = Shader.PropertyToID("_WarningAmount");
    public float WarningIntensity { get { return warningIntensity; } }
    public RegrowthEnemySkillVfx SkillVfx { get { return skillVfx; } }

    public RegrowthEnemyArt Art { get { return art; } }
    public int CurrentPose { get { return currentPose; } }
    public bool FacingLeft { get { return facingLeft; } }
    public SpriteRenderer BodyRenderer { get { return body; } }
    public bool TelegraphVisible
    {
        get
        {
            if (telegraphs == null) return false;
            foreach (var line in telegraphs) if (line != null && line.enabled) return true;
            return false;
        }
    }
    public Vector2 MouthWorldPosition
    {
        get
        {
            if (art == null || art.poses == null || art.poses.Length == 0 || art.poses[0] == null) return transform.position;
            Vector2 offset = Vector2.Scale(art.mouthOffset, art.poses[0].bounds.size);
            if (body != null && body.flipX) offset.x = -offset.x;
            return transform.TransformPoint(offset);
        }
    }

    public void Initialize(RegrowthEnemy owner, RegrowthEnemyArt source, SpriteRenderer renderer)
    {
        enemy = owner; art = source; body = renderer;
        facingLeft = art != null && art.facesLeft;
        swimTime = Random.value * .8f;
        previousState = enemy.state;
        stateStarted = Time.time;
        EnsureRig();
        ApplyPose(0);
    }

    void OnEnable()
    {
        if (enemy != null && art != null && body != null) { EnsureRig(); ApplyPose(currentPose); }
    }

    void EnsureRig()
    {
        if (body == null) body = GetComponent<SpriteRenderer>();
        if (body != null && art != null && art.IsComplete)
        {
            body.color = Color.white;
            if (enemy != null && enemy.kind >= 4 && warningMaterial == null)
            {
                var shader = Resources.Load<Shader>("RegrowthEnemyWarning");
                if (shader != null)
                {
                    warningMaterial = new Material(shader) { name = "Enemy windup pixels", hideFlags = HideFlags.DontSave };
                    warningMaterial.CopyPropertiesFromMaterial(art.material);
                }
            }
            if (warningMaterial != null) warningMaterial.SetColor("_WarningColor", new Color(1, .12f, .07f, 1));
            var targetMaterial = warningMaterial != null ? warningMaterial : art.material;
            if (body.sharedMaterial != targetMaterial) body.sharedMaterial = targetMaterial;
            var oldPixels = GetComponent<FishPixelStyle>();
            if (oldPixels != null && oldPixels.enabled) oldPixels.enabled = false;
            // SpriteRenderer owns its per-renderer texture binding. Clearing its
            // property block can erase _MainTex while the sprite still compares
            // equal, leaving an opaque white quad until a later frame changes it.
            // Rebind only when initializing/recovering the rig, never every tick.
            Sprite held = body.sprite;
            body.sprite = null;
            body.sprite = held;
        }
        if (enemy == null || enemy.kind < 4) return;
        if (attackPixels == null) attackPixels = RegrowthSkillMesh.Create(transform, "Elite attack water accents", 13);
        if(skillVfx==null)skillVfx=GetComponent<RegrowthEnemySkillVfx>();
        if(skillVfx==null)skillVfx=gameObject.AddComponent<RegrowthEnemySkillVfx>();
        skillVfx.Initialize(enemy);
        if (lineMaterial == null)
            lineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Enemy telegraph lines", hideFlags = HideFlags.DontSave };
        if (telegraphs == null || telegraphs.Length != TelegraphCount) telegraphs = new LineRenderer[TelegraphCount];
        for (int i = 0; i < telegraphs.Length; i++)
        {
            if (telegraphs[i] == null)
            {
                var existing = transform.Find("Attack telegraph " + i);
                var child = existing != null ? existing.gameObject : new GameObject("Attack telegraph " + i);
                child.transform.SetParent(transform, false);
                telegraphs[i] = child.GetComponent<LineRenderer>();
                if (telegraphs[i] == null) telegraphs[i] = child.AddComponent<LineRenderer>();
                telegraphs[i].enabled = false;
            }
            var line = telegraphs[i];
            line.sharedMaterial = lineMaterial;
            line.useWorldSpace = true;
            line.sortingLayerName = "GameObjects";
            line.sortingOrder = 12;
            line.numCapVertices = 0;
            line.numCornerVertices = 0;
        }
    }

    bool RigIsReady()
    {
        if (body == null || body.sharedMaterial != (warningMaterial != null ? warningMaterial : art.material)) return false;
        if (enemy.kind < 4) return true;
        if (attackPixels == null || skillVfx == null || lineMaterial == null || telegraphs == null || telegraphs.Length != TelegraphCount) return false;
        foreach (var line in telegraphs) if (line == null || line.sharedMaterial != lineMaterial) return false;
        return true;
    }

    public void FaceToward(Vector2 direction)
    {
        if (Mathf.Abs(direction.x) <= .18f) return;
        facingLeft = direction.x < 0;
        if (body == null || art == null) return;
        body.flipX = facingLeft != art.facesLeft;
        ApplyColliderOffset();
    }

    public void TickVisual(float deltaTime, Vector2 actualVelocity)
    {
        if (enemy == null || art == null || !art.IsComplete || enemy.game == null ||
            enemy.game.Phase != RegrowthPhase.Playing || Time.timeScale <= 0) return;
        if (!RigIsReady()) EnsureRig();
        if (previousState != enemy.state)
        {
            previousState = enemy.state;
            stateStarted = Time.time;
        }
        if (enemy.state == "蓄力" || enemy.state == "冲锋") FaceToward(enemy.CommittedDirection);
        else if (enemy.state == "游弋") FaceToward(actualVelocity);
        // Stopped windups, recovery and stun keep the last deliberate facing.
        float elapsed = Mathf.Max(0, Time.time - stateStarted);
        int pose = 0;
        if (enemy.kind < 4)
        {
            swimTime += Mathf.Max(0, deltaTime);
            pose = Mathf.FloorToInt(swimTime * (enemy.kind == 2 ? 3 : 6)) % 4;
        }
        else if (enemy.kind == 4)
            pose = enemy.state == "蓄力" ? 1 : enemy.state == "冲锋" ? 2 : enemy.state == "撞墙眩晕" ? 3 : 0;
        else if (enemy.kind == 5)
            pose = enemy.state == "巨蟹预警" ? 1 : enemy.state == "恢复" ? (elapsed < .24f ? 2 : 3) : 0;
        else if (enemy.kind == 6)
            pose = enemy.state == "巨浪预警" ? 1 : enemy.state == "巨口预警" || enemy.state == "深渊巨口" ? 2 : enemy.state == "冲锋" ? 3 : 0;
        else if (enemy.kind == RegrowthPrismShark.Kind && enemy.PrismShark != null)
            pose = enemy.PrismShark.VisualPose;
        ApplyPose(pose);
        UpdateWindupTint();
        DrawTelegraph(elapsed);
        DrawAttackWater(elapsed);
    }

    void DrawAttackWater(float elapsed)
    {
        if(skillVfx!=null){if(attackPixels!=null)attackPixels.Clear();skillVfx.Render(elapsed);return;}
        if (attackPixels == null) return;
        attackPixels.Begin();
        float scale = Mathf.Max(.01f, transform.lossyScale.x);
        if (enemy.state == "巨口预警" || enemy.state == "深渊巨口")
        {
            Vector2 center = transform.InverseTransformPoint(MouthWorldPosition);
            float strength = enemy.state == "深渊巨口" ? .52f : .21f;
            // Spiral beads flow into the real suction origin, with no damage
            // outside the existing nine-unit range.
            for (int strand = 0; strand < 5; strand++)
            for (int i = 0; i < 15; i++)
            {
                float t = Mathf.Repeat(i / 15f - elapsed * .33f, 1);
                float angle = strand * 72 + t * 105;
                Vector2 p = center + RegrowthSkillMesh.Direction(angle) * Mathf.Lerp(.65f, 8.5f, t) / scale;
                attackPixels.Dot(p, .045f / scale, new Color(.44f, .86f, 1, strength * Mathf.Sin(t * Mathf.PI)));
            }
        }
        else if (enemy.kind == 5 && enemy.state == "恢复" && elapsed < .35f)
        {
            Vector2 center = transform.InverseTransformPoint(enemy.AttackCenter);
            float t = elapsed / .35f;
            attackPixels.Arc(center, Mathf.Lerp(.25f, 3, t) / scale, 0, 360, .09f / scale, new Color(.42f, .88f, 1, (1 - t) * .65f));
            for (int i = 0; i < 14; i++)
            {
                Vector2 p = center + RegrowthSkillMesh.Direction(i * 137.508f) * (t * 2.8f) / scale;
                attackPixels.Dot(p, .07f / scale, new Color(.76f, .88f, .65f, (1 - t) * .7f));
            }
        }
        else if (enemy.state == "冲锋")
        {
            Vector2 behind = -enemy.CommittedDirection, across = new Vector2(-behind.y, behind.x);
            for (int i = 0; i < 12; i++)
            {
                float t = Mathf.Repeat(i / 12f + elapsed * 2, 1);
                Vector2 p = (behind * (1.3f + t * 1.7f) + across * ((i % 3 - 1) * .22f)) / scale;
                attackPixels.Dot(p, .055f / scale, new Color(.53f, .93f, 1, (1 - t) * .45f));
            }
        }
        attackPixels.End();
    }

    void ApplyPose(int pose)
    {
        if (art == null || !art.IsComplete || body == null) return;
        currentPose = Mathf.Clamp(pose, 0, 3);
        body.sprite = art.poses[currentPose];
        body.color = Color.white;
        body.flipX = facingLeft != art.facesLeft;
        ApplyColliderOffset();
    }

    void ApplyColliderOffset()
    {
        if (enemy == null || enemy.BodyCollider == null || art == null || art.poses == null || art.poses.Length == 0 || art.poses[0] == null || body == null) return;
        Vector2 offset = Vector2.Scale(art.bodyOffset, art.poses[0].bounds.size);
        if (body.flipX) offset.x = -offset.x;
        enemy.BodyCollider.offset = offset;
    }

    void UpdateWindupTint()
    {
        float duration = 0, progress = 0;
        if (enemy.kind >= 4)
        {
            if (enemy.state == "蓄力") duration = enemy.kind == 6 ? 1.8f : .9f;
            else if (enemy.state == "巨蟹预警" || enemy.state == "巨浪预警") duration = 1.2f;
            else if (enemy.state == "巨口预警") duration = 1.3f;
            else if (enemy.kind == RegrowthPrismShark.Kind && enemy.PrismShark != null && enemy.PrismShark.Casting)
            {
                float age = enemy.PrismShark.Age;
                if (age < RegrowthPrismShark.Windup)
                {
                    duration = RegrowthPrismShark.Windup;
                    progress = age / duration;
                }
                else if (age >= RegrowthPrismShark.Windup + RegrowthPrismShark.BeamTime && age < RegrowthPrismShark.SecondStarts)
                {
                    duration = RegrowthPrismShark.BetweenBeams;
                    progress = (age - RegrowthPrismShark.Windup - RegrowthPrismShark.BeamTime) / duration;
                }
            }
        }
        if (duration <= 0) { SetWarningIntensity(0); return; }
        if (enemy.kind != RegrowthPrismShark.Kind) progress = Mathf.Clamp01(1 - enemy.StateTimeRemaining / duration);
        // Use the AI's windup progress, so pause and paralysis freeze the cue
        // together with the pending attack. Pulses get stronger and faster.
        float elapsed = progress * duration;
        float pulse = .5f + .5f * Mathf.Sin((1.8f * elapsed + 1.5f * elapsed * progress) * Mathf.PI * 2);
        SetWarningIntensity(.15f + .28f * progress + (.16f + .10f * progress) * pulse);
    }

    void SetWarningIntensity(float intensity)
    {
        warningIntensity = intensity;
        if (body == null || warningMaterial == null) return;
        if (warningProperties == null) warningProperties = new MaterialPropertyBlock();
        // Preserve SpriteRenderer's texture bindings and existing properties.
        body.GetPropertyBlock(warningProperties);
        warningProperties.SetFloat(WarningAmount, intensity);
        body.SetPropertyBlock(warningProperties);
    }

    void DrawTelegraph(float elapsed)
    {
        if (telegraphs == null) return;
        foreach (var line in telegraphs) if (line != null) line.enabled = false;
        Color orange = enemy.kind==4?new Color(1,.18f,.22f,.72f+.18f*Mathf.Sin(Time.time*9)):
            new Color(1, .48f, .12f, .72f + .18f * Mathf.Sin(Time.time * 9));
        if (enemy.state == "巨蟹预警") DrawArc(0, enemy.AttackCenter, 3, 0, 360, orange, .065f);
        else if (enemy.kind == 5 && enemy.state == "恢复" && elapsed < .24f)
            DrawArc(0, enemy.AttackCenter, 3, 0, 360, new Color(1, .35f, .12f, 1 - elapsed / .24f), .11f);
        else if (enemy.state == "巨浪预警")
        {
            // ShootRing skips i%8<2: 0/15, 120/135 and 240/255 degrees.
            // Arc boundaries sit halfway between these exact projectile lanes.
            for (int i = 0; i < 3; i++) DrawArc(i, transform.position, 3, 22.5f + i * 120, 112.5f + i * 120, new Color(.24f, .92f, 1, .88f), .09f);
        }
        else if (enemy.state == "巨口预警" || enemy.state == "深渊巨口")
        {
            Vector2 mouth = MouthWorldPosition;
            DrawArc(0, mouth, 9, 0, 360, new Color(.32f, .85f, 1, .38f), .045f);
            float radius = Mathf.Lerp(7.8f, 1.1f, Mathf.Repeat(elapsed * .6f, 1));
            for (int i = 0; i < 4; i++)
            {
                Vector2 outward = Quaternion.Euler(0, 0, i * 90 + 45) * Vector2.right;
                DrawArrow(i + 1, mouth + outward * radius, -outward, .48f, new Color(.44f, .9f, 1, .7f));
            }
        }
        else if (enemy.state == "撞墙眩晕" && skillVfx == null)
        {
            Vector2 top = body.bounds.center + Vector3.up * (body.bounds.extents.y + .22f);
            for (int i = 0; i < 3; i++)
            {
                Vector2 p = top + new Vector2((i - 1) * .35f, Mathf.Sin(Time.time * 5 + i) * .07f);
                DrawArrow(i, p, Vector2.up, .13f, new Color(1, .88f, .28f, .9f));
            }
        }
    }

    LineRenderer PrepareLine(int index, Color color, float width, int points)
    {
        var line = telegraphs[index];
        line.enabled = true;
        line.startColor = line.endColor = color;
        line.startWidth = line.endWidth = width;
        line.positionCount = points;
        return line;
    }

    void DrawArc(int index, Vector2 center, float radius, float start, float end, Color color, float width)
    {
        int steps = Mathf.Max(8, Mathf.CeilToInt((end - start) / 6));
        var line = PrepareLine(index, color, width, steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            float angle = Mathf.Lerp(start, end, i / (float)steps) * Mathf.Deg2Rad;
            line.SetPosition(i, center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
        }
    }

    void DrawArrow(int index, Vector2 point, Vector2 direction, float size, Color color)
    {
        Vector2 across = new Vector2(-direction.y, direction.x);
        var line = PrepareLine(index, color, .055f, 3);
        line.SetPosition(0, point - direction * size + across * size * .55f);
        line.SetPosition(1, point);
        line.SetPosition(2, point - direction * size - across * size * .55f);
    }

    void OnDisable()
    {
        ClearAttackVisuals();
    }
    public void ClearAttackVisuals()
    {
        SetWarningIntensity(0);
        if (telegraphs != null) foreach (var line in telegraphs) if (line != null) line.enabled = false;
        if (attackPixels != null) attackPixels.Clear();
        if (skillVfx != null) skillVfx.Clear();
    }
    void LateUpdate(){if(enemy!=null&&(enemy.IsDefeated||enemy.game==null||enemy.game.Phase!=RegrowthPhase.Playing))ClearAttackVisuals();}

    void OnDestroy()
    {
        if (lineMaterial != null) Destroy(lineMaterial);
        if (warningMaterial != null) Destroy(warningMaterial);
    }
}

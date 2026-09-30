using UnityEngine;

// The original component still owns feeding, damage, audio and knockback.
// Only this component drives ordinary reef swimming.
[RequireComponent(typeof(EatableMovement), typeof(Rigidbody2D))]
public sealed class ReferenceReefSwimmer : MonoBehaviour
{
    public LayerMask terrainLayers = 1 << 9;
    public float swimRadius = 4f;
    public float swimSpeed = 1.1f;
    private const float FleeEnterDistance = 2.5f;
    private const float FleeExitDistance = 3.6f;
    private const float BlockedRetryDelay = 0.35f;
    private EatableMovement fish;
    private Rigidbody2D body;
    private Collider2D shape;
    private Transform player;
    private Vector2 home;
    private Vector2 destination;
    private Vector2 swimVelocity;
    private Vector2 facing = Vector2.right;
    private float nextDestination;
    private float previousHealth;
    private float recoilUntil;
    private float fleeUntil;
    private float blockedUntil;
    private bool fleeing;
    private bool hasDestination;
    private ContactFilter2D filter;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[8];

    private void Awake()
    {
        fish = GetComponent<EatableMovement>();
        fish.enabled = false;
        fish.immune = false;
        previousHealth = fish.health != null ? fish.health.currentHealth : 0f;
        if (fish.trail != null) { fish.trail.emitting = false; fish.trail.Clear(); }
        body = GetComponent<Rigidbody2D>();
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        shape = GetComponent<Collider2D>();
        home = body.position;
        destination = home;
        filter = new ContactFilter2D { useLayerMask = true, layerMask = terrainLayers, useTriggers = false };
        var playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null) player = playerObject.transform;
        nextDestination = Time.time + Random.Range(0.2f, 0.8f);
    }

    private void FixedUpdate()
    {
        Step(Time.time, Time.fixedDeltaTime);
    }

    private void Step(float now, float deltaTime)
    {
        if (fish.health != null && fish.health.currentHealth <= 0) return;
        if (fish.health != null)
        {
            if (fish.health.currentHealth < previousHealth)
            {
                recoilUntil = now + 0.2f;
                swimVelocity = Vector2.zero;
            }
            previousHealth = fish.health.currentHealth;
        }
        // Do not replace the existing bite/bubble impulse with steering.
        if (now < recoilUntil || shape == null || !shape.enabled) return;

        Vector2 position = body.position;
        float playerDistance = player != null ? Vector2.Distance(position, player.position) : float.PositiveInfinity;
        if (!fleeing && playerDistance < FleeEnterDistance)
        {
            fleeing = true;
            fleeUntil = now + 0.8f;
        }
        else if (fleeing && playerDistance > FleeExitDistance && now >= fleeUntil)
        {
            fleeing = false;
            // The old target may point straight back toward the player.
            hasDestination = false;
            nextDestination = now;
        }

        if (now < blockedUntil)
        {
            StopSwimming(position);
            return;
        }

        if (hasDestination && Vector2.Distance(position, destination) < 0.2f)
        {
            hasDestination = false;
            nextDestination = Mathf.Min(nextDestination, now + 0.25f);
        }
        if (now >= nextDestination) ChooseDestination(position, now);

        Vector2 direction = hasDestination ? (destination - position).normalized : Vector2.zero;
        float speed = swimSpeed;
        if (fleeing && player != null)
        {
            Vector2 away = position - (Vector2)player.position;
            if (away.sqrMagnitude > 0.0001f && ClearPath(away.normalized, 0.65f))
            {
                direction = away.normalized;
                speed *= 1.7f;
            }
        }

        swimVelocity = Vector2.MoveTowards(swimVelocity, direction * speed, swimSpeed * 4f * deltaTime);
        Vector2 step = swimVelocity * deltaTime;
        if (!fleeing && hasDestination)
            step = Vector2.ClampMagnitude(step, Vector2.Distance(position, destination));

        if (step.sqrMagnitude > 0.000001f && !ClearPath(step.normalized, step.magnitude + 0.08f))
        {
            // A failed cast must stop the previous MovePosition velocity. Also
            // wait before choosing again instead of rerolling every physics tick.
            hasDestination = false;
            blockedUntil = nextDestination = now + BlockedRetryDelay;
            StopSwimming(position);
            return;
        }
        body.MovePosition(position + step);
        if (step.sqrMagnitude > 0.000001f) UpdateFacing(step.normalized, deltaTime);
    }

    private void ChooseDestination(Vector2 position, float now)
    {
        bool found = false;
        for (int i = 0; i < 12; i++)
        {
            Vector2 candidate = home + Random.insideUnitCircle * swimRadius;
            Vector2 travel = candidate - position;
            if (travel.sqrMagnitude < 0.25f) continue;
            if (player != null && Vector2.Distance(candidate, player.position) < FleeEnterDistance + 0.4f) continue;
            if (!ClearPath(travel.normalized, travel.magnitude + 0.12f)) continue;
            destination = candidate;
            hasDestination = found = true;
            break;
        }
        nextDestination = now + (found ? Random.Range(2f, 5f) : BlockedRetryDelay);
        if (!found) hasDestination = false;
    }

    private bool ClearPath(Vector2 direction, float distance)
    {
        return shape.Cast(direction, filter, hits, distance) == 0;
    }

    private void StopSwimming(Vector2 position)
    {
        swimVelocity = Vector2.zero;
        // MovePosition(currentPosition) alone does not reliably cancel an
        // existing dynamic-body velocity when its displacement is zero.
        // This path is never reached during the protected knockback interval.
        body.velocity = Vector2.zero;
        body.MovePosition(position);
    }

    private void UpdateFacing(Vector2 direction, float deltaTime)
    {
        // Keep the previous left/right choice during near-vertical movement.
        // Tiny horizontal changes otherwise flip the discrete sprite clips.
        if (Mathf.Abs(direction.x) >= 0.18f) facing.x = direction.x;
        facing.y = direction.y;
        if (fish.animator == null) return;
        fish.animator.SetFloat("Horizontal", facing.x, 0.12f, deltaTime);
        fish.animator.SetFloat("Vertical", facing.y, 0.12f, deltaTime);
    }
}

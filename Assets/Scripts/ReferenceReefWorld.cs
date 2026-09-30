using UnityEngine;

/// <summary>Camera and collision support scoped to the reference reef scene.</summary>
[DefaultExecutionOrder(500)]
public sealed class ReferenceReefWorld : MonoBehaviour
{
    public Camera targetCamera;
    public StoryMovement playerMovement;
    public Transform regrowthPlayer;
    public RegrowthGame regrowthGame;
    public Rect worldBounds = new Rect(-20f, -44.75f, 104.5f, 58.8125f);
    public bool overview;
    public float playCameraSize = 5.5f;
    public LayerMask terrainLayers = 1 << 9;

    private const float Skin = 0.025f;
    private readonly RaycastHit2D[] castHits = new RaycastHit2D[32];
    private readonly Collider2D[] overlaps = new Collider2D[32];
    private Collider2D[] playerColliders;
    private StoryMovement boundMovement;
    private Transform playerRoot;
    private Rigidbody2D playerBody;
    private Vector2 safePosition;
    private bool hasSafePosition;
    private float nextPlayerSearch;

    private void OnEnable()
    {
        hasSafePosition = false;
    }

    private void Start()
    {
        if(regrowthPlayer!=null)return;
        // A fresh game must start on the protagonist, even after a map preview.
        overview = false;
        ResetSafePosition();
        FrameCamera(true);
    }

    private void LateUpdate()
    {
        if(regrowthPlayer!=null){if(regrowthGame!=null)overview=regrowthGame.MapOverview;return;}
        if (BindPlayer())
            ResolveMovement();

        if (Input.GetKeyDown(KeyCode.F))
        {
            FocusPlayer();
        }
        else if (Input.GetKeyDown(KeyCode.M))
        {
            overview = !overview;
            FrameCamera(true);
        }
        else
        {
            FrameCamera();
        }
    }

    public void FocusPlayer()
    {
        overview = false;
        FrameCamera(true);
        var locator = GetComponent<ReferenceReefPlayerLocator>();
        if (locator != null) locator.ShowFor(4f);
    }

    private bool BindPlayer()
    {
        if (playerMovement == null && Time.unscaledTime >= nextPlayerSearch)
        {
            playerMovement = FindObjectOfType<StoryMovement>();
            nextPlayerSearch = Time.unscaledTime + 0.25f;
        }

        if (playerMovement == null || !playerMovement.isActiveAndEnabled)
        {
            hasSafePosition = false;
            return false;
        }

        if (boundMovement != playerMovement || playerRoot == null)
        {
            boundMovement = playerMovement;
            playerBody = playerMovement.rb2d;
            if (playerBody == null)
                playerBody = playerMovement.GetComponent<Rigidbody2D>();
            playerRoot = playerBody != null ? playerBody.transform : playerMovement.transform;
            playerColliders = playerRoot.GetComponentsInChildren<Collider2D>();
            hasSafePosition = false;
        }

        if (!hasSafePosition)
        {
            Physics2D.SyncTransforms();
            safePosition = playerRoot.position;
            hasSafePosition = true;
        }
        return true;
    }

    /// <summary>Call after intentionally teleporting or respawning the player.</summary>
    public void ResetSafePosition()
    {
        boundMovement = null;
        hasSafePosition = false;
        BindPlayer();
    }

    private bool IsPlayerShape(Collider2D shape)
    {
        return shape != null && shape.enabled && shape.gameObject.activeInHierarchy &&
               !shape.isTrigger &&
               (playerBody == null || shape.attachedRigidbody == playerBody);
    }

    private void SetPlayerPosition(Vector2 position)
    {
        Vector3 worldPosition = playerRoot.position;
        worldPosition.x = position.x;
        worldPosition.y = position.y;
        playerRoot.position = worldPosition;
        if (playerBody != null)
            playerBody.position = position;
        Physics2D.SyncTransforms();
    }

    private void RemoveInwardVelocity(Vector2 normal)
    {
        if (playerBody == null)
            return;
        float inward = Vector2.Dot(playerBody.velocity, normal);
        if (inward < 0f)
            playerBody.velocity -= normal * inward;
    }

    private void ResolveMovement()
    {
        // StoryMovement writes the Transform while boosts move its Rigidbody2D.
        // Sweep the real collider shapes from the previous accepted position so
        // neither source can cross a thin wall between rendered frames.
        Physics2D.SyncTransforms();
        Vector2 requested = playerRoot.position;
        Vector2 target = ClampPlayerToWorld(requested);
        if (target.x != requested.x)
            RemoveInwardVelocity(target.x < requested.x ? Vector2.left : Vector2.right);
        if (target.y != requested.y)
            RemoveInwardVelocity(target.y < requested.y ? Vector2.down : Vector2.up);

        Vector2 remaining = target - safePosition;
        if (remaining.sqrMagnitude < 0.0000001f)
        {
            if ((requested - target).sqrMagnitude > 0f)
                SetPlayerPosition(target);
            return;
        }

        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(terrainLayers);
        filter.useTriggers = false;

        Vector2 resolved = safePosition;
        SetPlayerPosition(resolved);
        for (int step = 0; step < 4 && remaining.sqrMagnitude > 0.0000001f; step++)
        {
            float distance = remaining.magnitude;
            Vector2 direction = remaining / distance;
            RaycastHit2D nearest = new RaycastHit2D();
            float nearestDistance = float.PositiveInfinity;

            foreach (Collider2D shape in playerColliders)
            {
                if (!IsPlayerShape(shape))
                    continue;
                int count = shape.Cast(direction, filter, castHits, distance + Skin, true);
                for (int index = 0; index < count; index++)
                {
                    RaycastHit2D hit = castHits[index];
                    if (hit.collider != null && hit.distance < nearestDistance &&
                        Vector2.Dot(direction, hit.normal) < -0.0001f)
                    {
                        nearest = hit;
                        nearestDistance = hit.distance;
                    }
                }
            }

            if (nearest.collider == null)
            {
                resolved += remaining;
                remaining = Vector2.zero;
            }
            else
            {
                float travel = Mathf.Clamp(nearestDistance - Skin, 0f, distance);
                resolved += direction * travel;
                remaining -= direction * travel;
                float inward = Vector2.Dot(remaining, nearest.normal);
                if (inward < 0f)
                    remaining -= nearest.normal * inward;
                RemoveInwardVelocity(nearest.normal);
            }
            SetPlayerPosition(resolved);
        }

        // Reject endpoints inside terrain, including concave corners.
        foreach (Collider2D shape in playerColliders)
        {
            if (!IsPlayerShape(shape))
                continue;
            int count = shape.OverlapCollider(filter, overlaps);
            for (int index = 0; index < count; index++)
            {
                Collider2D other = overlaps[index];
                if (other == null || (playerBody != null && other.attachedRigidbody == playerBody))
                    continue;
                ColliderDistance2D separation = shape.Distance(other);
                if (separation.isValid && separation.distance < -0.002f)
                {
                    SetPlayerPosition(safePosition);
                    if (playerBody != null)
                        playerBody.velocity = Vector2.zero;
                    return;
                }
            }
        }
        safePosition = resolved;
    }

    private Vector2 ClampPlayerToWorld(Vector2 position)
    {
        Bounds bounds = new Bounds(playerRoot.position, Vector3.zero);
        foreach (Collider2D shape in playerColliders)
            if (IsPlayerShape(shape))
                bounds.Encapsulate(shape.bounds);

        float minX = worldBounds.xMin + position.x - bounds.min.x + Skin;
        float maxX = worldBounds.xMax + position.x - bounds.max.x - Skin;
        float minY = worldBounds.yMin + position.y - bounds.min.y + Skin;
        float maxY = worldBounds.yMax + position.y - bounds.max.y - Skin;
        return new Vector2(ClampAxis(position.x, minX, maxX), ClampAxis(position.y, minY, maxY));
    }

    /// <summary>Frame the full reference or follow the player; instant is useful for editor previews.</summary>
    public void FrameCamera(bool instant = false)
    {
        if (targetCamera == null)
            targetCamera = Camera.main;
        if (targetCamera == null || worldBounds.width <= 0f || worldBounds.height <= 0f)
            return;

        float aspect = Mathf.Max(targetCamera.aspect, 0.01f);
        targetCamera.orthographic = true;
        float halfHeight = overview
            ? Mathf.Max(worldBounds.height * 0.5f, worldBounds.width * 0.5f / aspect)
            : Mathf.Max(0.1f, playCameraSize);
        targetCamera.orthographicSize = halfHeight;
        float halfWidth = halfHeight * aspect;

        Vector2 destination = worldBounds.center;
        if (!overview && playerMovement != null && playerMovement.gameObject.activeInHierarchy)
            destination = playerMovement.transform.position;
        destination.x = ClampAxis(destination.x, worldBounds.xMin + halfWidth, worldBounds.xMax - halfWidth);
        destination.y = ClampAxis(destination.y, worldBounds.yMin + halfHeight, worldBounds.yMax - halfHeight);

        Vector3 current = targetCamera.transform.position;
        Vector2 next = instant || !Application.isPlaying
            ? destination
            : Vector2.Lerp(current, destination, 1f - Mathf.Exp(-8f * Time.deltaTime));
        // Clamp after smoothing too, so a resized viewport cannot reveal an edge.
        next.x = ClampAxis(next.x, worldBounds.xMin + halfWidth, worldBounds.xMax - halfWidth);
        next.y = ClampAxis(next.y, worldBounds.yMin + halfHeight, worldBounds.yMax - halfHeight);
        targetCamera.transform.position = new Vector3(next.x, next.y, current.z);
    }

    private static float ClampAxis(float value, float minimum, float maximum)
    {
        return minimum <= maximum ? Mathf.Clamp(value, minimum, maximum) : (minimum + maximum) * 0.5f;
    }
}

using UnityEngine;

// Inset body colliders: transparent sprite margins and decorative tentacles are not hurtboxes.
public static class RegrowthContact
{
    public static CapsuleCollider2D AddBody(SpriteRenderer renderer)
    {
        var collider=renderer.gameObject.AddComponent<CapsuleCollider2D>();
        Bounds bounds=renderer.sprite.bounds;
        collider.size=(Vector2)bounds.size*.65f;
        collider.offset=bounds.center;
        collider.direction=bounds.size.x>bounds.size.y?CapsuleDirection2D.Horizontal:CapsuleDirection2D.Vertical;
        collider.isTrigger=true;
        return collider;
    }

    public static bool Touching(Collider2D first,Collider2D second)
    {
        // Movement is transform-based; synchronize before querying the current frame's shapes.
        Physics2D.SyncTransforms();
        ColliderDistance2D contact=first.Distance(second);
        return contact.isValid&&contact.isOverlapped;
    }
}

using UnityEngine;

// Ambient seabed crab. This does not change fish combat or feeding behaviour.
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class CrabPatrol : MonoBehaviour
{
    [Min(0)] public float halfWidth = 0.65f;
    [Min(0)] public float speed = 0.3f;
    public bool startLeft;
    private Animator animator;
    private Vector3 origin;
    private float elapsed;
    private string state;

    private void Start()
    {
        animator = GetComponent<Animator>();
        origin = transform.position;
        Play("Idle");
    }
    private void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed < 1 || halfWidth <= 0 || speed <= 0) return;
        float offset = Mathf.PingPong((elapsed - 1) * speed + halfWidth, halfWidth * 2) - halfWidth;
        if (startLeft) offset = -offset;
        float nextX = origin.x + offset;
        Play(nextX > transform.position.x ? "Walk Right" : "Walk Left");
        transform.position = new Vector3(nextX, origin.y, origin.z);
    }
    private void Play(string next)
    {
        if (state == next) return;
        state = next;
        animator.Play(next);
    }
}

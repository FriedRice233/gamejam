using UnityEngine;

// A harmless sprite echo of confirmed defeated prey. Gameplay reward logic is
// deliberately absent here, so swallowing cannot grant a second drop or XP.
public sealed class RegrowthMealEffect : MonoBehaviour
{
    public const float Duration = .53f;
    [SerializeField] RegrowthGame game;
    [SerializeField] SpriteRenderer prey;
    [SerializeField] Vector3 source, sourceScale;
    [SerializeField] float age;
    [SerializeField] bool playEatingAudio, eatingAudioPlayed;
    [SerializeField] RegrowthCombatPixels pixels;
    public float Age { get { return age; } }
    public bool MouthOpen { get { return age >= .065f && age < .46f; } }

    public void Initialize(RegrowthGame owner, Sprite sprite, Material material, Vector3 position, Vector3 scale, Quaternion rotation, bool flip, bool audibleMeal = false)
    {
        game = owner; source = position; sourceScale = scale;
        playEatingAudio = audibleMeal; eatingAudioPlayed = false;
        var ghost = new GameObject("Prey sprite only - no collider"); ghost.transform.SetParent(transform, false);
        prey = ghost.AddComponent<SpriteRenderer>(); prey.sprite = sprite; prey.sharedMaterial = material;
        prey.flipX = flip; prey.sortingLayerName = "GameObjects"; prey.sortingOrder = 23;
        prey.transform.rotation = rotation;
        pixels = RegrowthCombatPixels.Create(transform, "Pixel mouth and feeding bubbles", 25);
        Render();
    }

    void Update() { Advance(game != null && game.Phase == RegrowthPhase.Won ? Time.unscaledDeltaTime : Time.deltaTime); }
    public void Advance(float seconds)
    {
        if (game == null || game.actor == null || game.Phase == RegrowthPhase.Dead) { Finish(); return; }
        if (game.MenuOpen || game.PendingUpgrades > 0 || (Time.timeScale == 0 && game.Phase != RegrowthPhase.Won)) return;
        age += Mathf.Max(0, seconds);
        if (playEatingAudio && !eatingAudioPlayed && age >= .33f)
        {
            eatingAudioPlayed = true;
            if (game.playerAudio != null) game.playerAudio.PlayEat();
        }
        if (age >= Duration) { Finish(); return; }
        Render();
    }

    void Render()
    {
        if (prey == null || pixels == null) return;
        Vector2 mouth = (game.playerArt != null ? game.playerArt.faceOffset : new Vector2(0, -.17f)) + new Vector2(0, -.16f);
        Vector3 destination = game.actor.TransformPoint(mouth);
        float pull = Mathf.SmoothStep(0, 1, Mathf.Clamp01((age - .08f) / .31f));
        prey.transform.position = Vector3.Lerp(source, destination, pull) + Vector3.up * (Mathf.Sin(pull * Mathf.PI) * .14f);
        float shrink = Mathf.Lerp(1, .035f, pull);
        Vector3 parentScale = transform.lossyScale;
        prey.transform.localScale = new Vector3(sourceScale.x / parentScale.x, sourceScale.y / parentScale.y, 1) * shrink;
        prey.color = new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((pull - .82f) / .18f)));
        prey.enabled = age < .40f;
        if (game.PlayerVisual != null) game.PlayerVisual.SetFeeding(this, MouthOpen);
        pixels.Begin();
        if (MouthOpen)
        {
            float open = Mathf.Min(Mathf.Clamp01((age - .065f) / .07f), Mathf.Clamp01((.46f - age) / .08f));
            float width = .22f + .06f * open, height = .06f + .21f * open;
            Color rim = new Color(.32f, .55f, .88f), inside = new Color(.025f, .065f, .17f);
            pixels.Quad(mouth, new Vector2(width, height * .65f), rim);
            pixels.Quad(mouth, new Vector2(width * .7f, height), rim);
            pixels.Quad(mouth, new Vector2(width - .05f, height * .62f), inside);
            pixels.Quad(mouth, new Vector2(width * .62f, height - .045f), inside);
            pixels.Quad(mouth + Vector2.down * height * .23f, new Vector2(width * .4f, .035f), new Color(.68f, .64f, 1));
        }
        if (age >= .33f)
        {
            float t = (age - .33f) / .2f;
            for (int i = 0; i < 5; i++)
            {
                Vector2 p = mouth + new Vector2((i - 2) * (.075f + t * .05f), .10f + t * (.17f + (i % 2) * .08f));
                pixels.Dot(p, .035f, new Color(.62f, 1, .91f, 1 - t));
            }
        }
        pixels.End();
    }

    void Finish()
    {
        if (game != null && game.PlayerVisual != null) game.PlayerVisual.SetFeeding(this, false);
        if (pixels != null) pixels.Clear();
        if (prey != null) prey.enabled = false;
        enabled = false;
        if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
    }
    void OnDestroy() { if (game != null && game.PlayerVisual != null) game.PlayerVisual.SetFeeding(this, false); }
}

using UnityEngine;

// The reef is a side-view map. Its soundscape follows the swimmer, not the
// camera's Z distance or the camera movement used by the overview map.
[DisallowMultipleComponent]
public sealed class ReefSoundscape : MonoBehaviour
{
    public Transform player;
    public AudioSource ambience, shallowMusic, deepMusic;
    [Range(0f, 1f)] public float ambienceVolume = .70f;
    [Range(0f, 1f)] public float shallowVolume = .75f;
    [Range(0f, 1f)] public float deepVolume = .75f;
    [Min(.1f)] public float crossfadeSeconds = 2.5f;
    public float shallowEdgeY = -12f;
    public float deepEdgeY = -24f;
    public float DeepBlend { get; private set; }
    float duckUntil;
    public void DuckFor(float seconds)
    {
        duckUntil = Mathf.Max(duckUntil, Time.unscaledTime + seconds);
        ApplyGains();
    }

    void OnEnable()
    {
        AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat("MasterVolume", AudioListener.volume));
        DeepBlend = EvaluateDepth(player == null ? shallowEdgeY : player.position.y);
        ApplyGains();
        EnsurePlaying(ambience);
        EnsurePlaying(shallowMusic);
        EnsurePlaying(deepMusic);
    }

    public float EvaluateDepth(float y)
    {
        float span = Mathf.Max(.01f, shallowEdgeY - deepEdgeY);
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((shallowEdgeY - y) / span));
    }

    public void GetMusicGains(float blend, out float shallow, out float deep)
    {
        blend = Mathf.Clamp01(blend);
        // Equal-power fades avoid a quiet seam where the two regions meet.
        shallow = shallowVolume * Mathf.Sqrt(1f - blend);
        deep = deepVolume * Mathf.Sqrt(blend);
    }

    void Update()
    {
        float target = EvaluateDepth(player == null ? shallowEdgeY : player.position.y);
        DeepBlend = Mathf.MoveTowards(DeepBlend, target, Time.unscaledDeltaTime / Mathf.Max(.1f, crossfadeSeconds));
        ApplyGains();
        if (AudioListener.pause) return;
        EnsurePlaying(ambience);
        EnsurePlaying(shallowMusic);
        EnsurePlaying(deepMusic);
    }

    void ApplyGains()
    {
        GetMusicGains(DeepBlend, out float shallow, out float deep);
        // Briefly give confirmed impacts and jet casts room in the mix.
        float duck = duckUntil <= 0 ? 1 : Mathf.Lerp(.45f, 1f, Mathf.Clamp01((Time.unscaledTime - duckUntil) / .35f));
        if (ambience != null) ambience.volume = ambienceVolume * duck;
        if (shallowMusic != null) shallowMusic.volume = shallow * duck;
        if (deepMusic != null) deepMusic.volume = deep * duck;
    }

    static void EnsurePlaying(AudioSource source)
    {
        if (source == null || !source.isActiveAndEnabled || source.mute ||
            source.clip == null || source.isPlaying || AudioListener.pause) return;
        // The three long clips stream and loop independently. A quiet region
        // keeps its playhead, so crossing a boundary never replays an intro.
        source.Play();
    }

    void OnDisable()
    {
        if (ambience != null) ambience.Stop();
        if (shallowMusic != null) shallowMusic.Stop();
        if (deepMusic != null) deepMusic.Stop();
    }
}

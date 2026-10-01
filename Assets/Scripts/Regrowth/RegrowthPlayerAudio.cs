using UnityEngine;

// Attack, successful casts and feeding have separate sound events. Movement,
// failed casts and non-fatal damage never trigger the feeding sound.
[DisallowMultipleComponent]
public sealed class RegrowthPlayerAudio : MonoBehaviour
{
    // Preserve serialized scene links and the user's existing volume settings.
    public AudioSource dashSource;
    public AudioSource hitSource;
    public ReefSoundscape soundscape;
    public AudioSource swingSource;
    public AudioSource skillSource;
    public AudioClip meleeSwingClip;
    public AudioClip[] abilityClips = new AudioClip[RegrowthAbilities.Count];

    public int SwingPlayCount { get; private set; }
    public int EatPlayCount { get; private set; }
    public int DashPlayCount { get; private set; }
    // Legacy diagnostics used this name for Chomp; it now counts food only.
    public int HitPlayCount { get { return EatPlayCount; } }

    readonly int[] abilityPlayCounts = new int[RegrowthAbilities.Count];
    static readonly string[] AbilityResources = {
        "ability-sweep", "ability-dash", null, null, "ability-ink",
        null, "ability-camouflage", null, "ability-saliva", "ability-barrier"
    };

    void Awake() { EnsureReady(); }
    void OnEnable() { EnsureReady(); }

    public void EnsureReady()
    {
        if (meleeSwingClip == null)
            meleeSwingClip = Resources.Load<AudioClip>("RegrowthAudio/melee-swing");
        if (abilityClips == null || abilityClips.Length != RegrowthAbilities.Count)
        {
            var previous = abilityClips;
            abilityClips = new AudioClip[RegrowthAbilities.Count];
            if (previous != null)
                System.Array.Copy(previous, abilityClips, Mathf.Min(previous.Length, abilityClips.Length));
        }
        for (int i = 0; i < AbilityResources.Length; i++)
            if (abilityClips[i] == null && AbilityResources[i] != null)
                abilityClips[i] = Resources.Load<AudioClip>("RegrowthAudio/" + AbilityResources[i]);

        if (swingSource == null) swingSource = FindOrCreateSource("Tentacle swing sound", .70f, 20);
        if (skillSource == null) skillSource = FindOrCreateSource("Active skill sound", .72f, 22);
        if (swingSource.clip == null) swingSource.clip = meleeSwingClip;
        if (skillSource.clip == null) skillSource.clip = abilityClips[0];

        // Old scenes referenced a menu-hover sound. Keep their source settings
        // while replacing only that clip with the authored underwater jet.
        if (dashSource != null && abilityClips[1] != null && dashSource.clip != abilityClips[1])
            dashSource.clip = abilityClips[1];
    }

    AudioSource FindOrCreateSource(string childName, float volume, int priority)
    {
        Transform child = transform.Find(childName);
        if (child != null)
        {
            var existing = child.GetComponent<AudioSource>();
            if (existing != null) return existing;
        }
        else
        {
            var created = new GameObject(childName);
            created.transform.SetParent(transform, false);
            child = created.transform;
        }
        var source = child.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.spatialize = false;
        source.dopplerLevel = 0f;
        source.reverbZoneMix = 0f;
        source.volume = volume;
        source.priority = priority;
        source.ignoreListenerVolume = false;
        source.ignoreListenerPause = false;
        return source;
    }

    bool PlayClip(AudioSource source, AudioClip clip, float duckSeconds)
    {
        if (!isActiveAndEnabled || source == null || !source.isActiveAndEnabled ||
            source.mute || clip == null || AudioListener.pause)
            return false;
        // OneShot allows a new accepted swing to start immediately, even while
        // the previous watery tail is still audible. Do not restart that tail.
        source.PlayOneShot(clip);
        if (soundscape != null) soundscape.DuckFor(duckSeconds);
        return true;
    }

    public bool PlayMeleeSwing()
    {
        if (!isActiveAndEnabled) return false;
        EnsureReady();
        if (!PlayClip(swingSource, meleeSwingClip, .18f)) return false;
        SwingPlayCount++;
        return true;
    }

    public bool PlayEat()
    {
        if (!isActiveAndEnabled) return false;
        // Chomp remains the original scene asset; never replace it with a cast.
        if (!PlayClip(hitSource, hitSource == null ? null : hitSource.clip, .30f)) return false;
        EatPlayCount++;
        return true;
    }

    public bool PlayAbility(int ability)
    {
        if (!isActiveAndEnabled || !RegrowthAbilities.IsActive(ability)) return false;
        EnsureReady();
        var source = ability == 1 && dashSource != null ? dashSource : skillSource;
        float duckSeconds = ability == 4 ? .55f : ability == 1 ? .45f : .35f;
        if (!PlayClip(source, abilityClips[ability], duckSeconds)) return false;
        abilityPlayCounts[ability]++;
        if (ability == 1) DashPlayCount++;
        return true;
    }

    public int AbilityPlayCount(int ability)
    {
        return ability >= 0 && ability < abilityPlayCounts.Length ? abilityPlayCounts[ability] : 0;
    }

    public AudioClip ClipForAbility(int ability)
    {
        if (!RegrowthAbilities.IsActive(ability)) return null;
        EnsureReady();
        return abilityClips[ability];
    }

    public bool PlayDash() { return PlayAbility(1); }
    public bool PlayHit() { return PlayEat(); }

    void OnDisable()
    {
        if (dashSource != null) dashSource.Stop();
        if (hitSource != null) hitSource.Stop();
        if (swingSource != null) swingSource.Stop();
        if (skillSource != null) skillSource.Stop();
    }
}

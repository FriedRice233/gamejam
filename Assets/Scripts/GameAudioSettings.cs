using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Persistent master volume; effects mute independently from the authored Music objects.
public class GameAudioSettings : MonoBehaviour
{
    static GameAudioSettings instance;
    public static float Volume {get;private set;}
    public static bool EffectsEnabled {get;private set;}
    readonly Dictionary<AudioSource,bool> muted=new Dictionary<AudioSource,bool>();
    float nextScan;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        Volume=Mathf.Clamp01(PlayerPrefs.GetFloat("MasterVolume",1));
        // The effects toggle was removed from Options. Clear any old muted
        // preference so players cannot be stuck with silent effects.
        EffectsEnabled=true;AudioListener.volume=Volume;
        if(PlayerPrefs.HasKey("SoundEffectsEnabled"))
        {
            PlayerPrefs.DeleteKey("SoundEffectsEnabled");
            PlayerPrefs.Save();
        }
        if(instance==null){var go=new GameObject("Audio Settings");instance=go.AddComponent<GameAudioSettings>();DontDestroyOnLoad(go);}
        else instance.ApplyEffects();
    }
    void OnEnable(){SceneManager.sceneLoaded+=Loaded;}
    void OnDisable(){SceneManager.sceneLoaded-=Loaded;}
    void Loaded(Scene scene,LoadSceneMode mode){ApplyEffects();}
    void Update(){if(Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+.2f;ApplyEffects();}}
    public static void SetVolume(float value){Volume=Mathf.Clamp01(value);AudioListener.volume=Volume;PlayerPrefs.SetFloat("MasterVolume",Volume);}
    public static void SetEffects(bool enabled){EffectsEnabled=enabled;PlayerPrefs.SetInt("SoundEffectsEnabled",enabled?1:0);if(instance!=null)instance.ApplyEffects();}
    public static bool IsMusic(AudioSource source)
    {for(var t=source.transform;t!=null;t=t.parent)if(t.name=="Music"||t.name.StartsWith("Synced audio - Music"))return true;return false;}
    void ApplyEffects()
    {
        foreach(var source in new List<AudioSource>(muted.Keys))
        {
            if(source==null){muted.Remove(source);continue;}
            if(EffectsEnabled||IsMusic(source)){source.mute=muted[source];muted.Remove(source);}
        }
        if(EffectsEnabled)return;
        foreach(var source in FindObjectsOfType<AudioSource>(true))
        {
            if(IsMusic(source))continue;
            if(!muted.ContainsKey(source))muted.Add(source,source.mute);
            source.mute=true;
        }
    }
    void OnApplicationQuit(){PlayerPrefs.Save();}
}

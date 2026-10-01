#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
[InitializeOnLoad]
public static class MainMenuValidation
{
    static MainMenuValidation(){EditorApplication.update+=Tick;}
    public static void Run(){EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");SessionState.SetBool("MenuProbe",true);EditorApplication.isPlaying=true;}
    static void Tick(){if(SessionState.GetBool("MenuProbe",false)&&EditorApplication.isPlaying&&!EditorApplication.isCompiling&&UnityEngine.Object.FindObjectOfType<MainMenuController>()!=null){SessionState.SetBool("MenuProbe",false);new GameObject("Menu probe").AddComponent<MenuProbe>();}}
}
public class MenuProbe:MonoBehaviour
{
    int checks,errors;string report="";float oldVolume;bool oldEffects;
    void Awake(){DontDestroyOnLoad(gameObject);oldVolume=GameAudioSettings.Volume;oldEffects=GameAudioSettings.EffectsEnabled;StartCoroutine(Guard());}
    void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;report+="PASS "+name+"\n";}
    IEnumerator Guard(){var test=Run();while(true){object current;try{if(!test.MoveNext())break;current=test.Current;}catch(Exception e){errors++;report+=e+"\n";break;}yield return current;}GameAudioSettings.SetVolume(oldVolume);GameAudioSettings.SetEffects(oldEffects);PlayerPrefs.Save();File.WriteAllText("menu-runtime-validation.txt",report+"Checks: "+checks+" Errors: "+errors);EditorApplication.Exit(errors==0?0:1);}
    IEnumerator Run()
    {
        yield return null;
        var menu=FindObjectOfType<MainMenuController>();Check(menu!=null,"Main menu controller loaded");
        var music=GameObject.Find("Music").GetComponent<AudioSource>();bool musicMute=music.mute;
        var effect=new GameObject("Test sound effect").AddComponent<AudioSource>();
        GameAudioSettings.SetVolume(.37f);Check(Mathf.Approximately(AudioListener.volume,.37f)&&Mathf.Approximately(PlayerPrefs.GetFloat("MasterVolume"),.37f),"Slider applies and stores master volume");
        GameAudioSettings.SetEffects(false);Check(effect.mute&&music.mute==musicMute,"Effects off mutes SFX but preserves music");
        GameAudioSettings.SetEffects(true);Check(!effect.mute,"Effects on restores SFX");
        GameAudioSettings.SetEffects(false);menu.StartGame();yield return null;yield return null;
        Check(SceneManager.GetActiveScene().name=="Level","Start enters Level");Check(Mathf.Approximately(AudioListener.volume,.37f)&&!GameAudioSettings.EffectsEnabled,"Audio settings survive scene change");
    }
}
#endif

using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(SpriteRenderer))]
public class MainMenuController : MonoBehaviour
{
    const string LanguagePref = "MainMenuLanguage";
    SpriteRenderer menu;
    bool showOptions,loading,volumeDragging;
    bool useChinese;
    GUIStyle label,heading,button;
    void Awake(){menu=GetComponent<SpriteRenderer>();useChinese=PlayerPrefs.GetInt(LanguagePref,0)==1;Time.timeScale=1;}
    void Update()
    {
        if (!showOptions) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { CloseOptions(); return; }
        UpdateVolumeDrag();
    }

    void UpdateVolumeDrag()
    {
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        if (scale <= 0f) return;
        Vector2 offset = new Vector2((Screen.width - 1280f * scale) * .5f,
            (Screen.height - 720f * scale) * .5f);
        Vector2 pointer = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        Rect hitArea = new Rect(offset.x + 425f * scale, offset.y + 292f * scale,
            430f * scale, 66f * scale);
        if (Input.GetMouseButtonDown(0) && hitArea.Contains(pointer)) volumeDragging = true;
        if (volumeDragging && Input.GetMouseButton(0))
        {
            float value = Mathf.Clamp01((pointer.x - offset.x - 440f * scale) / (400f * scale));
            if (!Mathf.Approximately(value, GameAudioSettings.Volume)) GameAudioSettings.SetVolume(value);
        }
        if (!Input.GetMouseButton(0)) volumeDragging = false;
    }
    void Styles()
    {
        if(label!=null)return;
        var font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","Arial"},24);
        label=new GUIStyle(GUI.skin.label){font=font,fontSize=22,alignment=TextAnchor.MiddleCenter};label.normal.textColor=new Color(.8f,1,1);
        heading=new GUIStyle(label){fontSize=30,fontStyle=FontStyle.Bold};
        button=new GUIStyle(GUI.skin.button){font=font,fontSize=22};
    }
    void OnGUI()
    {
        if(loading||Camera.main==null||menu.sprite==null)return;Styles();
        var camera=Camera.main;var min=camera.WorldToScreenPoint(menu.bounds.min);var max=camera.WorldToScreenPoint(menu.bounds.max);
        Rect image=new Rect(min.x,Screen.height-max.y,max.x-min.x,max.y-min.y);
        if(showOptions){DrawOptions();return;}
        if(MenuButton(image,new Rect(.389f,.497f,.255f,.111f),useChinese?"开始游戏":"START"))StartGame();
        if(MenuButton(image,new Rect(.389f,.637f,.255f,.102f),useChinese?"选项":"OPTIONS"))showOptions=true;
        if(MenuButton(image,new Rect(.389f,.768f,.255f,.110f),useChinese?"退出游戏":"EXIT"))Quit();
    }
    bool MenuButton(Rect image,Rect region,string text)
    {
        Rect area=new Rect(image.x+region.x*image.width,image.y+region.y*image.height,region.width*image.width,region.height*image.height);
        if(area.Contains(Event.current.mousePosition))Fill(area,new Color(.3f,1,1,.16f));
        var style=new GUIStyle(label){fontSize=Mathf.Clamp(Mathf.RoundToInt(area.height*.34f),14,40)};
        GUI.Label(area,text,style);return GUI.Button(area,GUIContent.none,GUIStyle.none);
    }
    void DrawOptions()
    {
        var old=GUI.matrix;float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
        GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)/2,(Screen.height-720*scale)/2),Quaternion.identity,Vector3.one*scale);
        Fill(new Rect(0,0,1280,720),new Color(.01f,.035f,.08f,.88f));
        Fill(new Rect(390,165,500,440),new Color(.025f,.12f,.2f,.99f));Fill(new Rect(390,165,500,3),Color.cyan);
        GUI.Label(new Rect(415,185,450,48),useChinese?"选项":"OPTIONS",heading);
        GUI.Label(new Rect(420,255,440,36),(useChinese?"音量  ":"VOLUME  ")+Mathf.RoundToInt(GameAudioSettings.Volume*100)+"%",label);
        Fill(new Rect(440,323,400,8),new Color(.01f,.035f,.055f));
        Fill(new Rect(440,323,400*GameAudioSettings.Volume,8),new Color(.1f,.77f,.84f));
        Fill(new Rect(440+400*GameAudioSettings.Volume-7,313,14,28),new Color(.72f,1f,1f));
        if(GUI.Button(new Rect(440,363,400,48),(useChinese?"音效  ":"SOUND EFFECTS  ")+(useChinese?(GameAudioSettings.EffectsEnabled?"开启":"关闭"):(GameAudioSettings.EffectsEnabled?"ON":"OFF")),button))GameAudioSettings.SetEffects(!GameAudioSettings.EffectsEnabled);
        GUI.Label(new Rect(440,420,400,28),useChinese?"语言":"LANGUAGE",label);
        if(useChinese)Fill(new Rect(437,457,196,52),Color.cyan);
        else Fill(new Rect(647,457,196,52),Color.cyan);
        if(GUI.Button(new Rect(440,460,190,46),"中文",button))SetLanguage(true);
        if(GUI.Button(new Rect(650,460,190,46),"English",button))SetLanguage(false);
        if(GUI.Button(new Rect(520,535,240,50),useChinese?"返回":"BACK",button))CloseOptions();
        GUI.matrix=old;
    }
    void SetLanguage(bool chinese)
    {
        if(useChinese==chinese)return;
        useChinese=chinese;
        PlayerPrefs.SetInt(LanguagePref,chinese?1:0);
        PlayerPrefs.Save();
    }
    static void Fill(Rect r,Color c){var old=GUI.color;GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;}
    public void StartGame(){if(loading)return;loading=true;PlayerPrefs.Save();Time.timeScale=1;SceneManager.LoadScene("Level");}
    void CloseOptions(){PlayerPrefs.Save();volumeDragging=false;showOptions=false;}
    public void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying=false;
#else
        Application.Quit();
#endif
    }
}

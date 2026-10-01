#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

// Run once on the original Level 1. Existing objects are kept inactive for reference.
public static class RegrowthLevelBuilder
{
    const string Folder="Assets/Regrowth";
    static Material material;static int index;
    static System.Random random=new System.Random(57);
    static float R(float a,float b){return a+(float)random.NextDouble()*(b-a);}
    public static RegrowthPlayerArt LoadPlayerArt()
    {
        var art=AssetDatabase.LoadAssetAtPath<RegrowthPlayerArt>("Assets/Regrowth/PlayerArtV3.asset");
        if(art==null||!art.IsComplete)throw new Exception("Install the complete V3 player art before rebuilding a scene.");
        return art;
    }
    public static void Build()
    {
        var playerArt=LoadPlayerArt();
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level 1.unity");
        if(UnityEngine.Object.FindObjectOfType<RegrowthGame>()!=null)throw new Exception("Level 1 already contains Regrowth; edit the existing scene instead of rebuilding.");
        Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
        material=new Material(Shader.Find("Sprites/Default"));AssetDatabase.CreateAsset(material,Folder+"/OceanColors.mat");
        var roots=scene.GetRootGameObjects();var archive=new GameObject("Original Level (archived)");
        foreach(var root in roots)root.transform.SetParent(archive.transform,true);archive.SetActive(false);
        var world=new GameObject("Regrowth Ocean");
        var shallow=new GameObject("01 Shallow Reef");shallow.transform.SetParent(world.transform);
        var deep=new GameObject("02 Deep Basin");deep.transform.SetParent(world.transform);
        for(int i=0;i<65;i++)
        {
            float t=i/64f;Color top=new Color(.025f,.48f,.56f),bottom=new Color(.014f,.028f,.105f);
            Quad("Water depth",world.transform,new Vector2(0,19.5f-i),new Vector2(72,1.04f),Color.Lerp(top,bottom,t),-100);
        }
        for(int i=0;i<9;i++)
        {
            float x=-38+i*10;
            Polygon("Sun shaft",shallow.transform,new[]{new Vector2(x,20),new Vector2(x+3,20),new Vector2(x-9,-9),new Vector2(x-14,-9)},new Color(.5f,1,.86f,.035f),-80);
        }
        Terrain("West reef shelf",shallow.transform,new Vector2(-22,-9),new Vector2(26,2),new Color(.06f,.23f,.25f));
        Terrain("East reef shelf",shallow.transform,new Vector2(24,-13),new Vector2(22,2),new Color(.05f,.19f,.24f));
        Terrain("Deep seabed",deep.transform,new Vector2(0,-44),new Vector2(70,2),new Color(.045f,.065f,.15f));
        Terrain("Deep west rock",deep.transform,new Vector2(-30,-29),new Vector2(7,3),new Color(.08f,.13f,.24f));
        Terrain("Deep east rock",deep.transform,new Vector2(28,-31),new Vector2(9,3),new Color(.08f,.13f,.24f));
        Wall("West world limit",world.transform,new Vector2(-35.5f,-12),new Vector2(1,66));
        Wall("East world limit",world.transform,new Vector2(35.5f,-12),new Vector2(1,66));
        Wall("Surface",world.transform,new Vector2(0,20.5f),new Vector2(72,1));
        for(int i=0;i<52;i++)
        {
            float x=i<18?R(-34,-10):i<32?R(14,34):R(-33,33);
            float y=i<18?-8:i<32?-12:-43;
            Plant(i<32?shallow.transform:deep.transform,new Vector2(x,y),i>=32);
        }
        for(int i=0;i<150;i++){float y=R(-42,19);Quad("Plankton",world.transform,new Vector2(R(-34,34),y),Vector2.one*R(.025f,.065f),new Color(.4f,1,.91f,.25f),-30);}
        var body=playerArt.bodyForms[4];
        var actor=new GameObject("Octopus");actor.transform.position=new Vector3(-12,8,0);actor.AddComponent<SpriteRenderer>().sortingOrder=10;
        actor.GetComponent<SpriteRenderer>().sprite=body;
        var cameraObject=new GameObject("Regrowth Camera");cameraObject.tag="MainCamera";cameraObject.transform.position=new Vector3(-12,8,-10);
        var camera=cameraObject.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=6.5f;camera.backgroundColor=new Color(.02f,.1f,.18f);camera.clearFlags=CameraClearFlags.SolidColor;
        cameraObject.AddComponent<AudioListener>();
        var tuning=ScriptableObject.CreateInstance<RegrowthTuning>();AssetDatabase.CreateAsset(tuning,Folder+"/RegrowthTuning.asset");
        var rules=new GameObject("Regrowth Game");var game=rules.AddComponent<RegrowthGame>();game.actor=actor.transform;game.gameCamera=camera;game.playerArt=playerArt;game.bodySprite=body;game.tuning=tuning;
        string[] names={"Whole/Poppy","Burg","Whole/Neel","Whole/Pakora","Whole/Phillip","Whole/Big Al","Whole/2.0"};
        game.fishSprites=names.Select(n=>FirstVisibleSprite("Assets/Graphics/"+n+".png")).ToArray();
        rules.AddComponent<RegrowthUI>().game=game;
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity",true),new EditorBuildSettingsScene("Assets/Scenes/Level 1.unity",true)};
        AssetDatabase.SaveAssets();File.WriteAllText("regrowth-build.txt","Level 1 built successfully\nBody: "+AssetDatabase.GetAssetPath(body)+"\nEnemies: "+game.fishSprites.Length);
        Debug.Log("REGROWTH_BUILD_OK");
    }
    static void Wall(string name,Transform parent,Vector2 position,Vector2 size)
    {var go=new GameObject(name);go.transform.SetParent(parent);go.transform.position=position;go.layer=8;go.AddComponent<BoxCollider2D>().size=size;}
    static void Terrain(string name,Transform parent,Vector2 position,Vector2 size,Color color)
    {Quad(name,parent,position,size,color,-5);Wall(name+" collision",parent,position,size);Quad(name+" rim",parent,position+Vector2.up*(size.y/2),new Vector2(size.x,.12f),new Color(.18f,.58f,.5f),-4);}
    static void Quad(string name,Transform parent,Vector2 p,Vector2 size,Color color,int order)
    {Polygon(name,parent,new[]{p+new Vector2(-size.x,-size.y)/2,p+new Vector2(size.x,-size.y)/2,p+size/2,p+new Vector2(-size.x,size.y)/2},color,order);}
    static void Polygon(string name,Transform parent,Vector2[] points,Color color,int order)
    {
        var mesh=new Mesh();mesh.name=name;mesh.vertices=points.Select(p=>(Vector3)p).ToArray();mesh.colors=points.Select(p=>color).ToArray();
        mesh.uv=points.Select(p=>Vector2.zero).ToArray();mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh,Folder+"/Mesh"+(index++)+".asset");
        var go=new GameObject(name);go.transform.SetParent(parent);go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=order;
    }
    static void Plant(Transform parent,Vector2 p,bool deep)
    {
        float height=R(.7f,2.2f);Color color=deep?new Color(.3f,.33f,.7f):new Color(.14f,.52f,.4f);
        for(int i=0;i<3;i++)
        {
            float offset=(i-1)*.3f;
            Polygon("Reef frond",parent,new[]{p+new Vector2(offset-.12f,0),p+new Vector2(offset+.12f,0),p+new Vector2(offset+.3f,height*(i==1?1:.65f)),p+new Vector2(offset+.13f,height*(i==1?1:.65f))},color,-3);
        }
        if(deep)Quad("Bioluminescent tip",parent,p+new Vector2(.15f,height),Vector2.one*.14f,new Color(.45f,1,.85f),-2);
    }
    public static void BuildPreview()
    {
        var result=BuildPipeline.BuildPlayer(new[]{"Assets/Scenes/MainMenu.unity","Assets/Scenes/Level.unity","Assets/Scenes/Level 1.unity"},"../OceanValidation/RegrowthPreview/Regrowth.exe",BuildTarget.StandaloneWindows64,BuildOptions.Development);
        if(result.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new Exception("Preview build failed: "+result.summary.result);
    }
    public static void FinalizeScene()
    {
        var playerArt=LoadPlayerArt();
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level 1.unity");
        foreach(var root in scene.GetRootGameObjects())foreach(var t in root.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        game.playerArt=playerArt;game.bodySprite=playerArt.bodyForms[4];game.actor.GetComponent<SpriteRenderer>().sprite=game.bodySprite;
        for(int i=0;i<game.fishSprites.Length;i++)
        {
            string path=Folder+"/Fish"+i+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if(existing!=null){game.fishSprites[i]=existing;continue;}
            Sprite source=game.fishSprites[i];Texture2D texture=source.texture;
            var target=RenderTexture.GetTemporary(texture.width,texture.height,0,RenderTextureFormat.ARGB32);
            Graphics.Blit(texture,target);var previous=RenderTexture.active;RenderTexture.active=target;
            var readable=new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);readable.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);readable.Apply();
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);
            Rect rect=source.rect;int minX=(int)rect.xMax,minY=(int)rect.yMax,maxX=(int)rect.xMin,maxY=(int)rect.yMin;
            var pixels=readable.GetPixels32();
            for(int y=(int)rect.yMin;y<(int)rect.yMax;y++)for(int x=(int)rect.xMin;x<(int)rect.xMax;x++)if(pixels[y*texture.width+x].a>20){minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);}
            UnityEngine.Object.DestroyImmediate(readable);
            if(maxX>=minX&&maxY>=minY)rect=new Rect(minX,minY,maxX-minX+1,maxY-minY+1);
            var trimmed=Sprite.Create(texture,rect,new Vector2(.5f,.5f),32);trimmed.name="Regrowth fish "+i;AssetDatabase.CreateAsset(trimmed,path);game.fishSprites[i]=trimmed;
        }
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
    }

    // Preserve the asset GUID, so existing Level 1 scene references do not change.
    public static void RepairInvisibleFish()
    {
        const string path=Folder+"/Fish3.asset";
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Graphics/Whole/Pakora.png");
        float sx=texture.width/3200f,sy=texture.height/3840f;
        var replacement=Sprite.Create(texture,new Rect(89*sx,2770*sy,460*sx,270*sy),new Vector2(.5f,.5f),32);
        replacement.name="Small fish - visible Pakora frame";
        var existing=AssetDatabase.LoadAssetAtPath<Sprite>(path);
        EditorUtility.CopySerialized(replacement,existing);EditorUtility.SetDirty(existing);
        UnityEngine.Object.DestroyImmediate(replacement);AssetDatabase.SaveAssets();
        ValidateFishVisibility();
    }

    public static void ValidateFishVisibility()
    {
        for(int i=0;i<7;i++)
        {
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Folder+"/Fish"+i+".asset");
            if(sprite==null)throw new Exception("Missing fish sprite "+i);
            var raw=new Texture2D(2,2,TextureFormat.RGBA32,false);
            raw.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite.texture)));
            float sx=raw.width/(float)sprite.texture.width,sy=raw.height/(float)sprite.texture.height;
            Rect r=sprite.rect;var pixels=raw.GetPixels32();int visible=0;
            for(int y=Mathf.RoundToInt(r.yMin*sy);y<Mathf.RoundToInt(r.yMax*sy);y++)
                for(int x=Mathf.RoundToInt(r.xMin*sx);x<Mathf.RoundToInt(r.xMax*sx);x++)
                    if(pixels[y*raw.width+x].a>20)visible++;
            UnityEngine.Object.DestroyImmediate(raw);
            if(visible==0)throw new Exception("Invisible fish sprite: "+i+" / "+sprite.name);
            Debug.Log("FISH_VISIBLE kind="+i+" opaquePixels="+visible);
        }
    }
    static Sprite FirstVisibleSprite(string path)
    {
        var raw=new Texture2D(2,2,TextureFormat.RGBA32,false);raw.LoadImage(File.ReadAllBytes(path));var pixels=raw.GetPixels32();
        try
        {
            foreach(var sprite in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>())
            {
                float sx=raw.width/(float)sprite.texture.width,sy=raw.height/(float)sprite.texture.height;Rect r=sprite.rect;
                for(int y=Mathf.RoundToInt(r.yMin*sy);y<Mathf.RoundToInt(r.yMax*sy);y++)for(int x=Mathf.RoundToInt(r.xMin*sx);x<Mathf.RoundToInt(r.xMax*sx);x++)
                    if(pixels[y*raw.width+x].a>20)return sprite;
            }
            throw new Exception("No visible sprite frames: "+path);
        }
        finally{UnityEngine.Object.DestroyImmediate(raw);}
    }
    public static void CaptureFishPreview()
    {
        var scene=EditorSceneManager.NewPreviewScene();
        var cameraObject=new GameObject("Fish preview camera");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject,scene);
        var camera=cameraObject.AddComponent<Camera>();camera.scene=scene;camera.transform.position=new Vector3(0,0,-10);camera.orthographic=true;camera.orthographicSize=2;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.025f,.1f,.16f);
        for(int i=0;i<7;i++)
        {
            var go=new GameObject("Fish "+i);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);go.transform.position=new Vector3((i-3)*2,0,0);
            var renderer=go.AddComponent<SpriteRenderer>();renderer.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Folder+"/Fish"+i+".asset");
            go.transform.localScale=Vector3.one*(1.5f/Mathf.Max(renderer.sprite.bounds.size.x,renderer.sprite.bounds.size.y));
        }
        var target=new RenderTexture(1400,400,24);camera.targetTexture=target;camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
        var image=new Texture2D(1400,400,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1400,400),0,0);image.Apply();File.WriteAllBytes("regrowth-fish-preview.png",image.EncodeToPNG());
        RenderTexture.active=previous;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);EditorSceneManager.ClosePreviewScene(scene);
    }
}
#endif

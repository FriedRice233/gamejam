using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class FishPixelArtSetup
{
    public const string Output="ArtDirection/fish-pixel-v01/";
    public const string MaterialPath="Assets/Textures/FishPixelArt/Unified fish pixels.mat";
    static readonly Dictionary<string,float> BodyWidths=new Dictionary<string,float>();
    public static bool IsCreature(string path)
    {
        return path.StartsWith("Assets/Graphics/Whole/",StringComparison.Ordinal)||
            path.StartsWith("Assets/Graphics/Split/",StringComparison.Ordinal)||
            path.StartsWith("Assets/Graphics/MarineLife/",StringComparison.Ordinal)||
            path=="Assets/Graphics/Shadow Poppu.png"||path=="Assets/Graphics/Burg.png";
    }
    static void Backup(string path)
    {
        foreach(string source in new[]{path,path+".meta"})
        {
            if(!File.Exists(source))continue;
            string destination=Output+"before/"+source;Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if(!File.Exists(destination))File.Copy(source,destination);
        }
    }
    [MenuItem("Tools/Codex/Fish Art/Apply Consistent Pixel Style")]
    public static void Install()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode first.");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Save pending scene edits first.");
        Directory.CreateDirectory(Output);
        Shader shader=Shader.Find("Fish/Consistent Pixel Art");if(shader==null)throw new InvalidOperationException("Pixel shader missing.");
        var material=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,MaterialPath);}
        material.shader=shader;material.SetColor("_Color",Color.white);material.SetFloat("_AlphaThreshold",0.45f);EditorUtility.SetDirty(material);
        var report=new StringBuilder("Unified fish pixels - "+DateTime.UtcNow.ToString("o")+"\n");
        BodyWidths.Clear();
        foreach(string guid in AssetDatabase.FindAssets("t:Texture2D",new[]{"Assets/Graphics"}))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);if(!IsCreature(path))continue;
            Sprite[] before=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();if(before.Length==0)continue;
            var identities=before.ToDictionary(s=>s.name,Identity);Backup(path);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode=FilterMode.Point;importer.mipmapEnabled=false;importer.textureCompression=TextureImporterCompression.Uncompressed;
            var settings=new TextureImporterSettings();importer.ReadTextureSettings(settings);settings.spriteMeshType=SpriteMeshType.FullRect;importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            Sprite[] after=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
            if(before.Length!=after.Length||after.Any(s=>!identities.ContainsKey(s.name)||Identity(s)!=identities[s.name]))
                throw new InvalidOperationException("Sprite references changed: "+path);
            BodyWidths[path]=MeasureAtlasBody(after);
            report.AppendLine(path+": "+after.Length+" frames; identities retained; body width="+BodyWidths[path].ToString("F3"));
        }
        int prefabs=0,renderers=0;
        foreach(string guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Prefabs"}))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(!asset.GetComponentsInChildren<SpriteRenderer>(true).Any(Qualifies))continue;
            Backup(path);GameObject root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                int count=Apply(root,material);renderers+=count;prefabs++;
                PrefabUtility.SaveAsPrefabAsset(root,path);report.AppendLine("PREFAB "+path+": "+count+" renderers");
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        Scene active=SceneManager.GetActiveScene();
        foreach(string guid in AssetDatabase.FindAssets("t:Scene",new[]{"Assets/Scenes"}))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);Scene scene=SceneManager.GetSceneByPath(path);
            bool alreadyOpen=scene.IsValid()&&scene.isLoaded;
            if(!alreadyOpen)scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
            try
            {
                int count=scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<SpriteRenderer>(true).Count(Qualifies));
                if(count==0)continue;Backup(path);
                foreach(var root in scene.GetRootGameObjects())Apply(root,material);
                EditorSceneManager.MarkSceneDirty(scene);if(!EditorSceneManager.SaveScene(scene))throw new IOException("Save failed: "+path);
                report.AppendLine("SCENE "+path+": "+count+" renderers, including inactive actors");
            }
            finally{if(!alreadyOpen)EditorSceneManager.CloseScene(scene,true);}
        }
        SceneManager.SetActiveScene(active);AssetDatabase.SaveAssets();
        report.AppendLine("Prefab assets="+prefabs+"; prefab sprite renderers="+renderers);
        report.AppendLine("All source PNG bytes, animation clips, movement scripts, renderer enabled state, tint, transform and colliders retained.");
        File.WriteAllText(Output+"installation.txt",report.ToString());
        Debug.Log("Fish pixel style installed: "+prefabs+" prefabs; animated frames and physics preserved.");
    }
    public static bool Qualifies(SpriteRenderer renderer)
    {return renderer.sprite!=null&&IsCreature(AssetDatabase.GetAssetPath(renderer.sprite));}
    static int Apply(GameObject root,Material material)
    {
        int count=0;
        foreach(var renderer in root.GetComponentsInChildren<SpriteRenderer>(true).Where(Qualifies))
        {
            string source=AssetDatabase.GetAssetPath(renderer.sprite);
            var style=renderer.GetComponent<FishPixelStyle>();if(style==null)style=renderer.gameObject.AddComponent<FishPixelStyle>();
            style.pixelMaterial=material;style.pixelsPerWorldUnit=32;style.referenceBodyWidth=BodyWidths[source];style.Refresh(true);
            EditorUtility.SetDirty(style);EditorUtility.SetDirty(renderer);
            if(PrefabUtility.IsPartOfPrefabInstance(style))PrefabUtility.RecordPrefabInstancePropertyModifications(style);
            if(PrefabUtility.IsPartOfPrefabInstance(renderer))PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            count++;
        }
        return count;
    }
    public static string Identity(Sprite sprite)
    {string guid;long id;AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out guid,out id);return guid+":"+id;}
    static float MeasureAtlasBody(Sprite[] sprites)
    {
        Texture2D source=sprites[0].texture;RenderTexture previous=RenderTexture.active;
        var target=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGB32);
        Texture2D readable=null;
        try
        {
            Graphics.Blit(source,target);RenderTexture.active=target;readable=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false);
            readable.ReadPixels(new Rect(0,0,source.width,source.height),0,0);readable.Apply();Color32[] pixels=readable.GetPixels32();float width=0;
            foreach(var sprite in sprites)
            {
                Rect r=sprite.rect;int left=(int)r.xMax,right=(int)r.xMin;
                for(int y=(int)r.yMin;y<(int)r.yMax;y++)for(int x=(int)r.xMin;x<(int)r.xMax;x++)
                    if(pixels[y*source.width+x].a>=115){left=Mathf.Min(left,x);right=Mathf.Max(right,x);}
                width=Mathf.Max(width,(right-left+1)/sprite.pixelsPerUnit);
            }
            return Mathf.Max(width,0.1f);
        }
        finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);if(readable!=null)UnityEngine.Object.DestroyImmediate(readable);}
    }
}

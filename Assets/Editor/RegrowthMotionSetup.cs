#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class RegrowthMotionSetup
{
    static string PathOf(Transform t)=>t.parent==null?t.name:PathOf(t.parent)+"/"+t.name;
    public static void Build()
    {
        var source=EditorSceneManager.OpenScene("Assets/Scenes/Level 1.unity");
        var audio=source.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<AudioSource>(true)).ToArray();
        File.WriteAllLines("audio-source-inventory.txt",audio.Select(a=>PathOf(a.transform)+" | active="+a.gameObject.activeInHierarchy+" | clip="+(a.clip==null?"none":a.clip.name)+" | play="+a.playOnAwake+" | loop="+a.loop));
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level.unity",OpenSceneMode.Additive);
        var game=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<RegrowthGame>()).Single();
        game.swimFrames=new RegrowthSwimFrames[7];
        string[] folders={"Poppy","Crab","Neel","Pakora","Phillip","Big Al","2.0"};
        for(int kind=0;kind<folders.Length;kind++)
        {
            string path="Assets/Regrowth/Swim"+kind+".asset";
            var data=AssetDatabase.LoadAssetAtPath<RegrowthSwimFrames>(path);
            if(data==null){data=ScriptableObject.CreateInstance<RegrowthSwimFrames>();AssetDatabase.CreateAsset(data,path);}
            var old=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();foreach(var sprite in old)UnityEngine.Object.DestroyImmediate(sprite,true);
            string verb=kind==1?"Walk":"Move";
            var right=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/"+folders[kind]+"/"+verb+" Right.anim");
            var left=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/"+folders[kind]+"/"+verb+" Left.anim");
            data.duration=Mathf.Max(.1f,right.length);
            data.right=Frames(right,data,game.fishSprites[kind]);data.left=Frames(left,data,game.fishSprites[kind]);
            if(data.right.Length<2||data.left.Length<2)throw new Exception("Missing swim frames: "+folders[kind]);
            EditorUtility.SetDirty(data);game.swimFrames[kind]=data;
        }
        // Ambient sources retain their complete serialized AudioSource settings and world pose.
        // Enemy one-shot sounds remain owned by their combat scripts.
        var report=new List<string>();
        foreach(var a in audio.Where(a=>a.gameObject.activeInHierarchy&&a.clip!=null&&(a.playOnAwake||a.loop)))
        {
            string path=PathOf(a.transform);
            var existing=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<AudioSource>(true)).FirstOrDefault(b=>PathOf(b.transform)==path);
            if(existing==null||!existing.gameObject.activeInHierarchy)
            {
                var go=new GameObject("Synced audio - "+path);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);
                go.transform.SetPositionAndRotation(a.transform.position,a.transform.rotation);go.transform.localScale=a.transform.lossyScale;
                existing=go.AddComponent<AudioSource>();
            }
            EditorUtility.CopySerialized(a,existing);EditorUtility.SetDirty(existing);
            existing.transform.position=a.transform.position;
            report.Add("PASS "+path+" position="+a.transform.position+" clip="+a.clip.name);
        }
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        File.WriteAllLines("motion-setup-validation.txt",new[]{"PASS seven fish types have left/right animated frames"}.Concat(report));
    }
    static Sprite[] Frames(AnimationClip clip,RegrowthSwimFrames asset,Sprite body)
    {
        var binding=AnimationUtility.GetObjectReferenceCurveBindings(clip).First(b=>b.propertyName=="m_Sprite");
        var keys=AnimationUtility.GetObjectReferenceCurve(clip,binding).Where(k=>k.time<clip.length-.001f).ToArray();
        var result=new List<Sprite>();
        foreach(var key in keys)
        {
            var src=key.value as Sprite;if(src==null)continue;
            var raw=new Texture2D(2,2);raw.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(src.texture)));var px=raw.GetPixels32();
            float sx=raw.width/(float)src.texture.width,sy=raw.height/(float)src.texture.height;
            int l=raw.width,r=-1,b=raw.height,t=-1;
            for(int y=Mathf.RoundToInt(src.rect.yMin*sy);y<Mathf.RoundToInt(src.rect.yMax*sy);y++)for(int x=Mathf.RoundToInt(src.rect.xMin*sx);x<Mathf.RoundToInt(src.rect.xMax*sx);x++)
                if(px[y*raw.width+x].a>100){l=Math.Min(l,x);r=Math.Max(r,x);b=Math.Min(b,y);t=Math.Max(t,y);}
            UnityEngine.Object.DestroyImmediate(raw);if(r<l)continue;
            var rect=new Rect(l/sx,b/sy,(r-l+1)/sx,(t-b+1)/sy);
            float ppu=Mathf.Max(rect.width,rect.height)/Mathf.Max(body.bounds.size.x,body.bounds.size.y);
            var sprite=Sprite.Create(src.texture,rect,new Vector2(.5f,.5f),ppu,0,SpriteMeshType.FullRect);sprite.name=clip.name+" "+result.Count;
            AssetDatabase.AddObjectToAsset(sprite,asset);result.Add(sprite);
        }
        return result.ToArray();
    }
}
#endif

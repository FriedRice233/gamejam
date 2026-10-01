#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// A scene-local cutout keeps the shared source panorama and the reference scene intact.
public static class RegrowthRemoveWalls
{
    static readonly string[] Names={"Upper central reef buttress","Central upper arch east wall"};
    const string Folder="Assets/Regrowth/";
    public static void RunLevel1()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level 1.unity");
        var depth=UnityEngine.Object.FindObjectOfType<ReferenceReefDepth>();
        var all=depth.world.GetComponentsInChildren<PolygonCollider2D>();
        var removed=all.Where(c=>Names.Contains(c.name)).ToArray();
        if(removed.Length!=2)throw new Exception("Expected two named walls in Level 1; no scene saved.");
        var centers=removed.Select(c=>(Vector2)c.transform.TransformPoint(c.points.Aggregate(Vector2.zero,(a,b)=>a+b)/c.points.Length+c.offset)).ToArray();
        var remaining=all.Except(removed).ToArray();var signatures=remaining.Select(Signature).ToArray();
        var material=AssetDatabase.LoadAssetAtPath<Material>(Folder+"OpenedReef.mat");
        if(material==null||material.GetTexture("_RemovalMask")==null)throw new Exception("Validated wall cutout material missing");
        depth.terrainArtwork.sharedMaterial=material;
        foreach(var wall in removed)UnityEngine.Object.DestroyImmediate(wall.gameObject);
        Physics2D.SyncTransforms();
        for(int i=0;i<remaining.Length;i++)if(Signature(remaining[i])!=signatures[i])throw new Exception("Unrelated terrain changed");
        foreach(var p in centers)if(Physics2D.OverlapCircle(p,.42f,depth.world.terrainLayers)!=null)throw new Exception("Removed wall interior blocked");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        File.WriteAllText("level1-wall-removal-validation.txt","PASS both named walls removed\nPASS both former wall interiors clear\nPASS remaining terrain geometry unchanged\nPASS shared validated visual cutout assigned\n");
        CaptureCamera(depth.world.targetCamera,depth,new Vector2(22,-8),9,"level1-wall-removal-close.png",false);
        CaptureCamera(depth.world.targetCamera,depth,depth.world.worldBounds.center,depth.world.worldBounds.height/2,"level1-wall-removal-overview.png",true);
    }
    public static void Preview()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");
        var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        var depth=UnityEngine.Object.FindObjectOfType<ReferenceReefDepth>();
        Capture(game,depth,game.world.center,game.world.height/2,"wall-removal-overview.png",true);
    }
    public static void Run()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");
        var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        var depth=UnityEngine.Object.FindObjectOfType<ReferenceReefDepth>();
        var all=depth.world.GetComponentsInChildren<PolygonCollider2D>();
        var removed=all.Where(c=>Names.Contains(c.name)).ToArray();
        if(removed.Length!=2)throw new Exception("Expected the two named wall colliders; no scene saved.");
        var paths=removed.Select(c=>c.points.Select(p=>(Vector2)c.transform.TransformPoint(p+c.offset)).ToArray()).ToArray();
        var surviving=all.Except(removed).ToArray();
        var signatures=surviving.Select(Signature).ToArray();
        Rect bounds=game.world;
        const int width=1672,height=941;
        var pixels=new Color32[width*height];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            Vector2 p=new Vector2(bounds.xMin+(x+.5f)/width*bounds.width,bounds.yMin+(y+.5f)/height*bounds.height);
            bool cut=paths.Any(points=>InsideOrNear(points,p,.4f));
            // Preserve adjoining authored solids where outlines meet.
            if(cut&&surviving.Any(c=>c.OverlapPoint(p)))cut=false;
            pixels[y*width+x]=cut?new Color32(255,255,255,255):new Color32(0,0,0,255);
        }
        var mask=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
        mask.name="Two removed central walls";mask.filterMode=FilterMode.Bilinear;mask.wrapMode=TextureWrapMode.Clamp;
        mask.SetPixels32(pixels);mask.Apply();AssetDatabase.CreateAsset(mask,Folder+"RemovedWallsMask.asset");
        var material=new Material(depth.terrainArtwork.sharedMaterial);material.name="Level reef with central openings";
        material.SetTexture("_RemovalMask",mask);AssetDatabase.CreateAsset(material,Folder+"OpenedReef.mat");
        material.SetVector("_OpeningRect",new Vector4(0.6615f,0.5143f,0.7f,0.5707f));
        material.SetFloat("_OpeningWaterX",0.718f);
        depth.terrainArtwork.sharedMaterial=material;
        foreach(var wall in removed)UnityEngine.Object.DestroyImmediate(wall.gameObject);
        Physics2D.SyncTransforms();
        for(int i=0;i<surviving.Length;i++)if(signatures[i]!=Signature(surviving[i]))throw new Exception("Unrelated wall changed");
        var water=RegrowthSceneIntegration.Reachable(game);
        var spawn=water.Where(p=>Physics2D.OverlapCircle(p,.8f,game.terrainLayers)==null).Where((p,i)=>i%6==0).ToArray();
        game.shallowSpawnPoints=spawn.Where(p=>p.y>=game.deepBoundaryY).ToArray();game.deepSpawnPoints=spawn.Where(p=>p.y<game.deepBoundaryY).ToArray();
        foreach(var points in paths)
        {
            Vector2 center=points.Aggregate(Vector2.zero,(a,b)=>a+b)/points.Length;
            if(Physics2D.OverlapCircle(center,.42f,game.terrainLayers)!=null||!water.Any(p=>(p-center).sqrMagnitude<.3f))throw new Exception("Removed wall is not navigable");
        }
        depth.Refresh();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        File.WriteAllText("wall-removal-validation.txt","PASS two named colliders removed\nPASS all other polygon geometry unchanged\nPASS both former wall interiors reachable by octopus\nReachable cells: "+water.Count+"\n");
        Capture(game,depth,new Vector2(22,-8),9,"wall-removal-close.png",false);
        Capture(game,depth,game.world.center,game.world.height/2,"wall-removal-overview.png",true);
    }
    static string Signature(PolygonCollider2D c)=>c.name+c.transform.localToWorldMatrix+string.Join(";",c.points.Select(p=>p.ToString("R")));
    static bool InsideOrNear(Vector2[] points,Vector2 p,float padding)
    {
        if(p.x<points.Min(v=>v.x)-padding||p.x>points.Max(v=>v.x)+padding||p.y<points.Min(v=>v.y)-padding||p.y>points.Max(v=>v.y)+padding)return false;
        bool inside=false;
        for(int i=0,j=points.Length-1;i<points.Length;j=i++)
        {
            Vector2 a=points[j],b=points[i],ab=b-a;
            if((p-(a+ab*Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude))).sqrMagnitude<=padding*padding)return true;
            if((a.y>p.y)!=(b.y>p.y)&&p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
        }
        return inside;
    }
    static void Capture(RegrowthGame game,ReferenceReefDepth depth,Vector2 center,float size,string path,bool overview)
    {CaptureCamera(game.gameCamera,depth,center,size,path,overview);}
    static void CaptureCamera(Camera camera,ReferenceReefDepth depth,Vector2 center,float size,string path,bool overview)
    {
        camera.transform.position=new Vector3(center.x,center.y,-10);camera.orthographicSize=size;depth.world.overview=overview;depth.Refresh();
        var rt=new RenderTexture(1600,900,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(rt);
    }
}
#endif

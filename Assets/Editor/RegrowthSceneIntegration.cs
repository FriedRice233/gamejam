#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class RegrowthSceneIntegration
{
    static string Geometry(ReferenceReefWorld world)
    {
        var text=new StringBuilder();
        foreach(var p in world.GetComponentsInChildren<PolygonCollider2D>(true))
        {text.Append(p.name).Append(p.transform.localToWorldMatrix);for(int i=0;i<p.pathCount;i++)foreach(var v in p.GetPath(i))text.Append(v.ToString("R"));}
        return text.ToString();
    }
    public static void Build()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level 1.unity");
        var world=UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();if(world==null)throw new Exception("Scene branch reef is missing");
        string geometry=Geometry(world);var camera=world.targetCamera;
        foreach(var player in UnityEngine.Object.FindObjectsOfType<StoryMovement>())player.gameObject.SetActive(false);
        foreach(var enemy in UnityEngine.Object.FindObjectsOfType<EatableMovement>())enemy.gameObject.SetActive(false);
        foreach(var enemy in UnityEngine.Object.FindObjectsOfType<MediumMovement>())enemy.gameObject.SetActive(false);
        foreach(var crab in UnityEngine.Object.FindObjectsOfType<CrabPatrol>())crab.gameObject.SetActive(false);
        foreach(var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())canvas.gameObject.SetActive(false);
        foreach(var root in scene.GetRootGameObjects())if(new[]{"Controls","Crosshair","Spit","ShadowFishSpawner","FadeIn_Out"}.Contains(root.name))root.SetActive(false);
        foreach(var locator in UnityEngine.Object.FindObjectsOfType<ReferenceReefPlayerLocator>())locator.enabled=false;
        foreach(var follow in UnityEngine.Object.FindObjectsOfType<PlayerCamera>())follow.enabled=false;
        var actor=new GameObject("Octopus");actor.tag="Player";actor.transform.position=Vector3.zero;
        var body=actor.AddComponent<SpriteRenderer>();body.sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Regrowth/OctopusBody.asset");body.sortingLayerName="Player";body.sortingOrder=10;
        var rules=new GameObject("Regrowth Game");var game=rules.AddComponent<RegrowthGame>();
        game.actor=actor.transform;game.gameCamera=camera;game.bodySprite=body.sprite;game.tuning=AssetDatabase.LoadAssetAtPath<RegrowthTuning>("Assets/Regrowth/LevelTuning.asset");
        game.world=world.worldBounds;game.terrainLayers=(1<<8)|(1<<9);game.deepBoundaryY=-18;
        game.shallowSpawnArea=new Rect(game.world.xMin+2,-15,game.world.width-4,27);game.deepSpawnArea=new Rect(game.world.xMin+2,game.world.yMin+3,game.world.width-4,23);
        game.explorationHint="沿遗迹水道向右下潜  ·  M 全图 / F 返回";game.allowMapOverview=true;
        game.fishPixelMaterial=AssetDatabase.LoadAssetAtPath<Material>(FishPixelArtSetup.MaterialPath);
        var actorPixels=actor.AddComponent<FishPixelStyle>();actorPixels.pixelMaterial=game.fishPixelMaterial;actorPixels.referenceBodyWidth=body.sprite.bounds.size.x;actorPixels.Refresh(true);
        string[] art={"Whole/Poppy","Whole/Crab","Whole/Neel","Whole/Pakora","Whole/Phillip","Whole/Big Al","Whole/2.0"};
        game.fishSprites=art.Select((path,i)=>TrimVisibleSprite("Assets/Graphics/"+path+".png",i)).ToArray();
        rules.AddComponent<RegrowthUI>().game=game;world.regrowthPlayer=actor.transform;world.regrowthGame=game;world.overview=false;world.playerMovement=null;
        camera.orthographicSize=world.playCameraSize;camera.transform.position=new Vector3(0,0,camera.transform.position.z);
        Physics2D.SyncTransforms();var water=Reachable(game);
        game.chargeElitePosition=Nearest(water,new Vector2(22,-26),1.7f,game.terrainLayers);
        game.slowElitePosition=Nearest(water,new Vector2(60,-29),1.7f,game.terrainLayers);
        game.bossPosition=Nearest(water,new Vector2(72,-39),2.6f,game.terrainLayers);
        var spawn=water.Where(p=>Physics2D.OverlapCircle(p,.8f,game.terrainLayers)==null).Where((p,i)=>i%6==0).ToArray();
        game.shallowSpawnPoints=spawn.Where(p=>p.y>=game.deepBoundaryY).ToArray();game.deepSpawnPoints=spawn.Where(p=>p.y<game.deepBoundaryY).ToArray();
        if(game.shallowSpawnPoints.Length<10||game.deepSpawnPoints.Length<10)throw new Exception("Insufficient reachable spawning water");
        if(geometry!=Geometry(world))throw new Exception("Scene-branch terrain geometry was altered");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene,"Assets/Scenes/Level.unity");AssetDatabase.SaveAssets();
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity",true),new EditorBuildSettingsScene("Assets/Scenes/Level.unity",true),new EditorBuildSettingsScene("Assets/Scenes/Level 1.unity",false)};
        File.WriteAllText("scene-integration.txt","PASS original scene branch terrain geometry unchanged\nReachable water cells="+water.Count+"\nShallow spawn points="+game.shallowSpawnPoints.Length+"; deep="+game.deepSpawnPoints.Length+"\nElite 1="+game.chargeElitePosition+"; elite 2="+game.slowElitePosition+"; boss="+game.bossPosition+"\n");
        Capture(game,"integrated-reef-overview.png",true);Capture(game,"integrated-reef-spawn.png",false);
    }
    static Sprite TrimVisibleSprite(string path,int index)
    {
        var raw=new Texture2D(2,2,TextureFormat.RGBA32,false);raw.LoadImage(File.ReadAllBytes(path));var pixels=raw.GetPixels32();
        foreach(var source in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(s=>s.name))
        {
            float sx=raw.width/(float)source.texture.width,sy=raw.height/(float)source.texture.height;Rect rect=source.rect;
            int left=raw.width,right=-1,bottom=raw.height,top=-1;
            for(int y=Mathf.RoundToInt(rect.yMin*sy);y<Mathf.RoundToInt(rect.yMax*sy);y++)for(int x=Mathf.RoundToInt(rect.xMin*sx);x<Mathf.RoundToInt(rect.xMax*sx);x++)
                if(pixels[y*raw.width+x].a>100){left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y);}
            if(right<left)continue;
            var sprite=Sprite.Create(source.texture,new Rect(left/sx,bottom/sy,(right-left+1)/sx,(top-bottom+1)/sy),new Vector2(.5f,.5f),32,0,SpriteMeshType.FullRect);
            string target="Assets/Regrowth/IntegratedFish"+index+".asset";sprite.name="Integrated fish "+index;
            var old=AssetDatabase.LoadAssetAtPath<Sprite>(target);if(old==null)AssetDatabase.CreateAsset(sprite,target);else{EditorUtility.CopySerialized(sprite,old);UnityEngine.Object.DestroyImmediate(sprite);sprite=old;EditorUtility.SetDirty(old);}
            UnityEngine.Object.DestroyImmediate(raw);return sprite;
        }
        UnityEngine.Object.DestroyImmediate(raw);throw new Exception("No opaque fish frame: "+path);
    }
    public static List<Vector2> Reachable(RegrowthGame game)
    {
        Physics2D.SyncTransforms();float step=.5f;var visited=new HashSet<Vector2Int>();var queue=new Queue<Vector2Int>();
        var start=Vector2Int.RoundToInt((Vector2)game.actor.position/step);visited.Add(start);queue.Enqueue(start);
        if(Physics2D.OverlapCircle((Vector2)start*step,.45f,game.terrainLayers)!=null)throw new Exception("Octopus spawn obstructed");
        var directions=new[]{Vector2Int.up,Vector2Int.down,Vector2Int.left,Vector2Int.right};
        while(queue.Count>0)
        {
            var cell=queue.Dequeue();foreach(var direction in directions)
            {
                var next=cell+direction;Vector2 point=(Vector2)next*step;
                if(visited.Contains(next)||!game.world.Contains(point))continue;
                if(Physics2D.OverlapCircle(point,.45f,game.terrainLayers)!=null||Physics2D.CircleCast((Vector2)cell*step,.45f,direction,step,game.terrainLayers).collider!=null)continue;
                visited.Add(next);queue.Enqueue(next);
            }
        }
        return visited.Select(p=>(Vector2)p*step).OrderBy(p=>p.y).ThenBy(p=>p.x).ToList();
    }
    static Vector2 Nearest(List<Vector2> water,Vector2 goal,float clearance,int mask)
    {foreach(var p in water.OrderBy(p=>(p-goal).sqrMagnitude))if(Physics2D.OverlapCircle(p,clearance,mask)==null)return p;throw new Exception("No space for elite/boss");}
    public static void Validate()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();var water=Reachable(game);
        foreach(var goal in new[]{game.chargeElitePosition,game.slowElitePosition,game.bossPosition})if(!water.Any(p=>(p-goal).sqrMagnitude<.01f))throw new Exception("Encounter unreachable: "+goal);
        if(UnityEngine.Object.FindObjectsOfType<StoryMovement>().Any(p=>p.enabled))throw new Exception("Old player still active");
        if(game.GetComponent<RegrowthUI>()==null||game.fishSprites.Any(s=>s==null))throw new Exception("Missing gameplay/UI assets");
        File.AppendAllText("scene-integration.txt","PASS integrated scene reload, encounter routes and exclusive octopus controller\n");
    }
    static void Capture(RegrowthGame game,string path,bool overview)
    {
        var camera=game.gameCamera;var world=UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();var depth=world.GetComponent<ReferenceReefDepth>();
        Vector3 old=camera.transform.position;float size=camera.orthographicSize;world.overview=overview;
        if(overview){camera.orthographicSize=Mathf.Max(game.world.height/2,game.world.width/2/(16f/9));camera.transform.position=new Vector3(game.world.center.x,game.world.center.y,old.z);}
        if(depth!=null)depth.Refresh();var rt=new RenderTexture(1600,900,24);camera.targetTexture=rt;camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;
        var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
        RenderTexture.active=previous;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(rt);world.overview=false;camera.transform.position=old;camera.orthographicSize=size;if(depth!=null)depth.Refresh();
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class RegrowthLevelMigration
{
    static string PathOf(Transform t){return t.parent==null?t.name:PathOf(t.parent)+"/"+t.name;}
    static string EnvironmentSnapshot()
    {
        var result=new StringBuilder();
        foreach(string rootName in new[]{"Scenery","Tile Map Bound","Tile Map Design"})
        {
            var root=GameObject.Find(rootName);
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                result.AppendLine(PathOf(t)+"|"+t.localPosition.ToString("R")+"|"+t.localRotation.ToString("R")+"|"+t.localScale.ToString("R")+"|"+t.gameObject.activeSelf);
                var sr=t.GetComponent<SpriteRenderer>();if(sr!=null)result.AppendLine(EditorJsonUtility.ToJson(sr));
                var map=t.GetComponent<Tilemap>();if(map!=null)foreach(var cell in map.cellBounds.allPositionsWithin)
                {var tile=map.GetTile(cell);if(tile!=null)result.AppendLine(cell+"|"+tile.name+"|"+map.GetColor(cell)+"|"+map.GetTransformMatrix(cell));}
            }
        }
        return result.ToString();
    }
    public static void Build()
    {
        var playerArt=RegrowthLevelBuilder.LoadPlayerArt();
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");
        if(UnityEngine.Object.FindObjectOfType<RegrowthGame>()!=null)throw new Exception("Level already migrated; edit the existing expansion.");
        string original=EnvironmentSnapshot();File.WriteAllText("level-environment-before.txt",original);
        var maps=UnityEngine.Object.FindObjectsOfType<Tilemap>().ToDictionary(m=>m.name);
        var camera=UnityEngine.Object.FindObjectOfType<Camera>();
        // Retire only the replaced gameplay systems, retaining original scenery and its transforms.
        foreach(var root in scene.GetRootGameObjects())
        {
            if(root.GetComponentInChildren<StoryMovement>(true)!=null||root.GetComponentInChildren<EatableMovement>(true)!=null||root.GetComponentInChildren<MediumMovement>(true)!=null||
                new[]{"Controls","Crosshair","Spit","ShadowFishSpawner","FadeIn_Out","HUD ","Canvas"}.Contains(root.name))root.SetActive(false);
        }
        foreach(var oldFollow in camera.GetComponents<PlayerCamera>())oldFollow.enabled=false;
        foreach(var canvas in camera.GetComponentsInChildren<Canvas>(true))canvas.gameObject.SetActive(false);
        foreach(var collider in GameObject.Find("Tile Map Bound").GetComponentsInChildren<Collider2D>())collider.gameObject.layer=8;
        var expansion=new GameObject("Regrowth Map Expansion");
        var grid=expansion.AddComponent<Grid>();EditorUtility.CopySerialized(GameObject.Find("Tile Map Bound").GetComponent<Grid>(),grid);
        var shallow=NewMap("01 Shallow - rock and grass",expansion.transform,maps["Floor - Bounds"],true,Color.white);
        var deep=NewMap("02 Deep - rock and grass",expansion.transform,maps["Floor - Bounds"],true,new Color(.63f,.76f,.92f));
        Shelf(shallow,40,82,-12,-7);Shelf(shallow,43,54,4,7);Shelf(shallow,67,80,8,11);
        Shelf(deep,-40,-25,-58,-29);Shelf(deep,66,88,-60,-26);
        Shelf(deep,-10,11,-33,-29);Shelf(deep,41,54,-26,-23);
        Shelf(deep,-8,9,-46,-42);Shelf(deep,51,65,-47,-43);
        Shelf(deep,-40,88,-68,-63);
        Stamp(maps["Back Structures"],expansion.transform,"Shallow stone pillars",new Vector2(55,-4),Color.white);
        Stamp(maps["Back Plants"],expansion.transform,"Shallow back coral",new Vector2(53,-10),Color.white);
        Stamp(maps["Front Plants"],expansion.transform,"Shallow front coral",new Vector2(54,-10),Color.white);
        Stamp(maps["Back Structures"],expansion.transform,"Deep west ruins",new Vector2(-3,-41),new Color(.58f,.72f,.93f));
        Stamp(maps["Back Structures"],expansion.transform,"Deep east ruins",new Vector2(53,-55),new Color(.55f,.69f,.91f));
        Stamp(maps["Back Plants"],expansion.transform,"Deep west coral",new Vector2(-19,-45),new Color(.6f,.68f,.95f));
        Stamp(maps["Front Plants"],expansion.transform,"Deep east coral",new Vector2(62,-44),new Color(.55f,.66f,.9f));
        Stamp(maps["Back Plants"],expansion.transform,"Boss basin coral",new Vector2(28,-67),new Color(.6f,.64f,.94f));
        var scenery=GameObject.Find("Scenery").GetComponentsInChildren<SpriteRenderer>();
        var background=scenery.First(r=>r.sprite!=null&&r.sprite.name=="Level 1 Bg");
        var bg=new GameObject("Extended original water background");bg.transform.SetParent(expansion.transform);bg.transform.position=new Vector3(24,-35,-8);
        var bgRenderer=bg.AddComponent<SpriteRenderer>();bgRenderer.sprite=background.sprite;bgRenderer.sharedMaterial=background.sharedMaterial;
        bgRenderer.sortingLayerName="Background";bgRenderer.sortingOrder=-2;bgRenderer.color=new Color(.42f,.56f,.8f);
        bg.transform.localScale=new Vector3(140/background.sprite.bounds.size.x,110/background.sprite.bounds.size.y,1);
        // Original foreground plants are retained; new seaweed uses the same imported sprite frames.
        var weed=scenery.First(r=>r.name=="seaweed_0");
        for(int i=0;i<12;i++)
        {
            var copy=UnityEngine.Object.Instantiate(weed.gameObject,expansion.transform);copy.name="Added seaweed "+i;
            copy.transform.position=new Vector3(i<5?43+i*7:-31+(i-5)*17,i<5?-5:-60,2);
            copy.transform.localScale=new Vector3((i%2==0?1:-1)*.7f,.7f,1);copy.GetComponent<SpriteRenderer>().color=i<5?Color.white:new Color(.5f,.63f,.87f);
        }
        Boundary(expansion.transform,"West boundary",new Vector2(-40.5f,-20),new Vector2(1,98));
        Boundary(expansion.transform,"East boundary",new Vector2(88.5f,-20),new Vector2(1,98));
        Boundary(expansion.transform,"Surface boundary",new Vector2(24,28.5f),new Vector2(130,1));
        Boundary(expansion.transform,"Seabed boundary",new Vector2(24,-68.5f),new Vector2(130,1));
        var actor=new GameObject("Octopus");actor.transform.position=Vector3.zero;
        var body=actor.AddComponent<SpriteRenderer>();body.sprite=playerArt.bodyForms[4];body.sortingLayerName="Player";body.sortingOrder=10;
        camera.orthographic=true;camera.orthographicSize=6.5f;camera.transform.position=new Vector3(0,0,-10);
        var rules=new GameObject("Regrowth Game");var game=rules.AddComponent<RegrowthGame>();
        game.actor=actor.transform;game.gameCamera=camera;game.playerArt=playerArt;game.bodySprite=body.sprite;game.tuning=AssetDatabase.LoadAssetAtPath<RegrowthTuning>("Assets/Regrowth/RegrowthTuning.asset");
        var levelTuning=AssetDatabase.LoadAssetAtPath<RegrowthTuning>("Assets/Regrowth/LevelTuning.asset");
        if(levelTuning==null){levelTuning=UnityEngine.Object.Instantiate(game.tuning);AssetDatabase.CreateAsset(levelTuning,"Assets/Regrowth/LevelTuning.asset");}
        levelTuning.shallowPopulation=32;levelTuning.deepPopulation=20;EditorUtility.SetDirty(levelTuning);game.tuning=levelTuning;
        game.fishSprites=Enumerable.Range(0,7).Select(i=>AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Regrowth/Fish"+i+".asset")).ToArray();
        game.world=new Rect(-40,-68,128,96);game.shallowSpawnArea=new Rect(-16,-2,95,24);game.deepSpawnArea=new Rect(-23,-58,85,36);game.deepBoundaryY=-18;
        game.shallowSpawnZones=new[]{new Rect(-7,0,18,12),new Rect(31,-10,9,31),new Rect(40,-5,40,25)};
        game.chargeElitePosition=new Vector2(-17,-36);game.slowElitePosition=new Vector2(59,-33);game.bossPosition=new Vector2(31,-53);
        game.explorationHint="从右上方游出遗迹，沿右侧海沟下潜";
        rules.AddComponent<RegrowthUI>().game=game;var atmosphere=rules.AddComponent<RegrowthDepthAtmosphere>();atmosphere.game=game;atmosphere.cameraBackground=camera.GetComponentInChildren<SpriteRenderer>();
        Physics2D.SyncTransforms();foreach(var c in UnityEngine.Object.FindObjectsOfType<TilemapCollider2D>())c.ProcessTilemapChanges();
        string after=EnvironmentSnapshot();if(original!=after)throw new Exception("Original environment was modified!");
        File.WriteAllText("level-preservation.txt","PASS: original Scenery, Tile Map Bound and Tile Map Design retain all transforms, active states, sprite renderers, tile cells, colors and tile transforms.\nOriginal terrain colliders are assigned layer 8 to connect the new movement system.\n");
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity",true),new EditorBuildSettingsScene("Assets/Scenes/Level.unity",true),new EditorBuildSettingsScene("Assets/Scenes/Level 1.unity",true)};
        CaptureViews();Debug.Log("LEVEL_MIGRATION_OK");
    }
    static Tilemap NewMap(string name,Transform parent,Tilemap template,bool solid,Color tint)
    {
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=template.transform.localPosition;go.transform.localScale=template.transform.localScale;
        var map=go.AddComponent<Tilemap>();map.tileAnchor=template.tileAnchor;map.color=tint;
        var renderer=go.AddComponent<TilemapRenderer>();var original=template.GetComponent<TilemapRenderer>();renderer.sharedMaterial=original.sharedMaterial;renderer.sortingLayerID=original.sortingLayerID;renderer.sortingOrder=original.sortingOrder;
        if(solid){go.layer=8;go.AddComponent<TilemapCollider2D>();}return map;
    }
    static void Shelf(Tilemap map,float left,float right,float bottom,float top)
    {
        var min=map.WorldToCell(new Vector3(left,bottom));var max=map.WorldToCell(new Vector3(right,top));
        var rock=AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Tiles/Pebbles/pebble square_4.asset");
        var moss=AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Tiles/Mossy Pebbles/mossy pebble square_4.asset");
        var grass=AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Tiles/Dirt and Grass/Dirt and Grass_2.asset");
        for(int x=min.x;x<=max.x;x++)
        {
            int edge=Mathf.Min(x-min.x,max.x-x);
            int surface=max.y-Mathf.Max(0,2-edge)+Mathf.RoundToInt(Mathf.Sin(x*.31f)*.8f);
            for(int y=min.y;y<=surface;y++)
                map.SetTile(new Vector3Int(x,y,0),y==surface?grass:y>=surface-2?moss:rock);
        }
    }
    static void Stamp(Tilemap source,Transform parent,string name,Vector2 offset,Color tint)
    {
        var map=NewMap(name,parent,source,false,tint);map.transform.position+=new Vector3(offset.x,offset.y,0);
        foreach(var cell in source.cellBounds.allPositionsWithin)
        {var tile=source.GetTile(cell);if(tile==null)continue;map.SetTile(cell,tile);map.SetTileFlags(cell,TileFlags.None);map.SetColor(cell,source.GetColor(cell));map.SetTransformMatrix(cell,source.GetTransformMatrix(cell));}
    }
    static void Boundary(Transform parent,string name,Vector2 position,Vector2 size)
    {var go=new GameObject(name);go.transform.SetParent(parent);go.transform.position=position;go.layer=8;go.AddComponent<BoxCollider2D>().size=size;}
    public static void CaptureViews()
    {
        var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();var camera=game.gameCamera;Vector3 position=camera.transform.position;float zoom=camera.orthographicSize;
        camera.transform.position=new Vector3(24,-20,-10);camera.orthographicSize=50;Capture(camera,"level-expanded-overview.png",1600,1200);
        camera.transform.position=new Vector3(0,2,-10);camera.orthographicSize=12;Capture(camera,"level-preserved-reef.png");
        camera.transform.position=new Vector3(57,0,-10);camera.orthographicSize=13;Capture(camera,"level-new-shallow.png");
        camera.transform.position=new Vector3(31,-53,-10);camera.orthographicSize=16;Capture(camera,"level-new-deep.png");
        camera.transform.position=position;camera.orthographicSize=zoom;
    }
    public static void ValidateLayout()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");
        var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        foreach(var c in UnityEngine.Object.FindObjectsOfType<TilemapCollider2D>())c.ProcessTilemapChanges();Physics2D.SyncTransforms();
        if(Physics2D.OverlapCircle(game.actor.position,.45f,1<<8)!=null)throw new Exception("Spawn is inside terrain");
        var start=Vector2Int.RoundToInt(game.actor.position);var visited=new HashSet<Vector2Int>{start};var queue=new Queue<Vector2Int>();queue.Enqueue(start);
        Vector2Int[] directions={Vector2Int.up,Vector2Int.down,Vector2Int.left,Vector2Int.right};
        while(queue.Count>0)
        {
            var cell=queue.Dequeue();foreach(var direction in directions)
            {
                var next=cell+direction;if(visited.Contains(next)||!game.world.Contains(next))continue;
                if(Physics2D.OverlapCircle(next,.45f,1<<8)!=null||Physics2D.CircleCast(cell,.45f,direction,1,1<<8).collider!=null)continue;
                visited.Add(next);queue.Enqueue(next);
            }
        }
        var report=new StringBuilder("Spawn is clear. Reachable water cells: "+visited.Count+"\n");
        var goals=new[]{new Vector2(33,19),new Vector2(57,0),game.chargeElitePosition,game.slowElitePosition,game.bossPosition};
        foreach(var goal in goals)
        {
            if(!visited.Contains(Vector2Int.RoundToInt(goal)))throw new Exception("No swim route to "+goal);
            report.AppendLine("PASS swim route from original spawn to "+goal);
        }
        if(!GameObject.Find("Scenery").activeInHierarchy||!GameObject.Find("Tile Map Design").activeInHierarchy||!GameObject.Find("Tile Map Bound").activeInHierarchy)throw new Exception("Original environment hidden");
        report.AppendLine("PASS original environment stays active; expansion uses Tilemap layers.");
        File.WriteAllText("level-layout-validation.txt",report.ToString());
    }
    public static void Inspect()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");var report=new StringBuilder();
        foreach(var root in scene.GetRootGameObjects())
        {
            report.AppendLine("ROOT "+root.name+" active="+root.activeSelf+" position="+root.transform.position+" scale="+root.transform.localScale);
            foreach(var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))if(behaviour!=null)report.AppendLine("  SCRIPT "+behaviour.GetType().Name+" on "+behaviour.name);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                report.AppendLine("  RENDER "+renderer.name+" "+renderer.GetType().Name+" bounds="+renderer.bounds+" sorting="+renderer.sortingLayerName+"/"+renderer.sortingOrder+" enabled="+renderer.enabled);
                var sr=renderer as SpriteRenderer;if(sr!=null&&sr.sprite!=null)report.AppendLine("    SPRITE "+AssetDatabase.GetAssetPath(sr.sprite)+" name="+sr.sprite.name+" color="+sr.color);
            }
            foreach(var map in root.GetComponentsInChildren<Tilemap>(true))
            {
                report.AppendLine("  TILEMAP "+map.name+" cells="+map.cellBounds+" scale="+map.transform.lossyScale+" tiles="+map.GetTilesBlock(map.cellBounds).Count(t=>t!=null));
                foreach(var tile in map.GetTilesBlock(map.cellBounds).Where(t=>t!=null).Distinct())report.AppendLine("    TILE "+AssetDatabase.GetAssetPath(tile));
            }
            foreach(var collider in root.GetComponentsInChildren<Collider2D>(true))report.AppendLine("  COLLIDER "+collider.name+" "+collider.GetType().Name+" bounds="+collider.bounds+" layer="+collider.gameObject.layer+" trigger="+collider.isTrigger);
        }
        File.WriteAllText("level-original-inspect.txt",report.ToString());
        var camera=UnityEngine.Object.FindObjectOfType<Camera>();camera.orthographic=true;camera.orthographicSize=24;camera.transform.position=new Vector3(0,0,-50);Capture(camera,"level-original.png",1600,1000);
    }
    static void Capture(Camera camera,string path,int width=1600,int height=1000)
    {
        var backdrop=camera.GetComponentInChildren<SpriteRenderer>();Vector3 savedScale=backdrop==null?Vector3.one:backdrop.transform.localScale;Color savedTint=backdrop==null?Color.white:backdrop.color;
        if(backdrop!=null)
        {
            float h=camera.orthographicSize*2;Vector3 size=backdrop.bounds.size;
            backdrop.transform.localScale*=Mathf.Max(h*width/height/size.x,h/size.y)*1.002f;
            if(UnityEngine.Object.FindObjectOfType<RegrowthGame>()!=null)backdrop.color=Color.Lerp(Color.white,new Color(.2f,.32f,.56f),Mathf.InverseLerp(-10,-42,camera.transform.position.y));
        }
        var target=new RenderTexture(width,height,24);camera.targetTexture=target;camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
        var texture=new Texture2D(width,height,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
        RenderTexture.active=previous;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(target);
        if(backdrop!=null){backdrop.transform.localScale=savedScale;backdrop.color=savedTint;}
    }
}
#endif

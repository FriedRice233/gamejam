using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ReferenceReefDressingSetup
{
    private const string Source = "Assets/ThirdParty/UnderwaterDressing/";
    private const string Materials = "Assets/Textures/ReferenceReef/Depth/";
    private const string Garden = "05 Reef gardens - terrain anchored";
    private const string Imported = "Imported pixel ruins";
    private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    private struct Site
    {
        public string region; public float x,y,height; public int type;
        public Site(string region,float x,float y,float height,int type) {this.region=region;this.x=x;this.y=y;this.height=height;this.type=type;}
    }

    [MenuItem("Tools/Codex/Reference Reef/Install Online Asset Dressing")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode first.");
        var world=UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();
        var depth=UnityEngine.Object.FindObjectOfType<ReferenceReefDepth>();
        if (world==null || depth==null || world.gameObject.scene.path!="Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Open the reef scene with its depth layers.");
        if (world.gameObject.scene.isDirty) throw new InvalidOperationException("Save current scene edits first.");
        string backup="ArtDirection/reef-dressing-v02/before-dressing/scene-before-install.unity";
        Directory.CreateDirectory(Path.GetDirectoryName(backup));
        if (!File.Exists(backup)) File.Copy(world.gameObject.scene.path,backup);
        ImportSprites();
        Shader shader=Shader.Find("Reference Reef/Imported Decoration");
        if (shader==null) throw new InvalidOperationException("Decoration shader did not compile.");
        var grounded=MakeMaterial("Imported reef gardens",shader,new Color(0.52f,0.67f,0.77f,1),false,false,0,0.045f);
        var near=MakeMaterial("Imported close silhouettes",shader,new Color(0.18f,0.30f,0.39f,0.96f),false,true,0.76f,0.07f);
        var ruinsFar=MakeMaterial("Imported hazy ruins",shader,new Color(0.8f,1.0f,1.2f,0.34f),true,false,0,0);
        var ruinsMiddle=MakeMaterial("Imported middle ruins",shader,new Color(0.65f,0.8f,1.0f,0.40f),true,false,0,0);
        foreach(Material material in new [] {ruinsFar,ruinsMiddle})
        {
            material.SetTexture("_TerrainMask",AssetDatabase.LoadAssetAtPath<Texture2D>(Materials+"Navigable water mask.asset"));
            material.SetTexture("_ReferenceTex",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/ReferenceReef/Underwater Ruins Reference.jpg"));
            Rect b=world.worldBounds;
            material.SetVector("_MapRect",new Vector4(b.x,b.y,b.width,b.height));
            EditorUtility.SetDirty(material);
        }

        // Replace only our prior decorative geometry and grid, preserving all gameplay objects.
        Transform far=depth.layers[0].root, middle=depth.layers[1].root, foreground=depth.layers[3].root;
        RemoveChild(far,"Hazy distant arches");
        RemoveChild(far,"Spawn landmark - arch behind the swimming area");
        RemoveChild(far,Imported); RemoveChild(middle,Imported);
        RemoveChild(middle,"Broken columns and stone arches");
        foreach(Transform child in foreground.Cast<Transform>().ToArray()) Undo.DestroyObjectImmediate(child.gameObject);
        RemoveChild(depth.transform,Garden);
        var layers=depth.layers.Where(l=>l!=null && l.root!=null).ToList();
        var garden=NewChild(depth.transform,Garden);
        layers.Add(new ReferenceReefDepth.Layer {root=garden,origin=Vector3.zero,scrollSpeed=1});
        // Near decoration also uses authored terrain roots. Modest extra camera travel creates
        // depth; opacity clears the player's space when passing a tall cluster.
        depth.layers[3].scrollSpeed=1.055f;

        Physics2D.SyncTransforms();
        Site[] sites = {
            new Site("spawn",220,342,3.9f,0), new Site("spawn",300,298,0.75f,3),
            new Site("spawn",463,277,2.3f,1), new Site("spawn",145,241,1.4f,2),
            new Site("shallow-west",91,221,1.8f,3), new Site("shallow-west",185,123,2.1f,1),
            new Site("shallow-west",489,137,1.2f,2), new Site("shallow-west",555,178,1.0f,3),
            new Site("shallow-central",693,241,1.6f,0), new Site("shallow-central",800,244,0.85f,2),
            new Site("shallow-central",761,116,1.2f,3), new Site("shallow-central",1021,149,1.5f,1),
            new Site("central",665,362,1.7f,2), new Site("central",768,423,2.5f,0),
            new Site("central",934,478,1.4f,1), new Site("central",1020,450,0.85f,3),
            new Site("central",1074,309,1.6f,2), new Site("central",811,560,1.4f,3),
            new Site("central",865,600,1.9f,1), new Site("west-caves",107,491,2.4f,0),
            new Site("west-caves",341,516,1.6f,2), new Site("west-caves",268,603,2.1f,1),
            new Site("west-deep",436,635,1.5f,3), new Site("west-deep",539,680,2.3f,0),
            new Site("west-deep",113,710,1.6f,2), new Site("west-deep",322,820,1.9f,1),
            new Site("west-deep",211,866,1.0f,3), new Site("west-deep",412,899,1.8f,1),
            new Site("west-deep",617,732,2.9f,0), new Site("west-deep",693,857,1.4f,2),
            new Site("deep-central",972,708,1.7f,2), new Site("deep-central",1060,788,2.8f,1),
            new Site("east-arch",1221,264,2.2f,0), new Site("east-arch",1385,295,0.9f,3),
            new Site("east-arch",1492,301,1.8f,2), new Site("east-arch",1282,446,2.6f,0),
            new Site("east-arch",1435,465,0.75f,3), new Site("east-arch",1529,538,3.1f,1),
            new Site("east-arch",1230,525,1.2f,2), new Site("east-top",1587,169,1.8f,1),
            new Site("east-top",1606,39,1.4f,3), new Site("east-top",1325,106,1.2f,0),
            new Site("east-deep",1198,795,1.1f,2), new Site("east-deep",1264,788,1.4f,3),
            new Site("east-deep",1412,754,2.0f,1), new Site("east-deep",1570,750,3.0f,0),
            new Site("east-deep",1425,894,2.3f,1), new Site("east-deep",1525,895,0.9f,3)
        };
        int installed=0;
        foreach(Site site in sites)
        {
            Vector2 hint=Pixel(site.x,site.y);
            Vector2 surface;
            if (!FindSurface(hint,world.terrainLayers,out surface))
            { Debug.LogWarning("No supporting ledge for optional reef garden: "+site.region+" "+hint); continue; }
            var group=NewChild(garden,site.region+" garden "+installed);
            group.position=new Vector3(surface.x,surface.y-0.06f,0);
            var marker=group.gameObject.AddComponent<ReferenceReefDressingAnchor>();
            marker.surface=surface; marker.visualHeight=site.height; marker.region=site.region;
            string main=site.type==0?"sea flora plant 1":site.type==1?"seaweed 4":site.type==2?"ansimuz-kelp":"ansimuz-purple-coral";
            Add(group,main,grounded,Vector2.zero,site.height,installed%2==0,"Background Decor",12,Color.white);
            string small=installed%3==0?"sea bush weed 2":"ansimuz-green-coral";
            Add(group,small,grounded,new Vector2(site.height*0.17f,-0.025f),Mathf.Min(0.8f,site.height*0.38f),
                installed%2!=0,"Background Decor",13,new Color(0.9f,0.88f,1,1));
            if(installed%3==0)
                Add(group,"seaweed 1",grounded,new Vector2(-site.height*0.17f,-0.04f),site.height*0.58f,false,
                    "Background Decor",11,new Color(0.67f,0.83f,0.88f,1));
            installed++;
        }
        if (installed<35) throw new InvalidOperationException("Too few grounded reef clusters: "+installed);

        FinishPassageEdges(world);

        // Asymmetric near groups, concentrated at major ledges rather than a repeating grid.
        Site[] nearSites = {
            new Site("spawn",170,263,3.5f,0), new Site("spawn",504,394,3.1f,1),
            new Site("central",755,426,3.0f,1), new Site("central",1118,467,3.8f,0),
            new Site("west-deep",286,826,3.5f,0), new Site("west-deep",562,691,2.4f,1),
            new Site("east-arch",1247,528,3.1f,0), new Site("east-arch",1570,541,3.6f,1),
            new Site("east-deep",1165,796,3.4f,1), new Site("east-deep",1504,757,3.1f,0),
            new Site("far-west",93,714,3.4f,1), new Site("lower-basin",833,617,2.8f,0),
            new Site("upper-east",1265,125,3.0f,1), new Site("upper-central",703,240,2.7f,0)
        };
        int nearIndex=0;
        foreach(Site site in nearSites)
        {
            Vector2 surface;
            if(!FindSurface(Pixel(site.x,site.y),world.terrainLayers,out surface)) continue;
            var group=NewChild(foreground,site.region+" near silhouette "+nearIndex);
            group.position=new Vector3(surface.x,surface.y-0.16f,-2);
            // Lift the pivot toward the current plane's apparent world position only through parallax.
            var marker=group.gameObject.AddComponent<ReferenceReefDressingAnchor>();
            marker.surface=surface;marker.visualHeight=site.height;marker.region=site.region;marker.foreground=true;
            Add(group,site.type==0?"sea flora plant 1":"seaweed 4",near,Vector2.zero,site.height,
                nearIndex%2==0,"Decor",20,Color.white);
            Add(group,"ansimuz-purple-coral",near,new Vector2(0.35f,-0.08f),site.height*0.4f,
                nearIndex%2!=0,"Decor",21,Color.white);
            nearIndex++;
        }
        Transform farProps=NewChild(far,Imported), midProps=NewChild(middle,Imported);
        // Large distant forms are offset to the sides of each swimming chamber.
        AddRuin(farProps,"ansimuz-column",ruinsFar,new Vector2(-5,-5.8f),6.2f,false);
        AddRuin(farProps,"ansimuz-broken-arch",ruinsFar,new Vector2(11,-12),7.0f,true);
        AddRuin(farProps,"ansimuz-arch",ruinsFar,new Vector2(45,-19)-new Vector2(38,-11)*0.72f,8.0f,false);
        AddRuin(farProps,"ansimuz-column",ruinsFar,new Vector2(15,-40)-new Vector2(8,-35)*0.72f,6.0f,true);
        AddRuin(farProps,"ansimuz-broken-arch",ruinsFar,new Vector2(56,-36)-new Vector2(60,-30)*0.72f,8.5f,false);
        AddRuin(farProps,"ansimuz-column",ruinsFar,new Vector2(73,-17)-new Vector2(67,-11)*0.72f,7.0f,false);
        AddRuin(midProps,"ansimuz-column-moss",ruinsMiddle,new Vector2(5.8f,-8),4.8f,false);
        AddRuin(midProps,"ansimuz-column",ruinsMiddle,new Vector2(32,-17)-new Vector2(38,-11)*0.42f,4.4f,true);
        AddRuin(midProps,"ansimuz-broken-arch",ruinsMiddle,new Vector2(63,-18)-new Vector2(67,-11)*0.42f,5.6f,false);
        AddRuin(midProps,"ansimuz-column-moss",ruinsMiddle,new Vector2(3,-39)-new Vector2(8,-35)*0.42f,4.6f,false);
        AddRuin(midProps,"ansimuz-column",ruinsMiddle,new Vector2(66,-38)-new Vector2(60,-30)*0.42f,5.6f,true);
        depth.layers=layers.ToArray();
        depth.depthRenderers=depth.GetComponentsInChildren<Renderer>(true);
        depth.Refresh();
        EditorUtility.SetDirty(depth);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
        if(!EditorSceneManager.SaveScene(world.gameObject.scene)) throw new IOException("Scene save failed.");
        File.WriteAllText("ArtDirection/reef-dressing-v02/installation.txt","Grounded clusters: "+installed+"\nNear clusters: "+nearIndex+
            "\nOnline source: "+Source+"SOURCES.txt\nTerrain, player and marine-life objects retained.\n");
        Debug.Log("Online reef art installed: "+installed+" ledge gardens, "+nearIndex+" close silhouettes, 11 textured distant ruins.");
        ReferenceReefVolumeSetup.Install();
    }

    private static Vector2 Pixel(float x,float y) {return new Vector2((x-320)/16,(225-y)/16);}
    private static void FinishPassageEdges(ReferenceReefWorld world)
    {
        // The shallow traced cutout left a disconnected triangular tip of sand.
        // Clear the existing authored opening, keeping the exact physics dimensions.
        var layout=JsonUtility.FromJson<ReferenceReefSetup.Layout>(File.ReadAllText("Tools/reference-reef-layout.json"));
        Transform openings=world.transform.Find("Open water passages - small local rock openings");
        foreach(int index in new[]{0})
        {
            var passage=layout.passages[index];
            Transform opening=openings.Find(passage.name);
            if(opening==null)continue;
            string path=Materials+"Finished water opening "+index+".asset";
            Mesh mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh==null){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,path);}
            mesh.Clear();mesh.name=passage.name+" - clear silhouette";
            Vector2 topLeft=Pixel(passage.x,passage.y), bottomRight=Pixel(passage.x+passage.width,passage.y+passage.height);
            mesh.vertices=new[]{new Vector3(topLeft.x,bottomRight.y),new Vector3(bottomRight.x,bottomRight.y),
                new Vector3(bottomRight.x,topLeft.y),new Vector3(topLeft.x,topLeft.y)};
            Vector4 uv=opening.GetComponent<Renderer>().sharedMaterial.GetVector("_SampleRect");
            mesh.uv=new[]{new Vector2(uv.x,uv.y),new Vector2(uv.x+uv.z,uv.y),new Vector2(uv.x+uv.z,uv.y+uv.w),new Vector2(uv.x,uv.y+uv.w)};
            mesh.colors=Enumerable.Repeat(Color.white,4).ToArray();mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateBounds();
            opening.GetComponent<MeshFilter>().sharedMesh=mesh;EditorUtility.SetDirty(mesh);
        }
        // Keep the eastern passage's close-fitting silhouette around its kelp and pillars.
        Transform east=openings.Find(layout.passages[5].name);
        if(east!=null) east.GetComponent<MeshFilter>().sharedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(
            "Assets/Textures/ReferenceReef/Passages/Water passage 05 mesh.asset");
    }
    private static bool FindSurface(Vector2 hint,LayerMask mask,out Vector2 surface)
    {
        foreach(float dx in new[]{0f,-0.25f,0.25f,-0.5f,0.5f})
        {
            RaycastHit2D hit=Physics2D.Raycast(hint+new Vector2(dx,1.5f),Vector2.down,3.5f,mask);
            if(hit.collider!=null && hit.normal.y>0.55f && Mathf.Abs(hit.point.y-hint.y)<1.4f)
            {surface=hit.point;return true;}
        }
        surface=hint;return false;
    }
    private static Transform NewChild(Transform parent,string name)
    {var obj=new GameObject(name);obj.transform.SetParent(parent,false);return obj.transform;}
    private static void RemoveChild(Transform parent,string name)
    {Transform child=parent.Find(name);if(child!=null)Undo.DestroyObjectImmediate(child.gameObject);}
    private static Material MakeMaterial(string name,Shader shader,Color tint,bool water,bool fade,float silhouette,float sway)
    {
        string path=Materials+name+".mat";var result=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(result==null){result=new Material(shader);AssetDatabase.CreateAsset(result,path);}
        result.shader=shader;result.SetColor("_Color",tint);result.SetFloat("_WaterOnly",water?1:0);
        result.SetFloat("_FadeAtPlayer",fade?1:0);result.SetFloat("_Silhouette",silhouette);result.SetFloat("_Sway",sway);
        EditorUtility.SetDirty(result);return result;
    }
    private static void Add(Transform parent,string name,Material material,Vector2 position,float height,bool flip,string layer,int order,Color tint)
    {
        Sprite sprite=sprites[name];var obj=NewChild(parent,name);obj.localPosition=position;
        float scale=height/sprite.bounds.size.y;obj.localScale=new Vector3(scale,scale,1);
        var renderer=obj.gameObject.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.sharedMaterial=material;
        renderer.sortingLayerName=layer;renderer.sortingOrder=order;renderer.flipX=flip;renderer.color=tint;
        var properties=new MaterialPropertyBlock();properties.SetFloat("_Height",sprite.bounds.size.y);renderer.SetPropertyBlock(properties);
    }
    private static void AddRuin(Transform parent,string sprite,Material material,Vector2 position,float height,bool flip)
    {
        var anchor=NewChild(parent,sprite+" landmark");anchor.position=new Vector3(position.x,position.y,3);
        Add(anchor,sprite,material,Vector2.zero,height,flip,"Background",4,Color.white);
    }
    private static SpriteMetaData Slice(string name,int x,int y,int width,int height)
    {return new SpriteMetaData {name=name,rect=new Rect(x,496-y-height,width,height),alignment=(int)SpriteAlignment.BottomCenter,pivot=new Vector2(0.5f,0)};}
    private static void ImportSprites()
    {
        AssetDatabase.Refresh();sprites.Clear();
        foreach(string path in Directory.GetFiles(Source,"*.png",SearchOption.AllDirectories))
        {
            string normalized=path.Replace('\\','/');var importer=(TextureImporter)AssetImporter.GetAtPath(normalized);
            importer.textureType=TextureImporterType.Sprite;importer.spritePixelsPerUnit=32;
            importer.filterMode=FilterMode.Point;importer.mipmapEnabled=false;importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.npotScale=TextureImporterNPOTScale.None;importer.wrapMode=TextureWrapMode.Clamp;
            importer.alphaIsTransparency=true;importer.maxTextureSize=2048;
            var settings=new TextureImporterSettings();importer.ReadTextureSettings(settings);
            settings.spriteMeshType=SpriteMeshType.FullRect;settings.spriteAlignment=(int)SpriteAlignment.BottomCenter;
            settings.spritePivot=new Vector2(0.5f,0);importer.SetTextureSettings(settings);
            if(normalized.EndsWith("/props.png"))
            {
                importer.spriteImportMode=SpriteImportMode.Multiple;
                importer.spritesheet=new [] {
                    Slice("ansimuz-arch",174,30,210,216), Slice("ansimuz-column",424,32,104,244),
                    Slice("ansimuz-column-moss",590,32,130,244), Slice("ansimuz-broken-arch",744,61,265,203),
                    Slice("ansimuz-green-coral",428,323,60,63), Slice("ansimuz-purple-coral",507,322,60,64),
                    Slice("ansimuz-kelp",610,307,67,80), Slice("ansimuz-rock",40,92,100,108)
                };
            }
            else importer.spriteImportMode=SpriteImportMode.Single;
            importer.SaveAndReimport();
            foreach(Sprite sprite in AssetDatabase.LoadAllAssetsAtPath(normalized).OfType<Sprite>()) sprites[sprite.name]=sprite;
        }
    }
}

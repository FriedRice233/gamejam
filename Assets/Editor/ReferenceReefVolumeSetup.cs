using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Separates the reference's solid reef from real parallax water and scenery.</summary>
public static class ReferenceReefVolumeSetup
{
    const string Art="Assets/Textures/ReferenceReef/Depth/";
    const string Sources="Assets/ThirdParty/UnderwaterDressing/";
    static readonly Dictionary<string,Sprite> Sprites=new Dictionary<string,Sprite>();

    [MenuItem("Tools/Codex/Reference Reef/Install Volumetric Composition")]
    public static void Install()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play mode first.");
        var depth=UnityEngine.Object.FindObjectOfType<ReferenceReefDepth>();
        if(depth==null||depth.world==null)throw new InvalidOperationException("Open the reef scene.");
        var world=depth.world;
        if(world.gameObject.scene.isDirty)throw new InvalidOperationException("Save existing scene edits first.");
        Sprites.Clear();
        foreach(string file in Directory.GetFiles(Sources,"*.png",SearchOption.AllDirectories))
            foreach(Sprite sprite in AssetDatabase.LoadAllAssetsAtPath(file.Replace('\\','/')).OfType<Sprite>())Sprites[sprite.name]=sprite;
        Texture mask=AssetDatabase.LoadAssetAtPath<Texture>(Art+"Navigable water mask.asset");
        depth.terrainArtwork=world.GetComponentsInChildren<Renderer>().First(r=>r.name.StartsWith("Reference panorama"));
        depth.terrainArtwork.sharedMaterial.SetTexture("_TerrainMask",mask);
        EditorUtility.SetDirty(depth.terrainArtwork.sharedMaterial);
        depth.passageArtwork=world.transform.Find("Open water passages - small local rock openings").GetComponentsInChildren<Renderer>(true);
        depth.terrainArtwork.sharedMaterial.SetTexture("_PassageMask",PassageMask(depth.passageArtwork,world.worldBounds));

        // Keep the authored terrain gardens. Replace the translucent overlays with opaque,
        // naturally occluded distant scenery below the newly isolated reef contour.
        var layers=depth.layers.Where(l=>l!=null&&l.root!=null).ToList();
        foreach(var layer in layers.Where(l=>l.root.name.StartsWith("06 ")||l.root.name.StartsWith("07 ")||l.root.name.StartsWith("08 ")).ToArray())
        {UnityEngine.Object.DestroyImmediate(layer.root.gameObject);layers.Remove(layer);}
        var far=layers[0];var mid=layers[1];var atmosphere=layers[2];
        Clear(far.root);Clear(mid.root);Clear(atmosphere.root);
        far.origin=mid.origin=atmosphere.origin=Vector3.zero;
        far.root.position=mid.root.position=atmosphere.root.position=Vector3.zero;
        far.scrollSpeed=0.22f;mid.scrollSpeed=0.52f;atmosphere.scrollSpeed=0.88f;
        far.root.name="01 Distant masonry - 22 percent travel";
        mid.root.name="02 Sunken halls - 52 percent travel";
        atmosphere.root.name="03 Suspended water light - 88 percent travel";
        Transform water=Layer(depth,layers,"06 Independent deep water",0.12f);
        Transform garden=Layer(depth,layers,"07 Middle kelp and ledges - 78 percent travel",0.78f);
        Transform close=Layer(depth,layers,"08 Close rock and coral - 118 percent travel",1.18f);

        var waterMaterial=WaterMaterial("Independent deep water",0,mask,world.worldBounds);
        var lightMaterial=WaterMaterial("Suspended shafts and motes",1,mask,world.worldBounds);
        Mesh quad=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"Water volume.asset");
        MeshObject(water,"Depth graded water",quad,waterMaterial,-100);
        MeshObject(atmosphere.root,"Light through the water column",quad,lightMaterial,8);
        Material farMat=Decor("Solid distant ruins",new Color(0.46f,0.65f,0.86f,1),0.72f,0,0);
        Material midMat=Decor("Solid middle ruins",new Color(0.53f,0.72f,0.78f,1),0.28f,0,0);
        Material midPlants=Decor("Submerged middle gardens",new Color(0.35f,0.57f,0.61f,0.94f),0.20f,0,0.025f);
        Material nearMat=Decor("Close reef volume",new Color(0.22f,0.37f,0.46f,1),0,0.42f,0);
        nearMat.SetFloat("_FadeAtPlayer",1);
        Material nearPlant=Decor("Close coral volume",new Color(0.24f,0.40f,0.44f,1),0,0.34f,0.035f);
        nearPlant.SetFloat("_FadeAtPlayer",1);

        Vector2[] views={new Vector2(0,0),new Vector2(38.125f,-11.25f),new Vector2(8.125f,-34.6875f),
            new Vector2(67.5f,-11.5625f),new Vector2(60,-30.3125f),new Vector2(20,-7),
            new Vector2(30,-24),new Vector2(-12,-19),new Vector2(40,6),new Vector2(70,7)};
        // Far-space spans only 22% of the map. Populate that space once rather than
        // copying every room into it, which piles multiple full-size arches together.
        Add(far.root,"ansimuz-arch",farMat,new Vector2(-5.5f,-7.8f),9.3f,false,-42);
        Add(far.root,"ansimuz-column",farMat,new Vector2(6.0f,-5.5f),7.0f,true,-42);
        Add(far.root,"ansimuz-broken-arch",farMat,new Vector2(14,-5.8f),9.0f,true,-42);
        Add(far.root,"ansimuz-arch",farMat,new Vector2(5.8f,-16.5f),8.5f,false,-42);
        for(int i=0;i<views.Length;i++)
        {
            Vector2 c=views[i];bool flip=i%2!=0;
            if(i<5)
                Add(mid.root,i%2==0?"ansimuz-column-moss":"ansimuz-broken-arch",midMat,
                    At(c,new Vector2(i%2==0?5.8f:-4.6f,-6.5f),mid.scrollSpeed),5.8f,flip,-22);
            Add(garden,"ansimuz-rock",midMat,At(c,new Vector2(3.6f,-5.9f),0.78f),2.0f,flip,-12);
            Add(garden,"ansimuz-kelp",midPlants,At(c,new Vector2(3.5f,-4.7f),0.78f),3.5f,flip,-11);
            Add(garden,"sea flora plant 1",midPlants,At(c,new Vector2(-6.4f,-5.0f),0.78f),4.0f,!flip,-11);
            // Each close group has its own stone footing. It can overlap the main reef without
            // seeming to float as the camera changes; the centre clears around the actor.
            float side=flip?1:-1;
            Vector2 footing=At(c,new Vector2(side*8.6f,-6.5f),1.18f);
            Add(close,"ansimuz-rock",nearMat,footing,3.5f,flip,24,"Decor");
            Add(close,"ansimuz-kelp",nearPlant,footing+new Vector2(side*0.4f,1.5f),4.0f,!flip,25,"Decor");
            Add(close,"ansimuz-purple-coral",nearPlant,footing+new Vector2(-side*0.7f,1.0f),1.6f,flip,26,"Decor");
        }
        depth.layers=layers.ToArray();depth.depthRenderers=depth.GetComponentsInChildren<Renderer>(true);
        depth.Refresh();EditorUtility.SetDirty(depth);
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
        if(!EditorSceneManager.SaveScene(world.gameObject.scene))throw new IOException("Scene save failed.");
        Directory.CreateDirectory("ArtDirection/reef-volume-v03");
        File.WriteAllText("ArtDirection/reef-volume-v03/installation.txt",
            "Original reef silhouette separated from baked open water.\nEight independent roots, travel 0.12/0.22/0.52/0.78/0.88/1/1.055/1.18.\n"+
            "Opaque far/middle ruins use true alpha occlusion behind reef. Ten authored chambers.\nOriginal map retained in overview; terrain and game objects unchanged.\n");
    }
    static Vector2 At(Vector2 view,Vector2 offset,float travel){return view*travel+offset;}
    static Texture2D PassageMask(Renderer[] passages,Rect bounds)
    {
        const int width=1672,height=941;
        var pixels=new Color32[width*height];
        foreach(Renderer renderer in passages)
        {
            var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;
            Mesh mesh=filter.sharedMesh;
            Vector2[] p=mesh.vertices.Select(v=>
            {
                Vector3 w=filter.transform.TransformPoint(v);
                return new Vector2((w.x-bounds.x)/bounds.width*width,(w.y-bounds.y)/bounds.height*height);
            }).ToArray();
            int[] triangles=mesh.triangles;
            for(int i=0;i<triangles.Length;i+=3)
            {
                Vector2 a=p[triangles[i]],b=p[triangles[i+1]],c=p[triangles[i+2]];
                int x0=Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))),0,width-1);
                int x1=Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))),0,width-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))),0,height-1);
                int y1=Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))),0,height-1);
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    Vector2 point=new Vector2(x+0.5f,y+0.5f);
                    float e1=Cross(b-a,point-a),e2=Cross(c-b,point-b),e3=Cross(a-c,point-c);
                    if((e1>=0&&e2>=0&&e3>=0)||(e1<=0&&e2<=0&&e3<=0))pixels[y*width+x]=new Color32(255,255,255,255);
                }
            }
        }
        string path=Art+"Authored passage exclusion.asset";
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(texture==null){texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);AssetDatabase.CreateAsset(texture,path);}
        texture.filterMode=FilterMode.Point;texture.wrapMode=TextureWrapMode.Clamp;texture.SetPixels32(pixels);texture.Apply(false,false);
        EditorUtility.SetDirty(texture);return texture;
    }
    static float Cross(Vector2 a,Vector2 b){return a.x*b.y-a.y*b.x;}
    static void Clear(Transform root){foreach(Transform child in root.Cast<Transform>().ToArray())UnityEngine.Object.DestroyImmediate(child.gameObject);}
    static Transform Layer(ReferenceReefDepth depth,List<ReferenceReefDepth.Layer> layers,string name,float travel)
    {var g=new GameObject(name);g.transform.SetParent(depth.transform,false);layers.Add(new ReferenceReefDepth.Layer{root=g.transform,origin=Vector3.zero,scrollSpeed=travel});return g.transform;}
    static Material Decor(string name,Color color,float haze,float silhouette,float sway)
    {
        Material m=Material(name,"Reference Reef/Imported Decoration");m.SetColor("_Color",color);
        m.SetFloat("_WaterOnly",0);m.SetFloat("_FadeAtPlayer",0);m.SetFloat("_Haze",haze);
        m.SetFloat("_Silhouette",silhouette);m.SetFloat("_Sway",sway);
        EditorUtility.SetDirty(m);return m;
    }
    static Material WaterMaterial(string name,float mode,Texture mask,Rect b)
    {
        var m=Material(name,"Reference Reef/Water Volume");m.SetFloat("_Mode",mode);m.SetTexture("_TerrainMask",mask);
        m.SetVector("_MapRect",new Vector4(b.x,b.y,b.width,b.height));EditorUtility.SetDirty(m);return m;
    }
    static Material Material(string name,string shader)
    {string path=Art+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m==null){m=new Material(Shader.Find(shader));AssetDatabase.CreateAsset(m,path);}m.shader=Shader.Find(shader);return m;}
    static void MeshObject(Transform root,string name,Mesh mesh,Material material,int order)
    {
        var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(root,false);
        go.GetComponent<MeshFilter>().sharedMesh=mesh;var r=go.GetComponent<MeshRenderer>();r.sharedMaterial=material;r.sortingLayerName="Background";r.sortingOrder=order;
    }
    static void Add(Transform parent,string spriteName,Material material,Vector2 position,float height,bool flip,int order,string sorting="Background")
    {
        Sprite sprite=Sprites[spriteName];var go=new GameObject(spriteName,typeof(SpriteRenderer));go.transform.SetParent(parent,false);
        go.transform.localPosition=new Vector3(position.x,position.y,0);float scale=height/sprite.bounds.size.y;
        go.transform.localScale=new Vector3(scale,scale,1);var r=go.GetComponent<SpriteRenderer>();
        r.sprite=sprite;r.sharedMaterial=material;r.flipX=flip;r.sortingLayerName=sorting;r.sortingOrder=order;
        var p=new MaterialPropertyBlock();p.SetFloat("_Height",sprite.bounds.size.y);r.SetPropertyBlock(p);
    }
}

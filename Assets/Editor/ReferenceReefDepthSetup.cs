using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Additive scene dressing; never rebuilds terrain or touches actors.</summary>
public static class ReferenceReefDepthSetup
{
    private const string AssetsRoot = "Assets/Textures/ReferenceReef/Depth/";
    private const string ChildName = "Depth presentation - independent visual planes";

    [MenuItem("Tools/Codex/Reference Reef/Install Layered Depth")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before saving depth presentation.");
        var world = UnityEngine.Object.FindObjectOfType<ReferenceReefWorld>();
        if (world == null || world.gameObject.scene.path != "Assets/Scenes/Level 1.unity")
            throw new InvalidOperationException("Open the reference reef level first.");
        if (world.gameObject.scene.isDirty)
            throw new InvalidOperationException("Save existing scene edits before adding depth.");
        Directory.CreateDirectory(AssetsRoot);
        Directory.CreateDirectory("ArtDirection/reference-reef-depth-v01/before-depth");
        string backup = "ArtDirection/reference-reef-depth-v01/before-depth/scene-before-install.unity";
        if (!File.Exists(backup)) File.Copy(world.gameObject.scene.path, backup);
        AssetDatabase.Refresh();
        Shader shader = Shader.Find("Reference Reef/Depth Planes");
        if (shader == null) throw new InvalidOperationException("Depth shader is unavailable.");
        Texture2D source = AssetDatabase.LoadAssetAtPath<Texture2D>(
            "Assets/Textures/ReferenceReef/Underwater Ruins Reference.jpg");
        Texture2D mask = MakeWaterMask(world);
        Transform old = world.transform.Find(ChildName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject(ChildName);
        Undo.RegisterCreatedObjectUndo(root, "Add independent reef depth planes");
        root.transform.SetParent(world.transform, false);
        var depth = root.AddComponent<ReferenceReefDepth>();
        depth.world = world;
        var layers = new List<ReferenceReefDepth.Layer>();
        Vector2 center = world.worldBounds.center;

        var far = Plane(root.transform, "01 Distant ruins - 28 percent terrain travel", layers,
            new Vector3(center.x, center.y, 4), 0.28f);
        Material farMaterial = Material("Distant blue ruins", shader, source, mask, world.worldBounds,
            new Color(0.055f,0.18f,0.265f,0.36f), 0);
        AddMesh(far, "Hazy distant arches", ReferenceReefDepthGeometry.BuildRuins(
            AssetsRoot + "Distant ruins.asset", 613, 22, 180, 110), farMaterial, "Background", 3);
        var landmark = new GameObject("Spawn landmark - arch behind the swimming area");
        landmark.transform.SetParent(far, false);
        landmark.transform.localPosition = new Vector3(-center.x-0.8f,-center.y,0);
        AddMesh(landmark.transform, "Distant gate", ReferenceReefDepthGeometry.BuildLandmark(
            AssetsRoot + "Spawn distant arch.asset"), farMaterial, "Background", 3);
        Material hazeMaterial = Material("Distance haze", shader, source, mask, world.worldBounds,
            new Color(0.035f,0.16f,0.28f,0.2f), 3);
        AddMesh(far, "Water haze softens baked distant detail", Quad(), hazeMaterial, "Background", 2);

        var middle = Plane(root.transform, "02 Submerged ruins - 58 percent terrain travel", layers,
            new Vector3(center.x-5, center.y-2, 3), 0.58f);
        Material middleMaterial = Material("Midwater ruin shadows", shader, source, mask, world.worldBounds,
            new Color(0.016f,0.065f,0.13f,0.32f), 0);
        AddMesh(middle, "Broken columns and stone arches", ReferenceReefDepthGeometry.BuildRuins(
            AssetsRoot + "Middle ruins.asset", 929, 25, 180, 110), middleMaterial, "Background", 4);

        var atmosphere = Plane(root.transform, "03 Water light and drifting plankton", layers,
            new Vector3(center.x, center.y, 2), 0.85f);
        Material atmosphereMaterial = Material("Restrained shafts and plankton", shader, source, mask,
            world.worldBounds, Color.white, 2);
        AddMesh(atmosphere, "Soft diagonal water shafts", Quad(), atmosphereMaterial, "Background", 5);

        var foreground = Plane(root.transform, "04 Close coral and kelp - 120 percent terrain travel", layers,
            new Vector3(0,0,-2), 1.2f);
        Material foliageMaterial = Material("Deep navy close foliage", shader, source, mask, world.worldBounds,
            new Color(0.009f,0.026f,0.050f,0.89f), 1);
        foliageMaterial.SetFloat("_Sway", 0.23f);
        Sprite[] shrouds = AssetDatabase.LoadAllAssetsAtPath("Assets/Graphics/Plants/Shroud.png").OfType<Sprite>()
            .Where(s => s.name == "Shroud_0" || s.name == "Shroud_1" || s.name == "Shroud_6").OrderBy(s => s.name).ToArray();
        Sprite[] weeds = AssetDatabase.LoadAllAssetsAtPath("Assets/Graphics/Plants/seaweed.png").OfType<Sprite>()
            .Where(s => s.name == "seaweed_8" || s.name == "seaweed_9" || s.name == "seaweed_10").OrderBy(s => s.name).ToArray();
        if (shrouds.Length == 0 || weeds.Length == 0) throw new InvalidOperationException("Legacy foreground sprites are missing.");
        var random = new System.Random(907);
        int index = 0;
        for (int row=-5; row<=2; row++)
        {
            for (int col=-2; col<=7; col++)
            {
                float x = -9 + col*18;
                float y = -6.5f + row*14;
                // Fixed authored world positions: they pass the camera, rather than following its edges.
                if (row != 0) x += (float)(random.NextDouble()-0.5)*6;
                float size = 0.50f + (float)random.NextDouble()*0.16f;
                AddPlant(foreground, "Close coral " + index, shrouds[index%shrouds.Length], foliageMaterial,
                    new Vector2(x,y), new Vector2(size,size), index%2==0, 20);
                AddPlant(foreground, "Close kelp " + index, weeds[index%weeds.Length], foliageMaterial,
                    new Vector2(x+1.0f,y+0.25f), new Vector2(0.29f,0.8f), index%2!=0, 21);
                index++;
            }
        }
        depth.layers = layers.ToArray();
        depth.depthRenderers = root.GetComponentsInChildren<Renderer>(true);
        depth.Refresh();
        EditorUtility.SetDirty(depth);
        EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(world.gameObject.scene)) throw new IOException("Could not save depth scene.");
        SceneView.RepaintAll();
        Debug.Log("Reef depth saved: two independent ruin planes, moving water light, and close native foliage; terrain and actors preserved.");
        // Rebuilding the presentation retains the selected online art direction.
        if (File.Exists("Assets/ThirdParty/UnderwaterDressing/Ansimuz/props.png"))
            ReferenceReefDressingSetup.Install();
    }

    private static Transform Plane(Transform parent, string name, List<ReferenceReefDepth.Layer> layers,
        Vector3 origin, float scrollSpeed)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = origin;
        layers.Add(new ReferenceReefDepth.Layer {root=go.transform, origin=origin, scrollSpeed=scrollSpeed});
        return go.transform;
    }

    private static Material Material(string name, Shader shader, Texture source, Texture mask, Rect bounds, Color color, float mode)
    {
        string path = AssetsRoot + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material,path); }
        material.shader = shader;
        material.SetColor("_Color", color);
        material.SetTexture("_ReferenceTex", source);
        material.SetTexture("_TerrainMask", mask);
        material.SetVector("_MapRect", new Vector4(bounds.x,bounds.y,bounds.width,bounds.height));
        material.SetFloat("_Mode", mode);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void AddMesh(Transform parent, string name, Mesh mesh, Material material, string layer, int order)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent,false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerName = layer;
        renderer.sortingOrder = order;
    }

    private static void AddPlant(Transform parent, string name, Sprite sprite, Material material,
        Vector2 position, Vector2 scale, bool flip, int order)
    {
        var go = new GameObject(name, typeof(SpriteRenderer));
        go.transform.SetParent(parent,false);
        go.transform.localPosition = position;
        go.transform.localScale = new Vector3(scale.x,scale.y,1);
        var renderer = go.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sharedMaterial = material;
        renderer.flipX = flip;
        renderer.sortingLayerName = "Decor";
        renderer.sortingOrder = order;
    }

    private static Mesh Quad()
    {
        string path = AssetsRoot + "Water volume.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh,path); }
        mesh.Clear();
        mesh.name = "Large water atmosphere plane";
        mesh.vertices = new [] {new Vector3(-110,-75),new Vector3(110,-75),new Vector3(110,75),new Vector3(-110,75)};
        mesh.uv = new [] {Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
        mesh.colors = Enumerable.Repeat(Color.white,4).ToArray();
        mesh.triangles = new [] {0,1,2,0,2,3};
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    // A shader data texture derived exclusively from the editable collider geometry.
    // It prevents parallax scenery painting over world-fixed rock and navigable ledges.
    private static Texture2D MakeWaterMask(ReferenceReefWorld world)
    {
        const int width=836, height=471;
        Rect bounds = world.worldBounds;
        int[] distance = Enumerable.Repeat(10000,width*height).ToArray();
        var intersections = new List<float>();
        foreach (PolygonCollider2D polygon in world.GetComponentsInChildren<PolygonCollider2D>())
        {
            if (polygon.gameObject.layer != 9) continue;
            for (int path=0; path<polygon.pathCount; path++)
            {
                Vector2[] points = polygon.GetPath(path).Select(p => (Vector2)polygon.transform.TransformPoint(p+polygon.offset)).ToArray();
                int first = Mathf.Clamp(Mathf.FloorToInt((points.Min(p=>p.y)-bounds.yMin)/bounds.height*height),0,height-1);
                int last = Mathf.Clamp(Mathf.CeilToInt((points.Max(p=>p.y)-bounds.yMin)/bounds.height*height),0,height-1);
                for (int y=first;y<=last;y++)
                {
                    float py=bounds.yMin+(y+0.5f)/height*bounds.height;
                    intersections.Clear();
                    for (int i=0,j=points.Length-1;i<points.Length;j=i++)
                    {
                        Vector2 a=points[i], b=points[j];
                        if ((a.y>py)==(b.y>py)) continue;
                        intersections.Add(a.x+(py-a.y)/(b.y-a.y)*(b.x-a.x));
                    }
                    intersections.Sort();
                    for (int i=0;i+1<intersections.Count;i+=2)
                    {
                        int left=Mathf.Clamp(Mathf.CeilToInt((intersections[i]-bounds.xMin)/bounds.width*width-0.5f),0,width-1);
                        int right=Mathf.Clamp(Mathf.FloorToInt((intersections[i+1]-bounds.xMin)/bounds.width*width-0.5f),0,width-1);
                        for (int x=left;x<=right;x++) distance[y*width+x]=0;
                    }
                }
            }
        }
        for (int y=0;y<height;y++) for (int x=0;x<width;x++)
        {
            int i=y*width+x;
            if (x>0) distance[i]=Math.Min(distance[i],distance[i-1]+1);
            if (y>0) distance[i]=Math.Min(distance[i],distance[i-width]+1);
        }
        for (int y=height-1;y>=0;y--) for (int x=width-1;x>=0;x--)
        {
            int i=y*width+x;
            if (x<width-1) distance[i]=Math.Min(distance[i],distance[i+1]+1);
            if (y<height-1) distance[i]=Math.Min(distance[i],distance[i+width]+1);
        }
        var pixels=new Color32[width*height];
        for (int i=0;i<pixels.Length;i++)
        {
            byte value=(byte)Mathf.RoundToInt(Mathf.Clamp01((distance[i]-1)/2f)*255);
            pixels[i]=new Color32(value,value,value,255);
        }
        string asset=AssetsRoot+"Navigable water mask.asset";
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(asset);
        if (texture==null)
        {
            texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            AssetDatabase.CreateAsset(texture,asset);
        }
        texture.name="Terrain-derived water aperture";
        texture.filterMode=FilterMode.Bilinear;
        texture.wrapMode=TextureWrapMode.Clamp;
        texture.SetPixels32(pixels);
        texture.Apply(false,false);
        EditorUtility.SetDirty(texture);
        return texture;
    }
}

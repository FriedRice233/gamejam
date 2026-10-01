#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Production import of approved, generated artwork. Every pose shares one anatomical anchor
// and scale: changing a fin or opening a mouth must not resize or recenter the creature.
public static class RegrowthMonsterArtSetup
{
    public const string Output = "Logs/MonsterArt/";
    public const string Source = "ArtDirection/monster-roster-v06/generated/";
    public const string Graphics = "Assets/Graphics/RegrowthMonsters/";
    public const string Data = "Assets/Regrowth/MonsterArt/";
    const string Level = "Assets/Scenes/Level.unity";
    const string ApprovedCrabSprite = "Assets/Regrowth/IntegratedFish3.asset";
    const string ApprovedCrabAnimation = "Assets/Regrowth/Swim3.asset";
    const float Ppu = 32f;

    sealed class Species
    {
        public string name;
        public int kind, width, height;
        public float size;
        public bool facesLeft;
        public Vector2 body, offset, mouth;
        public Species(string name, int kind, int width, int height, float size, bool left,
            Vector2 body, Vector2 offset, Vector2 mouth)
        { this.name=name;this.kind=kind;this.width=width;this.height=height;this.size=size;
          facesLeft=left;this.body=body;this.offset=offset;this.mouth=mouth; }
    }
    static readonly Species[] SpeciesList = {
        new Species("Needlefish",0,64,32,2.1f,false,new Vector2(.62f,.28f),new Vector2(-.05f,0),new Vector2(.38f,.02f)),
        new Species("Starfish",2,40,40,2.1f,false,new Vector2(.46f,.46f),Vector2.zero,new Vector2(.22f,0)),
        new Species("Seahorse",3,32,48,2.1f,false,new Vector2(.52f,.62f),new Vector2(0,-.03f),new Vector2(.2f,.22f)),
        new Species("Charger",4,96,64,4f,false,new Vector2(.63f,.45f),new Vector2(-.02f,-.03f),new Vector2(.35f,-.05f)),
        new Species("DeepCrab",5,112,80,4.2f,false,new Vector2(.56f,.36f),new Vector2(0,-.08f),new Vector2(0,-.12f)),
        new Species("Whale",6,192,96,7.5f,true,new Vector2(.62f,.52f),new Vector2(-.08f,0),new Vector2(-.34f,0))
    };
    [Serializable] sealed class OriginalBindings
    {
        public string scene, utc, crabSprite, crabAnimation;
        public string[] fishSprites, swimFrames;
    }

    [MenuItem("Tools/Codex/Monster Art/Install Approved Monster Artwork")]
    public static void Install()
    {
        RequireEdit();
        for(int i=0;i<SceneManager.sceneCount;i++)
            Require(!SceneManager.GetSceneAt(i).isDirty,"Save pending scene edits before installing monster artwork.");
        RegrowthGame game = Game();
        Require(game.fishSprites!=null && game.fishSprites.Length>=7,"Expected at least seven existing monster slots.");
        // Check every source before changing any assets or scene bindings.
        foreach(Species s in SpeciesList) Require(File.Exists(Source+s.name+".png"),"Missing generated source: "+s.name);
        Directory.CreateDirectory(Output+"before");
        if(!File.Exists(Output+"before/Level.unity")) File.Copy(Level,Output+"before/Level.unity");
        string baselinePath=Output+"before/original-bindings.json";
        if(!File.Exists(baselinePath))
        {
            var baseline=new OriginalBindings { scene=Level,utc=DateTime.UtcNow.ToString("o"),
                crabSprite=Id(game.fishSprites[1]),crabAnimation=Id(game.swimFrames!=null&&game.swimFrames.Length>1?game.swimFrames[1]:null),
                fishSprites=game.fishSprites.Select(value=>Id(value)).ToArray(),
                swimFrames=game.swimFrames==null?new string[0]:game.swimFrames.Select(value=>Id(value)).ToArray() };
            File.WriteAllText(baselinePath,JsonUtility.ToJson(baseline,true));
        }
        OriginalBindings original=JsonUtility.FromJson<OriginalBindings>(File.ReadAllText(baselinePath));
        Sprite orangeCrab=AssetDatabase.LoadAssetAtPath<Sprite>(ApprovedCrabSprite);
        RegrowthSwimFrames orangeCrabFrames=AssetDatabase.LoadAssetAtPath<RegrowthSwimFrames>(ApprovedCrabAnimation);
        Require(orangeCrab!=null&&orangeCrabFrames!=null&&orangeCrabFrames.right.Length==5&&orangeCrabFrames.left.Length==5,
            "The approved existing orange Pakora crab or its directional animation is missing.");
        Require(Id(game.fishSprites[1])==original.crabSprite||game.fishSprites[1]==orangeCrab,
            "The ordinary crab has an unexpected local binding; preserve it before proceeding.");
        Directory.CreateDirectory(Graphics);
        Directory.CreateDirectory(Data);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var material=AssetDatabase.LoadAssetAtPath<Material>(Data+"NativePixels.mat");
        if(material==null)
        {
            Shader shader=Shader.Find("Sprites/Default");
            Require(shader!=null,"Sprites/Default shader is unavailable.");
            material=new Material(shader) { name="Regrowth Monster Native Pixels" };
            AssetDatabase.CreateAsset(material,Data+"NativePixels.mat");
        }
        var report=new StringBuilder("Approved monster artwork installation - "+DateTime.UtcNow.ToString("o")+"\n");
        var artSlots=new RegrowthEnemyArt[Mathf.Max(7,game.enemyArt==null?0:game.enemyArt.Length)];
        if(game.enemyArt!=null)Array.Copy(game.enemyArt,artSlots,game.enemyArt.Length);
        var newFishSprites=(Sprite[])game.fishSprites.Clone();
        foreach(Species s in SpeciesList)
        {
            Sprite[] poses=Pack(s,report);
            string path=Data+s.name+".asset";
            RegrowthEnemyArt art=AssetDatabase.LoadAssetAtPath<RegrowthEnemyArt>(path);
            if(art==null) { art=ScriptableObject.CreateInstance<RegrowthEnemyArt>();AssetDatabase.CreateAsset(art,path); }
            art.poses=poses;art.worldSize=s.size;art.facesLeft=s.facesLeft;art.nativeWidth=s.width;
            art.material=material;art.bodySize=s.body;art.bodyOffset=s.offset;art.mouthOffset=s.mouth;
            art.groundOffset=s.kind==5?GroundOffset(poses[0]):.5f;
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssetIfDirty(art);
            artSlots[s.kind]=art;
            newFishSprites[s.kind]=poses[0];
        }
        Undo.RecordObject(game,"Install approved monster artwork");
        game.enemyArt=artSlots;
        game.normalEnemyWorldSize=2.1f;
        game.fishSprites=newFishSprites;
        game.fishSprites[1]=orangeCrab;
        Require(game.swimFrames!=null&&game.swimFrames.Length==7,"Expected seven existing swim frame slots.");
        game.swimFrames[1]=orangeCrabFrames;
        // The reference screenshot is the already-existing orange Pakora crab, which previously
        // occupied kind 3. Reuse its exact sprite and animation assets without repainting them.
        EditorUtility.SetDirty(game);
        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        Require(EditorSceneManager.SaveScene(game.gameObject.scene),"Could not save Level scene.");
        report.AppendLine("Restored user-approved orange crab: "+Id(orangeCrab)+" / "+Id(orangeCrabFrames));
        report.AppendLine("Original red-crab binding retained for recovery in before/original-bindings.json: "+original.crabSprite+" / "+original.crabAnimation);
        report.AppendLine("Four common species, two distinct elite species, one whale boss. Only Level bindings changed.");
        File.WriteAllText(Output+"installation.txt",report.ToString());
        Validate();
    }

    static Sprite[] Pack(Species s,StringBuilder report)
    {
        Texture2D source=new Texture2D(2,2,TextureFormat.RGBA32,false);
        try
        {
            Require(source.LoadImage(File.ReadAllBytes(Source+s.name+".png")),"Cannot decode "+s.name);
            Require(source.width%2==0&&source.height%2==0,"Expected a regular 2 x 2 source grid: "+s.name);
            int width=source.width/2,height=source.height/2;
            Color32[] all=source.GetPixels32();
            var frames=new Color32[4][];
            int minX=int.MaxValue,minY=int.MaxValue,maxX=int.MinValue,maxY=int.MinValue;
            var anchors=new Vector2Int[4];
            for(int pose=0;pose<4;pose++)
            {
                Vector2 normalized=SourceAnchor(s.name,pose);
                anchors[pose]=new Vector2Int(Mathf.RoundToInt(normalized.x*width),Mathf.RoundToInt((1-normalized.y)*height));
                frames[pose]=new Color32[width*height];
                int originX=(pose%2)*width,originY=(1-pose/2)*height;
                for(int y=0;y<height;y++) Array.Copy(all,(originY+y)*source.width+originX,frames[pose],y*width,width);
                CleanIslands(frames[pose],width,height);
                Require(anchors[pose].x>=0&&anchors[pose].x<width&&anchors[pose].y>=0&&anchors[pose].y<height&&
                    frames[pose][anchors[pose].y*width+anchors[pose].x].a>=64,
                    s.name+" pose "+pose+": anatomical source anchor is outside the silhouette; review the generated sheet.");
                int opaque=0;
                for(int y=0;y<height;y++) for(int x=0;x<width;x++)
                    if(frames[pose][y*width+x].a>=64)
                    { opaque++;minX=Math.Min(minX,x-anchors[pose].x);minY=Math.Min(minY,y-anchors[pose].y);
                      maxX=Math.Max(maxX,x-anchors[pose].x);maxY=Math.Max(maxY,y-anchors[pose].y); }
                Require(opaque>width*height*.01f&&opaque<width*height*.82f,
                    s.name+" pose "+pose+" has no usable transparent silhouette; regenerate the source with real alpha.");
            }
            Require(maxX>=minX&&maxY>=minY,"No visible artwork: "+s.name);
            const int padding=2;
            float scale=Mathf.Min((s.width-2f*padding)/(maxX-minX+1),(s.height-2f*padding)/(maxY-minY+1));
            Vector2 center=new Vector2((minX+maxX)*.5f,(minY+maxY)*.5f);
            var poses=new Sprite[4];
            string directory=Graphics+s.name+"/";
            Directory.CreateDirectory(directory);
            for(int pose=0;pose<4;pose++)
            {
                var pixels=new Color32[s.width*s.height];
                for(int y=0;y<s.height;y++) for(int x=0;x<s.width;x++)
                {
                    int sourceX=Mathf.RoundToInt(anchors[pose].x+center.x+(x-(s.width-1)*.5f)/scale);
                    int sourceY=Mathf.RoundToInt(anchors[pose].y+center.y+(y-(s.height-1)*.5f)/scale);
                    if(sourceX<0||sourceX>=width||sourceY<0||sourceY>=height)continue;
                    Color32 colour=frames[pose][sourceY*width+sourceX];
                    if(colour.a<64)continue;
                    // No interpolation, semitransparent fringe or dither: native pixels stay sharp.
                    colour.a=255;
                    pixels[y*s.width+x]=colour;
                }
                Texture2D target=new Texture2D(s.width,s.height,TextureFormat.RGBA32,false);
                string path=directory+s.name+"-"+pose+".png";
                try { target.SetPixels32(pixels);target.Apply();File.WriteAllBytes(path,target.EncodeToPNG()); }
                finally { Object.DestroyImmediate(target); }
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.spritePixelsPerUnit=Ppu;
                importer.filterMode=FilterMode.Point;
                importer.textureCompression=TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled=false;
                importer.alphaIsTransparency=true;
                importer.alphaSource=TextureImporterAlphaSource.FromInput;
                importer.wrapMode=TextureWrapMode.Clamp;
                importer.npotScale=TextureImporterNPOTScale.None;
                importer.maxTextureSize=2048;
                var settings=new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment=(int)SpriteAlignment.Center;
                settings.spritePivot=new Vector2(.5f,.5f);
                settings.spriteMeshType=SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
                poses[pose]=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Require(poses[pose]!=null,"Imported sprite is missing: "+path);
            }
            report.AppendLine(s.name+": source grid "+width+"x"+height+"; shared crop "+minX+","+minY+" to "+maxX+","+maxY+
                "; uniform scale "+scale.ToString("F5")+"; four "+s.width+"x"+s.height+" poses, center pivot, "+Ppu+" PPU.");
            report.AppendLine("  Shared anatomical source anchors (bottom-left pixel coordinates): "+string.Join(" / ",anchors.Select(value=>value.ToString())));
            return poses;
        }
        finally { Object.DestroyImmediate(source); }
    }

    // Approved generated sheets use equal cells but the generator can offset the creature inside
    // a cell. Hand-inspected eye anchors correct translation only, never frame-dependent scale.
    // Coordinates are normalized to each source cell with a top-left origin. The native pivot is
    // still the same canvas center for every pose; jaws, fins and claws can move around the body.
    static Vector2 SourceAnchor(string species,int pose)
    {
        Vector2[] pixels;
        switch(species)
        {
            case "Needlefish": pixels=new[]{new Vector2(434,349.5f),new Vector2(442.5f,349),new Vector2(436,290.5f),new Vector2(442,289.5f)};break;
            case "Starfish": pixels=new[]{new Vector2(310.5f,328),new Vector2(307.5f,328),new Vector2(310.5f,304),new Vector2(307.5f,303.5f)};break;
            case "Seahorse": pixels=new[]{new Vector2(376.5f,195.5f),new Vector2(376.5f,195.5f),new Vector2(376.5f,195.5f),new Vector2(376.5f,195.5f)};break;
            // The stunned fish lowers its head: align the gill-to-torso attachment, not its eye.
            case "Charger": pixels=new[]{new Vector2(456,412),new Vector2(428,432),new Vector2(460,311),new Vector2(419,325)};break;
            case "DeepCrab": pixels=new[]{new Vector2(379,419),new Vector2(379,419),new Vector2(379,337),new Vector2(379,337)};break;
            case "Whale": pixels=new[]{new Vector2(196.5f,412.5f),new Vector2(184,414.5f),new Vector2(202.5f,266),new Vector2(167,279)};break;
            default:return new Vector2(.5f,.5f);
        }
        // The source PNGs are 1254 x 1254: the actual cell is 627 pixels, not the 640
        // displayed by some scaled image viewers. Eye centers above were measured in raw pixels.
        return pixels[pose]/627f;
    }

    static float GroundOffset(Sprite sprite)
    {
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
        try
        {
            Require(texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))),"Cannot inspect ground contact pixels.");
            Color32[] pixels=texture.GetPixels32();
            for(int y=0;y<texture.height;y++)for(int x=0;x<texture.width;x++)
                if(pixels[y*texture.width+x].a>=128)return (texture.height*.5f-y)/texture.height;
            throw new InvalidOperationException("Grounded creature has no opaque pixels.");
        }
        finally {Object.DestroyImmediate(texture);}
    }

    static void CleanIslands(Color32[] pixels,int width,int height)
    {
        var visited=new bool[pixels.Length];
        var components=new List<List<int>>();
        int largest=0;
        for(int start=0;start<pixels.Length;start++)
        {
            if(visited[start]||pixels[start].a<64)continue;
            var indices=new List<int>();
            var queue=new Queue<int>();queue.Enqueue(start);visited[start]=true;
            while(queue.Count>0)
            {
                int index=queue.Dequeue();indices.Add(index);
                int x=index%width,y=index/width;
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
                {
                    int nx=x+dx,ny=y+dy;
                    if(nx<0||ny<0||nx>=width||ny>=height)continue;
                    int next=ny*width+nx;
                    if(visited[next]||pixels[next].a<64)continue;
                    visited[next]=true;queue.Enqueue(next);
                }
            }
            largest=Math.Max(largest,indices.Count);components.Add(indices);
        }
        int threshold=Math.Max(6,Mathf.RoundToInt(largest*.0015f));
        foreach(var component in components)
            if(component.Count<threshold)foreach(int index in component)pixels[index]=new Color32(0,0,0,0);
    }

    [MenuItem("Tools/Codex/Monster Art/Validate Monster Assets And Scene")]
    public static void Validate()
    {
        var report=new StringBuilder("Monster art validation - "+DateTime.UtcNow.ToString("o")+"\n");
        var failures=new List<string>();
        RegrowthGame game=Game();
        Check(game.enemyArt!=null&&game.enemyArt.Length>=7,"Original seven monster hierarchy slots retained",report,failures);
        Check(Mathf.Abs(game.normalEnemyWorldSize-2.1f)<.001f,"Original ordinary crab shares the common creature tier size",report,failures);
        Check(game.fishSprites!=null&&game.fishSprites.Length>=7&&game.fishSprites.All(s=>s!=null),"All monster base sprites assigned",report,failures);
        foreach(Species species in SpeciesList)
        {
            var art=AssetDatabase.LoadAssetAtPath<RegrowthEnemyArt>(Data+species.name+".asset");
            bool complete=art!=null&&art.IsComplete&&art.poses.Length==4;
            Check(complete,species.name+": four assigned poses",report,failures);
            if(!complete)continue;
            Check(game.enemyArt!=null&&game.enemyArt.Length>species.kind&&game.enemyArt[species.kind]==art&&game.fishSprites[species.kind]==art.poses[0],
                species.name+": correct Level hierarchy and HUD sprite",report,failures);
            Check(art.poses.Distinct().Count()==4,species.name+": four separate sprite assets",report,failures);
            Check(art.nativeWidth==species.width&&Mathf.Abs(art.worldSize-species.size)<.001f&&art.facesLeft==species.facesLeft,
                species.name+": native resolution, tier size and facing",report,failures);
            Check(art.material!=null&&art.material.shader!=null&&art.material.shader.name=="Sprites/Default"&&
                art.bodySize.x>0&&art.bodySize.y>0&&art.bodySize.x<1&&art.bodySize.y<1,
                species.name+": native sprite material and body-only collider proportions",report,failures);
            var hashes=new HashSet<string>();
            for(int pose=0;pose<4;pose++)
            {
                Sprite sprite=art.poses[pose];
                string path=AssetDatabase.GetAssetPath(sprite);
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                var settings=new TextureImporterSettings();if(importer!=null)importer.ReadTextureSettings(settings);
                Check(importer!=null&&importer.filterMode==FilterMode.Point&&!importer.mipmapEnabled&&
                    importer.textureCompression==TextureImporterCompression.Uncompressed&&settings.spriteMeshType==SpriteMeshType.FullRect&&
                    importer.alphaIsTransparency&&sprite.vertices.Length==4&&Mathf.Abs(sprite.pixelsPerUnit-Ppu)<.001f&&
                    sprite.rect.width==species.width&&sprite.rect.height==species.height&&
                    Vector2.Distance(sprite.pivot,new Vector2(species.width*.5f,species.height*.5f))<.001f,
                    species.name+" pose "+pose+": fixed canvas, center pivot, point, full rect, no compression",report,failures);
                byte[] png=File.ReadAllBytes(path);
                using(var hash=SHA256.Create())hashes.Add(Convert.ToBase64String(hash.ComputeHash(png)));
                Texture2D texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                try
                {
                    texture.LoadImage(png);
                    Color32[] pixels=texture.GetPixels32();
                    int opaque=pixels.Count(p=>p.a==255),clear=pixels.Count(p=>p.a==0);
                    Check(opaque>species.width*species.height*.02f&&clear>species.width*species.height*.15f&&opaque+clear==pixels.Length,
                        species.name+" pose "+pose+": binary alpha and visible silhouette",report,failures);
                    bool clearBorder=true;
                    for(int x=0;x<species.width;x++)clearBorder&=pixels[x].a==0&&pixels[(species.height-1)*species.width+x].a==0;
                    for(int y=0;y<species.height;y++)clearBorder&=pixels[y*species.width].a==0&&pixels[y*species.width+species.width-1].a==0;
                    Check(clearBorder,species.name+" pose "+pose+": transparent padding",report,failures);
                }
                finally {Object.DestroyImmediate(texture);}
            }
            Check(hashes.Count==4,species.name+": four distinct visual poses",report,failures);
        }
        string baseline=Output+"before/original-bindings.json";
        Check(File.Exists(baseline),"Original crab binding baseline exists",report,failures);
        if(File.Exists(baseline))
        {
            Check(game.enemyArt!=null&&game.enemyArt.Length>1&&game.enemyArt[1]==null&&
                game.fishSprites[1]==AssetDatabase.LoadAssetAtPath<Sprite>(ApprovedCrabSprite)&&
                game.swimFrames!=null&&game.swimFrames.Length>1&&game.swimFrames[1]==AssetDatabase.LoadAssetAtPath<RegrowthSwimFrames>(ApprovedCrabAnimation)&&
                AssetDatabase.AssetPathToGUID(ApprovedCrabSprite)=="d75a5782969e3a5489012afed7a59ca6"&&
                AssetDatabase.AssetPathToGUID(ApprovedCrabAnimation)=="9e0cae276508122489d4ec8613f3193f",
                "User-approved orange Pakora crab reuses its original sprite GUID and directional animation",report,failures);
        }
        int missing=game.gameObject.scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true))
            .Sum(transform=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject));
        Check(missing==0,"No missing scripts in Level",report,failures);
        report.AppendLine("RESULT: "+(failures.Count==0?"PASS":"FAIL"));
        Directory.CreateDirectory(Output);File.WriteAllText(Output+"import-validation.txt",report.ToString());
        if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
    }

    [MenuItem("Tools/Codex/Monster Art/Render Production Sprite Preview")]
    public static void Preview()
    {
        RequireEdit();Validate();
        RegrowthGame game=Game();
        Scene scene=EditorSceneManager.NewPreviewScene();
        try
        {
            var cameraObject=PreviewObject(scene,"Monster preview camera");
            var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;
            camera.orthographic=true;camera.orthographicSize=5.2f;camera.aspect=2f;
            camera.transform.position=new Vector3(0,0,-10);camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.025f,.08f,.12f,1);camera.allowHDR=false;camera.allowMSAA=false;
            string[] labels={"NEEDLEFISH","CRAB / ORIGINAL","STARFISH","SEAHORSE","CHARGER / ELITE","DEEP CRAB / ELITE","WHALE / BOSS"};
            Vector2[] positions={new Vector2(-7.5f,3.2f),new Vector2(-2.5f,3.2f),new Vector2(2.5f,3.2f),new Vector2(7.5f,3.2f),
                new Vector2(-6,0),new Vector2(0,0),new Vector2(5.8f,-2.3f)};
            for(int kind=0;kind<7;kind++)
            {
                RegrowthEnemyArt art=game.enemyArt[kind];
                var actor=PreviewObject(scene,labels[kind]);actor.transform.position=positions[kind];
                var renderer=actor.AddComponent<SpriteRenderer>();renderer.sprite=game.fishSprites[kind];
                float size=art!=null?art.worldSize:game.normalEnemyWorldSize;
                actor.transform.localScale=Vector3.one*(size/Mathf.Max(renderer.sprite.bounds.size.x,renderer.sprite.bounds.size.y));
                if(art!=null)renderer.sharedMaterial=art.material;
                AddLabel(scene,labels[kind],positions[kind]+Vector2.down*(kind==6?2.2f:kind>=4?1.9f:1.25f),.07f);
            }
            AddLabel(scene,"COMMON 2.1    /    ELITE 4.0 - 4.2    /    BOSS 7.5",new Vector2(-2.8f,-4.65f),.065f);
            Directory.CreateDirectory(Output);
            Render(camera,Output+"monster-roster-in-unity.png",2048,1024);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        // Separate pose sheet keeps every species at one constant size so frame alignment is reviewable.
        scene=EditorSceneManager.NewPreviewScene();
        try
        {
            var camera=PreviewObject(scene,"Pose preview camera").AddComponent<Camera>();camera.enabled=false;camera.scene=scene;
            camera.orthographic=true;camera.orthographicSize=9;camera.aspect=4f/3f;
            camera.transform.position=new Vector3(0,0,-10);camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.025f,.08f,.12f,1);camera.allowHDR=false;camera.allowMSAA=false;
            for(int row=0;row<SpeciesList.Length;row++)
            {
                Species species=SpeciesList[row];var art=game.enemyArt[species.kind];
                float y=7.4f-row*2.9f;
                for(int pose=0;pose<4;pose++)
                {
                    float x=-7.9f+pose*5.3f;
                    var actor=PreviewObject(scene,species.name+" pose "+pose);actor.transform.position=new Vector3(x,y,0);
                    var renderer=actor.AddComponent<SpriteRenderer>();renderer.sprite=art.poses[pose];renderer.sharedMaterial=art.material;
                    // One fixed per-species scale, including square and tall forms, fits the row.
                    actor.transform.localScale=Vector3.one*Mathf.Min(3.9f/renderer.sprite.bounds.size.x,2.05f/renderer.sprite.bounds.size.y);
                    AddLabel(scene,species.name+" / "+pose,new Vector2(x,y-1.15f),.06f);
                }
            }
            Render(camera,Output+"monster-four-poses-in-unity.png",2048,1536);
        }
        finally {EditorSceneManager.ClosePreviewScene(scene);}
    }

    static GameObject PreviewObject(Scene scene,string name)
    { var value=new GameObject(name);SceneManager.MoveGameObjectToScene(value,scene);return value; }
    static void AddLabel(Scene scene,string label,Vector2 position,float size)
    {
        var go=PreviewObject(scene,label);go.transform.position=new Vector3(position.x,position.y,-.1f);
        var text=go.AddComponent<TextMesh>();text.text=label;text.anchor=TextAnchor.MiddleCenter;
        text.alignment=TextAlignment.Center;text.fontSize=40;text.characterSize=size;text.color=new Color(.68f,.86f,.9f,1);
    }
    static void Render(Camera camera,string path,int width,int height)
    {
        var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);target.antiAliasing=1;
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);
        RenderTexture previous=RenderTexture.active;
        try
        {
            camera.targetTexture=target;camera.Render();RenderTexture.active=target;
            texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
        }
        finally {camera.targetTexture=null;RenderTexture.active=previous;target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(texture);}
    }
    static RegrowthGame Game()
    {
        Scene scene=SceneManager.GetActiveScene();Require(scene.path==Level,"Open Level.unity before working with monster artwork.");
        var games=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<RegrowthGame>(true)).ToArray();
        Require(games.Length==1,"Expected exactly one RegrowthGame in Level.");return games[0];
    }
    static string Id(Object obj)
    {
        if(obj==null)return "null";
        string guid;long local;
        return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out guid,out local)?guid+":"+local:AssetDatabase.GetAssetPath(obj);
    }
    static void RequireEdit() {Require(!EditorApplication.isPlayingOrWillChangePlaymode,"Stop Play mode before importing or previewing monster artwork.");}
    static void Require(bool condition,string message) {if(!condition)throw new InvalidOperationException(message);}
    static void Check(bool condition,string message,StringBuilder report,List<string> failures)
    {report.AppendLine((condition?"PASS: ":"FAIL: ")+message);if(!condition)failures.Add(message);}
}
#endif

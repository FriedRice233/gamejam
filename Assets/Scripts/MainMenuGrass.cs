using UnityEngine;

public sealed class MainMenuGrass : MonoBehaviour
{
    [SerializeField] Texture2D grassSheet;
    [SerializeField, Min(0f)] float swayAmplitude = 0.16f;
    [SerializeField, Min(0f)] float swaySpeed = 1.1f;
    [SerializeField, Range(0.1f, 0.5f)] float rootLockHeight = 0.25f;

    const int Columns = 12;
    const int Rows = 24;
    static readonly float[] ViewportX = { 0.07f, 0.22f, 0.78f, 0.93f };
    static readonly float[] Scale = { 1.05f, 0.8f, 0.85f, 1.1f };
    static readonly float[] Phase = { 0f, 1.8f, 3.7f, 5.1f };

    readonly Mesh[] meshes = new Mesh[ViewportX.Length];
    readonly MeshRenderer[] plants = new MeshRenderer[ViewportX.Length];
    Vector3[] restVertices, bentVertices;
    Vector2[] uvs;
    Color32[] colors;
    int[] triangles;
    Material material;
    Camera menuCamera;
    float plantHeight;
    int screenWidth, screenHeight;

    void Start()
    {
        if (grassSheet == null) return;
        menuCamera = Camera.main;
        if (menuCamera == null) return;

        // Use one still plant. Changing source frames also changes the roots.
        Rect crop = FindPlantBounds();
        float width = crop.width / 100f;
        plantHeight = crop.height / 100f;
        BuildGrid(width, plantHeight, crop);
        material = new Material(GetComponent<SpriteRenderer>().sharedMaterial);
        material.mainTexture = grassSheet;
        for (int i = 0; i < plants.Length; i++)
        {
            meshes[i] = new Mesh { name = "Root-anchored menu grass" };
            meshes[i].MarkDynamic();
            meshes[i].vertices = restVertices;
            meshes[i].uv = uvs;
            meshes[i].colors32 = colors;
            meshes[i].triangles = triangles;
            var plant = new GameObject("Menu grass " + (i + 1));
            plant.transform.localScale = Vector3.one * Scale[i];
            plant.AddComponent<MeshFilter>().sharedMesh = meshes[i];
            plants[i] = plant.AddComponent<MeshRenderer>();
            plants[i].sharedMaterial = material;
            plants[i].sortingOrder = 2;
        }
        PositionPlants();
    }

    Rect FindPlantBounds()
    {
        int cellWidth = grassSheet.width / 8;
        int minX = cellWidth, minY = grassSheet.height, maxX = -1, maxY = -1;
        Color32[] pixels = grassSheet.GetPixels32();
        for (int y = 0; y < grassSheet.height; y++)
        for (int x = 0; x < cellWidth; x++)
        {
            if (pixels[y * grassSheet.width + x].a <= 8) continue;
            minX = Mathf.Min(minX, x);
            maxX = Mathf.Max(maxX, x);
            minY = Mathf.Min(minY, y);
            maxY = Mathf.Max(maxY, y);
        }
        if (maxX < minX) return new Rect(0, 0, cellWidth, grassSheet.height);
        // Trim the transparent margin so the visible root sits on the floor.
        return new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    void BuildGrid(float width, float height, Rect crop)
    {
        restVertices = new Vector3[(Columns + 1) * (Rows + 1)];
        bentVertices = new Vector3[restVertices.Length];
        uvs = new Vector2[restVertices.Length];
        colors = new Color32[restVertices.Length];
        triangles = new int[Columns * Rows * 6];
        int index = 0;
        for (int y = 0; y <= Rows; y++)
        for (int x = 0; x <= Columns; x++)
        {
            int vertex = y * (Columns + 1) + x;
            restVertices[vertex] = new Vector3((x / (float)Columns - 0.5f) * width,
                y / (float)Rows * height, 0f);
            // UVs stay fixed while vertex positions bend the artwork.
            uvs[vertex] = new Vector2((crop.x + x / (float)Columns * crop.width) / grassSheet.width,
                (crop.y + y / (float)Rows * crop.height) / grassSheet.height);
            colors[vertex] = new Color32(255, 255, 255, 255);
            if (x == Columns || y == Rows) continue;
            triangles[index++] = vertex;
            triangles[index++] = vertex + Columns + 1;
            triangles[index++] = vertex + 1;
            triangles[index++] = vertex + 1;
            triangles[index++] = vertex + Columns + 1;
            triangles[index++] = vertex + Columns + 2;
        }
    }

    static Vector3 BendVertex(Vector3 rest, float height, float lockedHeight,
        float amplitude, float time, float phase)
    {
        float relativeHeight = rest.y / height;
        // Return the original coordinates exactly throughout the root zone.
        if (relativeHeight <= lockedHeight) return rest;
        float weight = Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(lockedHeight, 1f, relativeHeight));
        float wave = Mathf.Sin(time + phase - relativeHeight * 0.8f);
        float leafRipple = 0.15f * Mathf.Sin(time * 1.7f + phase + rest.x * 2f);
        return new Vector3(rest.x + amplitude * weight * (wave + leafRipple), rest.y, rest.z);
    }

    void Update()
    {
        if (restVertices == null) return;
        if (screenWidth != Screen.width || screenHeight != Screen.height) PositionPlants();
        for (int i = 0; i < plants.Length; i++)
        {
            for (int v = 0; v < restVertices.Length; v++)
                bentVertices[v] = BendVertex(restVertices[v], plantHeight, rootLockHeight,
                    swayAmplitude, Time.unscaledTime * swaySpeed, Phase[i]);
            meshes[i].vertices = bentVertices;
            meshes[i].RecalculateBounds();
        }
    }

    void PositionPlants()
    {
        if (menuCamera == null) return;
        screenWidth = Screen.width;
        screenHeight = Screen.height;
        float distance = Mathf.Abs(menuCamera.transform.position.z);
        for (int i = 0; i < plants.Length; i++)
        {
            Vector3 position = menuCamera.ViewportToWorldPoint(new Vector3(ViewportX[i], 0f, distance));
            position.z = 0f;
            plants[i].transform.position = position;
        }
    }

    void OnDestroy()
    {
        foreach (var plant in plants)
            if (plant != null) Destroy(plant.gameObject);
        foreach (var mesh in meshes)
            if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}

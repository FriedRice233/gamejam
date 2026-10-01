using System;
using UnityEngine;

/// <summary>Independent visual planes. Gameplay terrain and camera scale remain world anchored.</summary>
[ExecuteAlways, DefaultExecutionOrder(700)]
[DisallowMultipleComponent]
public sealed class ReferenceReefDepth : MonoBehaviour
{
    [Serializable]
    public sealed class Layer
    {
        public Transform root;
        public Vector3 origin;
        [Tooltip("Screen travel relative to terrain: distant layers < 1, close foliage > 1.")]
        public float scrollSpeed = 1f;
    }

    public ReferenceReefWorld world;
    [Tooltip("Show the same panorama and water colors during play as in the M map.")]
    public bool useMapBackgroundInPlay = true;
    public Layer[] layers = new Layer[0];
    public Renderer[] depthRenderers = new Renderer[0];
    public Renderer terrainArtwork;
    public Renderer[] passageArtwork = new Renderer[0];
    private MaterialPropertyBlock properties;

    private void OnEnable() { Refresh(); }
    private void LateUpdate() { Refresh(); }

    public void Refresh()
    {
        if (world == null || world.targetCamera == null) return;
        Camera camera = world.targetCamera;
        Vector3 offset = camera.transform.position;
        offset.z = 0;
        foreach (Layer layer in layers)
            if (layer != null && layer.root != null)
                layer.root.position = layer.origin + offset * (1f - layer.scrollSpeed);

        // The map stays legible and shows the exact navigable layout.
        bool visible = isActiveAndEnabled && !world.overview && !useMapBackgroundInPlay;
        if (properties == null) properties = new MaterialPropertyBlock();
        if (terrainArtwork != null)
        {
            terrainArtwork.GetPropertyBlock(properties);
            properties.SetFloat("_SeparateWater", visible ? 1f : 0f);
            terrainArtwork.SetPropertyBlock(properties);
        }
        // Water is a separate volume in play. The original overview keeps its traced openings.
        foreach (Renderer passage in passageArtwork)
            if (passage != null) passage.enabled = !visible;
        Vector3 player = world.regrowthPlayer != null ? camera.WorldToViewportPoint(world.regrowthPlayer.position) : world.playerMovement != null
            ? camera.WorldToViewportPoint(world.playerMovement.transform.position)
            : new Vector3(0.5f, 0.5f, 0);
        if (properties == null) properties = new MaterialPropertyBlock();
        foreach (Renderer renderer in depthRenderers)
        {
            if (renderer == null) continue;
            renderer.enabled = visible;
            renderer.GetPropertyBlock(properties);
            properties.SetVector("_PlayerViewport", new Vector4(player.x, player.y, camera.aspect, 0));
            renderer.SetPropertyBlock(properties);
        }
    }

    private void OnDisable()
    {
        foreach (Renderer renderer in depthRenderers)
            if (renderer != null) renderer.enabled = false;
        if (terrainArtwork != null)
        {
            if (properties == null) properties = new MaterialPropertyBlock();
            terrainArtwork.GetPropertyBlock(properties);
            properties.SetFloat("_SeparateWater", 0);
            terrainArtwork.SetPropertyBlock(properties);
        }
        foreach (Renderer passage in passageArtwork)
            if (passage != null) passage.enabled = true;
    }
}

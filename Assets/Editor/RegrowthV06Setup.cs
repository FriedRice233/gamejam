#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
public static class RegrowthV06Setup
{
    public static void Build()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Level.unity");
        var game=UnityEngine.Object.FindObjectOfType<RegrowthGame>();
        game.tuning.deepPopulation=0;
        game.fishSprites[5]=game.fishSprites[1];game.swimFrames[5]=game.swimFrames[1];
        float height=3*game.fishSprites[5].bounds.size.y/Mathf.Max(game.fishSprites[5].bounds.size.x,game.fishSprites[5].bounds.size.y);
        bool found=false;
        foreach(var p in RegrowthSceneIntegration.Reachable(game).Where(p=>p.y<game.deepBoundaryY).OrderBy(p=>(p-game.slowElitePosition).sqrMagnitude))
        {
            var hit=Physics2D.Raycast(p,Vector2.down,10,game.terrainLayers);
            if(hit.collider==null||hit.normal.y<.8f)continue;
            Vector2 center=hit.point+Vector2.up*(height*.5f+.035f);
            if(center.y>=game.deepBoundaryY||Physics2D.OverlapCircle(center,.7f,game.terrainLayers)!=null)continue;
            game.slowElitePosition=center;found=true;break;
        }
        if(!found)throw new Exception("No grounded deep-crab encounter location");
        EditorUtility.SetDirty(game.tuning);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
    }
}
#endif

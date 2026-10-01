using UnityEngine;

// A short-range injection, resolved at contact. Visuals never apply status.
public sealed class RegrowthAbilityCast : MonoBehaviour
{
    [SerializeField] RegrowthGame game;
    [SerializeField] float age;
    [SerializeField] Vector2 direction;
    [SerializeField] bool resolved, finished;
    [SerializeField] RegrowthSkillEffect effect;
    public float Age { get { return age; } }
    public bool Finished { get { return finished; } }
    public static RegrowthAbilityCast Spawn(RegrowthGame owner, Vector2 position, Vector2 heading)
    {
        var node=new GameObject("麻痹唾液 - 近身注射");node.transform.SetParent(owner.actor.parent,true);node.transform.position=position;
        var cast=node.AddComponent<RegrowthAbilityCast>();cast.game=owner;cast.direction=heading.sqrMagnitude>.001f?heading.normalized:Vector2.right;
        var wall=Physics2D.CircleCast(position,.05f,cast.direction,owner.tuning.salivaRange,owner.terrainLayers);
        float visibleReach=wall.collider!=null?Mathf.Max(.1f,wall.distance):owner.tuning.salivaRange;
        cast.effect=RegrowthSkillEffect.Spawn(owner,RegrowthSkillEffectKind.SalivaJet,position,visibleReach,.42f,cast.direction);
        cast.effect.transform.SetParent(node.transform,true);return cast;
    }
    void Update(){Advance(Time.deltaTime);}
    public void Advance(float seconds)
    {
        if(finished)return;
        if(game==null||game.actor==null||game.Phase!=RegrowthPhase.Playing){Finish();return;}
        if(game.MenuOpen||game.PendingUpgrades>0||Time.timeScale<=0)return;
        age+=Mathf.Max(0,seconds);
        if(!resolved&&age>=.14f)
        {
            resolved=true;RegrowthEnemy target=null;float nearest=game.tuning.salivaRange;
            foreach(var enemy in game.enemies)
            {
                if(enemy==null||enemy.IsDefeated||!enemy.IsCrustacean)continue;
                Vector2 d=enemy.transform.position-transform.position;
                if(d.magnitude>=nearest||Vector2.Dot(d.normalized,direction)<.7f||Physics2D.Linecast(transform.position,enemy.transform.position,game.terrainLayers).collider!=null)continue;
                target=enemy;nearest=d.magnitude;
            }
            if(target!=null)target.Paralyze(game.tuning.salivaDuration);
        }
        if(age>=.42f)Finish();
    }
    public void Finish()
    {
        if(finished)return;finished=true;enabled=false;if(effect!=null)effect.Stop();
        if(Application.isPlaying)Destroy(gameObject);else DestroyImmediate(gameObject);
    }
}

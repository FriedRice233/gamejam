using UnityEngine;

// Stable library IDs; up to four active abilities can be held at once.
public static class RegrowthAbilities
{
    public const int Siphon = 7, Saliva = 8, Barrier = 9, Count = 10;
    public static readonly int[] ActiveCandidates = {0,1,4,6,8,9};
    public static readonly int[] PassiveCandidates = {2,3,5,7};
    public static bool IsActive(int id) { return id==0||id==1||id==4||id==6||id==8||id==9; }
    public static readonly string[] Names = {
        "触腕横扫", "喷射推进", "更长的触腕", "快速游动", "墨雾", "具黏性的触腕", "伪装", "营养吸附", "麻痹唾液", "水流屏障"
    };
    public static readonly string[] Effects = {
        "前方扇形横扫，造成 1D 伤害并击退敌人。冷却 2 秒。",
        "沿最后移动方向短距离喷射，可穿越普通怪；不提供无敌。冷却 5 秒。",
        "增加触腕横扫的距离与范围，同时作用于横扫残留。",
        "基础游动速度提高 25%，移动时出现细碎水流拖尾。",
        "原地释放墨团，干扰敌人追踪，持续 2 秒。冷却 7 秒。",
        "横扫命中的敌人减速 2 秒，附着黄绿色黏液；同时作用于横扫残留。",
        "伪装 3 秒，身体变为半透明；主动攻击或受击立即解除。冷却 10 秒。",
        "营养吸引半径增加 50%，进入范围后缓慢飞向玩家；不吸敌人，不增加回血或经验。",
        "向前方近距离注射麻痹唾液，使甲壳类停滞 2 秒。麻痹期间，绕到其背后可吞食比自身大 1 级以内的甲壳类。冷却 8 秒。",
        "水流屏障持续 3 秒，下一次受击减伤 50% 后破碎。剩余伤害向上取整且至少为 1；不叠加、不回血。冷却 12 秒。"
    };
    public static readonly string[] Remnants = {
        "原地横扫一次，造成 0.3D 伤害。", "释放水流，短暂推开附近敌人，不移动玩家。",
        "长触腕在原地横扫一次，保留增大的范围，造成 0.3D 伤害。", "经过水流区域时获得短暂加速。",
        "落点留下 1 秒墨云，小幅降低敌人视野。", "落点留下 2 秒减速黏液。",
        "首次进入隐蔽区域获得 1 秒伪装。", "落点吸附圈持续 2 秒，将营养拉向圈心；不会自动结算奖励。",
        "落点留下短时麻痹唾液，使周围敌人短暂停滞。",
        "落点防护水泡存在 3 秒；首次进入获得一次 25% 减伤屏障，最多保留 2 秒。"
    };
    public static Color ColorFor(int id)
    {
        if(id==8)return new Color(.81f,.95f,.38f);
        if(id==9)return new Color(.3f,.8f,1);
        if(id==7||id==5)return new Color(.57f,.96f,.53f);
        if(id==4||id==6)return new Color(.7f,.67f,1);
        return new Color(.36f,.94f,.89f);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Hit = RemnantSaveGuardian.GuideIndex.Hit;

namespace RemnantSaveGuardian.Services;

// The client receives a catalog recipe, never the visitor's map, seed, quest
// inventory or checkpoint. Only the local mod resolves it against a live room.
public sealed partial class MapLink
{
    public sealed record GuestNode(Hit Hit, int[] Requires, bool Either);
    private List<GuestNode>? guestNodes;
    public bool Guest => guestNodes != null;
    public int GuestChoice { get; private set; }
    public int GuestStep { get; private set; }
    public IReadOnlyList<GuestNode> GuestStages => guestNodes ?? (IReadOnlyList<GuestNode>)Array.Empty<GuestNode>();

    public static bool GuestTarget(Hit hit) => hit.Item != null || hit.Quest != null || hit.Puzzle != null;

    // Post-order indices are stable even for a shared prerequisite, and allow
    // the game to skip a whole subtree when its reward is already in inventory.
    public static List<GuestNode> GuestChain(GuideIndex catalog, Hit goal)
    {
        if (!catalog.Guest || !GuestTarget(goal) || !catalog.Hits.Contains(goal)) return [];
        var nodes = new List<GuestNode>();
        var visiting = new HashSet<string>();
        int Add(Hit hit)
        {
            var existing = nodes.FindIndex(s => s.Hit.Id == hit.Id);
            if (existing >= 0) return existing + 1;
            if (!visiting.Add(hit.Id)) throw new InvalidOperationException("前置道具循环引用。");
            var rule = GuideIndex.Recipe(GuideIndex.KeyOf(hit));
            var requires = new List<int>();
            foreach (var key in rule?.Keys ?? [])
            {
                var child = catalog.Hits.FirstOrDefault(h => GuideIndex.KeyOf(h) == key);
                if (child != null) requires.Add(Add(child));
            }
            visiting.Remove(hit.Id);
            nodes.Add(new(hit, requires.ToArray(), rule?.Either == true));
            return nodes.Count;
        }
        Add(goal);
        return nodes;
    }

    // These are label hints, not claims that the host rolled a particular zone.
    // A real ground actor in the current zone always takes precedence.
    private static string? GuestArea(Hit hit)
    {
        if (hit.Quest != null) return hit.Quest.Area;
        if (hit.Puzzle != null) return hit.Puzzle.ZoneKey;
        if (hit.Item is not { } item) return null;
        string key = item.RawName;
        var source = GameInfo.EventItem.FirstOrDefault(p => p.Key != key && p.Value.Any(v => v.RawName == key)).Key;
        return key switch
        {
            "Amulet_RedDoeSigil" or "Ring_BurdenOfTheRebel" or "Ring_SealOfTheEmpress" or "Weapon_Shotgun" => "TheRedThrone",
            "Amulet_MatriarchsInsignia" => "WidowsCourt",
            "MetaGem_GhostShell" or "Weapon_RitualistScythe" or "Amulet_EffigyPendant" or "Ring_StrongArmBand" => null,
            "Weapon_Sparkfire" or "Ring_LightHouseKeepersRing" => "DerelictLighthouse",
            "Ring_RingOfDiversion" => "TheLament",
            "Ring_RingOfGrace" => "HarvestersReach",
            "Ring_RingOfRetribution" => "TheTormentedAsylum",
            "Amulet_OrnateAmulet" or "Weapon_Redeemer" or "Relic_Consumable_RipenedHeart" => "Ward13",
            "Amulet_GiftOfEuphoria" or "Mod_KnightGuard" => "WalkOfRemembrance",
            "Amulet_GiftOfMelancholy" => "PathwayOfTheFallen",
            "Weapon_Sorrow" => null,
            "Quest_Item_Train_AICore" => "TerminusStation",
            "Quest_Item_Extermination_AICore" => "DormantNErudianFacility",
            _ when source == "Spark" => "Ward13",
            _ => GuideIndex.FixedStage(key, source) ?? PuzzleBook.ForItem(key)?.ZoneKey ??
                (source != null && Loc.GameTHas(source) && !source.EndsWith("Story",StringComparison.Ordinal) ? source : null)
        };
    }

    private static string GuestPacket(IReadOnlyList<GuestNode> nodes, int choice)
    {
        var text = new StringBuilder();
        void Row(params string?[] parts) => text.AppendJoin('\t', parts.Select(Field)).Append('\n');
        Row("follow",choice.ToString());
        var goal = nodes[^1].Hit;
        var objective = GuideIndex.KeyOf(goal);
        var keep = objective is "Amulet_RedDoeSigil" or "MetaGem_GhostShell" or "RottenFruit" or
            "Amulet_CervineKeepsake" or "Amulet_OrnateAmulet" or "Weapon_Redeemer";
        for (int i=0; i<nodes.Count; i++)
        {
            var node = nodes[i];
            var hit = node.Hit;
            var key = GuideIndex.KeyOf(hit);
            var id = (i+1).ToString();
            var classes = hit.Quest != null ? string.Join(",",hit.Quest.Classes) : hit.Item?.RawName switch
            {
                "TraitBook" => "Material_TomeOfKnowledge",
                "Simulacrum" => "Material_Simulacrum",
                var raw => raw ?? ""
            };
            var category = hit.Quest is {Interaction:true} ? "action" : hit.Puzzle != null ? "hint" : "pickup";
            var area = GuestArea(hit);
            var en = area == null ? "" : GuideIndex.English(area);
            var zh = area == null ? "" : GuideIndex.Label(area);
            var need = key == "CrimsonKingCoin" && objective != "Ring_RingOfAshes" && goal != hit ? 3 :
                key == "TowerOrbKey" && objective == "Amulet_Samoflange" ? 2 : 1;
            var verb = InferVerb(hit);
            Row("node",id,Cap(hit.Title,55),category,classes,Cap(en,70),Cap(zh,55),
                node.Either ? "any" : "all",string.Join(",",node.Requires),need.ToString(),Cap(verb,12));
            var puzzle = hit.Puzzle ?? (hit.Item is { } r ? PuzzleBook.ForItem(r.RawName) : null);
            var steps = hit.Quest?.Steps ?? puzzle?.Steps ??
                SplitTextToSteps("获取提示",hit.Quest?.Hint ?? hit.Item?.ItemNotes).ToArray();
            if (key == "Amulet_RedDoeSigil")
                steps = [new("完整交给女皇","回红王座，把未开的华丽锁箱交给女皇换红鹿魔符。")];
            if (key == "MetaGem_GhostShell")
                steps = [new("检查腐烂的塞恩果实","在任务背包旋转果实并互动，取得鬼魅甲壳。")];
            foreach (var s in steps.Take(10)) Row("hint",id,Cap(s.Short,36),Cap(s.Instruction,150));
            var warning = key == "OrnateLockbox" && keep
                ? objective is "Amulet_OrnateAmulet" or "Weapon_Redeemer" ? "不要开箱，保留完整锁箱交给火花。" : "不要开箱，原封不动交给女皇。"
                : GuideIndex.Avoid(key) ?? GuideIndex.Recipe(key)?.Note;
            if (!string.IsNullOrWhiteSpace(warning)) Row("warn",id,Cap(warning,110));
        }
        return text.Append("end\n").ToString();
    }

    private void StartGuest(GuideIndex catalog, Hit goal, int slot, bool guided)
    {
        var nodes = GuestChain(catalog,goal);
        if (nodes.Count is 0 or > 64) return;
        if (Active) Stop();
        guestNodes = nodes;
        character = slot;
        Id = goal.Id;
        SelectGuestStep(guided ? 0 : nodes.Count);
    }

    public void SelectGuestStep(int choice)
    {
        if (guestNodes == null || choice < 0 || choice > guestNodes.Count) return;
        GuestChoice = choice;
        GuestStep = 0;
        Title = guestNodes[^1].Hit.Title;
        session = Guid.NewGuid().ToString("N");
        payload = GuestPacket(guestNodes,choice);
        Pulse();
    }

    // Never use a visitor ACK to change the local campaign's pickup ledger.
    private string? ReadGuestStatus(string[] f)
    {
        if (guestNodes == null || f.Length != 5 || f[0] != "RSGG1" || f[2] != session ||
            !long.TryParse(f[1], out var when) || when < Now-10 || when > Now+5 ||
            !int.TryParse(f[4],out int step) || step < 0 || step > guestNodes.Count) return null;
        GuestStep = step;
        string last = guestNodes[^1].Hit.Title;
        Title = step > 0 && step < guestNodes.Count ? $"{guestNodes[step-1].Hit.Title} → {last}" : last;
        if (f[3] == "acquired" && step == guestNodes.Count && GuestChoice == 0)
        {
            var message = $"联机背包已确认「{last}」，本次追踪结束。";
            Stop(message);
            return message;
        }
        return f[3] switch
        {
            "item" => "本区已找到物品，沿蓝线前往金标。",
            "door" => "已按当前世界的出口导航，沿蓝线前往下一扇门。",
            "item_local" or "door_local" => "蓝线由本机按附近地形估算，请留意机关和锁门。",
            "item_pin" or "door_pin" => "已标出位置。客户端没有完整步行路线，请看任务提示。",
            "item_partial" or "door_partial" => "请按蓝标换层，过梯子后自动重算。",
            "nearby" => "已在目标区域。物品尚不可见，请看任务提示。",
            "search" => "尚未看到目标或相连的出口。换区后自动重查。",
            "owned" => "当前背包已有目标。可改为单独定位，或取消追踪。",
            "action" => "请按游戏内提示交互。若背包未同步，可手动选择下一步。",
            "ready" => "插件已连接，等待进入世界。",
            "layout" or "unsupported" => "无法读取当前地图界面。",
            "error" => "联机追踪暂不可用，请查看 UE4SS 日志。",
            _ => null
        };
    }
}

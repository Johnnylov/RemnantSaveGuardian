using System;
using System.Collections.Generic;
using System.Linq;
using RemnantSaveGuardian.Saves;

namespace RemnantSaveGuardian;

/// <summary>Offline reference pictures. The static examples never substitute for a rolled zone.</summary>
public static class GuideAtlas
{
    public sealed record Sheet(int Id, string World, string Name, string Caption)
    {
        public string Path => $"img/atlas/{Id:D2}." + (Id <= 13 ? "png" : "jpg");
        public string Credit => Id <= 13 ? "制图 · HCR" : "地图 · Remnant 2 Wiki / SpIit";
    }

    public static readonly Sheet[] Sheets =
    [
        new(1, "洛斯曼", "莫洛堂区 · 织夜者", "从街区绕进疗养院，再去废弃区。拿到灵魂钥匙后回地下室，找织夜者的网。"),
        new(2, "洛斯曼", "喜乐宫 · 翡凌与翡麟", "从小丑处拿魔法羽毛，再找墙上的门框。收集两块壁画碎片后，回庭院切换明暗宫殿。"),
        new(3, "洛斯曼", "凄凉海岸 · 独一真皇", "主线绕回海岸后半段，再从哀悼长廊上坡进宫。宫殿下层能回海岸，上层通往王座。"),
        new(4, "洛斯曼", "本体 · 物品收集", "按街区、下水道和宫殿找到对应事件，先确认需要哪一种任务奖励。"),
        new(5, "洛斯曼", "真皇的苏醒 · 物品收集", "查秘密灯塔的钥匙用法、记录员的交换物品和独一真皇的结局分支。"),
        new(6, "耶莎", "古代穹顶 · 莉杜莎", "从闪耀洞穴一带出发，过主线地宫后拉杆放下巨像，再经断血王座去辉光谷地。"),
        new(7, "耶莎", "红王座 · 腐化者", "从枯萎原野穿过主线地宫到遥远森林，再经红寡妇王庭前往巨树。开锁箱前先决定奖励。"),
        new(8, "耶莎", "禁林 · 劫掠者与鹿", "先过主线地宫，绕到失落神庙上层给水琴供能，解谜后过桥。救鹿和杀鹿的奖励不同。"),
        new(9, "耶莎", "失落的王国 · 物品收集", "检查沃尔特的对话、珍贵碎片去向和石像机关。"),
        new(10, "耶莎", "本体 · 物品收集", "对照地宫名找事件。红王座、禁林和血月有各自的前置条件。"),
        new(11, "涅鲁德", "遗忘监牢 · 达拉裟", "经深渊裂隙前往万古地下室。在毒雾边界寻找亮灯的地下设施，拿到灵魂火种后返回。"),
        new(12, "涅鲁德", "追寻者的休憩 · 沙哈拉", "起点和两座主线地宫各有一把钥匙。集齐后回哨兵要塞，使用超载钥匙前先完成其他收集。"),
        new(13, "涅鲁德", "本体 · 物品收集", "核对地宫奖励、保管人的交换条件和世界首领的击杀方式。"),
        new(14, "黑暗的视界", "农艺区 · 轨道车起点", "红色水晶是起点。沿坡走向轨道车，折返时留意紫色标记的灾难转换器。"),
        new(18, "黑暗的视界", "农艺区 · 瞭望台与核心", "从瞭望台拾取原型的头。左侧核心后的两道屏障分别通向修理工具和潜心，蓝点是园丁。"),
        new(17, "黑暗的视界", "农艺区 · 收获者镰刀", "紫柱旁是进入低处洞穴的方向，红线标出镰刀附近的入口。下方还能找到原型手臂。"),
        new(15, "黑暗的视界", "农艺区 · 繁育场", "上层的红色水晶是繁育场。星号标出了火花可能出现的位置。"),
        new(16, "黑暗的视界", "农艺区 · 维修实验室", "底层北侧是维修实验室和原型。向下看左侧小岛，那里有第一个支线地宫入口。"),
        new(21, "黑暗的视界", "农艺区 · 高塔与分身", "下方可前往首领地宫，菱形标记是分身。先确定需要的奖励，再决定是否摧毁分身。"),
        new(20, "黑暗的视界", "枯萎墓地 · 上层", "从温室附近找园丁，沿滑翔路线去拿风化装置。西北侧的红线指向纳米镀层套装。"),
        new(19, "黑暗的视界", "枯萎墓地 · 中层与融合", "园丁下方通往第二个支线地宫，中央塔是第三个。右上角通往融合，左上是另一处分身。")
    ];

    public static int? Suggest(GuideIndex index, GuideIndex.Hit? hit)
    {
        var map = index.Map;
        var node = hit?.Zone ?? (hit == null ? map.Current : null);
        var world = hit?.Encounter?.RawWorld;
        if (node != null && string.IsNullOrEmpty(world))
            world = index.Hits.FirstOrDefault(h => h.Zone == node && h.Encounter != null)?.Encounter?.RawWorld;
        var key = hit?.Item?.RawName;
        if (string.IsNullOrEmpty(world) && key != null)
            world = GameInfo.ItemWorld.GetValueOrDefault(key);
        if (world is "World_Earth" or "World_RootEarth" or "World_Labyrinth" or "Story" or "Uncategorized")
            return null;
        if (world is "World_Fae" or "Fae" or "DLC1")
        {
            if (map.Find("ForlornCoast") != null) return 3;
            if (map.Find("MorrowParish") != null) return 1;
            if (map.Find("BeatificPalace") != null) return 2;
            return world == "DLC1" ? 5 : 4;
        }
        if (world is "World_Jungle" or "Jungle" or "DLC2")
        {
            if (map.Find("AncientCanopy") != null) return 6;
            if (map.Find("TheRedThrone") != null) return 7;
            if (map.Find("TheForbiddenGrove") != null) return 8;
            return world == "DLC2" ? 9 : 10;
        }
        if (world is "World_Nerud" or "Nerud" or "DLC3")
        {
            if (map.Find("AgronomySector") != null || map.Find("WitheredNecropolis") != null || world == "DLC3")
            {
                if (key?.Contains("Nanoplated", StringComparison.Ordinal) == true || key?.EndsWith("_Warden", StringComparison.Ordinal) == true)
                    return 20;
                return key switch
                {
                    "Ring_DisasterConverter" => 14,
                    "Weapon_RepairTool" or "Relic_Consumable_LatentHeart" => 18,
                    "MetaGem_ChargedWounds" or "Ring_SpiritAlternator" => 16,
                    "Weapon_HarvesterScythe" or "MetaGem_Detonator" => 17,
                    "Weapon_Monorail" or "Weapon_DarkMatterGauntlets" or "Trait_Insight" => 19,
                    _ when node != null && (node == map.Find("WitheredNecropolis") ||
                        node == map.Find("TheConvergence") || Adjacent(map, "WitheredNecropolis", node) && node != map.Find("AgronomySector")) => 19,
                    _ when node != null && Adjacent(map, "AgronomySector", node) =>
                        map.Neighbors(map.Find("AgronomySector")!).Any(p => p.To == node && p.Exit.SideDungeon) ? 16 : 21,
                    _ => 18
                };
            }
            if (map.Find("ForgottenPrison") != null) return 11;
            if (map.Find("SeekersRest") != null) return 12;
            return 13;
        }
        return null;
    }

    private static bool Adjacent(ZoneMap map, string name, ZoneInfo zone) =>
        map.Find(name) is { } hub && map.Neighbors(hub).Any(p => p.To == zone);
}

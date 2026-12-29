using System;
using System.Collections.Generic;
using System.Linq;
using RemnantSaveGuardian.Saves;

namespace RemnantSaveGuardian;

/// <summary>Search results for one character and one mode. A catalog result is never a spawn prediction.</summary>
public sealed partial class GuideIndex
{
    public sealed record Hit(string Id, string Title, string Subtitle, string SearchText,
        RemnantItem? Item, ZoneInfo? Zone, RemnantWorldEvent? Encounter, bool Missing)
    {
        public Puzzle? Puzzle { get; init; }
        public QuestObject? Quest { get; init; }
        public QuestStatus QuestState { get; init; }
        public bool PickupPending { get; init; }
        public bool CatalogOnly => Zone == null && Encounter == null;
    }

    public ZoneMap Map { get; }
    public bool Guest { get; }
    public List<Hit> Hits { get; } = new();
    public int Remaining => Hits.Count(h => h.Item != null && h.Missing && !h.CatalogOnly);
    private readonly HashSet<string> eventKeys = new();
    private static readonly Dictionary<string, string> WikiNames = new()
    {
        ["Weapon_FeralJudgment"] = "Feral Judgement", ["MetaGem_Bandit"] = "Bandit (Mutator)",
        ["Ring_BurdenOfTheFollower"] = "Burden of the Follower", ["Amulet_ChainsOfAmplification"] = "Chains of Amplification",
        ["Ring_RingOfRestocking"] = "Ring of Restocking", ["Quest_Item_DLC_DreamLevel"] = "Dran's Dream",
        ["Mod_RingOfSpears"] = "Ring of Spears", ["Quest_Hidden_Item_SparkWard13"] = "Spark",
        ["Ring_EncryptedLoop"] = "Encrypted Ring", ["TraitBook"] = "Tome of Knowledge",
    };

    public static string English(string key) => Loc.GameT(key, new() { { "locale", "en-US" } });
    public static string WikiTitle(string key) => WikiNames.TryGetValue(key, out var title) ? title : English(key);
    public static string WikiUrl(string key) =>
        "https://remnant2.wiki.gg/wiki/" + Uri.EscapeDataString(WikiTitle(key).Replace(' ', '_'));
    public static string Label(string name)
    {
        var key = LocationKeys.FromName(name);
        return Loc.GameTHas(key) ? Loc.GameT(key) : Loc.GameT(name);
    }
    public static string ZoneName(ZoneInfo zone) => Label(zone.Label!);

    public GuideIndex(RemnantCharacter? character, bool adventure, bool guest = false)
    {
        // A visitor's local world is unrelated to the host. Start with the
        // complete catalog, including items absent or already consumed at home.
        Guest = guest;
        if (guest) character = null;
        Map = (adventure ? character?.AdventureMap : character?.CampaignMap) ?? ZoneMap.Empty;
        var events = adventure ? character?.AdventureEvents : character?.CampaignEvents;
        var inventory = new HashSet<string>(character?.Inventory ?? new(), StringComparer.OrdinalIgnoreCase);
        var inRoll = new HashSet<string>();
        var seen = new HashSet<string>();
        var showCoop = Properties.Settings.Default.ShowCoopItems;
        foreach (var zone in Map.Zones)
        {
            var name = ZoneName(zone);
            var stones = string.Join(" ", zone.VisitedStones.Select(Label));
            var status = zone == Map.Current ? "上次存档点" : zone.VisitedStones.Count > 0 ? "有到访记录" : "本局区域";
            Hits.Add(new($"Z:{zone.Id}", name, status, $"{name} {zone.Label} {stones}", null, zone, null, false));
        }
        foreach (var e in events ?? new())
        {
            eventKeys.Add(e.RawName);
            var zone = Map.Locate(e);
            var sub = zone == null ? e.Location : $"{e.World} · {ZoneName(zone)}";
            var context = $"{sub} {zone?.Label} {e.Name} {English(e.RawName)}";
            if (e.RawType != "Item" && e.RawType != "Home" && e.Name != sub)
                Hits.Add(new($"E:{e.RawName}:{e.ZoneId}:{sub}", e.Name, $"{e.Type} · {sub}", context, null, zone, e, false));
            foreach (var item in e.MissingItems.Concat(e.PossibleItems))
            {
                var dest = Destination(item.RawName, zone, e);
                var id = $"I:{item.RawName}:{dest?.Id}:{e.RawName}";
                if (!seen.Add(id)) continue;
                inRoll.Add(item.RawName);
                var location = dest != null ? ZoneName(dest) : e.RawType == "Home" ? "13 号实验区" : e.Location;
                var source = item.Name != e.Name && e.Name != location && e.RawType != "Story"
                    && !(dest != null && e.RawType == "Home") ? $"{location} · {e.Name}" : location;
                Hits.Add(new(id, item.Name, source, $"{ItemText(item)} {context} {source}", item, dest, e, !inventory.Contains(item.Key)));
            }
        }
        // Include items outside the roll so an empty search never suggests rerolling a campaign.
        foreach (var pair in GameInfo.EventItem)
        {
            foreach (var item in pair.Value)
            {
                if (inRoll.Contains(item.RawName) || !seen.Add("C:" + item.RawName)) continue;
                var source = pair.Key == item.RawName ? item.Type : Loc.GameT(pair.Key);
                Hits.Add(new("C:" + item.RawName, item.Name, "图鉴 · " + source,
                    $"{ItemText(item)} {source}", item, null, null, !inventory.Contains(item.Key)));
            }
        }
        if (!showCoop) Hits.RemoveAll(h => h.Item?.Coop == true && !h.CatalogOnly);
        foreach (var puzzle in PuzzleBook.All)
        {
            var zone = puzzle.Locate(this);
            var sub = zone == null ? puzzle.Place : $"{ZoneName(zone)} · 本局";
            Hits.Add(new Hit("P:" + puzzle.Id, puzzle.Title, sub, $"{puzzle.Keywords} {sub}",
                null, zone, null, false) { Puzzle = puzzle });
        }
        AddQuestObjects();
    }

    private static string ItemText(RemnantItem item) =>
        $"{item.Name} {item.Type} {English(item.RawName)} {WikiTitle(item.RawName)} {item.RawName}";

    // Some rows describe a whole storyline. Point to the relevant stage, not whichever
    // of the story's areas happened to be parsed first.
    private ZoneInfo? Destination(string item, ZoneInfo? origin, RemnantWorldEvent e)
    {
        var stage = FixedStage(item, e.RawName);
        return stage == null ? origin : Map.Find(stage) ?? origin;
    }

    public static string? FixedStage(string item, string? source = null) => item switch
        {
            "Weapon_Monarch" or "Weapon_Wrathbringer" or "Amulet_InsipidTalon" or "Ring_BurdenOfTheDeparted"
                or "Relic_Consumable_PaperHeart" or "Amulet_CostOfBetrayal" => "ChamberOfTheFaithless",
            "Weapon_Monolith" or "Ring_TearOfLydusa" => "TheBloodlessThrone",
            "Weapon_RedDoeStaff" or "Weapon_Merciless" or "Weapon_FeralJudgment" or "Amulet_RavagersMark" => "RavagersLair",
            "Weapon_Aphelion" or "Weapon_SpectralBlade" => "SentinelsKeep",
            "Weapon_Nebula" or "Weapon_TalRatha_Hammer" or "Amulet_NavigatorsPendant" => "ForgottenPrison",
            "Weapon_TommyGun" or "Weapon_Polygun" or "Armor_Head_Leto2" or "Armor_Legs_Leto2"
                or "Armor_Body_Leto2" or "Armor_Gloves_Leto2" => "TheLabyrinth",
            "Amulet_NightweaversGrudge" or "Weapon_RunePistol" or "Relic_Consumable_TormentedHeart"
                or "Weapon_Dreamcatcher" or "Ring_BitterMemento" => "TheTormentedAsylum",
            "Relic_Consumable_LatentHeart" or "Weapon_RepairTool" => "AgronomySector",
            "Ring_ShieldAlternator" or "Ring_SpiritAlternator" or "MetaGem_ChargedWounds" => "AgronomySector",
            "Weapon_Mirage" => "GoddesssRest",
            "Weapon_Monorail" or "Weapon_DarkMatterGauntlets" or "Trait_Insight" => "TheConvergence",
            _ when source == "LabyrinthBackrooms" => "TheBackrooms",
            _ when source == "BicentennialMan" => "AgronomySector",
            _ when source == "OneTrueKingStory" => "PalaceOfTheOneTrueKing",
            _ => null
        };

    public IEnumerable<Hit> Search(string query, string filter)
    {
        query = query.Trim();
        if (filter == "quest")
            return Hits.Where(h => h.Quest != null && h.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(h => h.Title == query ? -1 : h.QuestState == QuestStatus.Placed && !h.PickupPending ? 0 :
                    h.Missing && h.Zone != null ? 1 : h.CatalogOnly && h.Missing ? 3 : 2)
                .ThenBy(h => h.Title);
        if (filter == "puzzles")
            return Hits.Where(h => h.Puzzle != null && h.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(h => h.Zone != null && h.Zone == Map.Current ? 0 : h.Zone != null ? 1 : 2);
        if (query.Length > 0)
        {
            return Hits.Where(h => h.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(h => h.Title.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
                    h.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ? 1 :
                    h.Item != null && English(h.Item.RawName).Contains(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3)
                .ThenBy(h => h.CatalogOnly).ThenBy(h => h.Item == null && h.Encounter != null);
        }
        return filter switch
        {
            "zones" => Hits.Where(h => h.Puzzle == null && h.Quest == null && h.Zone != null && h.Item == null && h.Encounter == null)
                .OrderByDescending(h => h.Zone == Map.Current).ThenByDescending(h => h.Zone!.VisitedStones.Count > 0),
            "items" => Hits.Where(h => h.Item != null).DistinctBy(h => h.Item!.RawName).OrderBy(h => h.Title),
            _ => Hits.Where(h => !h.CatalogOnly && h.Missing && h.Item != null)
                .OrderBy(h => h.Zone != null && h.Zone == Map.Current ? 0 : h.Zone != null && h.Encounter?.RawType != "Home" ? 1 : 2)
                .ThenBy(h => h.Item!.RawName is "TraitBook" or "Simulacrum" ? 1 : 0)
        };
    }

    // Landmarks are hints for the parent area, never fixed coordinates. SideD numbers
    // describe slots in the roll. The dungeon in each slot comes from this save.
    public string? EntranceTip(ZoneInfo goal)
    {
        foreach (var hub in Map.Zones)
        {
            var edge = Map.Neighbors(hub).FirstOrDefault(p => p.To == goal);
            if (edge == null || !edge.Exit.SideDungeon) continue;
            var door = edge.Exit.Door;
            bool slot2 = door.EndsWith("SideD2", StringComparison.OrdinalIgnoreCase);
            bool slot3 = door.EndsWith("SideD3", StringComparison.OrdinalIgnoreCase);
            var gate = Map.Neighbors(hub).FirstOrDefault(p => p.Exit.MainPath &&
                p.Exit.Door.Contains("Miniboss", StringComparison.OrdinalIgnoreCase));
            string through = gate == null ? "主线地宫" : ZoneName(gate.To);
            return LocationKeys.FromName(hub.Label!) switch
            {
                "ForlornCoast" when slot2 => $"从海岸起点走时，先穿过「{through}」返回海岸后半段，在淹没之城附近找支线门。",
                "ForlornCoast" => "在凄凉海岸前段先查下水道入口，不必先登上宫殿。",
                "PalaceOfTheOneTrueKing" => "从宫殿内找侧门，通往王座的上层是主线。",
                "AncientCanopy" => "从闪耀洞穴一带找岔路。通往巨大石像和断血王座的路是主线。",
                "LuminousVale" when slot3 => $"先过「{through}」回到辉光谷地后半段，再检查壁画附近的支线门。",
                "LuminousVale" => "从微光通道一带找支路，留意通往另一座地宫的门。",
                "TheForbiddenGrove" or "ForbiddenGrove" => "从禁林起点往第一个随机地标走，留意没有主线标记的入口。",
                "TheWitheringWeald" or "WitheringWeald" => "从红王座进入枯萎原野，优先搜查第一段大地图的支线门。",
                "TheFarWoods" or "FarWoods" or "FaithlessThicket" => "在第二片森林的随机地标附近找岔路，主线地宫的回程也可能通往新区。",
                "BeatificPalace" => "先向小丑取得魔法羽毛，再检查宫殿中可画出的门框。",
                "MorrowParish" => "先穿过街区的主线地宫，在通往疗养院的街道两侧找支路。",
                "ForsakenQuarter" or "Ironborough" or "BrocwitheQuarter" => "查看街区边缘的下水道或宫殿门。若遇钟楼，另有一条通往莱马克区的路。",
                "TheEonVault" or "EonVault" or "TimelessHorizon" => "从第二片荒野的地标向毒雾边缘搜索，注意塔楼电梯和向下的地堡入口。",
                "AbyssalRift" or "PhantomWasteland" => "沿第一片荒野的外缘找地宫入口，升天尖塔是保管人所在的地标。",
                "AgronomySector" or "WitheredNecropolis" => "先找滑翔机，从高处观察下层平台和崖壁洞口。利用上升气流换层。",
                _ => null
            };
        }
        return null;
    }

    public sealed record Requirement(string Title, ZoneInfo? Zone, bool Found);
    public IEnumerable<Requirement> Requirements(string key)
    {
        string[] stages = key switch
        {
            "Weapon_PulseRifle" or "Relic_Consumable_LatentHeart" => ["TerminusStation", "DormantNErudianFacility"],
            "Amulet_NightweaversGrudge" => ["TheLament", "TheTormentedAsylum"],
            "Weapon_RunePistol" => ["TheGreatHall", "TheTormentedAsylum"],
            "Relic_Consumable_TormentedHeart" => ["TimelessHorizon", "TheTormentedAsylum"],
            "Ring_BitterMemento" => ["PathwayOfTheFallen", "TheTormentedAsylum"],
            "Ring_RingOfRetribution" => ["HarvestersReach", "TheTormentedAsylum"],
            "Weapon_Mirage" => ["GoddesssRest", "TheBloodlessThrone"],
            "Armor_Head_CrimsonGuard" or "Armor_Legs_CrimsonGuard" or "Armor_Body_CrimsonGuard"
                or "Armor_Gloves_CrimsonGuard" => ["GildedChambers", "ChamberOfTheFaithless"],
            _ => []
        };
        foreach (var stage in stages)
        {
            var zone = Map.Find(stage);
            yield return new(Label(stage), zone, zone != null || eventKeys.Contains(stage));
        }
    }
}

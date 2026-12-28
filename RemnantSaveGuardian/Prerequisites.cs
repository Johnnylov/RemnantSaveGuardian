using System;
using System.Collections.Generic;
using System.Linq;
using RemnantSaveGuardian.Saves;

namespace RemnantSaveGuardian;

public sealed partial class GuideIndex
{
    public sealed record Needs(string[] Keys, string Note, bool Either = false, bool Independent = false);
    public sealed record PrerequisitePlan(List<Hit> Steps, string Note, bool Either, Hit? Next, string? Blocked)
    {
        public bool Complete => Next == null && Blocked == null;
    }

    private void AddQuestObjects()
    {
        foreach (var obj in QuestBook.Objects)
        {
            var held = obj.Classes.Any(Map.Carries);
            var drops = obj.Classes.SelectMany(Map.Spawns).ToArray();
            var active = drops.Where(s => s.State == LootState.InWorld).ToList();
            var places = (active.Count > 0 ? active : drops.AsEnumerable()).Select(Map.SpawnZone).OfType<ZoneInfo>().Distinct().ToList();
            var zone = places.Count == 1 ? places[0] :
                places.Count == 0 && obj.Area != null ? Map.Find(obj.Area) : null;
            var state = held ? QuestStatus.Held : active.Count > 0 ? QuestStatus.Placed :
                drops.Length > 0 && drops.All(s => s.Destroyed) ? QuestStatus.Gone : QuestStatus.Unknown;
            var place = zone != null ? ZoneName(zone) : obj.Place;
            var alias = obj.Key switch
            {
                "OrnateLockbox" => "华丽的锁箱 华丽宝箱 华丽箱子 华丽珠宝盒",
                "OrnateLockbox_Key" => "华丽的钥匙 华丽锁箱钥匙",
                "TarnishedKey" => "褪色钥匙 失去光泽的钥匙",
                "Asylum_StoneDoll_Final" => "织夜者石雕 织夜者石制人偶",
                _ => ""
            };
            var row = new Hit(obj.Id, obj.Name, "任务道具 · " + place,
                $"{obj.Name} {obj.Wiki} {place} {alias} {obj.Hint} {obj.Class}", null, zone, null,
                state is QuestStatus.Unknown or QuestStatus.Placed) { Quest = obj, QuestState = state };
            Hits.Add(row);
            // Two quest items already have old equipment-catalog rows. Keep the catalog
            // size and the old IDs, but take their ownership from this mode's inventory.
            for (int i = 0; i < Hits.Count; i++)
            {
                var h = Hits[i];
                if (h.Item?.RawName == obj.Class) Hits[i] = h with { Missing = row.Missing, QuestState = state };
            }
        }
    }

    public static string StateLabel(Hit h) => h.PickupPending ? "已拾取 · 等待存档" : h.QuestState switch
    {
        QuestStatus.Held when h.Quest?.Key is "CrimsonKingCoin" or "TowerOrbKey" or "Core_DatapadDevice_Stage1" or "CouncilKey_1"
            => "已持有 · 请核对数量",
        QuestStatus.Held => "任务背包已有",
        QuestStatus.Gone => "已取走 · 当前未持有",
        QuestStatus.Placed => "存档显示在地图上",
        _ when h.Item != null && !h.Missing => "背包已有",
        _ when h.Quest is { Interaction: true } => "交互取得 · 见说明",
        _ when h.Zone == null => "本局未定位",
        _ when h.Item != null => "背包未检出",
        _ => "已定位区域 · 待确认"
    };

    public static string? KeyOf(Hit h) => h.Quest?.Key ?? h.Item?.RawName;
    public static string? Avoid(string? key) => key switch
    {
        "Weapon_Thorn" => "先别捡鸟蛋。留在巢里，推进至辉光谷地后回巢。",
        "Relic_Consumable_VoidHeart" => "这条路线不能插超载钥匙。先完成涅鲁德的其他收集。",
        "Amulet_EchoChamber" => "不要放入指令球，直接启动控制台。",
        "Ring_BloodlessKingsVow" or "MetaGem_SearingWounds" => "和祭坛互动前，确认任务背包里没有珍贵碎片。",
        "Ring_JewelOfTheBeholden" => "拒绝刺杀委托。接下任务会改变结局。",
        _ => null
    };
    public IEnumerable<Hit> Uses(QuestObject item) =>
        Hits.Where(h => Recipe(KeyOf(h))?.Keys.Contains(item.Key) == true)
            .DistinctBy(KeyOf).OrderByDescending(h => h.Zone != null);

    public PrerequisitePlan? Plan(Hit reward)
    {
        string? key = KeyOf(reward);
        if (Recipe(key) is not { } rule) return null;
        if (key == "Mod_KnightGuard" && Hits.Any(h => h.Item?.RawName == "Armor_Head_TrueCrimsonCrown" && !h.Missing))
            rule = rule with { Keys = ["GardenMaze_MausoleumMedallionKey","Armor_Head_TrueCrimsonCrown"] };
        // A transformed item can be in the quest inventory after its ingredients vanished.
        if (key is "Ring_BurdenOfTheRebel" or "Relic_Consumable_RipenedHeart" && Map.Carries("Quest_Item_ThaenSeed"))
            return new([], "塞恩种子已在任务背包。"+(key == "Ring_BurdenOfTheRebel" ? "回红王座交给女皇。" : "回 13 号实验区种下。"),false,null,null);
        if (key is "Ring_RingOfDiversion" or "Ring_SymbolOfRoyalty" && Map.Carries("Quest_Item_KolketsKey"))
            return new([], "科尔凯特的钥匙已在任务背包。",false,null,null);
        if (key is "Relic_Consumable_PaperHeart" or "Ring_BurdenOfTheSciolist" or "Ring_RingOfInfiniteDamage" &&
            Map.Carries("Quest_Item_OTK_ScribeMedallionKey"))
            return new([], "书中勋章已在任务背包。",false,null,null);

        var steps = new List<Hit>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string id)
        {
            if (!seen.Add(id)) return;
            var target = QuestBook.ByKey.TryGetValue(id, out var obj)
                ? Hits.FirstOrDefault(h => h.Id == obj.Id)
                : Hits.Where(h => h.Item?.RawName == id).OrderByDescending(h => h.Zone != null).FirstOrDefault();
            if (target == null) return;
            if (target.Missing && id == "OTK_NimuesWard" && Map.Carries("Quest_Item_OTK_NimuesBloodWard")) return;
            if (target.Missing && id == "Amulet_RedDoeSigil" && key == "MetaGem_GhostShell" &&
                Hits.Any(h => h.Id == "Q:RottenFruit" && (h.PickupPending || h.QuestState == QuestStatus.Held))) return;
            if (!rule.Either && !rule.Independent && target.Missing && Recipe(id) is { Either: false, Independent: false } before)
                foreach (var part in before.Keys) Add(part);
            steps.Add(target);
        }
        foreach (var id in rule.Keys) Add(id);
        static bool Ready(Hit h) => !h.Missing && h.QuestState != QuestStatus.Gone;
        static bool CanVisit(Hit h) => h.Zone is { Seed: not null, NameId.Length: > 0 } && h.Zone.NameId != "None";
        var todo = steps.Where(s => !Ready(s)).ToList();
        if (rule.Either && steps.Any(Ready)) todo.Clear();
        if (rule.Either)
            todo = todo.OrderByDescending(s => s.QuestState == QuestStatus.Placed)
                .ThenByDescending(s => s.Missing && CanVisit(s)).Take(1).ToList();
        // A missing key already used on a permanent door is not another pickup.
        bool UsedOnRoute(Hit s) => s.QuestState == QuestStatus.Gone && (s.Quest?.Key switch
        {
            "Asylum_ThirdFloorKey" or "Asylum_PrisonKey" or "Extermination_Keycard" or "SupplyRoomKey" or
                "StoreRoom_KeyCard" or "KauelaTempleKey" or "DreamlessSleep_SmallKey" => true,
            "Train_AICore" or "Extermination_AICore" => key is "Weapon_PulseRifle" or "Weapon_RepairTool" or
                "Relic_Consumable_LatentHeart" or "Amulet_CoreBooster",
            "Story_BicentennialManHead" or "Story_BicentennialManPart2" or "Story_BicentennialManPart3"
                or "Story_BicentennialManPart1_A" => true,
            _ => false
        });
        Hit? next = null;
        if (rule.Independent)
        {
            // A list of separate crafts (Spark) can be completed across rolls.
            // Prefer a missing ingredient available here over an unavailable earlier recipe.
            foreach (var candidate in todo.Where(s => s.Missing))
            {
                var sub = Recipe(KeyOf(candidate)) is { Independent: false } ? Plan(candidate) : null;
                if (sub?.Blocked != null) continue;
                var first = sub?.Next ?? candidate;
                if (!CanVisit(first)) continue;
                next = first;
                if (!steps.Contains(first)) steps.Insert(0,first);
                break;
            }
        }
        next ??= todo.FirstOrDefault(s => !UsedOnRoute(s));
        string? blocked = next switch
        {
            { QuestState: QuestStatus.Gone } => $"{next.Title}已取走，当前任务背包里没有。若已用来开门或交付，可直接查看后续目标。",
            { } when !CanVisit(next) => $"尚未定位{next.Title}，请先核对模式、区域或任务进度。",
            _ => null
        };
        return new(steps,rule.Note,rule.Either,blocked == null ? next : null,blocked);
    }

    public static Needs? Recipe(string? key) => key switch
    {
        "Ring_RingOfCrisis" => new(["StoreRoom_KeyCard"],"用纹饰开储藏室的门，继续上到顶层。"),
        "Trait_Glutton" => new(["RavenousMedallion"],"用勋章开门，联机参加盛宴时救起倒地队友。"),
        "Mod_KnightGuard" => new(["GardenMaze_MausoleumMedallionKey","Armor_Head_RedPrince"],"在纪念之行用钥匙开第一道门，再戴红王子的王冠或真正的绯红皇冠。"),
        "Ring_CatalogersJewel" => new(["AllFather_MuralPiece1"],"完成小丑的纸牌游戏，在邪恶宫殿开门后再切换到喜乐宫。"),
        "Amulet_Samoflange" => new(["TowerOrbKey"],"共需两块电池，留意门边可拆下的电源。"),
        "Weapon_SMG" => new(["ShipCargoControlRoomKey"],"福特房间密码 0415。带钥匙去 13 号实验区码头开门。"),
        "Weapon_Redeemer" => new(["Amulet_OrnateAmulet","Amulet_TimekeepersForfeit","Amulet_VolatileCartridge",
            "Ring_ForceMultiplier","Ring_MortalCoil","Ring_RingOfAshes","Ring_StrandOfSinew","Ring_SymbolOfRoyalty","Ring_WiredInhibitor"],
            "先营救火花。点任一配方查看材料，做齐九件后回去交谈。背包记录仅供对照，实际进度以火花为准。",Independent:true),
        "Item_HiddenContainer_Material_Engram_Archon" or "Ring_BisectedRing" or "Amulet_GunfireSecurityLanyard" =>
            new(["LabyrinthZoneDoorKey","Weapon_Shotgun","Weapon_LabyrinthStaff","Weapon_CubeGun","Relic_Consumable_VoidHeart",
                "Armor_Head_Explorer","Armor_Body_Explorer","Armor_Legs_Explorer","Armor_Gloves_Explorer","Amulet_LetosAmulet",
                "Ring_AmberMoonstone","Ring_AnastasijasInspiration","Ring_BlackCatBand","Ring_ZaniasMalice"],
                "穿齐清单，选择探索者的寻宝技能和入侵者的虫洞技能。出现腐化效果后，在迷宫开启腐化门。",Independent:true),
        "ThaenSeed" => new(["OrnateLockbox","OrnateLockbox_Key"],"在背包打开锁箱取得种子。开箱会失去交完整锁箱的分支。"),
        "KolketsKey" => new(["KolketsRazor"],"检查剃刀并展开成钥匙。想换织夜者的仇怨就不要展开。"),
        "OTK_ScribeMedallionKey" => new(["OTK_ScribeTome"],"检查回忆录，取出勋章。"),
        "Ring_TearOfKaeula" => new(["KauelaTempleKey"],"用钥匙开神庙的门，再去瀑布旁的雕像。"),
        "Mod_Rootlash" => new(["Ring_TearOfKaeula"],"拾取戒指会触发首领战。"),
        "Amulet_CervineKeepsake" => new(["Amulet_RedDoeSigil"],"戴好魔符后再去红鹿祭坛。"),
        "Weapon_TommyGun" or "Armor_Head_Leto2" or "Armor_Body_Leto2" or "Armor_Gloves_Leto2" or "Armor_Legs_Leto2" =>
            new(["LabyrinthZoneDoorKey"],"在迷宫绕到隐藏传送门，用钥匙打开通往货船的门。"),
        "Weapon_RitualistScythe" => new(["SewerChamber_ScythePiece1","SewerChamber_ScythePiece2"],"检查镰刀柄，再把刀刃装上去。"),
        "Ring_WhiteGlassBead" => new(["OTK_FeastmasterLeftovers"],"先见雷维斯，再带盛宴主人的剩菜回来。"),
        "Relic_Consumable_BrokenHeart" => new(["OTK_NimueDeathItem"],"接受任务后用惩戒之杖杀死尼姆埃。此选择与帮助她互斥。"),
        "OTK_NimuesWard" => new(["OTK_NimueDeathItem"],"接到真皇的任务后改为帮助尼姆埃。"),
        "OTK_NimuesBloodWard" => new(["OTK_NimuesWard"],"携带誓言击败独一真皇。"),
        "Amulet_GiftOfTheUnbound" => new(["OTK_NimuesBloodWard"],"带染血的誓言回去找尼姆埃。"),
        "Amulet_CessationBulbel" => new(["DLC3_CropSample","OTK_NimuesBloodWard"],"同一战役保留两个任务物品，在 13 号实验区喂给根蔓荆棘。"),
        "Ring_StrongArmBand" => new(["TheNest_DranSeveredHand"],"在背包检查断手，取下戒指。"),
        "Amulet_EffigyPendant" => new(["Rookery_WoodenBox"],"检查木盒并打开。"),
        "Ring_ClearHalo" or "MetaGem_Insulator" => new(["DLC3_LightBeamKey"],"先插指令球再启动装置。本轮不能再选回声室。"),
        "Weapon_Nebula" or "Weapon_TalRatha_Hammer" => new(["DryzrEmbro"],"带火种去遗忘监牢。" +
            (key == "Weapon_Nebula" ? "拒绝被吞下。" : "同意被吞下。")),
        "MetaGem_Disengage" => new(["StoreRoom_KeyCard"],"打开储藏室的门，击败里面的畸变怪。"),
        "Ring_RingOfAshes" => new(["CrimsonKingCoin"],"带一枚硬币和 25 个秘银合金找火花。"),
        "Mod_BloodDraw" or "Armor_Head_CrimsonGuard" or "Armor_Body_CrimsonGuard" or "Armor_Legs_CrimsonGuard" or "Armor_Gloves_CrimsonGuard" =>
            new(["CrimsonKingCoin"],"需要三枚硬币，一次性交给红王子。请在游戏里确认数量。"),
        "Amulet_RedDoeSigil" => new(["OrnateLockbox"],"交给红王座的女皇。保持锁箱原封不动，不需要钥匙。"),
        "Amulet_OrnateAmulet" => new(["OrnateLockbox"],"不要开箱。带完整锁箱和 50 个远古合金去 13 号实验区找火花。"),
        "Ring_BurdenOfTheRebel" => new(["OrnateLockbox","OrnateLockbox_Key"],"友好接下任务。在背包检查锁箱并用钥匙打开，将塞恩种子交给女皇。开箱会放弃红鹿魔符。"),
        "Relic_Consumable_RipenedHeart" => new(["OrnateLockbox","OrnateLockbox_Key"],"用钥匙开箱，把种子带回 13 号实验区种下。不要交给女皇。"),
        "Amulet_MatriarchsInsignia" => new(["TarnishedKey"],"回到王庭入口上层开门。这扇门不用华丽钥匙。"),
        "Weapon_Shotgun" => new(["Ring_SealOfTheEmpress"],"戴上女皇封印，走到红王座图书室地毯上。"),
        "Ring_LodestoneRing" => new(["Armor_Head_LodestoneCrown"],"戴上磁石王冠再和贝德尔交谈。"),
        "MetaGem_GhostShell" => new(["Amulet_RedDoeSigil","RottenFruit"],"戴魔符打开雕像暗道。检查取得的果实并互动。"),
        "RottenFruit" => new(["Amulet_RedDoeSigil"],"需要戴上红鹿魔符，雕像暗道才会打开。"),
        "Consumable_01_FruitOfDeath" => new(["Amulet_RavagersMark"],"戴上劫掠者标记后再接近雕像。"),
        "Ring_MortalCoil" => new(["Consumable_01_FruitOfDeath"],"保留果实，带上 25 个远古合金找火花。"),
        "Relic_Consumable_LifelessHeart" => new(["Consumable_01_FruitOfDeath"],"在背包里连续吃三次果实。"),
        "Weapon_Sorrow" => new(["Ring_TearOfKaeula"],"交给梅德拉会消耗戒指。"),
        "Armor_Head_RedWidow" or "Armor_Body_RedWidow" or "Armor_Legs_RedWidow" or "Armor_Gloves_RedWidow" =>
            new(["SupplyRoomKey"],"开补给室后经过锯片通道，到尽头开金棺。"),
        "Amulet_NightweaversGrudge" => new(["KolketsRazor"],"同一战役还要有织夜者的网。保留剃刀原状，不要变成钥匙。"),
        "Ring_RingOfDiversion" => new(["KolketsRazor"],"检查剃刀并展开成钥匙，过隐形桥开门。"),
        "Ring_SymbolOfRoyalty" => new(["KolketsRazor"],"检查剃刀展开成钥匙，带上 25 个远古合金找火花。"),
        "Weapon_Mirage" => new(["Story_McGuffin"],"前往女神之息点亮五个火盆并献上碎片。避开沃尔特，不要先交给莉杜莎。"),
        "Weapon_Monolith" => new(["Story_McGuffin"],"把碎片带到断血王座，击败莉杜莎。不要献给女神之息。"),
        "Amulet_EchoOfTheForest" => new(["Story_DwellsItem"],"先找叨沃接任务。每轮取一件，需要三轮。"),
        "Weapon_RunePistol" => new(["RavenousMedallion"],"保留勋章交给织夜者的网，再找尼姆埃制作。别用来开宴会厅。"),
        "Ring_FeastmastersSignet" or "Amulet_NeckboneNecklace" => new(["RavenousMedallion"],"用勋章开大厅的门。本轮会失去拿它换符文的机会。"),
        "Ring_OutcastRing" => new(["Amulet_SpiritWispAmulet"],"把项链交给下水道的男子。"),
        "Ring_RingOfRetribution" => new(["CharnelHouse_Anklet"],"保留脚链给织夜者的网，不要交还给男子。"),
        "Ring_RingOfGrace" => new(["CharnelHouse_Anklet"],"交还给世界之石旁的男子，不要交给蛛网。"),
        "Asylum_PrisonKey" => new(["Asylum_ThirdFloorKey"],"用钥匙去疗养院三楼。若三楼已开，可直接找牢房钥匙。"),
        "Asylum_StoneDoll_Final" => new(["Asylum_PrisonKey"],"用钥匙开地下室牢门。普通的三尊石雕不是必需品。"),
        "Weapon_Dreamcatcher" => new(["Asylum_StoneDoll_Final"],"把石像交给苦痛精神病院的蛛网。"),
        "Ring_StrandOfSinew" => new(["Asylum_StoneDoll_Final"],"不要交给蛛网，带上 25 个秘银合金找火花。"),
        "Weapon_OrnateBlade" => new(["FaeCouncil_AssassinsDagger1"],"检查柄上的标记，向议会指认正确的叛徒。"),
        "Weapon_AssassinsDagger" => new(["FaeCouncil_AssassinsDagger1"],"把任务匕首交给尼姆埃制作，别先给议会。"),
        "Armor_Head_RedPrince" => new(["Weapon_AssassinsDagger"],"用制作好的武器打出最后一击。"),
        "Armor_Head_TrueCrimsonCrown" => new(["Armor_Head_RedPrince","Armor_Head_CrimsonGuard"],"带齐两件头盔后找尼姆埃。"),
        "Amulet_OneTrueKingSigil" => new(["Ring_FaelinsSigil","Ring_FaerinsSigil"],"通常需要分两轮走不同分支，再找尼姆埃合成。"),
        "Relic_Consumable_UnsulliedHeart" => new(["Amulet_OneTrueKingSigil"],"戴好魔符再去喜乐宫的雕像。"),
        "Amulet_NimuesRibbon" => new(["Amulet_GoldenRibbon","Amulet_SilverRibbon"],"一金一银，凑齐后找尼姆埃合成。"),
        "Amulet_GoldenRibbon" or "Amulet_SilverRibbon" => new(["SilverGold_PlainRibbon"],"给牵手雕像系上缎带。明暗宫殿对应不同奖励。"),
        "Weapon_CrescentMoon" or "Item_HiddenContainer_Material_Engram_Invader" => new(["Weapon_Dreamcatcher"],"先装备捕梦者，再按下方说明进入梦境。"),
        "Mod_TimeLapse" => new(["ClockTower_Flywheel"],"去修钟楼，不要拿齿轮和火花交易。"),
        "Amulet_TimekeepersForfeit" => new(["ClockTower_Flywheel"],"保留齿轮和 50 个秘银合金交给火花，不要先修钟。"),
        "Ring_BitterMemento" => new(["GardenMaze_MausoleumMedallionKey"],"钥匙交给蛛网，别用来开门。"),
        "Amulet_GiftOfMelancholy" or "Amulet_GiftOfEuphoria" => new(["GardenMaze_MausoleumMedallionKey"],"钥匙只能用一次，先确定要开明亮还是黑暗世界的门。"),
        "Weapon_Sparkfire" => new(["Lighthouse_KeyA"],"在背包检查并翻转钥匙，开地下室的门。不要先开楼上。"),
        "Ring_LightHouseKeepersRing" => new(["Lighthouse_KeyA"],"拿钥匙开楼上房门。"),
        "Amulet_IndexOfTheScribe" => new(["OTK_ScribeTome"],"保持回忆录完整，交给雷维斯。"),
        "Relic_Consumable_PaperHeart" or "Ring_BurdenOfTheSciolist" or "Ring_RingOfInfiniteDamage" =>
            new(["OTK_ScribeTome"],"检查回忆录，取出书中勋章。取出后无法上交完整回忆录。"),
        "Relic_Consumable_TranquilHeart" => new(["Relic_Consumable_TormentedHeart"],"找尼姆埃交换，会消耗折磨之心。"),
        "Relic_Consumable_TormentedHeart" => new(["Core_OverridePin"],"同一战役还需织夜者的网。别把超载钥匙插在首领控制台。"),
        "Weapon_Aphelion" => new(["Core_OverridePin"],"插入首领控制台前先完成本世界其他收集。"),
        "Amulet_VolatileCartridge" => new(["Core_OverridePin"],"带上 50 个外星合金交给火花，不要先使用钥匙。"),
        "Extermination_AICore" or "Quest_Item_Extermination_AICore" or "Amulet_ToxicReleaseValve" =>
            new(["Extermination_Keycard"],"拿纹饰回设施起点开门。门已开时可以直接追踪目标。"),
        "Weapon_PulseRifle" or "Relic_Consumable_LatentHeart" => new(["Train_AICore","Extermination_AICore"],"同一局的两个插槽都要填满，已插入的核心无需重拿。"),
        "Amulet_CoreBooster" or "Weapon_RepairTool" => new(["Train_AICore","Extermination_AICore"],"任选一件插入控制台即可。",true),
        "Ring_ForceMultiplier" => new(["Train_AICore"],"保留密码和 25 个外星合金交给火花。"),
        "Weapon_RuptureCannon" => new(["StasisSiege_Keycard"],"用纹饰开启终点的门。"),
        "Ring_WiredInhibitor" => new(["StasisSiege_Keycard"],"不要开门，带上 25 个外星合金找火花。"),
        "Armor_Head_SpaceWorker" or "Armor_Body_SpaceWorker" or "Armor_Legs_SpaceWorker" or "Armor_Gloves_SpaceWorker" =>
            new(["DreamlessSleep_SmallKey"],"带回起点楼上的纹饰门。"),
        "Relic_Consumable_ShieldedHeart" => new(["TowerOrbKey"],"把电池装到雕像后面的插槽。"),
        "Weapon_PlasmaCutter" => new(["Armor_Head_PilotsHelm"],"装备领航员头盔，再让飞船舱门扫描。"),
        "Amulet_NavigatorsPendant" => new(["Amulet_RustedNavigatorsPendant"],"进入首领战前戴上生锈的吊坠。"),
        "MetaGem_Repercussion" => new(["DLC3_CropSample"],"种在红色雕像旁，不能同时选蓝色。"),
        "Relic_Consumable_GossamerHeart" => new(["DLC3_CropSample"],"种在蓝色雕像旁，离开区域再回来。"),
        "MetaGem_ChargedWounds" or "Ring_SpiritAlternator" or "Ring_ShieldAlternator" =>
            new(["Story_BicentennialManHead","Story_BicentennialManPart2","Story_BicentennialManPart3","Story_BicentennialManPart1_A"],
                key == "Ring_SpiritAlternator" ? "装配前检查核心，切换成蓝色。" : "保持核心红色，装配后击败原型。"),
        "Weapon_CorruptedAphelion" or "Weapon_CorruptedDeceit" or "Weapon_CorruptedMerciless" or "Weapon_CorruptedMeridian" or "Weapon_CorruptedRunePistol" =>
            new([key.Replace("Corrupted","")],"带原版武器和 10 个腐化碎片去找叨沃，转换会消耗原武器。"),
        _ => null
    };
}

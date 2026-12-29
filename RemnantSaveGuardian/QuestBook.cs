using System;
using System.Collections.Generic;
using System.Linq;

namespace RemnantSaveGuardian;

public enum QuestStatus { Unknown, Placed, Held, Gone }

/// <summary>Keys are the exact part between Quest_Item_ and _C. Only look up listed game classes.</summary>
public sealed record QuestObject(string Key, string Name, string? Area, string Wiki, string Hint,
    string[]? Variants = null, PuzzleStep[]? Steps = null, bool Interaction = false)
{
    public string Class => Key == "Flashlight" ? "Item_Flashlight" : "Quest_Item_" + Key;
    public IEnumerable<string> Classes => new[] { Class }.Concat((Variants ?? []).Select(v => "Quest_Item_" + v));
    public string Id => "Q:" + Key;
    public string Url => "https://remnant2.wiki.gg/wiki/" + Uri.EscapeDataString(Wiki.Replace(' ', '_'));
    public string Place => Area == null ? "按获取提示查找" : GuideIndex.Label(Area);
}

public static class QuestBook
{
    // Each page's Quest Item filepath supplies the actor name. Spawn containers override
    // these landmark hints. No fixed XYZ positions or coordinates from a different roll.
    public static readonly QuestObject[] Objects =
    [
        new("ThaenSeed","塞恩种子",null,"Thaen Seed","在背包里检查华丽锁箱，用华丽钥匙打开。开箱后无法交完整锁箱。",Interaction:true),
        new("KolketsKey","科尔凯特的钥匙",null,"Kolket's Key","在背包检查科尔凯特的剃刀，转动到可互动处并展开。",Interaction:true),
        new("KauelaTempleKey","神庙钥匙","KaeulasRest","Temple Key","在卡尤拉的休憩从锁门旁的岔路绕到尽头，拿钥匙后原路返回。"),
        new("StoreRoom_KeyCard","储藏室纹饰",null,"Aerary Glyph","在涅鲁德有储藏室的地宫里找门卡，开门后小心里面的敌人。"),
        new("DryzrEmbro","灵魂火种圆筒","TheEonVault","Soul Spark Cylinder","在万古地下室寻找完好的地堡，进入地下取火种，带回遗忘监牢。"),
        new("DLC3_LightBeamKey","指令球","AthenaeumWek","House Wek Command Orb","在阅览室乘右侧六边形升降台上去，先决定是否把指令球插入装置。"),
        new("DLC3_CargoBelt_Key","里戈尔家族纹饰","LogisticsBridge","House Rigol Glyph","在物流桥击败对应的虚空畸变怪取得。"),
        new("Story_GlidePermission","滑翔通行纹饰","AgronomySector","D.H. Transit Glyph","在农艺区第一个存档点附近与园丁交谈，取得使用滑翔机的权限。",Interaction:true),
        new("Core_DatapadDevice_Stage1","追寻者钥匙",null,"Seeker's Key","第一把在追寻者起点，其余两把在主线地宫尽头的雕像处。插入哨兵要塞门口的装置。",
            ["Core_DatapadDevice_Stage2","Core_DatapadDevice_Stage3"]),
        new("Rookery_WoodenBox","木盒",null,"Wooden Box","在有成群乌鸦的街区搜寻木盒，检查并打开它。"),
        new("TheNest_DranSeveredHand","断手",null,"Severed Hand","在下水道找到悬挂的笼子，射击带发光物的尸体，让断手落在平台上。"),
        new("SewerChamber_ScythePiece1","镰刀刃","TheForgottenCommune","Scythe Blade","摧毁公社的污秽祭坛，刀刃与镰刀柄来自不同祭坛。"),
        new("SewerChamber_ScythePiece2","镰刀柄","TheForgottenCommune","Scythe Hilt","摧毁另一座污秽祭坛，在背包检查镰刀柄并装上刀刃。"),
        new("AllFather_MagicQuill","魔法羽毛","BeatificPalace","Magic Quill","在喜乐宫找抛接骷髅的小丑，拿到羽毛再检查墙上的门框。",Interaction:true),
        new("OTK_ScribeMedallionKey","书中勋章",null,"Bookbound Medallion","检查遗失的回忆录后取出勋章。若想保留整本回忆录就不要取出。",Interaction:true),
        new("OTK_FeastmasterLeftovers","盛宴主人的剩菜","TheGreatHall","Feast Master's Leftovers","先认识凄凉海岸的雷维斯，再向盛宴主人提起他。",Interaction:true),
        new("OTK_NimueDeathItem","惩戒之杖","ChamberOfTheFaithless","Rod of Retribution","在无信者之间答应独一真皇刺杀尼姆埃的要求。",Interaction:true),
        new("OTK_NimuesWard","尼姆埃的誓言","ForlornCoast","Nimue's Vow","接下刺杀委托后放过尼姆埃，答应协助她。",Interaction:true),
        new("OTK_NimuesBloodWard","尼姆埃染血的誓言","ChamberOfTheFaithless","Nimue's Blood-Marred Vow","带着尼姆埃的誓言击败独一真皇。",Interaction:true),
        new("CrimsonKingCoin","绯红王硬币","GildedChambers","Crimson King Coin","在鎏金大厅击败金甲骑士。献给红王子需三枚，交给火花只用一枚。"),
        new("CouncilKey_1","议员钥匙", "CouncilChamber","High Councilor's Key","检查议员席位前的钥匙，记好颜色和座位顺序，再到镜像法庭还原。",["CouncilKey_2","CouncilKey_3"]),
        new("Asylum_StoneDoll_1","石雕人偶（一楼）","MorrowParish","Stone-carved Doll","找疗养院一楼办公室旁的书房。集齐三尊交给地下室的医生可以获得保险箱提示。"),
        new("Asylum_StoneDoll_2","石雕人偶（院子）","MorrowParish","Stone-carved Doll","去疗养院前院，在电锯敌人的小屋附近搜寻。"),
        new("Asylum_StoneDoll_3","石雕人偶（三楼）","MorrowParish","Stone-carved Doll","在三楼破损房间相连的阳台寻找。注意区分牢房钥匙。"),
        new("DLCInjectable_BloodyMedallion_Stage1","奇怪的护符","EtherealManor","Strange Talisman","进入飘渺庄园的梦境，按房间线索反复寻找护符。"),
        new("DLCInjectable_BloodyMedallion_Stage4","染血的护符","EtherealManor","Strange Talisman/Bloody Talisman","继续完成飘渺庄园梦境的最后一轮。"),
        new("MasterPortalKey","主传送门钥匙","TheLabyrinth","Master Portal Key","进入迷宫的围攻区域，击碎漂浮水晶并坚持到大门打开。"),
        new("LabyrinthZoneDoorKey","生物群落传送门钥匙","TheLabyrinth","Biome Portal Key","击败迷宫哨兵后继续往内殿走，与守卫对话。",Interaction:true),
        new("LabyrinthSegment_1","世界碎片",null,"Segment","战役中击败世界首领取得，带回迷宫交给守卫。",["LabyrinthSegment_2","LabyrinthSegment_3"],Interaction:true),
        new("ShipCargoControlRoomKey","货船控制室钥匙","Ward13","Cargo Control Key","在 13 号实验区的福特办公室输入 0415，开箱取钥匙再去码头。",Interaction:true),
        new("Flashlight","手电筒","Ward13","Flashlight","教程由福特交给你。检查手电筒底部可看到福特箱子的密码。",Interaction:true),
        new("Matchbook","火柴盒","Ward13","Matchbook","在教程中检查福特旧办公室里的隐藏处。",Interaction:true),
        new("Ward13Key","13 号实验区钥匙","Ward13","Ward 13 Key","在背包中检查火柴盒并互动。",Interaction:true),
        new("OrnateLockbox","华丽锁箱","WidowsCourt","Ornate Lockbox",
            "从入口左楼下到积水层，在稀有宝箱旁穿过假墙，乘电梯上顶楼。要交完整锁箱就不要开箱。",
            Steps: [new("从入口进左边的楼","从红寡妇王庭入口进入左边的建筑，沿楼梯向下，跳到积水层。"),
                    new("穿过稀有宝箱旁的假墙","沿积水层找到稀有宝箱，直接穿过旁边的假墙，进入电梯间。"),
                    new("坐电梯到顶层拿锁箱","乘电梯上到顶楼找金标。拿走锁箱不会自动打开，先看奖励分支再决定。")]),
        new("OrnateLockbox_Key","华丽钥匙","WidowsCourt","Ornate Key",
            "在王庭找倒下的潘族卫兵，钥匙在信件旁。只在打开华丽锁箱时需要。"),
        new("TarnishedKey","锈蚀钥匙","WidowsCourt","Tarnished Key","下到王庭中央积水的裂缝，搜查瀑布后方。用它开入口上层的门。",
            Steps: [new("跳入王庭中央积水裂缝","在红寡妇王庭中庭找到向下的积水裂缝区域并跳下去。"),
                    new("搜查瀑布后方拿钥匙","穿过积水区域后方的瀑布，拾取锈蚀钥匙。"),
                    new("回王庭入口上层开门","返回红寡妇王庭入口处，上到二楼用锈蚀钥匙开锁门领取母系徽章。")]),
        new("RottenFruit","腐烂的塞恩果实","WidowsCourt","Rotten Thaen Fruit","戴上红鹿魔符接近狼鹿雕像，进入打开的暗道。取得果实后在背包检查并互动。",
            Steps: [new("先装备红鹿魔符","打开装备栏，确认已佩戴项链「红鹿魔符」（没有则需先拿完整华丽锁箱去红王座找女皇换取）。"),
                    new("靠近狼鹿雕像开暗道","前往红寡妇王庭中层的狼鹿雕像前，佩戴红鹿魔符后雕像后方地板会自动打开暗道。"),
                    new("下暗道拾取果实并检查","沿暗道下去拿到腐烂的塞恩果实，打开任务背包旋转检查果实并互动，即可获得鬼魅甲壳。")]),
        new("SupplyRoomKey","补给室钥匙","TheLament","Supply Room Key","打碎存档点附近的罐子，进入下层暗道，检查墙边的小水渠。",
            Steps: [new("打碎存档点附近的罐子","在挽歌存档点附近留意靠墙堆放的陶罐，打碎后露出隐藏缺口。"),
                    new("钻进下层暗道找水渠","从缺口进入下层隐藏通道，沿墙边小水渠搜寻拾取补给室钥匙。"),
                    new("开补给室穿锯片拿套装","用钥匙打开补给室大门，穿过锯片通道到尽头开金棺拿红寡妇套装。")]),
        new("KolketsRazor","科尔凯特的剃刀","TheLament","Kolket's Razor","通过挽歌转盘后搜查棺材，击败出现的精英敌人。要交给织夜者就不要展开成钥匙。",
            Steps: [new("解开挽歌转盘开墓室","先在挽歌解开四符号转盘，打开通往墓室的大门。"),
                    new("搜查棺材击败凋零","进入墓室后调查棺材触发精英敌人「凋零」，击败它拾取科尔凯特的剃刀。"),
                    new("确认分支再决定是否展开","要换织夜者的仇怨请保留剃刀原状；要开隐形桥门则在背包检查剃刀并展开成钥匙。")]),
        new("Consumable_01_FruitOfDeath","死亡之果","TheForbiddenGrove","Fruit of Death","戴上劫掠者标记靠近贝德尔附近的狼鹿雕像，进入暗道。交给火花前不要吃掉。"),
        new("Story_BirdEgg","库里库里鸟蛋","AncientCanopy","Kuri Kuri Egg","爬到树冠上的鸟巢。想做荆棘就把蛋留在巢里。"),
        new("Story_McGuffin","珍贵碎片","LuminousVale","Cherished Fracture","打通辉光谷地的地宫，清理堵水的树枝后回雕像处。想去女神之息就避开沃尔特。"),
        new("Story_DwellsItem","三位一体信物","LuminousVale","Trinity Memento","查找瀑布旁的洞穴、木吊桥或士兵洞穴下方的平台。每轮只取一件。"),
        new("RavenousMedallion","贪婪勋章","TheGreatHall","Ravenous Medallion","到大厅尽头下楼，去厨房找勋章。想换符文手枪就保留它，不要开宴会厅。"),
        new("Asylum_ThirdFloorKey","疗养院三楼钥匙","MorrowParish","Asylum Third Floor Key","进入莫洛疗养院院子，搜查电锯敌人所在的小屋。"),
        new("Asylum_PrisonKey","牢房钥匙","MorrowParish","Prison Cell Key","去疗养院三楼有地洞的房间，从窗户翻到阳台拿钥匙。"),
        new("Asylum_StoneDoll_Final","织夜者石像","MorrowParish","Nightweaver Stone Doll","用牢房钥匙开地下室医生的牢门，进牢房拿石像。普通石雕不是这件任务物品。"),
        new("Asylum_NightweaverKey","灵魂钥匙",null,"Soulkey Tribute","从废弃区进入主线首领地宫，在尽头拾取，回疗养院地下室开通道路。"),
        new("CharnelHouse_Anklet","德里娅的脚链","HarvestersReach","Dria's Anklet","清掉骨堆，击败藏在其中的精英敌人。交给男子和交给蛛网是两个不同分支。"),
        new("ClockTower_Flywheel","时钟齿轮","LemarkDistrict","Clockwork Pinion","按钟楼的指针设置莱马克区的小钟，打开暗格取齿轮。"),
        new("GardenMaze_MausoleumMedallionKey","纪念章钥匙","PathwayOfTheFallen","Memoriam Medallion Key","击败花园迷宫尽头的敌人。开门或交给蛛网都会消耗这把钥匙。"),
        new("Lighthouse_KeyA","灯塔钥匙","DerelictLighthouse","Lighthouse Key","击败灯塔附近两只畸变怪。检查并翻转钥匙可切换上下层。",["Lighthouse_KeyB"],
            Steps: [new("去左侧仓库清两只畸变怪","从秘密灯塔存档点往左侧仓库走，击败守卫钥匙的两只畸变怪拾取灯塔钥匙。"),
                    new("先决定要枪还是戒指","灯塔钥匙只能使用一次：开地下室门拿星火霰弹枪，开楼上房门拿灯塔守卫的戒指。"),
                    new("要星火霰弹枪需翻转钥匙","若要星火霰弹枪，先在任务背包检查并旋转翻转钥匙，再去灯塔地下室开门。")]),
        new("OTK_ScribeTome","遗失的回忆录","ForlornCoast","Misplaced Memoir","检查宫殿升降梯底部单向门后、通往庭院的小存档点附近和第二口钟周围。"),
        new("SilverGold_PlainRibbon","普通缎带",null,"Plain Ribbon","在有牵手雕像的宫殿事件里搜寻，找到后给雕像系上。"),
        new("FaeCouncil_AssassinsDagger1","刺客匕首（任务物品）","CouncilTribunal","Assassin Dagger","在镜像法庭还原座位标记，绕到王座背后取匕首。检查柄上的宝石。",["FaeCouncil_AssassinsDagger2","FaeCouncil_AssassinsDagger3"]),
        new("AllFather_MuralPiece2","翡凌壁画碎片","BeatificPalace","Faelin Mural Piece","从喜乐宫图书馆进入后方房间。"),
        new("AllFather_MuralPiece1","翡麟壁画碎片","MaleficPalace","Faerin Mural Piece","在邪恶宫殿完成小丑的纸牌游戏，选择冒名者图案的门。"),
        new("Core_OverridePin","超载钥匙","TimelessHorizon","Override Pin","找不通往地宫的无名塔，乘电梯上楼，在雕像旁找暗道再坐电梯下去。",
            Steps: [new("寻找不通往地宫的无名塔","在永恒地平线荒野中寻找一座没有地宫门的独立高塔。"),
                    new("乘电梯上楼进雕像暗道","进塔乘电梯到达上层，在雕像旁找到隐藏通道继续往里走。"),
                    new("再乘电梯下去拾取钥匙","沿暗道乘第二部电梯到达下层密室，拾取超载钥匙。注意别误插首领控制台。")]),
        new("Train_AICore","礼仪密码","TerminusStation","Decorum Cipher","完成列车战，沿存档点旁暗道爬梯，从车顶进入第一节车厢。",
            Steps: [new("打完列车限时防守战","在终点站完成列车车厢战斗，抵达终点存档点。"),
                    new("存档点旁暗道爬上车顶","在终点存档点附近找到隐藏通道并爬梯子登上列车顶部。"),
                    new("从舱口落入车头拾取","沿车顶走到第一节车厢上方，从舱口跳下去拾取礼仪密码。")]),
        new("Extermination_Keycard","生物控制纹饰","DormantNErudianFacility","Biome-Control Glyph","在桥上找可跳下的缺口，乘电梯上控制室，在手动控制台旁拾取。",
            Steps: [new("在设施桥面找跳下缺口","在沉睡的涅鲁德设施中段桥梁边缘，留意可以安全跳下的缺口。"),
                    new("跳下后乘电梯上控制室","跳到下方通道一路前进，乘电梯进入隔离控制室。"),
                    new("在控制台旁拾取纹饰","在手动启动清除程序的控制台旁拾取生物控制纹饰，然后回入口附近开门。")]),
        new("Extermination_AICore","记忆核心 II","DormantNErudianFacility","Memory Core II","用生物控制纹饰打开设施入口附近的门，进房拿核心。",
            Steps: [new("确认已拿生物控制纹饰","先拿到沉睡的涅鲁德设施里的生物控制纹饰（桥面缺口→控制室）。"),
                    new("回设施入口附近开纹饰门","返回沉睡的涅鲁德设施入口附近，用生物控制纹饰打开上锁的门。"),
                    new("进房间拾取记忆核心 II","进入密室拾取记忆核心 II，随后带回升天尖塔保管人下方插槽。")]),
        new("StasisSiege_Keycard","莱斯拉家族纹饰","VaultOfTheFormless","House Lythla Glyph","进入第二座旋转塔，等通道再次旋转后进隐藏房间。"),
        new("DreamlessSleep_SmallKey","静滞舱纹饰","VoidVesselFacility","Stasis Pod Glyph","在虚空躯壳建筑末端操作控制台，打开静滞舱后搜寻。"),
        new("TowerOrbKey","恒星能量电池","TowerOfTheUnseen","Stellar-Powered Cell","在不可见之塔上层的门旁取下供电电池，换到另一处插槽。"),
        new("DLC3_CropSample","作物样本",null,"Crop Sample","到作物实验室找样本，种下前先确认要红色还是蓝色雕像的奖励。"),
        new("Story_BicentennialManHead","原型的头","AgronomySector","Prototype Head","在农艺区起点的列车坠毁处检查被压住的机器人。"),
        new("Story_BicentennialManPart2","原型的手臂","AgronomySector","Prototype Arm","使用滑翔机向下飞，到右侧洞穴找手臂。"),
        new("Story_BicentennialManPart3","原型的爪","WitheredNecropolis","Prototype Claw","从园丁左边到滑翔机，落在桥上，沿隧道走到桥的尽头。"),
        new("Story_BicentennialManPart1_A","原型的记忆核心","WitheredNecropolis","Prototype Memory Core","从园丁左边乘滑翔机，飞过桥落到下方平台。装配前检查核心的颜色。")
    ];

    public static readonly IReadOnlyDictionary<string, QuestObject> ByKey = Objects.ToDictionary(o => o.Key);
}

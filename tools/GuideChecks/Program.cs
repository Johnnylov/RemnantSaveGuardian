using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RemnantSaveGuardian;
using RemnantSaveGuardian.Components.Pages;
using RemnantSaveGuardian.Saves;
using RemnantSaveGuardian.Services;

CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hans");
CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "RemnantSaveGuardian.sln")))
    root = root.Parent;
if (root == null) throw new InvalidOperationException("Run from the source build.");
var app = Path.Combine(root.FullName, "RemnantSaveGuardian");
foreach (var group in new[] { "Strings", "GameStrings" })
{
    Dictionary<string, string> Read(string language) =>
        XDocument.Load(Path.Combine(app, "locales", group + language + ".resx")).Root!.Elements("data")
            .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")!.Value);
    var english = Read("");
    var chinese = Read(".zh-Hans");
    Check(chinese.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == chinese.Count, "Duplicate resource: " + group);
    foreach (var (key, value) in english)
    {
        Check(chinese.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text), "Missing: " + key);
        if (group == "Strings")
        {
            static string Args(string text) => string.Join("|", Regex.Matches(text, @"\{[^{}]+\}").Select(m => m.Value).Order());
            Check(Args(value) == Args(text!), "Placeholder mismatch: " + key);
        }
    }
    Console.WriteLine($"{group}: {english.Count}/{english.Count}");
}

var catalog = new GuideIndex(null, false);
var all = catalog.Search("", "items").ToList();
Check(all.Count == 706, $"Expected 706 items, got {all.Count}");
var objects = catalog.Search("", "quest").ToList();
Check(objects.Select(h => h.Quest!.Wiki).Distinct().Count() == 67, "Quest item pages plus Fruit of Death");
Check(objects.Count == QuestBook.ByKey.Count && objects.Select(x => x.Id).Distinct().Count() == objects.Count,
    "Lost or duplicate quest item");
Check(objects.All(h => h.Quest!.Classes.All(k => Regex.IsMatch(k, "^[a-zA-Z0-9_]+$")) &&
    !h.Title.Contains('_') && !h.Quest.Place.Contains('_')), "Unresolved quest item or class");
var goals = all.Concat(objects).Where(h => GuideIndex.Recipe(GuideIndex.KeyOf(h)) != null).ToArray();
var known = all.Concat(objects).Select(GuideIndex.KeyOf).ToHashSet();
foreach (var goal in goals)
{
    var prereq = GuideIndex.Recipe(GuideIndex.KeyOf(goal))!;
    Check(prereq.Keys.All(known.Contains), $"Missing ingredient for {goal.Title}");
    var p = catalog.Plan(goal)!;
    Check(p.Steps.Count > 0 && p.Next == null && p.Blocked != null, $"Offline route: {goal.Title}");
    Check(p.Steps.DistinctBy(s => s.Id).Count()==p.Steps.Count && !p.Steps.Contains(goal), "Cycle in " + goal.Title);
}
Check(catalog.Search("华丽锁箱","missing").First().Quest?.Key == "OrnateLockbox", "Search exact quest title");
Check(catalog.Search("Ornate Key","quest").Single().Quest?.Key == "OrnateLockbox_Key", "Search by English");
GuideIndex.Hit Reward(string name) => all.Single(h => h.Item!.RawName == name);
Check(catalog.Plan(Reward("Amulet_RedDoeSigil"))!.Steps.Single().Id == "Q:OrnateLockbox", "Unopened lockbox never needs the key");
Check(catalog.Plan(Reward("Ring_BurdenOfTheRebel"))!.Steps.Count == 2, "Seed branch needs box and key");
Check(catalog.Plan(Reward("MetaGem_GhostShell"))!.Steps.Select(h => h.Title).SequenceEqual(
    new[]{"华丽锁箱","红鹿魔符","腐烂的塞恩果实"}), "Ghost Shell dependency order");
Check(catalog.Plan(Reward("Weapon_Redeemer"))!.Steps.Count==9, "Spark recipes");
Check(catalog.Plan(Reward("Ring_BisectedRing"))!.Steps.Count==14, "Backrooms equipment");
var fakeRoot = new QuestInfo { Id = 10, InventoryPaths = { "/Game/Items/Quest_Item_OrnateLockbox_Key.Quest_Item_OrnateLockbox_Key_C" } };
var fakeRoom = new ZoneInfo {Id=20, Seed=-1, NameId="Room20", Label="The Widow's Court"};
var spawned = new LootSpawn { ActorPath="Quest_Item_OrnateLockbox.Quest_Item_OrnateLockbox_C", ContainerKey="/Game/Maps/Zone_20_Template.Room:PersistentLevel" };
var entrance = new QuestInfo { Id=11, ZoneId=4, Spawns={spawned} };
var testMap = ZoneMap.FromTree(new QuestTree(fakeRoot,[entrance],[fakeRoom]));
Check(testMap.Carries("Quest_Item_OrnateLockbox_Key") && !testMap.Carries("Quest_Item_OrnateLockbox") &&
    testMap.SpawnZone(testMap.Spawns("Quest_Item_OrnateLockbox").Single()) == fakeRoom &&
    !ZoneMap.Empty.Carries("Quest_Item_OrnateLockbox_Key"), "Root inventory and actual spawn zone isolation");
Console.WriteLine($"{objects.Count} quest entries, {goals.Count(h=>h.Item!=null)} equipment goals and {goals.Count(h=>h.Quest!=null)} intermediate goals OK.");
foreach (var hit in all)
{
    var item = hit.Item!;
    Check(hit.CatalogOnly && !hit.Title.Contains('_') && hit.Title.Length > 0, "Unresolved name: " + hit.Title);
    Check(Regex.IsMatch(item.ItemNotes, @"[\u4e00-\u9fff]") && !item.ItemNotes.Contains('{'), "Missing note: " + item.RawName);
    Check(!item.Type.Contains('_'), "Missing type: " + item.RawName);
    Check(GuideIndex.WikiTitle(item.RawName) != item.RawName, "Wiki title: " + item.RawName);
    Check(new Uri(GuideIndex.WikiUrl(item.RawName)).Host == "remnant2.wiki.gg", "Wiki host");
}
Check(catalog.Search("Black Cat Band", "").First().Title == "黑猫指环", "English search");
Check(catalog.Search("黑猫指环", "").First().Item!.ItemNotes.Contains("15"), "Unlock condition");
Check(catalog.Search("encrypted ring", "").First().Title == "加密指环", "Wiki alias");
Check(catalog.Requirements("Weapon_PulseRifle").Count(x => !x.Found) == 2, "Required areas");
Check(!catalog.Search("not-a-real-item", "items").Any(), "Empty results");
Check(!catalog.Search("", "missing").Any(), "No save must not produce current-roll results");
Console.WriteLine($"Item notes: {all.Count}/{all.Count}. Search, fallback and prerequisites OK.");

var a = new ZoneInfo { Id = 0, NameId = "a", Seed = 11, Label = "Forlorn Coast" };
var b = new ZoneInfo { Id = 1, NameId = "b", Seed = -12, Label = "The Lament" };
var c = new ZoneInfo { Id = 2, NameId = "c", Seed = 13, Label = "Derelict Lighthouse" };
var d = new ZoneInfo { Id = 3, NameId = "d", Label = "The Red Throne" };
a.Exits.Add(new("b", true, true, false));
a.Exits.Add(new("missing", true, false, false));
b.Exits.Add(new("a", false, false, false));
b.Exits.Add(new("c", false, false, true, "ToSideD2"));
var map = new ZoneMap([a, b, c, d], 0);
Check(map.Route(c).Select(s => s.Zone.Id).SequenceEqual(new[] {0, 1, 2}), "Cycle or direction");
Check(map.Route(c)[2].Via!.SideDungeon && map.Route(c)[1].Via!.MainPath, "Entrance kinds");
Check(map.Route(d).Count == 0 && map.Route(a).Count == 1, "Unreachable / already there");
Check(map.Find("Lament") == b && map.Find("The Red Throne") == d, "Label normalization");
Check(new ZoneMap([a, b, c], 2).Route(a).Count == 0, "Must not invent reverse edges");
b.VisitedStones.Add("The Lament");
Check(map.Route(c).First().Zone == b, "Closer visited stone");
Check(map.Route(c, a).First().Zone == a && map.Route(c, a).Count == 3, "Live steps must not start from another stone");
Check(map.Route(a, c).Count == 0 && map.Route(c, new ZoneInfo { Id = 1 }).Count == 0, "Must reject wrong world or direction");
var pin = new GuideIndex.Hit("Z:2", "灯塔\t测试\n换行", "", "", null, c, null, false);
Check(!MapLink.Supported(all[0]) && !MapLink.Supported(pin with { Zone = d }), "Reject catalog and unknown seed");
var packet = MapLink.Describe(map, pin, false);
Check(packet.Contains("灯塔 测试 换行") && packet.Contains("\tToSideD2\t2\tc\t") && packet.EndsWith("end\n"), "Native tracking data");
var temp = Directory.CreateTempSubdirectory("RsgMapChecks");
try
{
    var test = new MapLink(temp.FullName);
    test.Start(catalog, all.First(), false, 0);
    Check(!test.Active && !temp.GetFiles().Any(), "Catalog cannot start tracking");
    Check(!MapLink.Supported(pin with { Zone = null }), "No zone pin");
}
finally { temp.Delete(true); }
Check(ZoneMap.Empty.Route(c).Count == 0, "No cross-mode route");
Check(GuideAtlas.Sheets.Select(s => s.Id).Distinct().Count() == 21, "Sheet count");
await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
Task<string> Render<T>(Dictionary<string, object?> args) where T : IComponent =>
    renderer.Dispatcher.InvokeAsync(async () =>
    {
        var view = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(args));
        return System.Net.WebUtility.HtmlDecode(view.ToHtmlString());
    });
foreach (var sheet in GuideAtlas.Sheets)
{
    var path = Path.Combine(app, "wwwroot", sheet.Path);
    Check(File.Exists(path) && new FileInfo(path).Length > 40000, "Missing sheet: " + path);
    var html = await Render<MapAtlas>(new() { ["Start"] = sheet.Id });
    Check(html.Contains($"src=\"{sheet.Path}\"") && html.Contains(sheet.Caption) && !html.Contains("https://"), "Offline viewer: " + sheet.Name);
}
var offline = await Render<TrailGuide>(new() { ["Index"] = catalog, ["Query"] = "脉冲步枪", ["NoCharacter"] = true });
var guestFolder = Directory.CreateTempSubdirectory("RsgGuest");
try
{
    var visitor = new GuideIndex(null, false, guest: true);
    var tracker = new MapLink(guestFolder.FullName);
    var gear = visitor.Search("鬼魅甲壳", "items").First(h=>h.Item?.RawName=="MetaGem_GhostShell");
    var html = await Render<TrailGuide>(new(){["Index"]=visitor,["Query"]="鬼魅甲壳",["Link"]=tracker,["NoCharacter"]=true});
    Check(html.Contains("联机队员") && html.Contains("联机追踪 · 先找前置") && html.Contains("华丽锁箱")
        && !html.Contains("本局未收集") && !html.Contains("背包未检出") && !html.Contains("当前模式未定位"),"Guest catalog UI");
    var file = Path.Combine(guestFolder.FullName, "target.tsv");
    var ack = Path.Combine(guestFolder.FullName, "status.tsv");
    var count = 0;
    foreach (var target in visitor.Hits.Where(MapLink.GuestTarget))
    {
        tracker.Navigate(visitor,target,false,0);
        var t = File.ReadAllText(file);
        Check(t.StartsWith("RSGG1\t") && !t.Contains("\nzone\t") && t.EndsWith("\nend\n") &&
              System.Text.Encoding.UTF8.GetByteCount(t)<131072 && tracker.Guest && tracker.Id == target.Id &&
              tracker.GuestStages[^1].Hit == target, "Guest request "+target.Title);
        count++;
    }
    var callbacks = 0;
    tracker.PickedUp += _ => callbacks++;
    tracker.Navigate(visitor,gear,false,-1);
    var data=File.ReadAllLines(file);
    Check(tracker.GuestStages.Select(n=>n.Hit.Title).SequenceEqual(["华丽锁箱","红鹿魔符","腐烂的塞恩果实","鬼魅甲壳"])
        && data.Any(l=>l.Contains("Quest_Item_OrnateLockbox\t") && l.Contains("红寡妇王庭")) &&
        !data.Any(l=>l.Contains("Quest_Item_OrnateLockbox_Key")), "Intact guest lockbox");
    Check(data.Any(x=>x.StartsWith("node\t2\t") && x.Contains("红王座")), "Guest turn-in area missing");
    var stamp = data[0];
    File.WriteAllText(ack,stamp.Replace("RSGG1","RSG1")+"\tcollected\n");
    tracker.Poll();
    Check(tracker.Active && callbacks==0, "Host reply leaked to guest");
    File.WriteAllText(ack,stamp+"\titem\t1\n");
    tracker.Poll();
    Check(tracker.GuestStep==1 && tracker.Title=="华丽锁箱 → 鬼魅甲壳", "Guest active target feedback");
    tracker.SelectGuestStep(3);
    Check(File.ReadLines(file).Skip(1).First()=="follow\t3" && tracker.GuestStep==0, "Manual override and session rotation");
    File.WriteAllText(ack,stamp+"\tacquired\t4\n");
    tracker.Poll();
    Check(tracker.Active, "Previous room cannot complete a new request");
    tracker.SelectGuestStep(0);
    File.WriteAllText(ack,File.ReadLines(file).First()+"\tacquired\t4\n");
    tracker.Poll();
    Check(!tracker.Active && callbacks==0 && !File.Exists(file), "Guest confirmation must not touch local pickup state");
    tracker.Navigate(visitor,gear,false,0);
    tracker.Refresh(catalog,false,0);
    Check(!tracker.Active && !File.Exists(file),"Leaving guest mode must cancel");
    tracker.Start(visitor,gear,false,0);
    Check(tracker.GuestChoice==tracker.GuestStages.Count,"Explicit direct target");
    tracker.Refresh(visitor,false,1);
    Check(!tracker.Active,"Changing character must cancel guest tracking");
    Console.WriteLine($"Guest catalog, {count} target packets, override, local save and session isolation OK.");
}
finally { guestFolder.Delete(true); }
var boxCard = await Render<TrailGuide>(new(){ ["Index"] = catalog, ["Query"] = "华丽锁箱", ["NoCharacter"] = true });
Check(boxCard.Contains("前置道具") && boxCard.Contains("红鹿魔符") && boxCard.Contains("假墙") &&
    !boxCard.Contains("先导航到"), "Searchable offline quest card");
Check(offline.Contains("图鉴资料") && offline.Contains("终点站") && offline.Contains("沉睡的涅鲁德设施"), "Offline guidance");
Check(!offline.Contains("tieba.baidu") && !offline.Contains("原帖"), "Unexpected external post");
Check(!offline.Contains("在游戏地图追踪"), "No tracking on offline catalog");
var puzzles = catalog.Search("", "puzzles").ToArray();
Check(puzzles.Length == 32 && puzzles.DistinctBy(p => p.Id).Count() == puzzles.Length, "Missing or duplicated puzzle");
Check(catalog.Search("解密", "missing").Count(h => h.Puzzle != null) == puzzles.Length, "Alias for puzzle search");
Check(catalog.Search("预兆教堂", "puzzles").Count() == 3, "All three shadow puzzles");
Check(catalog.Search("下水道保险箱", "puzzles").Single().Puzzle?.Id == "safe", "Puzzle search");
Check(catalog.Search("石匠之负担", "puzzles").Single().Puzzle?.Id == "mason", "Search by reward");
var offlineSteps = Directory.CreateTempSubdirectory("RsgTips");
try
{
    var sender = new MapLink(offlineSteps.FullName);
    foreach (var hit in puzzles)
    {
        var card = hit.Puzzle!;
        Check(card.Steps.Length > 1 && card.Steps.All(s => s.Short.Length <= 13 && s.Instruction.Length >= 9), "Invalid hint: " + card.Id);
        Check(card.Rewards.All(k => all.Any(a => a.Item?.RawName == k)), "Unknown reward: " + card.Id);
        var panel = await Render<PuzzlePanel>(new() { ["Card"] = card, ["CanTrack"] = true });
        Check(panel.Contains("F8") && panel.Contains(card.Steps.Last().Short), "Missing answer for " + card.Id);
        sender.Start(catalog, hit, false, 0);
        sender.Refresh(catalog, false, 0);
        var file = Path.Combine(offlineSteps.FullName, "target.tsv");
        var rows = File.ReadAllLines(file);
        Check(sender.Active && rows.Count(s => s.StartsWith("hint\t")) == card.Steps.Length &&
            !rows.Any(s => s.StartsWith("zone\t")), "Hint-only request cannot set a marker");
        sender.Stop();
        Check(!File.Exists(file), "Clear offline hint");
    }
}
finally { offlineSteps.Delete(true); }
Check(PuzzleTools.SafeCode([3,5,0,1]) == "3581" && PuzzleTools.SafeCode([1,3,5,1]).Contains("重复"), "Safe puzzle");
for (int n = 3; n <= 8; n++)
foreach (var goal in new[] {false,true})
{
    var best = new Dictionary<int,int>();
    var mask = (1 << n)-1;
    for (int shots = 0; shots <= mask; shots++)
    {
        int before = ((goal ? mask : 0) ^ shots ^ (shots<<1) ^ (shots>>1)) & mask;
        best[before] = Math.Min(best.GetValueOrDefault(before, n+1), System.Numerics.BitOperations.PopCount((uint)shots));
    }
    for (int colors = 0; colors <= mask; colors++)
    {
        var seq = PuzzleTools.Shots(Enumerable.Range(0,n).Select(i => ((colors>>i)&1)!=0).ToArray(), goal);
        Check((seq?.Length ?? -1)==best.GetValueOrDefault(colors,-1), "Wrong shot count");
        if (seq == null) continue;
        int state=colors;
        foreach (int shot in seq) state ^= (7 << (shot-1))>>1;
        Check((state & mask) == (goal ? mask : 0), "Torch solver");
    }
}
Console.WriteLine("32 puzzle cards, hints, safe and 1008 torch patterns OK.");
Console.WriteLine("Directed routes, landmarks, disconnected zones and 21 offline maps OK.");

var cases = 0;
foreach (var (w, h) in new[] { (800, 600), (1024, 768), (1280, 720), (1366, 768), (1920, 1080), (2560, 1440), (3840, 2160) })
foreach (double dpi in new[] { 1, 1.25, 1.5, 1.75, 2 })
foreach (var stored in new[] { (0, 0), (640, 400), (3000, 1800) })
{
    double width = w / dpi, height = (h - 48) / dpi;
    var size = WindowSizing.Fit(width, height, stored.Item1, stored.Item2);
    Check(size.Width <= width && size.Height <= height && size.Width > 0 && size.Height > 0, "Outside work area");
    cases++;
}
Check(WindowSizing.Fit(1600, 960, 920, 575) == (920, 575), "Should retain saved size");
Console.WriteLine($"Window sizing: {cases} cases OK.");

// Only use an optional local COPY; never publish player data or identifiers.
if (args.Length > 0)
{
    var save = new RemnantSave(Path.GetFullPath(args[0]));
    save.UpdateCharacters();
    Check(save.Characters.Count > 0, "No character in supplied sample");
    foreach (var character in save.Characters)
    foreach (var adventure in new[] { false, true })
    {
        var index = new GuideIndex(character, adventure);
        var roll = index.Map;
        var guestIndex = new GuideIndex(character, adventure, guest:true);
        Check(guestIndex.Map.Zones.Count==0 && guestIndex.Hits.All(h=>h.Zone==null && h.QuestState==QuestStatus.Unknown) &&
            guestIndex.Search("", "quest").All(h=>h.Missing), "Local map/quest state leaked into another host's game");
        if (index.Hits.FirstOrDefault(h => h.Item?.RawName=="MetaGem_GhostShell" && h.Missing) is { } shell &&
            index.Plan(shell)?.Next is { Id: "Q:OrnateLockbox" } lockbox)
        {
            var tempRoute = Directory.CreateTempSubdirectory("RsgQuestTest");
            try
            {
                var bridge = new MapLink(tempRoute.FullName);
                var pending = new LivePickups();
                var current = new GuideIndex(character, adventure);
                bridge.PickedUp += id =>
                {
                    Check(pending.Record(character.WorldIndex, adventure, current.Hits.Single(h => h.Id == id)), "Pending quest pickup");
                    current = new GuideIndex(character, adventure);
                    pending.Apply(character, current, adventure);
                };
                bridge.ContinueTo += id => bridge.Navigate(current, current.Hits.Single(h=>h.Id==id), adventure, 0);
                var view = await Render<TrailGuide>(new(){["Index"]=index, ["Query"]=shell.Title, ["Link"]=bridge});
                Check(view.Contains("先导航到华丽锁箱") && view.Contains("腐烂的塞恩果实"), "Prerequisite navigation UI");
                bridge.Navigate(current, current.Hits.Single(h=>h.Id==shell.Id), adventure, 0);
                var file = Path.Combine(tempRoute.FullName,"target.tsv");
                var ack = Path.Combine(tempRoute.FullName,"status.tsv");
                var request = File.ReadAllLines(file);
                Check(bridge.GoalId==shell.Id && bridge.Id==lockbox.Id && request[1].Contains("\tQuest_Item_OrnateLockbox\t") &&
                    request[2].Contains("勿开箱"), "Lockbox class and keep-closed hint");
                Check(request.Any(r => r.StartsWith("quest\t鬼魅甲壳\t拾取\t")), "MMO quest header for Ghost Shell");
                Check(request.Any(r => r.StartsWith("warn\t") && r.Contains("不开箱")), "MMO missable branch warning");
                Check(request.Count(r => r.StartsWith("stage\t")) == 4 &&
                    request.Any(r => r.StartsWith("stage\tactive\t1\t") && r.Contains("华丽锁箱")) &&
                    request.Any(r => r.StartsWith("stage\ttodo\t2\t") && r.Contains("红鹿魔符")) &&
                    request.Any(r => r.StartsWith("stage\ttodo\t3\t") && r.Contains("腐烂的塞恩果实")) &&
                    request.Any(r => r.StartsWith("stage\ttodo\t4\t") && r.Contains("鬼魅甲壳")), "MMO 4-stage Ghost Shell chain");
                File.WriteAllText(ack,request[0]+"\tcollected\n");
                bridge.Poll();
                Check(bridge.Title=="红鹿魔符 → 鬼魅甲壳", "Continue after picking up the lockbox");
                bridge.Poll();
                Check(bridge.Title=="红鹿魔符 → 鬼魅甲壳", "Old ACK must not skip turn-in");
                var amulet = current.Hits.FindIndex(h => h.Id==bridge.Id);
                current.Hits[amulet] = current.Hits[amulet] with { Missing=false };
                bridge.Refresh(current,adventure,0);
                Check(bridge.Id=="Q:RottenFruit" && File.ReadLines(file).Skip(1).First().Contains("Quest_Item_RottenFruit"),
                    "Continue after inventory confirms the amulet");
                bridge.Refresh(current,!adventure,0);
                Check(!bridge.Active && !File.Exists(file), "Never continue a quest in another mode");
                Console.WriteLine("Lockbox pickup, NPC hand-in and automatic redirection to the fruit OK.");
            }
            finally { tempRoute.Delete(true); }
        }
        if (index.Hits.FirstOrDefault(MapLink.CanRoute) is { } destination)
        {
            var box = Directory.CreateTempSubdirectory("RsgLinkLive");
            try
            {
                var tracking = new MapLink(box.FullName);
                tracking.Start(index, destination, adventure, 0);
                var file = Path.Combine(box.FullName, "target.tsv");
                var rows = File.ReadAllLines(file);
                Check(tracking.Active && rows[^1] == "end" && rows[0].StartsWith("RSG1\t"), "Tracking start");
                var session = rows[0].Split('\t')[2];
                var ack = Path.Combine(box.FullName, "status.tsv");
                if (index.Hits.FirstOrDefault(h => h.Item != null && h.Missing && MapLink.CanRoute(h)) is { } missing)
                {
                    var receiver = new MapLink(box.FullName);
                    var live = new LivePickups();
                    var count = 0;
                    receiver.PickedUp += id =>
                    {
                        count++;
                        Check(live.Record(character.WorldIndex, adventure, index.Hits.Single(h => h.Id == id)), "Pending pickup");
                    };
                    tracking.Stop();
                    receiver.Start(index, missing, adventure, 0);
                    var activeSession = File.ReadLines(file).First().Split('\t')[2];
                    File.WriteAllText(ack, $"RSG1\t{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\t{session}\tcollected\n");
                    receiver.Poll();
                    Check(count == 0 && receiver.Active && File.Exists(file), "Old pickup notice cannot clear the next target");
                    File.WriteAllText(ack, $"RSG1\t{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\t{activeSession}\tcollected\n");
                    receiver.Poll();
                    receiver.Poll();
                    Check(count == 1 && !receiver.Active && !File.Exists(file) && receiver.Status=="", "Pickup must clear the request and indicator once");
                    for (int reload = 0; reload < 2; reload++)
                    {
                        var preview = new GuideIndex(character, adventure);
                        live.Apply(character, preview, adventure);
                        Check(!preview.Search("", "missing").Any(h => h.Id == missing.Id) &&
                              preview.Hits.Single(h => h.Id == missing.Id).PickupPending &&
                              preview.Remaining < index.Remaining, "Hide pickups while the saved profile lags");
                    }
                    Check(!live.IsPending(character.WorldIndex + 1, adventure, missing.Item!, missing.Encounter), "Pickup leaked to another slot");
                    live.Clear();
                    var reset = new GuideIndex(character, adventure);
                    live.Apply(character, reset, adventure);
                    Check(reset.Search("", "missing").Any(h => h.Id == missing.Id), "Restore must release the pending state without editing inventory");
                    Console.WriteLine("Pickup before autosave, repeated refresh and restore OK.");
                    receiver.Start(index, missing, adventure, 0);
                    var slot = index.Hits.IndexOf(missing);
                    index.Hits[slot] = missing with { Missing=false };
                    receiver.Refresh(index, adventure, 0);
                    index.Hits[slot] = missing;
                    Check(!receiver.Active && !File.Exists(file), "Pickup confirmed by inventory must clear tracking");
                    tracking.Start(index, destination, adventure, 0);
                    session = File.ReadLines(file).First().Split('\t')[2];
                }
                File.WriteAllText(ack, $"RSG1\t{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\t{session}\titem_partial\n");
                tracking.Refresh(index, adventure, 0);
                Check(tracking.Status.Contains("蓝线"), "Plugin reply");
                File.WriteAllText(ack, $"RSG1\t0\t{session}\titem\n");
                tracking.Pulse();
                Check(tracking.Status.Contains("等待"), "Ignore stale reply");
                tracking.Refresh(index, !adventure, 0);
                Check(!File.Exists(file) && !tracking.Active, "Mode change stops tracking");
                tracking.Start(index, destination, adventure, 0);
                tracking.Refresh(index, adventure, 1);
                Check(!File.Exists(file) && !tracking.Active, "Character change stops tracking");
                tracking.Start(index, destination, adventure, 0);
                tracking.Refresh(catalog, adventure, 0);
                Check(!File.Exists(file) && !tracking.Active, "Disappeared target stops tracking");
                var visible = await Render<TrailGuide>(new() { ["Index"] = index, ["Query"] = destination.Title, ["Link"] = tracking });
                Check(visible.Contains("在游戏地图追踪"), "Missing map tracking button");
                var backup = await Render<TrailGuide>(new() { ["Index"] = index, ["Query"] = destination.Title });
                Check(!backup.Contains("在游戏地图追踪"), "Backup tracking must stay off");
                Console.WriteLine("MapLink live request, reply, mode, character and restore isolation OK.");
            }
            finally { box.Delete(true); }
        }
        Check(index.Search("", "items").Count(h => h.Item!.RawName is not ("TraitBook" or "Simulacrum")) == 706, "Catalog changed by roll");
        foreach (var zone in roll.Zones)
        {
            var path = roll.Route(zone);
            if (path.Count > 0) Check(path.Last().Zone == zone, "Route endpoint mismatch");
        }
        foreach (var hit in index.Hits)
        {
            if (GuideAtlas.Suggest(index, hit) is int id)
                Check(GuideAtlas.Sheets.Any(s => s.Id == id), "Bad preview ID");
            if (hit.Zone == null) continue;
            if (hit.Item?.RawName == "Weapon_Sparkfire")
            {
                Check(GuideIndex.ZoneName(hit.Zone) == "秘密灯塔", "Wrong lighthouse");
                var guideHtml = await Render<TrailGuide>(new() { ["Index"] = index, ["Query"] = "星火霰弹枪" });
                Check(guideHtml.Contains("秘密灯塔") && guideHtml.Contains("翻转钥匙"), "Lamp instructions");
                if (roll.Find("ForlornCoast") != null)
                    Check(guideHtml.Contains("img/atlas/03.png"), "Coast map not embedded");
                Console.WriteLine("Lamp route: " + string.Join(" > ", roll.Route(hit.Zone).Select(s => GuideIndex.ZoneName(s.Zone))));
                Console.WriteLine("Entrance: " + index.EntranceTip(hit.Zone));
            }
        }
        Console.WriteLine($"{(adventure ? "Adventure" : "Campaign")}: {roll.Zones.Count} zones, " +
            $"{roll.Zones.Sum(z => roll.Neighbors(z).Count())} exits, {roll.Zones.Sum(z => z.VisitedStones.Count)} stones, " +
            $"{index.Hits.Count(h => !h.CatalogOnly)} indexed entries.");
    }
}

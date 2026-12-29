using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RemnantSaveGuardian.Saves;

namespace RemnantSaveGuardian.Services;

/// <summary>A short-lived local request for the in-game map. No save path, profile or player identifier.</summary>
public sealed partial class MapLink
{
    private readonly string folder;
    private string Request => Path.Combine(folder, "target.tsv");
    private string session = "";
    private string payload = "";
    private int? seed;
    private bool adventure;
    private int character;
    private bool wasMissing;
    private string? zoneKey;
    public string? Id { get; private set; }
    public string? GoalId { get; private set; }
    private string? goalNote;
    private int? goalSeed;
    private string? goalZone;
    public event Action<string>? ContinueTo;
    public string Title { get; private set; } = "";
    public string Status { get; private set; } = "";
    public bool Active => Id != null;
    public event Action<string>? PickedUp;
    private long lastWrite;

    public MapLink(string? directory = null) => folder = directory ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RemnantSaveGuardian", "MapLink");

    public static bool CanRoute(GuideIndex.Hit hit) =>
        hit.Zone is { Seed: not null, NameId: { Length: > 0 } key } && key != "None";
    public static bool Supported(GuideIndex.Hit hit) =>
        (CanRoute(hit) && (hit.Quest == null || hit.Missing)) || hit.Puzzle != null;

    private static string Field(string? v) => (v ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    private static string Cap(string? v, int maxChars)
    {
        var s = Field(v);
        return s.Length <= maxChars ? s : s[..(maxChars - 1)] + "…";
    }

    private static string PlaceOf(GuideIndex.Hit hit) =>
        hit.Zone != null ? GuideIndex.ZoneName(hit.Zone)
        : hit.Quest?.Place ?? hit.Puzzle?.Place
        ?? (hit.Item?.RawName == "MetaGem_GhostShell" ? "任务背包" : hit.Subtitle);

    private static string InferVerb(GuideIndex.Hit hit)
    {
        if (hit.Puzzle != null) return "解谜";
        if (hit.Quest is { Interaction: true } iq)
        {
            if (iq.Hint.Contains("背包") || iq.Hint.Contains("检查")) return "背包";
            if (iq.Hint.Contains("交谈") || iq.Hint.Contains("对话") || iq.Hint.Contains("答应") || iq.Hint.Contains("放过")) return "对话";
            return "交互";
        }
        if (hit.Quest != null) return "拾取";
        if (hit.Item is { } item)
        {
            if (item.RawName == "Amulet_RedDoeSigil") return "对话";
            if (item.RawName == "MetaGem_GhostShell") return "背包";
            if (PuzzleBook.ForItem(item.RawName) != null) return "解谜";
            var notes = item.ItemNotes ?? "";
            if ((notes.Contains("背包") || notes.Contains("检查")) &&
                (notes.Contains("旋转") || notes.Contains("互动") || notes.Contains("打开") || notes.Contains("吃")))
                return "背包";
            if (notes.Contains("交给") || notes.Contains("交谈") || notes.Contains("对话") ||
                notes.Contains("找火花") || notes.Contains("找尼姆埃") || notes.Contains("找叨沃") ||
                notes.Contains("购买") || notes.Contains("商店"))
                return "对话";
            if (notes.Contains("戴上") || notes.Contains("装备") || notes.Contains("穿齐")) return "佩戴";
            if (notes.Contains("击败") || notes.Contains("击杀") || notes.Contains("首领") || notes.Contains("畸变怪")) return "击杀";
            return "拾取";
        }
        return "前往";
    }

    private static List<PuzzleStep> SplitTextToSteps(string fallbackShort, string? raw)
    {
        var steps = new List<PuzzleStep>();
        if (string.IsNullOrWhiteSpace(raw)) return steps;
        var pieces = raw.Split(['。', '；', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
        if (pieces.Count == 0) return steps;
        var merged = new List<string>();
        foreach (var piece in pieces)
        {
            if (merged.Count > 0 && piece.Length <= 10) merged[^1] = merged[^1] + "，" + piece;
            else merged.Add(piece);
        }
        foreach (var line in merged.Take(6))
        {
            var full = line.EndsWith('。') || line.EndsWith('！') || line.EndsWith('？') ? line : line + "。";
            var brief = line.Length <= 14 ? line : line[..14].TrimEnd('，', '、', '：') + "…";
            steps.Add(new PuzzleStep(merged.Count == 1 && fallbackShort.Length <= 14 ? fallbackShort : brief, full));
        }
        return steps;
    }

    private static string BuildActionSummary(GuideIndex.Hit hit, GuideIndex.Hit? goal, string? purpose, string verb)
    {
        string place = PlaceOf(hit);
        if (hit.Item?.RawName == "Amulet_RedDoeSigil")
            return "在「红王座」与女皇交谈，交出完整的「华丽锁箱」换取「红鹿魔符」（切勿开箱）";
        if (hit.Item?.RawName == "MetaGem_GhostShell")
            return "打开任务背包旋转检查「腐烂的塞恩果实」并互动，取得「鬼魅甲壳」";
        if (hit.Quest is { } obj)
        {
            bool intact = obj.Key == "OrnateLockbox" && purpose?.Contains("不开箱") == true;
            return intact
                ? $"在「{place}」{verb}「{obj.Name}」（切勿用钥匙开箱，拿到后直接交女皇）"
                : $"在「{place}」{verb}「{obj.Name}」" + (goal != null && goal.Id != hit.Id ? $"（用于获取「{goal.Title}」）" : "");
        }
        if (hit.Puzzle is { } p) return $"在「{place}」完成解谜「{p.Title}」";
        return $"在「{place}」{verb}「{hit.Title}」";
    }

    private static List<string> ExtractWarnings(GuideIndex.Hit hit, GuideIndex.Hit? goal, string? purpose, GuideIndex.PrerequisitePlan? plan)
    {
        var list = new List<string>();
        void AddWarn(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var clean = text.Trim();
            if (clean.Length > 0 && !list.Any(x => x.Contains(clean, StringComparison.Ordinal) || clean.Contains(x, StringComparison.Ordinal)))
                list.Add(clean);
        }
        static void ScanCautionSentences(string? text, Action<string> emit)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string[] cues = ["不开箱", "不要", "勿", "别", "互斥", "只能用一次", "会消耗", "放弃", "无法", "会失去"];
            foreach (var part in text.Split(['。', '；', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var s = part.Trim();
                if (s.Length >= 4 && cues.Any(c => s.Contains(c, StringComparison.Ordinal)))
                    emit(s.EndsWith('。') || s.EndsWith('！') ? s : s + "。");
            }
        }
        if (goal != null) AddWarn(GuideIndex.Avoid(GuideIndex.KeyOf(goal)));
        AddWarn(GuideIndex.Avoid(GuideIndex.KeyOf(hit)));
        ScanCautionSentences(purpose, AddWarn);
        ScanCautionSentences(plan?.Note, AddWarn);
        ScanCautionSentences(hit.Quest?.Hint, AddWarn);
        return list.Take(2).ToList();
    }

    // Send a next hop for each possible live zone. The checkpoint can be several maps behind the player.
    public static string Describe(ZoneMap map, GuideIndex.Hit hit, bool isAdventure, string? purpose = null,
        GuideIndex? index = null, GuideIndex.Hit? goal = null)
    {
        if (!Supported(hit) || (CanRoute(hit) && !map.Zones.Contains(hit.Zone!)))
            throw new ArgumentException("只能追踪当前世界内的目标。");
        var text = new StringBuilder();
        void Row(params string?[] parts) => text.AppendJoin('\t', parts.Select(Field)).Append('\n');
        var puzzle = hit.Puzzle ?? (hit.Item is { } reward ? PuzzleBook.ForItem(reward.RawName) : null);
        var finalGoal = goal ?? hit;
        var plan = index?.Plan(finalGoal);
        bool keepIntact = hit.Quest?.Key == "OrnateLockbox" && purpose?.Contains("不开箱") == true;

        void WriteSteps()
        {
            if (hit.Quest is { } obj)
            {
                var steps = obj.Steps != null
                    ? obj.Steps.ToList()
                    : SplitTextToSteps("找" + obj.Name, obj.Hint);
                if (steps.Count == 0) steps.Add(new PuzzleStep("找" + obj.Name, obj.Hint));
                foreach (var s in steps)
                {
                    Row("hint", Cap(keepIntact ? "勿开箱 · " + s.Short : s.Short, 36), Cap(s.Instruction, 155));
                }
                if (purpose != null) Row("hint", "拿到后怎么做", Cap(purpose, 155));
                return;
            }
            if (hit.Item?.RawName == "Amulet_RedDoeSigil")
            {
                Row("hint", "把未开锁箱交给女皇", "前往红王座与女皇对话，交出完整的华丽锁箱。不要用钥匙打开。拿到红鹿魔符后，等游戏存档更新背包。");
                return;
            }
            if (hit.Item?.RawName == "MetaGem_GhostShell")
            {
                Row("hint", "检查果实并互动", "在任务背包里找到腐烂的塞恩果实，旋转检查到可互动点并触发，即可取得鬼魅甲壳。");
                return;
            }
            if (puzzle != null)
            {
                foreach (var step in puzzle.Steps) Row("hint", Cap(step.Short, 36), Cap(step.Instruction, 155));
                return;
            }
            if (hit.Item is { ItemNotes.Length: > 0 } item)
            {
                foreach (var step in SplitTextToSteps("获取步骤", item.ItemNotes))
                    Row("hint", Cap(step.Short, 36), Cap(step.Instruction, 155));
            }
        }

        void WriteMmoMetadata()
        {
            var verb = InferVerb(hit);
            var summary = BuildActionSummary(hit, goal, purpose, verb);
            Row("quest", Cap(finalGoal.Title, 55), Cap(verb, 12), Cap(summary, 150));
            foreach (var w in ExtractWarnings(hit, goal, purpose, plan))
                Row("warn", Cap(w, 110));
            if (plan is { Steps.Count: > 0 })
            {
                bool intactChain = GuideIndex.KeyOf(finalGoal) is "Amulet_RedDoeSigil" or "MetaGem_GhostShell"
                    or "RottenFruit" or "Amulet_CervineKeepsake" or "Amulet_OrnateAmulet" or "Weapon_Redeemer";
                static bool IsDone(GuideIndex.Hit s) => (!s.Missing && s.QuestState != QuestStatus.Gone) || s.PickupPending;
                var allSteps = plan.Steps;
                if (allSteps.Count <= 7)
                {
                    for (int i = 0; i < allSteps.Count; i++)
                    {
                        var s = allSteps[i];
                        var state = s.Id == hit.Id ? "active" : IsDone(s) ? "done" : "todo";
                        var label = s.Quest?.Key == "OrnateLockbox" && intactChain
                            ? $"{InferVerb(s)}「{s.Title}」（勿开箱）"
                            : s.Item?.RawName == "Amulet_RedDoeSigil"
                            ? $"交完整锁箱换「{s.Title}」"
                            : $"{InferVerb(s)}「{s.Title}」";
                        Row("stage", state, (i + 1).ToString(), Cap(label, 60), Cap(PlaceOf(s), 40));
                    }
                    var finalState = finalGoal.Id == hit.Id ? "active" : !finalGoal.Missing ? "done" : "todo";
                    Row("stage", finalState, (allSteps.Count + 1).ToString(), Cap($"{InferVerb(finalGoal)} → 「{finalGoal.Title}」", 60), Cap(PlaceOf(finalGoal), 40));
                }
                else
                {
                    int doneCount = allSteps.Count(IsDone);
                    if (doneCount > 0)
                        Row("stage", "done", "✓", $"已收集 {doneCount}/{allSteps.Count} 件前置", "背包");
                    var remaining = allSteps.Where(s => !IsDone(s) || s.Id == hit.Id).ToList();
                    var ordered = remaining.OrderByDescending(s => s.Id == hit.Id).Take(5).ToList();
                    for (int i = 0; i < ordered.Count; i++)
                    {
                        var s = ordered[i];
                        var state = s.Id == hit.Id ? "active" : "todo";
                        Row("stage", state, (i + 1).ToString(), Cap($"{InferVerb(s)}「{s.Title}」", 60), Cap(PlaceOf(s), 40));
                    }
                    if (remaining.Count > ordered.Count)
                        Row("stage", "todo", "…", $"其余 {remaining.Count - ordered.Count} 件前置见管理器", "前置清单");
                    var finalState = finalGoal.Id == hit.Id ? "active" : !finalGoal.Missing ? "done" : "todo";
                    Row("stage", finalState, "★", Cap($"{InferVerb(finalGoal)} → 「{finalGoal.Title}」", 60), Cap(PlaceOf(finalGoal), 40));
                }
            }
            if (index != null && CanRoute(hit) && index.EntranceTip(hit.Zone!) is { Length: > 0 } tip)
                Row("entrance", Cap(tip, 130));
        }

        if (!CanRoute(hit))
        {
            Row("target", "0", "", hit.Title, puzzle!.Place, "仅提示", "", puzzle.Hint);
            WriteSteps();
            WriteMmoMetadata();
            return text.Append("end\n").ToString();
        }
        var goalZoneObj = hit.Zone!;
        var route = map.Route(goalZoneObj);
        string start = route.FirstOrDefault()?.Zone is { } origin
            ? origin.VisitedStones.Count > 0 ? GuideIndex.Label(origin.VisitedStones[0]) : GuideIndex.ZoneName(origin)
            : GuideIndex.ZoneName(goalZoneObj);
        var item = hit.Quest is { Interaction: true } ? "" : hit.Quest is { } pickup
            ? pickup.Classes.FirstOrDefault(k => map.Spawns(k).Any(x => x.State == LootState.InWorld)) ?? pickup.Class
            : hit.Item?.RawName switch
        {
            "TraitBook" => "Material_TomeOfKnowledge",
            "Simulacrum" => "Material_Simulacrum",
            var raw => raw ?? ""
        };
        Row("target", goalZoneObj.Id.ToString(), item, hit.Title, GuideIndex.ZoneName(goalZoneObj),
            isAdventure ? "冒险" : "战役", start, hit.Quest?.Hint ?? hit.Item?.ItemNotes ?? puzzle?.Hint ?? hit.Subtitle);
        WriteSteps();
        WriteMmoMetadata();
        foreach (var zone in map.Zones.Where(z => z.Seed.HasValue && !string.IsNullOrEmpty(z.NameId)))
        {
            var steps = map.Route(goalZoneObj, zone);
            var next = steps.Skip(1).FirstOrDefault();
            Row("zone", zone.Id.ToString(), zone.NameId, zone.Seed.ToString(), GuideIndex.ZoneName(zone),
                next?.Via?.Door, next?.Zone.Id.ToString(), next?.Zone.NameId,
                next == null ? "" : GuideIndex.ZoneName(next.Zone),
                next?.Via == null ? "" : next.Via.MainPath ? "主线" : next.Via.SideDungeon ? "支线" : "过图",
                string.Join(" → ", steps.Select(s => GuideIndex.ZoneName(s.Zone))));
        }
        return text.Append("end\n").ToString();
    }

    public void Navigate(GuideIndex index, GuideIndex.Hit goal, bool isAdventure, int characterIndex)
    {
        if (index.Guest) { StartGuest(index, goal, characterIndex, true); return; }
        if (characterIndex < 0 || !index.Hits.Contains(goal)) return;
        var plan = index.Plan(goal);
        if (plan?.Blocked is { } reason) { Stop(reason); return; }
        var target = plan?.Next ?? goal;
        if (!Supported(target))
        {
            Stop(plan?.Complete == true ? $"下一步 · {goal.Title}　{plan.Note}" : "当前存档没有可定位的目标。");
            return;
        }
        var note = target.Quest?.Key == "OrnateLockbox" && GuideIndex.KeyOf(goal) is "Amulet_RedDoeSigil" or "MetaGem_GhostShell" or "RottenFruit"
            or "Amulet_CervineKeepsake" ? "不开箱，直接回红王座交给女皇，领取红鹿魔符。" :
            target.Quest?.Key == "OrnateLockbox" && GuideIndex.KeyOf(goal) is "Amulet_OrnateAmulet" or "Weapon_Redeemer"
            ? "不开箱，带完整锁箱和 50 个远古合金去 13 号实验区找火花。" : plan?.Note;
        Start(index, target, isAdventure, characterIndex, target == goal ? null : goal, note);
    }

    public void Start(GuideIndex index, GuideIndex.Hit hit, bool isAdventure, int characterIndex,
        GuideIndex.Hit? goal = null, string? note = null)
    {
        if (index.Guest) { StartGuest(index, hit, characterIndex, false); return; }
        if (characterIndex < 0 || !index.Hits.Contains(hit) || !Supported(hit)) return;
        var next = Describe(index.Map, hit, isAdventure, note, index, goal);
        if (Active) Stop();
        session = Guid.NewGuid().ToString("N");
        payload = next;
        seed = hit.Zone?.Seed;
        zoneKey = hit.Zone?.NameId;
        wasMissing = (hit.Item != null || hit.Quest != null) && hit.Missing;
        character = characterIndex;
        adventure = isAdventure;
        Id = hit.Id;
        GoalId = goal?.Id;
        goalSeed = goal?.Zone?.Seed;
        goalZone = goal?.Zone?.NameId;
        goalNote = note;
        Title = goal == null ? hit.Title : $"{hit.Title} → {goal.Title}";
        Pulse();
    }

    public void Refresh(GuideIndex? index, bool isAdventure, int characterIndex)
    {
        if (!Active) return;
        if (Guest || index?.Guest == true)
        {
            if (!Guest || index?.Guest != true || characterIndex != character || !index.Hits.Any(h => h.Id == Id))
                Stop("已切换角色或世界模式，追踪已停止。");
            else Pulse();
            return;
        }
        var hit = index?.Hits.FirstOrDefault(h => h.Id == Id);
        GuideIndex.Hit? goal = null;
        if (GoalId is string goalId)
        {
            goal = index?.Hits.FirstOrDefault(h => h.Id == goalId);
            if (characterIndex != character || adventure != isAdventure || hit == null ||
                hit.Zone?.Seed != seed || hit.Zone?.NameId != zoneKey || goal == null ||
                goal.Zone?.Seed != goalSeed || goal.Zone?.NameId != goalZone)
            {
                Stop("角色、模式或本局目标已变化，已停止追踪。");
                return;
            }
            if (!goal.Missing) { Stop(); return; }
            if (index!.Plan(goal)?.Next?.Id != Id)
            {
                Navigate(index, goal, adventure, characterIndex);
                return;
            }
        }
        if (characterIndex == character && adventure == isAdventure && wasMissing &&
            (hit == null || !hit.Missing))
        {
            Stop();
            return;
        }
        if (characterIndex != character || adventure != isAdventure || hit == null ||
            hit.Zone?.Seed != seed || hit.Zone?.NameId != zoneKey)
        {
            Stop("角色、模式或本局目标已变化，已停止追踪。");
            return;
        }
        payload = Describe(index!.Map, hit, adventure, goalNote, index, goal);
        Pulse();
    }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // Replace whole snapshots. A crashed/closed manager cannot leave a permanent stale marker.
    public void Poll()
    {
        if (!Active) return;
        if (Now - lastWrite >= 3) Pulse();
        else AcceptReply();
    }

    private void AcceptReply()
    {
        if (Id is not { } id) return;
        var status = ReadStatus();
        if (status != null) { Status = status; return; }
        var goal = GoalId;
        Stop();
        PickedUp?.Invoke(id);
        if (goal != null && !Active) ContinueTo?.Invoke(goal);
    }

    public void Pulse()
    {
        if (!Active) return;
        try
        {
            Directory.CreateDirectory(folder);
            var temp = Path.Combine(folder, session + ".tmp");
            try
            {
                File.WriteAllText(temp, $"{(Guest ? "RSGG1" : "RSG1")}\t{Now}\t{session}\n" + payload, new UTF8Encoding(false));
                File.Move(temp, Request, true);
            }
            finally { File.Delete(temp); }
            lastWrite = Now;
            AcceptReply();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "联动文件暂时无法写入，将自动重试。";
        }
    }

    private string? ReadStatus()
    {
        const string waiting = "等待插件连接。请确认已安装同版本的游戏插件，进入世界后查看小地图下方任务栏。";
        try
        {
            var path = Path.Combine(folder, "status.tsv");
            if (!File.Exists(path) || new FileInfo(path).Length > 1024) return waiting;
            var fields = File.ReadAllText(path).Trim().Split('\t');
            if (Guest) return ReadGuestStatus(fields) ?? waiting;
            if (fields.Length != 4 || fields[0] != "RSG1" || fields[2] != session ||
                !long.TryParse(fields[1], out var when) || when < Now - 10 || when > Now + 5) return waiting;
            return fields[3] switch
            {
                "collected" => null,
                "ready" => "游戏已连接，进入世界后查看右上角小地图与任务追踪栏。",
                "puzzle" => "任务指引已同步到小地图下方任务栏。按 F7 收起/展开，按 F8 高亮下一步。",
                "travel" => "请先在世界之石传送到路线起点，任务栏已显示目标与步骤。",
                "world" => "当前世界与追踪目标不符，请检查角色、模式和房主。",
                "door" => "地图已标出下一扇门和蓝线，任务栏显示完整过图路线。",
                "item" => "地图已标出地面物品和蓝线，按 F7 可折叠任务栏。",
                "door_partial" => "已标出出口，蓝线画到梯子或可确认路段。",
                "item_partial" => "已标出物品，蓝线画到梯子或可确认路段。",
                "door_pin" => "已标出下一扇门，请按任务栏指引接近入口。",
                "item_pin" => "已标出物品金标，请按任务栏分步走法绕行或换层。",
                "area" => "已抵达目标区域，请按任务栏明确步骤完成交互或查找。",
                "missing" => "入口尚未加载，任务栏已显示过图顺序与入口提示。",
                "layout" => "已连接，当前地图无法对齐标记，请看任务栏指引。",
                "unsupported" => "插件未找到兼容的地图界面，请检查游戏和插件版本。",
                "error" => "插件运行异常，已暂停标记。请查看 UE4SS.log 中的 RSGMapLink 记录。",
                _ => waiting
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return waiting; }
    }

    public void Stop(string reason = "")
    {
        if (Active)
        {
            try
            {
                if (File.Exists(Request) && File.ReadLines(Request).FirstOrDefault()?.EndsWith("\t" + session, StringComparison.Ordinal) == true)
                    File.Delete(Request);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reason = "已停止发送。旧标记将在 15 秒内自动消失。";
            }
        }
        Id = GoalId = goalZone = goalNote = null;
        guestNodes = null;
        GuestChoice = GuestStep = 0;
        goalSeed = null;
        Title = payload = session = "";
        Status = reason;
    }
}

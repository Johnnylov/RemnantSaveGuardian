using System;
using System.IO;
using System.Linq;
using System.Text;
using RemnantSaveGuardian.Saves;

namespace RemnantSaveGuardian.Services;

/// <summary>A short-lived local request for the in-game map. No save path, profile or player identifier.</summary>
public sealed class MapLink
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
    public string Title { get; private set; } = "";
    public string Status { get; private set; } = "";
    public bool Active => Id != null;
    public event Action<string>? PickedUp;
    private long lastWrite;

    public MapLink(string? directory = null) => folder = directory ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RemnantSaveGuardian", "MapLink");

    public static bool CanRoute(GuideIndex.Hit hit) =>
        hit.Zone is { Seed: not null, NameId: { Length: > 0 } key } && key != "None";
    public static bool Supported(GuideIndex.Hit hit) => CanRoute(hit) || hit.Puzzle != null;

    private static string Field(string? v) => (v ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    // Send a next hop for each possible live zone. The checkpoint can be several maps behind the player.
    public static string Describe(ZoneMap map, GuideIndex.Hit hit, bool isAdventure)
    {
        if (!Supported(hit) || (CanRoute(hit) && !map.Zones.Contains(hit.Zone!)))
            throw new ArgumentException("只能追踪当前世界内的目标。");
        var text = new StringBuilder();
        void Row(params string?[] parts) => text.AppendJoin('\t', parts.Select(Field)).Append('\n');
        var puzzle = hit.Puzzle ?? (hit.Item is { } reward ? PuzzleBook.ForItem(reward.RawName) : null);
        void WriteSteps()
        {
            if (puzzle == null) return;
            foreach (var step in puzzle.Steps) Row("hint", step.Short, step.Instruction);
        }
        if (!CanRoute(hit))
        {
            Row("target", "0", "", hit.Title, puzzle!.Place, "仅提示", "", puzzle.Hint);
            WriteSteps();
            return text.Append("end\n").ToString();
        }
        var goal = hit.Zone!;
        var route = map.Route(goal);
        string start = route.FirstOrDefault()?.Zone is { } origin
            ? origin.VisitedStones.Count > 0 ? GuideIndex.Label(origin.VisitedStones[0]) : GuideIndex.ZoneName(origin)
            : GuideIndex.ZoneName(goal);
        var item = hit.Item?.RawName switch
        {
            "TraitBook" => "Material_TomeOfKnowledge",
            "Simulacrum" => "Material_Simulacrum",
            var raw => raw ?? ""
        };
        Row("target", goal.Id.ToString(), item, hit.Title, GuideIndex.ZoneName(goal),
            isAdventure ? "冒险" : "战役", start, hit.Item?.ItemNotes ?? puzzle?.Hint ?? hit.Subtitle);
        WriteSteps();
        foreach (var zone in map.Zones.Where(z => z.Seed.HasValue && !string.IsNullOrEmpty(z.NameId)))
        {
            var steps = map.Route(goal, zone);
            var next = steps.Skip(1).FirstOrDefault();
            Row("zone", zone.Id.ToString(), zone.NameId, zone.Seed.ToString(), GuideIndex.ZoneName(zone),
                next?.Via?.Door, next?.Zone.Id.ToString(), next?.Zone.NameId,
                next == null ? "" : GuideIndex.ZoneName(next.Zone),
                next?.Via == null ? "" : next.Via.MainPath ? "主线" : next.Via.SideDungeon ? "支线" : "过图",
                string.Join(" → ", steps.Select(s => GuideIndex.ZoneName(s.Zone))));
        }
        return text.Append("end\n").ToString();
    }

    public void Start(GuideIndex index, GuideIndex.Hit hit, bool isAdventure, int characterIndex)
    {
        if (characterIndex < 0 || !index.Hits.Contains(hit) || !Supported(hit)) return;
        var next = Describe(index.Map, hit, isAdventure);
        if (Active) Stop();
        session = Guid.NewGuid().ToString("N");
        payload = next;
        seed = hit.Zone?.Seed;
        zoneKey = hit.Zone?.NameId;
        wasMissing = hit.Item != null && hit.Missing;
        character = characterIndex;
        adventure = isAdventure;
        Id = hit.Id;
        Title = hit.Title;
        Pulse();
    }

    public void Refresh(GuideIndex? index, bool isAdventure, int characterIndex)
    {
        if (!Active) return;
        var hit = index?.Hits.FirstOrDefault(h => h.Id == Id);
        if (characterIndex == character && adventure == isAdventure && wasMissing &&
            (hit == null || hit is { Item: not null, Missing: false }))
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
        payload = Describe(index!.Map, hit, adventure);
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
        Stop();
        PickedUp?.Invoke(id);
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
                File.WriteAllText(temp, $"RSG1\t{Now}\t{session}\n" + payload, new UTF8Encoding(false));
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
        const string waiting = "等待插件连接。请确认已安装同版本的游戏插件，进入世界后查看小地图。";
        try
        {
            var path = Path.Combine(folder, "status.tsv");
            if (!File.Exists(path) || new FileInfo(path).Length > 1024) return waiting;
            var fields = File.ReadAllText(path).Trim().Split('\t');
            if (fields.Length != 4 || fields[0] != "RSG1" || fields[2] != session ||
                !long.TryParse(fields[1], out var when) || when < Now - 10 || when > Now + 5) return waiting;
            return fields[3] switch
            {
                "collected" => null,
                "ready" => "游戏已连接，进入世界后查看右上角小地图。",
                "puzzle" => "解谜提示已同步。在游戏中按 F8 切换步骤。",
                "travel" => "请先传送到路线起点，详情见大地图。",
                "world" => "当前世界与追踪目标不符，请检查角色、模式和房主。",
                "door" => "地图已标出下一扇门和路线。",
                "item" => "地图已标出地面物品和路线。",
                "door_partial" => "已标出出口，蓝线只画到目前能确认的路段。",
                "item_partial" => "已标出物品，蓝线只画到目前能确认的路段。",
                "door_pin" => "已标出下一扇门，暂时没有可验证的步行路线。",
                "item_pin" => "已标出物品，暂时没有可验证的步行路线。",
                "area" => "已抵达目标区域，未找到可定位的地面物品。请看获取提示。",
                "missing" => "未找到已加载的入口，地图上显示过图顺序。",
                "layout" => "已连接，当前地图无法对齐标记。请看过图提示。",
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
        Id = null;
        Title = payload = session = "";
        Status = reason;
    }
}

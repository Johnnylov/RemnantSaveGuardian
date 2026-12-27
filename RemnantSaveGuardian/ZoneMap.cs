using System;
using System.Collections.Generic;
using System.Linq;
using RemnantSaveGuardian.Saves;

namespace RemnantSaveGuardian;

/// <summary>One roll only. No inferred reverse links, shared zone numbers across modes or guessed directions.</summary>
public sealed class ZoneMap
{
    public sealed record Passage(ZoneInfo To, ZoneExit Exit);
    public sealed record Step(ZoneInfo Zone, ZoneExit? Via);

    private readonly Dictionary<int, List<Passage>> exits = new();
    private readonly Dictionary<string, ZoneInfo> named;
    public IReadOnlyList<ZoneInfo> Zones { get; }
    public ZoneInfo? Current { get; }
    public static ZoneMap Empty { get; } = new(Array.Empty<ZoneInfo>(), null);
    public static ZoneMap FromTree(QuestTree? tree) => tree == null ? Empty : new(tree.Zones, tree.LastCheckpointZoneId);

    public ZoneMap(IEnumerable<ZoneInfo> zones, int? current)
    {
        Zones = zones.Where(z => z.Id >= 0 && !string.IsNullOrWhiteSpace(z.Label))
            .GroupBy(z => z.Id).Where(g => g.Count() == 1).Select(g => g.Single()).ToList();
        Current = Zones.FirstOrDefault(z => z.Id == current);
        // DestinationZone stores NameID, not the numeric zone ID or the localized label.
        var byId = Zones.Where(z => !string.IsNullOrWhiteSpace(z.NameId) && z.NameId != "None")
            .GroupBy(z => z.NameId!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single(), StringComparer.OrdinalIgnoreCase);
        named = Zones.GroupBy(z => RemnantWorldEvent.NormalizeZoneName(z.Label!))
            .Where(g => g.Key.Length > 0 && g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        foreach (var zone in Zones)
        {
            exits[zone.Id] = zone.Exits.Where(x => byId.ContainsKey(x.Destination))
                .Select(x => new Passage(byId[x.Destination], x)).Where(p => p.To != zone)
                .OrderByDescending(p => p.Exit.Used).ThenByDescending(p => p.Exit.MainPath)
                .DistinctBy(p => p.To.Id).ToList();
        }
    }

    public IEnumerable<Passage> Neighbors(ZoneInfo zone) =>
        exits.TryGetValue(zone.Id, out var links) ? links : Enumerable.Empty<Passage>();

    public ZoneInfo? Find(string label) => named.GetValueOrDefault(RemnantWorldEvent.NormalizeZoneName(label));

    public ZoneInfo? Locate(RemnantWorldEvent encounter)
    {
        if (encounter.ZoneId is int id)
            return Zones.FirstOrDefault(z => z.Id == id);
        // Companion rows created by the analyzer do not always carry a quest or a zone ID.
        foreach (var label in encounter.Locations.Skip(1).Reverse().Append(encounter.RawName))
            if (Find(label) is { } zone) return zone;
        return null;
    }

    /// <summary>Fewest zone changes from the checkpoint or any stone marked Used. A path is a
    /// structural hint only. Gates and quest requirements are not recorded by these edges.</summary>
    public IReadOnlyList<Step> Route(ZoneInfo goal, ZoneInfo? walkFrom = null)
    {
        var queue = new Queue<ZoneInfo>();
        var visited = new Dictionary<ZoneInfo, (ZoneInfo? Parent, ZoneExit? Via)>();
        void Start(ZoneInfo z)
        {
            if (visited.TryAdd(z, (null, null))) queue.Enqueue(z);
        }
        if (walkFrom != null)
        {
            if (!Zones.Contains(walkFrom)) return Array.Empty<Step>();
            Start(walkFrom);
        }
        else
        {
            if (Current != null) Start(Current);
            foreach (var zone in Zones.Where(z => z.VisitedStones.Count != 0)) Start(zone);
        }
        while (queue.TryDequeue(out var here))
        {
            if (here == goal)
            {
                var path = new List<Step>();
                for (ZoneInfo? z = here; z != null; z = visited[z].Parent)
                    path.Add(new Step(z, visited[z].Via));
                path.Reverse();
                return path;
            }
            foreach (var p in Neighbors(here))
                if (visited.TryAdd(p.To, (here, p.Exit))) queue.Enqueue(p.To);
        }
        return Array.Empty<Step>();
    }
}

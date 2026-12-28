using System;
using System.Collections.Generic;
using System.Linq;

namespace RemnantSaveGuardian.Services;

/// <summary>Bridge the interval between an in-game pickup and the next profile write.
/// This state is local to the live analyzer and never modifies a save or a backup.</summary>
public sealed class LivePickups
{
    private sealed record Pickup(int Character, bool Adventure, int Zone, string? ZoneKey,
        int Seed, string Hit, string Item, bool Repeatable);
    private readonly HashSet<Pickup> pending = new();

    public void Clear() => pending.Clear();

    public bool Record(int character, bool adventure, GuideIndex.Hit? hit)
    {
        if (character < 0 || hit?.Zone?.Seed is not int seed || !hit.Missing) return false;
        var raw = hit.Quest?.Class ?? hit.Item?.RawName;
        if (raw == null) return false;
        return pending.Add(new(character, adventure, hit.Zone.Id, hit.Zone.NameId, seed,
            hit.Id, raw, raw is "TraitBook" or "Simulacrum" || raw.StartsWith("Quest_Item_", StringComparison.Ordinal)));
    }

    public bool IsPending(int character, bool adventure, RemnantItem item, RemnantWorldEvent? encounter = null) =>
        pending.Any(p => p.Character == character && p.Item == item.RawName &&
            (!p.Repeatable || (p.Adventure == adventure && encounter?.ZoneId == p.Zone)));

    public void Apply(RemnantCharacter? character, GuideIndex guide, bool adventure)
    {
        if (character == null || pending.Count == 0) return;
        int slot = character.WorldIndex;
        var owned = character.Inventory.ToHashSet(StringComparer.OrdinalIgnoreCase);
        pending.RemoveWhere(p =>
        {
            if (p.Character != slot) return false;
            var map = p.Adventure ? character.AdventureMap : character.CampaignMap;
            if (!map.Zones.Any(z => z.Id == p.Zone && z.NameId == p.ZoneKey && z.Seed == p.Seed)) return true;
            if (p.Item.StartsWith("Quest_Item_", StringComparison.Ordinal))
                return p.Adventure == adventure && !guide.Hits.Any(h => h.Id == p.Hit && h.Missing);
            var current = guide.Hits.FirstOrDefault(h => h.Item?.RawName == p.Item);
            if (!p.Repeatable && current?.Item != null && owned.Contains(current.Item.Key)) return true;
            return p.Repeatable && adventure == p.Adventure && !guide.Hits.Any(h => h.Id == p.Hit);
        });
        for (var i = 0; i < guide.Hits.Count; i++)
        {
            var hit = guide.Hits[i];
            var raw = hit.Quest?.Class ?? hit.Item?.RawName;
            if (raw == null || !hit.Missing) continue;
            if (pending.Any(p => p.Character == slot && p.Item == raw &&
                (!p.Repeatable || (p.Adventure == adventure && (hit.Id == p.Hit || raw.StartsWith("Quest_Item_", StringComparison.Ordinal))))))
                guide.Hits[i] = hit with { Missing = false, PickupPending = true };
        }
    }

    // A manager-only upgrade can carry the current target and confirmed, unsaved pickups.
    // Consume the process-local snapshot once. Ignore stale data and other characters/rolls.
    public GuideIndex.Hit? Import(string? value, int slot, bool adventure, GuideIndex guide)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 16384) return null;
        var lines = value.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;
        var header = lines[0].Split('\t');
        if (header.Length != 4 || header[0] != "RSG1" || !long.TryParse(header[1], out long when)
            || DateTimeOffset.UtcNow.ToUnixTimeSeconds() - when is < -3 or > 45 ||
            header[2] != slot.ToString() || header[3] != (adventure ? "1" : "0")) return null;

        GuideIndex.Hit? resume = null;
        foreach (var line in lines.Skip(1))
        {
            var f = line.Split('\t');
            if (f.Length != 4 || !int.TryParse(f[2], out int seed)) continue;
            var hit = guide.Hits.FirstOrDefault(h => h.Id == f[1] && h.Zone?.Seed == seed && h.Zone.NameId == f[3]);
            if (hit == null) continue;
            if (f[0] == "taken") Record(slot, adventure, hit);
            if (f[0] == "resume" && (hit.Item == null || hit.Missing)) resume = hit;
        }
        return resume;
    }
}

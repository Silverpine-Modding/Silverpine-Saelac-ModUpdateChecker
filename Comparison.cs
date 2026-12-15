using System;
using System.Collections.Generic;

namespace Silverpine.ModUpdateChecker;

internal sealed class LocalMod
{
    internal string Id = "", Name = "", Version = "", Kind = "";
    internal Version? ParsedVersion;
}

internal sealed class UpdateRow
{
    internal CatalogMod? Mod;
    internal string Name = "", Installed = "", Latest = "", Status = "";
    internal string Key = "";
    internal bool IsInstalled;
    internal readonly List<string> Details = new();
    internal bool NeedsAttention => IsInstalled && Status is "Update available" or "Obsolete" or "Check installation";
}

internal static class Comparison
{
    internal static List<UpdateRow> Compare(Catalog catalog, IReadOnlyList<LocalMod> local)
    {
        var byId = new Dictionary<string, List<LocalMod>>(local.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var item in local)
        {
            if (!byId.TryGetValue(item.Id, out var matches))
                byId.Add(item.Id, matches = new List<LocalMod>(1));
            NumericVersion.TryParse(item.Version, out item.ParsedVersion);
            matches.Add(item);
        }

        var rows = new List<UpdateRow>(catalog.Mods.Count);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in catalog.Mods)
        {
            var row = new UpdateRow { Mod = mod, Name = mod.Name, Key = mod.Repository,
                Latest = mod.ReleaseTag ?? "No stable release", Status = "Not installed" };
            bool update = false, newer = false, invalid = false, patcher = false;
            List<string>? versions = null;
            foreach (var component in mod.Components)
            {
                known.Add(component.Id);
                if (byId.TryGetValue(component.Id, out var matches))
                {
                    row.IsInstalled = true;
                    patcher |= component.Kind == "patcher";
                    if (matches.Count > 1)
                    {
                        invalid = true;
                        row.Details.Add("Duplicate installed identity: " + component.Id + ". Check for extra DLL copies.");
                    }
                    foreach (var match in matches)
                    {
                        versions ??= new List<string>(1);
                        if (!versions.Contains(match.Version)) versions.Add(match.Version);
                        if (match.ParsedVersion == null || match.Kind != component.Kind)
                        {
                            invalid = true;
                            row.Details.Add("Cannot compare " + match.Kind + " " + component.Id + " (" + match.Version +
                                ") with the published " + component.Kind + ". Check its version and location.");
                            continue;
                        }
                        int comparison = match.ParsedVersion.CompareTo(component.ParsedVersion);
                        update |= comparison < 0;
                        newer |= comparison > 0;
                        string label = string.IsNullOrWhiteSpace(component.Name) ? component.Id : component.Name;
                        row.Details.Add(label + " (" + component.Id + "): " + match.Version + " installed, " +
                            component.Version + " published" + (comparison < 0 ? " — update available" : comparison > 0 ? " — newer locally" : ""));
                    }
                }
                else
                {
                    // Optional bundled components need not be installed together.
                    row.Details.Add((string.IsNullOrWhiteSpace(component.Name) ? component.Id : component.Name) +
                        " (" + component.Id + "): " + component.Version + " published, not installed.");
                }
                foreach (var dep in component.Dependencies)
                {
                    if (dep.Optional) continue;
                    bool loaded = byId.TryGetValue(dep.Id, out var dependencies);
                    if (loaded && (dep.ParsedMinimum == null || MeetsMinimum(dependencies!, dep.ParsedMinimum))) continue;
                    string subject = mod.Components.Count == 1 ? "Latest release" :
                        (string.IsNullOrWhiteSpace(component.Name) ? component.Id : component.Name);
                    row.Details.Add(subject + " requires " + dep.Id +
                        (dep.MinimumVersion == null ? "" : " >= " + dep.MinimumVersion) +
                        (loaded ? ". Please update this dependency too." : " (not loaded)."));
                }
            }
            if (versions != null)
                row.Installed = versions.Count == 1 ? versions[0] : string.Join(", ", versions);
            if (newer && update)
                row.Details.Add("Some components are newer locally. Update only the older components to avoid downgrades.");
            if (row.IsInstalled)
                row.Status = invalid || newer && update ? "Check installation" :
                    update ? "Update available" : newer ? "Newer local build" : "Up to date";
            if (mod.Status == "obsolete") row.Status = "Obsolete";
            else if (mod.Status == "archived") row.Details.Add("This repository is archived.");
            else if (mod.Status == "unreleased") row.Details.Add("This repository has no stable release.");
            if (!string.IsNullOrWhiteSpace(mod.Notes)) row.Details.Add(mod.Notes!);
            if (patcher) row.Details.Add("Patcher versions are read from disk. Restart after changing patcher files.");
            rows.Add(row);
        }

        foreach (var pair in byId)
        {
            if (known.Contains(pair.Key)) continue;
            var first = pair.Value[0];
            var row = new UpdateRow { Key = "local:" + first.Id, Name = first.Name, Installed = first.Version, Latest = "Unknown",
                Status = "Not in catalog", IsInstalled = true, Details = { first.Id, "No published version mapping. This does not mean the mod is up to date." } };
            if (pair.Value.Count > 1)
            {
                row.Status = "Check installation";
                row.Installed = string.Join(", ", pair.Value.ConvertAll(item => item.Version));
                row.Details.Add("Duplicate installed identity (" + row.Installed + "). Check for extra DLL copies.");
            }
            rows.Add(row);
        }
        rows.Sort((a, b) =>
        {
            int order = b.NeedsAttention.CompareTo(a.NeedsAttention);
            if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            return order == 0 ? StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key) : order;
        });
        return rows;
    }

    private static bool MeetsMinimum(List<LocalMod> dependencies, Version minimum)
    {
        foreach (var dep in dependencies)
            if (dep.ParsedVersion != null && dep.ParsedVersion.CompareTo(minimum) >= 0) return true;
        return false;
    }
}

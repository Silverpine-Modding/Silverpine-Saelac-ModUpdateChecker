using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace Silverpine.ModUpdateChecker;

internal sealed class Catalog
{
    internal const int MaxBytes = 2 * 1024 * 1024;
    public int SchemaVersion { get; set; }
    public DateTimeOffset GeneratedAt { get; set; }
    public List<CatalogMod> Mods { get; set; } = new();

    internal static Catalog Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxBytes)
            throw new InvalidDataException("Catalog is empty or too large.");

        // Stream directly to the DTOs. Keep duplicate checks even though Json.NET
        // normally overwrites fields, including differently cased versions of them.
        using var input = new StringReader(json);
        using var reader = new CatalogReader(input);
        var serializer = new JsonSerializer
        {
            CheckAdditionalContent = true, MaxDepth = 32, DateParseHandling = DateParseHandling.None,
            TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore
        };
        var catalog = serializer.Deserialize<Catalog>(reader);
        if (catalog == null || catalog.SchemaVersion != 1)
            throw new InvalidDataException("Unsupported catalog format. Update Mod Update Checker.");
        if (catalog.GeneratedAt == default || catalog.Mods == null || catalog.Mods.Count == 0 || catalog.Mods.Count > 1000)
            throw new InvalidDataException("Incomplete catalog.");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var repos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in catalog.Mods)
        {
            if (mod == null || string.IsNullOrWhiteSpace(mod.Name) || !ValidRepository(mod.Repository) ||
                !repos.Add(mod.Repository) || !string.Equals(mod.RepositoryUrl, "https://github.com/" + mod.Repository, StringComparison.OrdinalIgnoreCase) ||
                mod.Components == null || mod.Status is not ("active" or "obsolete" or "archived" or "unreleased"))
                throw new InvalidDataException("Invalid or duplicate repository in catalog.");

            if (mod.Status == "unreleased")
            {
                if (mod.ReleaseUrl != null || mod.ReleaseTag != null || mod.Components.Count != 0)
                    throw new InvalidDataException("Unexpected release metadata for " + mod.Name);
            }
            else if (string.IsNullOrWhiteSpace(mod.ReleaseTag) || !SafeLink(mod.ReleaseUrl) ||
                     !mod.ReleaseUrl!.StartsWith(mod.RepositoryUrl + "/releases/tag/", StringComparison.OrdinalIgnoreCase) ||
                     Uri.UnescapeDataString(mod.ReleaseUrl.Substring(mod.RepositoryUrl.Length + "/releases/tag/".Length)) != mod.ReleaseTag)
                throw new InvalidDataException("Missing or mismatched release link for " + mod.Name);
            else if (mod.Components.Count == 0)
                throw new InvalidDataException("Missing components for " + mod.Name);

            if (mod.ReplacementRepository != null && (!ValidRepository(mod.ReplacementRepository) ||
                mod.Repository.Equals(mod.ReplacementRepository, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Invalid replacement repository.");
            if (mod.ReplacementMinimumVersion != null && (mod.ReplacementRepository == null ||
                !NumericVersion.TryParse(mod.ReplacementMinimumVersion, out _)))
                throw new InvalidDataException("Invalid replacement version.");

            foreach (var component in mod.Components)
            {
                if (component == null || string.IsNullOrWhiteSpace(component.Id) || !ids.Add(component.Id) ||
                    !NumericVersion.TryParse(component.Version, out component.ParsedVersion) ||
                    component.Kind is not ("plugin" or "patcher") || component.Dependencies == null)
                    throw new InvalidDataException("Invalid or duplicate component in " + mod.Name);
                foreach (var dependency in component.Dependencies)
                    if (dependency == null || string.IsNullOrWhiteSpace(dependency.Id) ||
                        (dependency.MinimumVersion != null && !NumericVersion.TryParse(dependency.MinimumVersion, out dependency.ParsedMinimum)))
                        throw new InvalidDataException("Invalid dependency in " + mod.Name);
            }
        }
        return catalog;
    }

    private sealed class CatalogReader : JsonTextReader
    {
        private readonly HashSet<string>?[] fields = new HashSet<string>?[32];
        internal CatalogReader(TextReader input) : base(input) { MaxDepth = fields.Length; }

        public override bool Read()
        {
            if (!base.Read()) return false;
            if (TokenType == JsonToken.StartObject)
                (fields[Depth] ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Clear();
            else if (TokenType == JsonToken.PropertyName && !fields[Depth - 1]!.Add((string)Value!))
                throw new InvalidDataException("Duplicate catalog field.");
            return true;
        }
    }

    internal static bool ValidRepository(string? value)
    {
        const string prefix = "Silverpine-Modding/";
        if (value == null || !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            value.Length <= prefix.Length || value.Length > prefix.Length + 100) return false;
        for (int i = prefix.Length; i < value.Length; ++i)
        {
            char c = value[i];
            if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c is '_' or '-' or '.'))
                return false;
        }
        return !value.EndsWith("/.", StringComparison.Ordinal) && !value.EndsWith("/..", StringComparison.Ordinal);
    }

    // Only allow release pages. Validate the original string too, before a URI
    // parser can normalize a different path, embedded whitespace or backslashes.
    internal static bool SafeLink(string? value)
    {
        const string prefix = "https://github.com/";
        if (value == null || !value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || value.Length > 2048)
            return false;
        int groupEnd = value.IndexOf('/', prefix.Length);
        if (groupEnd < 0) return false;
        int index = value.IndexOf('/', groupEnd + 1);
        if (index < 0 || !ValidRepository(value.Substring(prefix.Length, index - prefix.Length))) return false;
        var path = value.Substring(index);
        if (path == "/releases") return true;
        const string tag = "/releases/tag/";
        if (!path.StartsWith(tag, StringComparison.Ordinal) || path.Length == tag.Length) return false;
        foreach (char c in path)
            if (char.IsControl(c) || char.IsWhiteSpace(c) || c is '\\' or '?' or '#') return false;
        var decoded = Uri.UnescapeDataString(path);
        foreach (char c in decoded)
            if (char.IsControl(c) || c == '\\') return false;
        return !decoded.Contains("/../") && !decoded.Contains("/./") &&
            !decoded.EndsWith("/..", StringComparison.Ordinal) && !decoded.EndsWith("/.", StringComparison.Ordinal);
    }
}

internal sealed class CatalogMod
{
    public string Repository { get; set; } = "";
    public string Name { get; set; } = "";
    public string RepositoryUrl { get; set; } = "";
    public string? ReleaseUrl { get; set; }
    public string? ReleaseTag { get; set; }
    public string Status { get; set; } = "";
    public string? Notes { get; set; }
    public string? ReplacementRepository { get; set; }
    public string? ReplacementMinimumVersion { get; set; }
    public List<CatalogComponent> Components { get; set; } = new();
}
internal sealed class CatalogComponent
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Kind { get; set; } = "";
    public List<CatalogDependency> Dependencies { get; set; } = new();
    internal Version ParsedVersion = null!;
}
internal sealed class CatalogDependency
{
    public string Id { get; set; } = "";
    public string? MinimumVersion { get; set; }
    public bool Optional { get; set; }
    internal Version? ParsedMinimum;
}

internal static class NumericVersion
{
    // BepInEx versions can omit zero build/revision parts. Version.CompareTo
    // treats missing parts as -1, so normalize before all comparisons.
    internal static bool TryParse(string? value, out Version version)
    {
        if (value == null || !Version.TryParse(value, out var parsed))
        {
            version = null!;
            return false;
        }
        version = parsed.Revision >= 0 ? parsed :
            new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), 0);
        return true;
    }
}

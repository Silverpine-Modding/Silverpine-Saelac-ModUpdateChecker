using System;
using System.Collections.Generic;

namespace Silverpine.ModUpdateChecker;

// Rebuild only for a new inventory or changed filters, never for a repaint.
internal sealed class UpdateList
{
    internal const int RowHeight = 38;
    internal readonly List<UpdateRow> Visible = new();
    internal UpdateRow? Selected { get; private set; }
    internal string Summary { get; private set; } = "";
    private IReadOnlyList<UpdateRow>? source;
    private string search = "";
    private bool showAvailable;
    private bool attentionOnly;

    internal bool Refresh(IReadOnlyList<UpdateRow> rows, string query, bool available, bool attention)
    {
        bool changed = !ReferenceEquals(source, rows);
        if (!changed && query == search && available == showAvailable && attention == attentionOnly)
            return false;

        source = rows;
        search = query;
        showAvailable = available;
        attentionOnly = attention;
        string? selectedKey = Selected?.Key;
        Selected = null;
        Visible.Clear();
        int updates = 0, obsolete = 0, problems = 0;
        foreach (var row in rows)
        {
            if (changed && row.IsInstalled)
            {
                if (row.Status == "Update available") ++updates;
                else if (row.Status == "Obsolete") ++obsolete;
                else if (row.Status == "Check installation") ++problems;
            }
            if ((!available && !row.IsInstalled) || (attention && !row.NeedsAttention)) continue;
            if (query.Length != 0 && !Matches(row, query)) continue;
            Visible.Add(row);
            if (string.Equals(row.Key, selectedKey, StringComparison.OrdinalIgnoreCase)) Selected = row;
        }
        if (changed) Summary = $"{updates} updates, {obsolete} obsolete, {problems} to review";
        return true;
    }

    private static bool Matches(UpdateRow row, string query)
    {
        if (row.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            row.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (row.Mod != null)
            foreach (var component in row.Mod.Components)
                if (component.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (component.Name?.IndexOf(query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0) return true;
        return false;
    }

    internal void Select(UpdateRow? row) => Selected = row;

    // Draw partial rows at both edges. Clamp when filtering or resizing a pane.
    internal (int start, int end) Range(float offset, float height)
    {
        offset = Math.Max(0, Math.Min(offset, Visible.Count * RowHeight - height));
        return ((int)(offset / RowHeight), Math.Min(Visible.Count, (int)Math.Ceiling((offset + height) / RowHeight)));
    }
}

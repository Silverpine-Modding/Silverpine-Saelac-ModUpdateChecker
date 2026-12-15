using System;
using System.Collections.Generic;
using Silverpine.ModdingTools;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Silverpine.ModUpdateChecker;

internal sealed class UpdateWindow : ModToolBehaviour
{
    private const float Width = 1560, ContentWidth = Width - 32;
    private static readonly Rect Panel = new(160, 70, 1600, 940);
    private readonly UpdateList list = new();
    private readonly GUIContent measurement = new();
    private Vector2 scroll, detailScroll, messageScroll;
    private string search = "";
    private bool showAvailable, attentionOnly;
    private GUIStyle? wrap;
    private GUIStyle cell = null!, button = null!, heading = null!;
    private string summary = "", details = "", detailTitle = "", replacementLabel = "", replacementUrl = "";
    private string lastError = "", messages = "", checkLabel = "Check now";
    private int lastCooldown = -1;
    private float detailHeight, messageHeight;
    private IReadOnlyList<UpdateRow>? lastRows;
    private UpdateRow? pressedLink;
    private const string SearchControl = "Silverpine.ModUpdateChecker.Search";

    internal static void Open(ModToolSession session)
    {
        if (session.IsClosed) return;
        GameObject? root = null;
        try
        {
            root = ModUi.CreateOverlayCanvas("SilverpineModUpdateWindow", sortingOrder: 10000);
            var shield = root.AddComponent<Image>();
            shield.color = new Color(0, 0, 0, 0.01f);
            shield.raycastTarget = true;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            var window = root.AddComponent<UpdateWindow>();
            window.useGUILayout = false;
            window.AttachSession(session);
            if (!session.IsClosed) UpdateService.Instance.Open();
        }
        catch
        {
            if (root != null) Destroy(root);
            session.Close();
            throw;
        }
    }

    private void Update() { if (Input.GetKeyDown(KeyCode.Escape)) Close(); }
    private void Close() { ReleaseSession(); gameObject.SetActive(false); Destroy(gameObject); }

    private void OnGUI()
    {
        if (FrameworkSession == null || FrameworkSession.IsClosed) return;
        using var scope = ModGui.BeginScaled();
        GUI.enabled = true;
        GUI.depth = -1100;
        GUI.backgroundColor = GUI.contentColor = Color.white;
        GUI.color = new Color(0.055f, 0.065f, 0.085f, 1);
        GUI.DrawTexture(Panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, false);
        GUI.color = Color.white;
        if (wrap == null)
        {
            wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            cell = new GUIStyle(GUI.skin.label) { wordWrap = false, richText = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            button = new GUIStyle(GUI.skin.button) { wordWrap = false, richText = false, clipping = TextClipping.Clip };
            heading = new GUIStyle(cell) { fontStyle = FontStyle.Bold };
        }
        GUI.BeginGroup(Panel, GUI.skin.window);
        try { DrawPanel(UpdateService.Instance); }
        finally { GUI.EndGroup(); }
    }

    private void DrawPanel(UpdateService service)
    {
        var searchBounds = new Rect(106, 112, 560, 34);
        if (Event.current.type == EventType.MouseDown)
        {
            pressedLink = null;
            if (!searchBounds.Contains(Event.current.mousePosition) && GUI.GetNameOfFocusedControl() == SearchControl)
                GUIUtility.keyboardControl = 0;
        }
        GUI.Label(new Rect(20, 14, 1160, 34), "Check for Updates — Silverpine mods", heading);
        int cooldown = service.Cooldown;
        if (cooldown != lastCooldown)
        {
            lastCooldown = cooldown;
            checkLabel = cooldown > 0 ? "Check in " + cooldown + "s" : "Check now";
        }
        GUI.enabled = !service.Busy && cooldown == 0;
        if (GUI.Button(new Rect(1300, 14, 160, 34), service.Busy ? "Checking..." : checkLabel)) service.Check();
        GUI.enabled = true;
        if (GUI.Button(new Rect(1470, 14, 110, 34), "Close")) { Close(); return; }
        GUI.Label(new Rect(20, 52, Width, 28), "One catalog request per check. Open a release page to download updates. Close Silverpine before replacing DLLs.", cell);

        GUI.Label(new Rect(20, 112, 84, 34), "Search", cell);
        GUI.SetNextControlName(SearchControl);
        search = GUI.TextField(searchBounds, search, 160);
        showAvailable = GUI.Toggle(new Rect(700, 116, 320, 32), showAvailable, "Show mods not installed");
        attentionOnly = GUI.Toggle(new Rect(1030, 116, 340, 32), attentionOnly, "Needs attention only");

        bool newRows = !ReferenceEquals(lastRows, service.Rows);
        var previous = list.Selected;
        if (list.Refresh(service.Rows, search, showAvailable, attentionOnly))
        {
            scroll = Vector2.zero;
            pressedLink = null;
            if (!ReferenceEquals(previous, list.Selected)) SetDetails(list.Selected, service.Catalog);
        }
        if (newRows)
        {
            lastRows = service.Rows;
            if (service.CheckedAt.HasValue)
                summary = "Last successful check: " + service.CheckedAt.Value.ToString("g") +
                    "   |   Catalog changed: " + service.Catalog!.GeneratedAt.ToLocalTime().ToString("g") +
                    "   |   " + list.Summary;
        }
        if (newRows || service.Error != lastError)
        {
            lastError = service.Error;
            messages = lastError;
            if (lastError.Length != 0 && service.Catalog != null)
                messages += " Showing previous results. They may be outdated.";
            if (service.InventoryWarnings.Count != 0)
                messages += (messages.Length == 0 ? "" : "\n") + string.Join("\n", service.InventoryWarnings);
            messageHeight = Measure(messages);
            messageScroll = Vector2.zero;
        }
        GUI.Label(new Rect(20, 80, Width, 28), service.Busy ? "Checking the shared catalog..." : summary, cell);

        float top = 154;
        if (messages.Length > 0)
        {
            GUI.contentColor = new Color(1f, 0.7f, 0.45f);
            float height = Math.Min(92, messageHeight);
            DrawText(new Rect(20, top, Width, height), ref messageScroll, messages, messageHeight);
            GUI.contentColor = Color.white;
            top += height + 6;
        }
        GUI.Label(new Rect(26, top, 660, 32), "Mod", heading);
        GUI.Label(new Rect(700, top, 220, 32), "Installed", heading);
        GUI.Label(new Rect(930, top, 210, 32), "Latest release", heading);
        GUI.Label(new Rect(1150, top, 230, 32), "Status", heading);
        top += 34;
        float bottom = list.Selected == null ? 888 : 655;
        DrawRows(new Rect(20, top, Width, bottom - top), service);
        if (list.Selected != null)
        {
            GUI.Label(new Rect(20, 663, 1000, 36), detailTitle, heading);
            if (replacementUrl.Length > 0 && GUI.Button(new Rect(1020, 663, 450, 36), replacementLabel, button))
                OpenLink(replacementUrl);
            if (GUI.Button(new Rect(1480, 663, 100, 36), "Hide")) SetDetails(null, null);
            else DrawText(new Rect(20, 705, Width, 183), ref detailScroll, details, detailHeight);
        }
        GUI.Label(new Rect(20, 895, Width, 32), "Select a mod for details. Checks loaded plugins and patcher files only. Disabled or unloaded plugins are excluded.", cell);
    }

    private void DrawRows(Rect area, UpdateService service)
    {
        if (list.Visible.Count == 0)
        {
            if (service.Catalog != null) GUI.Label(area, "No mods match these filters.", cell);
            return;
        }

        float height = list.Visible.Count * UpdateList.RowHeight;
        scroll.y = Mathf.Clamp(scroll.y, 0, Mathf.Max(0, height - area.height));
        scroll = GUI.BeginScrollView(area, scroll, new Rect(0, 0, ContentWidth, height));
        try
        {
            var (start, end) = list.Range(scroll.y, area.height);
            for (int i = start; i < end; ++i)
            {
                var row = list.Visible[i];
                float y = i * UpdateList.RowHeight;
                GUI.Box(new Rect(0, y, ContentWidth, UpdateList.RowHeight - 1), GUIContent.none);
                if (GUI.Button(new Rect(4, y + 3, 662, 31), row.Name, button))
                    SetDetails(row, service.Catalog);
                GUI.Label(new Rect(680, y, 220, 36), row.IsInstalled ? row.Installed : "—", cell);
                GUI.Label(new Rect(910, y, 210, 36), row.Latest, cell);
                GUI.Label(new Rect(1130, y, 230, 36), row.Status, cell);
                if (row.Mod == null) continue;
                var link = new Rect(1370, y + 3, 150, 31);
                // Scrolling between press and release can recycle a visible button's control ID.
                if (Event.current.type == EventType.MouseDown && link.Contains(Event.current.mousePosition))
                    pressedLink = row;
                if (GUI.Button(link, "Releases") && ReferenceEquals(row, pressedLink))
                    OpenLink(ReleaseLink(row.Mod));
            }
        }
        finally { GUI.EndScrollView(); }
    }

    private void SetDetails(UpdateRow? row, Catalog? catalog)
    {
        list.Select(row);
        detailScroll = Vector2.zero;
        replacementUrl = "";
        if (row == null) return;
        detailTitle = row.Name + " — " + row.Status;
        details = string.Join("\n", row.Details);
        detailHeight = Measure(details);
        string? repository = row.Mod?.ReplacementRepository;
        if (repository == null) return;
        var replacement = catalog?.Mods.Find(m => string.Equals(m.Repository, repository, StringComparison.OrdinalIgnoreCase));
        replacementLabel = "Open replacement: " + (replacement?.Name ?? repository);
        if (row.Mod!.ReplacementMinimumVersion != null) replacementLabel += " " + row.Mod.ReplacementMinimumVersion + "+";
        replacementUrl = replacement == null ? "https://github.com/" + repository + "/releases" : ReleaseLink(replacement);
    }

    private float Measure(string text)
    {
        measurement.text = text;
        return Mathf.Max(32, wrap!.CalcHeight(measurement, ContentWidth) + 6);
    }

    private void DrawText(Rect area, ref Vector2 offset, string text, float height)
    {
        var content = new Rect(0, 0, ContentWidth, height);
        offset = GUI.BeginScrollView(area, offset, content);
        try { GUI.Label(content, text, wrap); }
        finally { GUI.EndScrollView(); }
    }

    private static string ReleaseLink(CatalogMod mod) => mod.ReleaseUrl ?? mod.RepositoryUrl + "/releases";
    private static void OpenLink(string url) { if (Catalog.SafeLink(url)) Application.OpenURL(url); }
}

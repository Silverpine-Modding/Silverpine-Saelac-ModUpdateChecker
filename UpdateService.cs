using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Silverpine.ModdingTools;
using UnityEngine;
using UnityEngine.Networking;

namespace Silverpine.ModUpdateChecker;

// Results belong to the process, not to a Unity scene/MonoBehaviour wrapper.
internal sealed class UpdateService
{
    internal const string CatalogUrl = "https://raw.githubusercontent.com/Silverpine-Modding/.github/main/versions.json";
    internal static UpdateService Instance { get; } = new();
    internal Catalog? Catalog { get; private set; }
    internal IReadOnlyList<UpdateRow> Rows { get; private set; } = Array.Empty<UpdateRow>();
    internal IReadOnlyList<string> InventoryWarnings { get; private set; } = Array.Empty<string>();
    internal bool Busy { get; private set; }
    private string checkError = "";
    private string inventoryError = "";
    internal string Error => inventoryError.Length != 0 ? inventoryError : checkError;
    internal DateTimeOffset? CheckedAt { get; private set; }
    private bool attempted;
    private double nextAllowed;
    private int generation;
    private UnityWebRequest? activeRequest;
    internal int Cooldown => (int)Math.Max(0, Math.Ceiling(nextAllowed - Time.realtimeSinceStartupAsDouble));
    internal bool CanCheck => !Busy && Cooldown == 0;

    internal void Open()
    {
        if (!attempted) Check();
        else if (!Busy && Catalog != null && CheckedAt.HasValue)
            inventoryError = RefreshInventory(Catalog, CheckedAt.Value);
    }

    internal void Check()
    {
        if (!CanCheck) return;
        attempted = true;
        Busy = true;
        checkError = inventoryError = "";
        nextAllowed = Time.realtimeSinceStartupAsDouble + 30;
        int current = ++generation;
        try { UpdateRunner.Run(Fetch(current), () => Interrupt(current)); }
        catch (Exception ex)
        {
            Interrupt(current);
            checkError = "Could not start the update check: " + ex.Message;
        }
    }

    private void Interrupt(int current)
    {
        if (current != generation || !Busy) return;
        ++generation;
        Busy = false;
        nextAllowed = Time.realtimeSinceStartupAsDouble;
        checkError = "The update check was interrupted by scene cleanup. Choose Check now to retry.";
        ReleaseRequest(abort: true);
    }

    private void ReleaseRequest(bool abort)
    {
        var request = activeRequest;
        activeRequest = null;
        if (request == null) return;
        try
        {
            try { if (abort) request.Abort(); }
            finally { request.Dispose(); }
        }
        catch (Exception ex) { checkError = "Could not finish closing the update request: " + ex.Message; }
    }

    private string RefreshInventory(Catalog catalog, DateTimeOffset checkedAt)
    {
        try
        {
            // ModInventory reads Unity/BepInEx state and must run on the main thread.
            var inventory = ModInventory.Capture();
            var local = new LocalMod[inventory.Mods.Count];
            for (int i = 0; i < local.Length; ++i)
            {
                var m = inventory.Mods[i];
                local[i] = new LocalMod { Id = m.Id, Name = m.Name, Version = m.Version.ToString(), Kind = m.Kind };
            }
            var rows = Comparison.Compare(catalog, local);
            // Publish only after the complete comparison succeeds.
            Rows = rows;
            InventoryWarnings = inventory.Warnings;
            Catalog = catalog;
            CheckedAt = checkedAt;
            return "";
        }
        catch (Exception ex) { return "Could not read installed mods: " + ex.Message; }
    }

    private IEnumerator Fetch(int current)
    {
        if (current != generation) yield break;
        try
        {
            UnityWebRequestAsyncOperation? operation;
            UnityWebRequest request;
            CatalogDownload download;
            try
            {
                activeRequest = request = new UnityWebRequest(CatalogUrl, "GET");
                request.downloadHandler = download = new CatalogDownload();
                request.timeout = 25;
                request.redirectLimit = 0;
                request.SetRequestHeader("Cache-Control", "no-cache");
                operation = request.SendWebRequest();
                if (operation == null) throw new InvalidOperationException("No request operation was returned.");
            }
            catch (Exception ex)
            {
                checkError = "Could not start the update request: " + ex.Message;
                yield break;
            }
            while (current == generation && !operation.isDone && !download.TooLarge)
                yield return null;
            if (current != generation) yield break;
            if (download.TooLarge || request.downloadedBytes > Catalog.MaxBytes)
            {
                checkError = "The version catalog exceeded the 2 MiB limit.";
                ReleaseRequest(abort: !operation.isDone);
                yield break;
            }
            if (request.result != UnityWebRequest.Result.Success || request.responseCode != 200)
            {
                checkError = "Could not check GitHub: " + (request.error ?? "HTTP " + request.responseCode) + ". Try again when connected.";
                yield break;
            }

            // A worker handles only managed bytes. It cannot touch a Unity object
            // or publish a stale result if a scene transition cancels the check.
            var bytes = download.Bytes;
            ReleaseRequest(abort: false);
            var parsing = Task.Run(() => ParseResponse(bytes));
            while (current == generation && !parsing.IsCompleted) yield return null;
            if (current != generation) yield break;
            var result = parsing.GetAwaiter().GetResult();
            if (result.catalog == null) checkError = "Could not read the version catalog: " + result.error;
            else checkError = RefreshInventory(result.catalog, DateTimeOffset.Now);
        }
        finally
        {
            if (current == generation)
            {
                Busy = false;
                ReleaseRequest(abort: false);
            }
        }
    }

    private static (Catalog? catalog, string error) ParseResponse(ArraySegment<byte> bytes)
    {
        try
        {
            var json = new UTF8Encoding(false, true).GetString(bytes.Array!, bytes.Offset, bytes.Count);
            if (json.Length != 0 && json[0] == '\uFEFF') json = json.Substring(1);
            return (Catalog.Parse(json), "");
        }
        catch (Exception ex) { return (null, ex.Message); }
    }
}

// Limit bytes delivered to the application, including decompressed responses
// and servers that omit Content-Length. Never buffer a whole oversize response.
internal sealed class CatalogDownload : DownloadHandlerScript
{
    private readonly MemoryStream content = new(128 * 1024);
    internal bool TooLarge { get; private set; }
    internal ArraySegment<byte> Bytes => new(content.GetBuffer(), 0, (int)content.Length);
    internal CatalogDownload() : base(new byte[64 * 1024]) { }

    protected override void ReceiveContentLengthHeader(ulong contentLength)
    {
        if (contentLength > Catalog.MaxBytes) TooLarge = true;
    }

    protected override bool ReceiveData(byte[] data, int dataLength)
    {
        if (dataLength > Catalog.MaxBytes - content.Length) TooLarge = true;
        if (TooLarge || dataLength < 0 || dataLength > (data?.Length ?? 0)) return false;
        if (dataLength > 0) content.Write(data!, 0, dataLength);
        return true;
    }
}

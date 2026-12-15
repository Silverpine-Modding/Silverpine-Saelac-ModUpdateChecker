using Silverpine.ModUpdateChecker;
using UnityEngine;
using UnityEngine.Networking;
using Silverpine.ModdingTools;

int count = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); Console.WriteLine("PASS " + message); count++; }
void Reject(string json, string message)
{
    bool rejected = false;
    try { Catalog.Parse(json); } catch { rejected = true; }
    Check(rejected, message);
}
string fixture = """
{
  "schemaVersion": 1, "generatedAt": "2026-10-26T00:00:00Z",
  "mods": [
    {
      "repository": "Silverpine-Modding/Framework", "repositoryUrl": "https://github.com/Silverpine-Modding/Framework",
      "name": "Framework", "releaseUrl": "https://github.com/Silverpine-Modding/Framework/releases/tag/v1.10.0",
      "releaseTag": "v1.10.0", "status": "active", "components": [
        {"id":"framework","name":"Framework","version":"1.10.0","kind":"plugin","dependencies":[]},
        {"id":"legacy","name":"Compatibility","version":"1.10.0","kind":"plugin","dependencies":[]}
      ]
    },
    {
      "repository": "Silverpine-Modding/Old", "repositoryUrl": "https://github.com/Silverpine-Modding/Old",
      "name": "Old", "releaseUrl": "https://github.com/Silverpine-Modding/Old/releases/tag/v1.0.0",
      "releaseTag":"v1.0.0", "status":"obsolete","replacementRepository":"Silverpine-Modding/Framework","components":[
        {"id":"assembly:Old","name":"Old","version":"1.0.0.0","kind":"patcher","dependencies":[]}
      ]
    },
    {
      "repository": "Silverpine-Modding/Consumer", "repositoryUrl": "https://github.com/Silverpine-Modding/Consumer",
      "name":"Consumer", "releaseUrl":"https://github.com/Silverpine-Modding/Consumer/releases/tag/v2.0.0",
      "releaseTag":"v2.0.0","status":"active","components":[
        {"id":"consumer","name":"Consumer","version":"2.0.0","kind":"plugin","dependencies":[
          {"id":"framework","minimumVersion":"1.10.0","optional":false},
          {"id":"optional","minimumVersion":"1.0.0","optional":true}
        ]}
      ]
    }
  ]
}
""";
LocalMod Local(string id, string version, string kind = "plugin") => new() { Id=id,Name=id,Version=version,Kind=kind };
var catalog = Catalog.Parse(fixture);
Version Numeric(string text) => NumericVersion.TryParse(text, out var v) ? v : throw new Exception("Invalid version");
Check(Numeric("1.10.0").CompareTo(Numeric("1.9.9")) > 0, "numeric comparison handles multi-digit components");
Check(Numeric("1.0.0.0").CompareTo(Numeric("1.0")) == 0, "missing assembly version components normalize to zero");
Check(Numeric("1.0.0.1").CompareTo(Numeric("1.0.0")) > 0, "fourth assembly version component participates");
Check(!NumericVersion.TryParse("1.2.3-beta", out _), "release tags are not mistaken for BepInEx numeric versions");
var rows = Comparison.Compare(catalog, new[] { Local("framework","1.9.0"),Local("legacy","1.9.0"),Local("consumer","1.0.0"),Local("assembly:Old","9.0.0","patcher"),Local("unlisted","1.0.0") });
Check(rows.Count(r => r.Name == "Framework") == 1 && rows.Single(r => r.Name == "Framework").Status == "Update available", "legacy and current identities produce one repository row");
Check(rows.Single(r => r.Name == "Consumer").Details.Any(d => d.Contains("update this dependency")), "latest-release dependency upgrades are reported");
Check(!rows.Single(r => r.Name == "Consumer").Details.Any(d => d.Contains("optional")), "optional dependencies are not required");
Check(rows.Single(r => r.Name == "Old").Status == "Obsolete", "obsolete state overrides newer installed version");
Check(rows.Single(r => r.Name == "Old").Details.Any(d => d.Contains("read from disk")), "patcher results explain restart/disk semantics");
Check(rows.Single(r => r.Name == "unlisted").Status == "Not in catalog", "unknown mods never become up-to-date");
Check(Comparison.Compare(catalog,new[] { Local("framework","2.0.0") }).Single(r=>r.Name=="Framework").Status=="Newer local build", "newer local builds are not downgraded");
Check(Comparison.Compare(catalog,new[] { Local("framework","1.10.0.0") }).Single(r=>r.Name=="Framework").Status=="Up to date", "equal normalized versions are current");
Check(Comparison.Compare(catalog,new[] { Local("framework","1.10.0"),Local("framework","1.9.0") }).Single(r=>r.Name=="Framework").Status=="Check installation", "duplicate installed identities are flagged");
Check(Comparison.Compare(catalog,new[] { Local("framework","garbage") }).Single(r=>r.Name=="Framework").Status=="Check installation", "bad installed version is not a false success");
Check(Comparison.Compare(catalog,new[] { Local("consumer","1.0.0") }).Single(r=>r.Name=="Consumer").Details.Any(d=>d.Contains("not loaded")), "missing hard dependency reported");
Check(Comparison.Compare(catalog,Array.Empty<LocalMod>()).All(r=>!r.IsInstalled), "catalog browsing does not imply installation");
Reject(fixture.Replace("\"schemaVersion\": 1","\"schemaVersion\": 99"), "unsupported schema rejected");
Reject(fixture.Replace("\"schemaVersion\": 1","\"schemaVersion\": 1, \"schemaVersion\": 2"), "duplicate JSON fields rejected");
Reject(fixture.Replace("\"id\":\"legacy\"","\"id\":\"framework\""), "ambiguous duplicate GUIDs rejected");
Reject(fixture.Replace("\"version\":\"2.0.0\"","\"version\":\"banana\""), "invalid published versions rejected");
Reject(fixture.Replace("\"dependencies\":[]","\"dependencies\":null"), "null dependencies rejected");
Reject(fixture.Replace("\"status\": \"active\"","\"status\": \"bogus\""), "unknown status rejected");
Reject("<html>maintenance</html>", "HTML error pages rejected");
Reject(new string(' ',2*1024*1024+1), "oversized documents rejected");
foreach (string url in new[] { "file:///C:/Windows", "http://github.com/Silverpine-Modding/a", "https://github.com.evil.example/Silverpine-Modding/a", "https://evil@github.com/Silverpine-Modding/a", "https://github.com:8443/Silverpine-Modding/a", "https://github.com/unrelated/a" })
    Check(!Catalog.SafeLink(url), "unsafe link blocked: " + url);
Check(Catalog.SafeLink("https://github.com/Silverpine-Modding/Mod/releases/tag/v1.0.0"), "organization HTTPS release links accepted");
Reject(fixture.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2, \"SchemaVersion\": 1"), "case variants cannot shadow root fields");
Reject(fixture.Replace("\"id\":\"legacy\"", "\"Id\":\"other\",\"id\":\"legacy\""), "case variants cannot shadow nested fields");
Reject(fixture.Replace("\"optional\":false", "\"optional\":true,\"optional\":false"), "repeated dependency property rejected");
Reject(fixture.Replace("\"mods\":", "\"unused\":" + new string('[', 40) + new string(']', 40) + ",\"mods\":"), "depth limit applies during reading, even for ignored fields");
Reject(fixture + " {}", "trailing JSON object rejected");
Reject(fixture.Replace("/Framework/releases/", "/Old/releases/"), "mismatched release repository rejected");
Reject(fixture.Replace("/tag/v1.10.0", "/tag/v1.1.0"), "mismatched release tag rejected");
Reject(fixture.Replace("\"releaseTag\":\"v2.0.0\"", "\"releaseTag\":null"), "published release requires a tag");
Reject(fixture.Replace("\"replacementRepository\":", "\"replacementMinimumVersion\":\"bad\",\"replacementRepository\":"), "invalid minimum replacement rejected");
Reject(fixture.Replace("\"status\": \"active\"", "\"status\": \"unreleased\""), "unreleased repository cannot claim published components");
foreach (var tail in new[] { "Other/issues", "../releases", "Mod/releases/tag/../issues", "Mod/releases/tag/%2e%2e/issues", "Mod/releases/tag/x%0a", "Mod/releases/tag/v?query=1", "Mod/releases/tag/v#fragment", "Mod/releases/tag/v\\page" })
    Check(!Catalog.SafeLink("https://github.com/Silverpine-Modding/" + tail), "non-release or ambiguous path blocked: " + tail);
Check(Catalog.SafeLink("https://github.com/Silverpine-Modding/releases-tools/releases"), "repository names can start with releases");
Check(Catalog.SafeLink("https://github.com/Silverpine-Modding/Mod/releases/tag/build/v1.0%2Bmetadata"), "nested release tags accepted");
var mixed = Comparison.Compare(catalog, new[] { Local("framework", "2.0"), Local("legacy", "1.0") }).Single(r=>r.Name=="Framework");
Check(mixed.Status=="Check installation" && mixed.Details.Any(d=>d.Contains("downgrade")), "mixed older and newer components show a downgrade caution");
Check(Comparison.Compare(catalog, new[]{ Local("framework","1.10","patcher") }).Single(r=>r.Name=="Framework").Status=="Check installation", "wrong identity kind never reports up to date");
var available = Comparison.Compare(catalog, Array.Empty<LocalMod>());
Check(available.Single(r=>r.Name=="Consumer").Details.Any(d=>d.Contains("framework") && d.Contains("not loaded")), "uninstalled mods include dependency information");
Check(available.All(r=>!r.NeedsAttention), "uninstalled obsolete repository never counts as an installation issue");
var unknown = Comparison.Compare(catalog, new[] { Local("unk","1.0"),Local("UNK","2.0") }).Single(r=>r.IsInstalled);
Check(unknown.NeedsAttention && unknown.Installed.Contains("2.0"), "unknown duplicate IDs are grouped and flagged");
var view = new UpdateList();
Check(view.Refresh(rows, "", false, false) && view.Visible.Count==4 && view.Summary=="2 updates, 1 obsolete, 0 to review", "installed list and counts");
Check(!view.Refresh(rows, "", false, false), "unchanged GUI events reuse cached filtering");
view.Refresh(rows, "compatibility", true, false);
Check(view.Visible.Single().Name=="Framework", "search includes bundled component names");
view.Select(view.Visible.Single());
var refreshed = Comparison.Compare(catalog, new[] { Local("framework", "2.0") });
view.Refresh(refreshed, "", false, false);
Check(view.Selected?.Status=="Newer local build", "selection follows the repository across refreshes");
view.Refresh(refreshed, "", true, true);
Check(view.Selected==null && view.Visible.Count==0, "filters clear hidden selections and exclude unavailable issues");
var twins = new[] { Local("one","1.0"), Local("two","1.1") };
twins[0].Name=twins[1].Name="Same display name";
view.Refresh(Comparison.Compare(catalog,twins), "", false, false);
view.Select(view.Visible.Single(r=>r.Installed=="1.1"));
twins[1].Version="1.2";
view.Refresh(Comparison.Compare(catalog,twins), "", false, false);
Check(view.Selected?.Installed=="1.2", "same-name unknown mods use distinct IDs");
view.Refresh(Comparison.Compare(catalog,new[]{twins[0]}), "", false, false);
Check(view.Selected==null, "disappearing entry removes its stale details");
var large = Enumerable.Range(0,1000).Select(id=>new UpdateRow {Key="id"+id,Name="Mod"+id,IsInstalled=true}).ToArray();
view.Refresh(large, "", false, false);
Check(view.Range(0,380)==(0,10) && view.Range(39,380)==(1,12) && view.Range(90000,380)==(990,1000), "virtual list includes partial rows and clamps at the bottom");
view.Refresh(large, "absent", false, false);
Check(view.Range(10000,380)==(0,0), "empty filtered list has no out-of-range controls");
var service = new UpdateService();
Check(UnityWebRequest.Sent.Count == 0, "service creation does not contact GitHub");
Check(GameObject.Created == 0, "service initialization does not create a bootstrap Unity host");
UnityWebRequest.Next = new();
UnityWebRequest.Next.Text = fixture;
service.Open(); service.Open(); service.Check(); MonoBehaviour.Latest.Finish();
var request = UnityWebRequest.Sent.Single();
Check(request.Url == UpdateService.CatalogUrl && request.Method == "GET" && request.Headers["Cache-Control"] == "no-cache" && request.timeout == 25 && request.redirectLimit == 0 && request.Disposed,
    "one bounded, redirect-free request is disposed after success");
Check(service.Catalog != null && service.Error == "" && !service.Busy, "successful network result populates catalog");
service.Check();
Check(UnityWebRequest.Sent.Count == 1, "cooldown prevents repeat requests");
Time.realtimeSinceStartupAsDouble = 31;
UnityWebRequest.Next = new() { result=UnityWebRequest.Result.ConnectionError, error="offline", responseCode=0 };
service.Check(); MonoBehaviour.Latest.Finish();
Check(service.Catalog != null && service.Error.Contains("offline") && !service.Busy, "offline check retains previous results and reports failure");
Time.realtimeSinceStartupAsDouble = 62;
UnityWebRequest.Next = new();
UnityWebRequest.Next.Text = "<html>error</html>";
service.Check(); MonoBehaviour.Latest.Finish();
Check(service.Catalog != null && service.Error.Contains("Could not read") && !service.Busy, "malformed network response preserves last successful catalog");
Time.realtimeSinceStartupAsDouble = 93;
UnityWebRequest.Next = new() { downloadedBytes=3*1024*1024 };
service.Check(); MonoBehaviour.Latest.Finish();
Check(service.Error.Contains("limit") && !service.Busy, "oversized response is rejected");
Time.realtimeSinceStartupAsDouble = 124;
UnityWebRequest.Next = new() { ThrowOnSend=true };
service.Check(); MonoBehaviour.Latest.Finish();
Check(service.Error.Contains("Could not start") && !service.Busy && UnityWebRequest.Next.Disposed,
    "request startup exception releases busy state and request");
Check(GameObject.Created == 1, "healthy runtime host is reused between checks");
var destroyed = MonoBehaviour.Latest;
var cached = service.Catalog;
destroyed.Destroyed = true;
Check(destroyed == null && !ReferenceEquals(destroyed, null), "test models Unity's destroyed-object null semantics");
Time.realtimeSinceStartupAsDouble = 155;
UnityWebRequest.Next = new();
UnityWebRequest.Next.Text = fixture;
service.Check();
Check(!ReferenceEquals(MonoBehaviour.Latest, destroyed) && ReferenceEquals(cached, service.Catalog),
    "destroyed native host is replaced without losing cached results");
MonoBehaviour.Latest.Finish();
Check(service.Error == "" && !service.Busy, "checking succeeds after a destroyed host is recreated");
Time.realtimeSinceStartupAsDouble = 186;
var interruptedRequest = new Response();
interruptedRequest.Operation.isDone = false;
UnityWebRequest.Next = interruptedRequest;
service.Check();
var oldRunner = MonoBehaviour.Latest;
oldRunner.Tick();
var stoppedRoutine = oldRunner.Pending;
cached = service.Catalog;
int sentBeforeCleanup = UnityWebRequest.Sent.Count;
oldRunner.Enabled = false;
oldRunner.Callback("OnDisable");
Check(interruptedRequest.Aborted && interruptedRequest.Disposed && !service.Busy && service.CanCheck,
    "scene interruption aborts/disposes HTTP and releases busy state for retry");
Check(ReferenceEquals(cached, service.Catalog) && service.Error.Contains("interrupted") &&
    UnityWebRequest.Sent.Count == sentBeforeCleanup,
    "scene cleanup retains results and never initiates another request");
var retried = new Response();
retried.Operation.isDone = false;
retried.Text = fixture;
UnityWebRequest.Next = retried;
service.Check();
var newRunner = MonoBehaviour.Latest;
newRunner.Tick();
Check(!ReferenceEquals(newRunner, oldRunner), "disabled host is replaced on explicit retry");
oldRunner.Destroyed = true;
oldRunner.Callback("OnDestroy");
((IDisposable)stoppedRoutine!).Dispose();
Check(interruptedRequest.Disposals == 1, "interrupted request disposed exactly once after late cleanup");
Check(service.Busy && !retried.Aborted && !retried.Disposed,
    "late destruction/disposal of old host cannot cancel the new request");
retried.Operation.isDone = true;
newRunner.Finish();
Check(service.Error == "" && !service.Busy && retried.Disposed, "retry after scene cleanup completes successfully");
Time.realtimeSinceStartupAsDouble = 217;
MonoBehaviour.FailNextStart = true;
service.Check();
Check(!service.Busy && service.CanCheck && service.Error.Contains("Could not start the update check"),
    "coroutine startup failure does not leave the menu stuck checking");
var offline = new UpdateService();
UnityWebRequest.Next = new() { result = UnityWebRequest.Result.ConnectionError, error = "no network" };
offline.Open();
MonoBehaviour.Latest.Finish();
int sent = UnityWebRequest.Sent.Count;
Time.realtimeSinceStartupAsDouble += 31;
offline.Open();
Check(offline.CanCheck && !offline.Busy && offline.Error.Contains("no network") && UnityWebRequest.Sent.Count==sent, "reopening after a failed first request never silently retries");
UnityWebRequest.Next = new() { Text = "\uFEFF" + fixture };
offline.Check();
MonoBehaviour.Latest.Finish();
Check(offline.Catalog != null && offline.Error=="" && UnityWebRequest.Sent.Count==sent+1, "explicit retry accepts UTF-8 BOM and clears previous failure");
Check(ModInventory.CaptureThread == Environment.CurrentManagedThreadId, "inventory capture stays on the calling thread");
Time.realtimeSinceStartupAsDouble += 29.1;
Check(!offline.CanCheck && offline.Cooldown==1, "fractional cooldown rounds up to one second");
Time.realtimeSinceStartupAsDouble += 0.9;
Check(offline.CanCheck && offline.Cooldown==0, "cooldown expires after thirty seconds");
var successfulTime = offline.CheckedAt;
var successfulRows = offline.Rows;
var successfulCatalog = offline.Catalog;
ModInventory.Fail=true;
UnityWebRequest.Next = new(){Text=fixture.Replace("Consumer","Changed")};
offline.Check();
MonoBehaviour.Latest.Finish();
Check(offline.Error.Contains("installed mods") && offline.CheckedAt==successfulTime && ReferenceEquals(offline.Rows,successfulRows) && ReferenceEquals(offline.Catalog,successfulCatalog),
    "failed inventory capture preserves the previous catalog, time and rows together");
offline.Open();
Check(!offline.Busy && ReferenceEquals(offline.Rows,successfulRows), "inventory failure on reopening cannot break the window");
ModInventory.Fail=false;
ModInventory.Next.Mods.Add(new InstalledModInfo { Id="consumer", Name="Consumer", Version=new Version(1,2), Kind="plugin" });
ModInventory.Next.Warnings.Add("unreadable patcher");
sent = UnityWebRequest.Sent.Count;
offline.Open();
Check(offline.Rows.Single(r=>r.IsInstalled).Installed=="1.2" && offline.InventoryWarnings.Count==1 &&
    offline.CheckedAt==successfulTime && UnityWebRequest.Sent.Count==sent, "reopening refreshes local inventory without fetching or changing the successful check time");
void Simulate(Response response)
{
    Time.realtimeSinceStartupAsDouble+=31;
    UnityWebRequest.Next=response;
    offline.Check();
    MonoBehaviour.Latest.Finish();
    Check(!offline.Busy && response.Disposals==1, "request released on completion");
}
Simulate(new Response { NullOperation=true });
Check(offline.Error.Contains("Could not start"), "null request operation is reported");
Simulate(new Response { responseCode=304, Text=fixture });
Check(offline.Error.Contains("304"), "non-200 payload rejected");
Simulate(new Response { Raw=new byte[] { 0xff, 0xfe, 0x7b, 0x7d } });
Check(offline.Error.Contains("Could not read"), "invalid UTF-8 does not replace cached results");
var oversized = new Response { ContentLength=Catalog.MaxBytes+1 };
oversized.Operation.isDone=false;
Simulate(oversized);
Check(offline.Error.Contains("limit") && oversized.Aborted, "oversized header stops an in-progress transfer with a size error");
Simulate(new Response { Raw=new byte[Catalog.MaxBytes+1] });
Check(offline.Error.Contains("limit"), "oversize decompressed body reports limit before network error");
var download = new CatalogDownload();
byte[] buffer = new byte[65536];
for(int i=0; i<32; ++i) if(!download.Deliver(buffer, buffer.Length)) throw new Exception("rejected within limit");
Check(!download.TooLarge && download.Bytes.Count==Catalog.MaxBytes && !download.Deliver(buffer, 1) &&
    download.TooLarge && download.Bytes.Count==Catalog.MaxBytes, "incremental body accepts exactly 2 MiB and rejects the next byte without retaining it");
var partial = new CatalogDownload();
Check(partial.Deliver(new byte[]{1,2,3},2) && partial.Deliver(new byte[]{4,5,6},1) && partial.Bytes.SequenceEqual(new byte[]{1,2,4}), "reused Unity buffer contributes only the received bytes");
Time.realtimeSinceStartupAsDouble+=31;
UnityWebRequest.Next=new(){ThrowOnAbort=true};
UnityWebRequest.Next.Operation.isDone=false;
offline.Check();
MonoBehaviour.Latest.Tick();
var abandoned = MonoBehaviour.Latest.Pending;
MonoBehaviour.Latest.Enabled=false;
MonoBehaviour.Latest.Callback("OnDisable");
Check(offline.CanCheck && UnityWebRequest.Next.Disposals==1 && !abandoned!.MoveNext(), "abort failure still cleans up and prevents a stale continuation");
UnityWebRequest.Next=new(){ Text=fixture };
offline.Check();
MonoBehaviour.Latest.Finish();
Check(offline.Error=="" && !offline.Busy && offline.Catalog!=null, "success after cleanup resets error state");
ModInventory.Fail=true;
offline.Open();
Check(offline.Error.Contains("installed mods"), "failed cached inventory refresh is reported");
ModInventory.Fail=false;
offline.Open();
Check(offline.Error=="", "successful local refresh clears a transient local error");
Simulate(new Response { result=UnityWebRequest.Result.ConnectionError, error="offline" });
offline.Open();
Check(offline.Error.Contains("offline"), "local-only refresh retains a failed online check warning");
if (args.Length > 0)
{
    var real = Catalog.Parse(File.ReadAllText(args[0]));
    Check(real.Mods.All(m => !m.Repository.EndsWith("SILCStudio")), "standalone SILC Studio excluded");
    Check(real.Mods.Count >= 55, "current organization mod coverage");
    Check(real.Mods.Count(m=>m.Status=="obsolete" && (m.Repository.EndsWith("CustomItemFreezeFix") || m.Repository.EndsWith("CustomItemPromptPatcher")))==2, "both obsolete item fixes mapped");
    Check(real.Mods.Single(m=>m.Repository.EndsWith("Modding-Tools")).Components.Count==2, "published framework GUIDs extracted");
    var actual = real.Mods.SelectMany(m=>m.Components).Select(c=>Local(c.Id,c.Version,c.Kind)).ToList();
    var exact = Comparison.Compare(real,actual);
    Check(exact.All(r=>!r.IsInstalled || r.Status is "Up to date" or "Obsolete"), "all real published component versions round-trip without false updates");
    Check(exact.Count==real.Mods.Count, "every real component maps to exactly one repository");
    Console.WriteLine("Validated real catalog: " + real.Mods.Count + " mods.");
}
Console.WriteLine(count + " checks passed.");

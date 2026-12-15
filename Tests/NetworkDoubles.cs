using System.Collections;

// Exercise the production coroutine without Unity native libraries or live HTTP.
namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static bool operator ==(Object? left, Object? right) =>
            ReferenceEquals(left, right) || ((ReferenceEquals(left, null) || left.Destroyed) && (ReferenceEquals(right, null) || right.Destroyed));
        public static bool operator !=(Object? left, Object? right) => !(left == right);
        public override bool Equals(object? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        protected static void DontDestroyOnLoad(Object root) { }
        protected static void Destroy(Object root) => root.Destroyed = true;
    }
    public class GameObject : Object
    {
        public static int Created;
        public GameObject(string name) => Created++;
        public T AddComponent<T>() where T : MonoBehaviour
        {
            var component = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
            MonoBehaviour.Latest = component;
            return component;
        }
    }
    public class MonoBehaviour : Object
    {
        public static MonoBehaviour Latest = null!;
        public static bool FailNextStart;
        public bool Enabled = true;
        public bool isActiveAndEnabled => !Destroyed && Enabled;
        public IEnumerator? Pending;
        protected void StartCoroutine(IEnumerator routine)
        {
            if (Destroyed) throw new NullReferenceException("Native Unity object was destroyed");
            if (FailNextStart) { FailNextStart=false; throw new InvalidOperationException("Coroutine start failed"); }
            Pending = routine;
        }
        protected void StopAllCoroutines() => Pending = null; // Deliberately do not dispose the enumerator.
        public void Callback(string name) => GetType().GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(this, null);
        public void Tick() => Pending!.MoveNext();
        public void Finish()
        {
            var timeout = System.Diagnostics.Stopwatch.StartNew();
            while (Pending!.MoveNext())
            {
                if (timeout.Elapsed.TotalSeconds > 5) throw new Exception("Coroutine did not finish");
                Thread.Sleep(1);
            }
        }
    }
    public static class Time { public static double realtimeSinceStartupAsDouble; }
}
namespace UnityEngine.Networking
{
    public sealed class UnityWebRequestAsyncOperation { public bool isDone = true; }
    public abstract class DownloadHandlerScript
    {
        protected DownloadHandlerScript(byte[] buffer) { }
        protected abstract bool ReceiveData(byte[] data, int length);
        protected abstract void ReceiveContentLengthHeader(ulong length);
        public void Header(ulong length) => ReceiveContentLengthHeader(length);
        public bool Deliver(byte[] data, int length) => ReceiveData(data, length);
    }
    public sealed class Response
    {
        public bool ThrowOnSend, Aborted, ThrowOnAbort, NullOperation;
        public int Disposals;
        public bool Disposed => Disposals != 0;
        public UnityWebRequest.Result result;
        public long responseCode = 200;
        public string? error;
        public ulong downloadedBytes;
        public string Text = "";
        public byte[]? Raw;
        public ulong? ContentLength;
        public readonly UnityWebRequestAsyncOperation Operation = new();
    }
    public sealed class UnityWebRequest : IDisposable
    {
        public enum Result { Success, ConnectionError }
        public static readonly List<UnityWebRequest> Sent = new();
        public static Response Next = new();
        private readonly Response response = Next;
        public string Url, Method;
        public int timeout, redirectLimit;
        public Result result => response.result;
        public long responseCode => response.responseCode;
        public string? error => response.error;
        public ulong downloadedBytes => response.downloadedBytes;
        public bool Disposed => response.Disposed;
        public DownloadHandlerScript downloadHandler = null!;
        public readonly Dictionary<string,string> Headers = new();
        public UnityWebRequest(string url, string method) { Url = url; Method = method; }
        public UnityWebRequestAsyncOperation? SendWebRequest()
        {
            Sent.Add(this);
            if (response.ThrowOnSend) throw new Exception("offline");
            if (response.NullOperation) return null;
            if (response.ContentLength.HasValue) downloadHandler.Header(response.ContentLength.Value);
            var data = response.Raw ?? System.Text.Encoding.UTF8.GetBytes(response.Text);
            if (!downloadHandler.Deliver(data, data.Length)) response.result = Result.ConnectionError;
            return response.Operation;
        }
        public void SetRequestHeader(string key,string value) => Headers[key]=value;
        public void Abort()
        {
            response.Aborted=true;
            if (response.ThrowOnAbort) throw new Exception("Abort failed");
            response.result=Result.ConnectionError;
            response.error="aborted";
            response.Operation.isDone=true;
        }
        public void Dispose() => response.Disposals++;
    }
}
namespace Silverpine.ModdingTools
{
    public sealed class InstalledModInfo
    {
        public string Id="", Name="", Kind="";
        public Version Version=new(1,0);
    }
    public sealed class ModInventorySnapshot
    {
        public List<InstalledModInfo> Mods=new();
        public List<string> Warnings=new();
    }
    public static class ModInventory
    {
        public static bool Fail;
        public static int CaptureThread;
        public static ModInventorySnapshot Next = new();
        public static ModInventorySnapshot Capture()
        {
            CaptureThread = Environment.CurrentManagedThreadId;
            return Fail ? throw new Exception("scan failure") : Next;
        }
    }
}

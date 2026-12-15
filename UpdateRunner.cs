using System;
using System.Collections;
using UnityEngine;

namespace Silverpine.ModUpdateChecker;

/// <summary>Disposable Unity host, recreated after Silverpine cleans up runtime objects.</summary>
internal sealed class UpdateRunner : MonoBehaviour
{
    private static UpdateRunner? instance;
    private Action? interrupted;

    internal static void Run(IEnumerator routine, Action onInterrupted)
    {
        // Unity's overloaded null check detects a destroyed native object even when
        // its managed wrapper is still reachable. Do not replace with ?? or ??=.
        if (instance == null || !instance.isActiveAndEnabled)
        {
            var root = new GameObject("SilverpineModUpdateChecker");
            try
            {
                DontDestroyOnLoad(root);
                instance = root.AddComponent<UpdateRunner>();
            }
            catch
            {
                Destroy(root);
                throw;
            }
        }
        instance.interrupted = onInterrupted;
        try { instance.StartCoroutine(routine); }
        catch
        {
            instance.interrupted = null;
            throw;
        }
    }

    private void OnDisable() => Interrupt();
    private void OnDestroy()
    {
        Interrupt();
        if (ReferenceEquals(instance, this)) instance = null;
    }
    private void Interrupt()
    {
        var callback = interrupted;
        interrupted = null;
        // Unity does not guarantee disposal of a stopped coroutine's enumerator.
        // Explicitly abort/dispose its HTTP request and release the service's busy state.
        if (callback == null) return;
        try { callback(); }
        finally { StopAllCoroutines(); }
    }
}

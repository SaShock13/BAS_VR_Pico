using System;
using System.Collections;
using UnityEngine;

public sealed class GeometryCollisionBlink : MonoBehaviour
{
    internal void Begin(Action<bool> pulse) => StartCoroutine(Blink(pulse));

    private static IEnumerator Blink(Action<bool> pulse)
    {
        var interval = new WaitForSecondsRealtime(0.4f);
        while (true)
        {
            pulse(true);
            yield return interval;
            pulse(false);
            yield return interval;
        }
    }
}

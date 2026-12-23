using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class PhotoCapture
{
    // Both dimensions are bounded: an unusually tall XR mirror must not multiply capture cost.
    public static Vector2Int Size(float aspect)
    {
        aspect = Mathf.Clamp(aspect, .5f, 2f);
        return aspect >= 1f ? new Vector2Int(1280, Mathf.RoundToInt(1280 / aspect))
            : new Vector2Int(Mathf.RoundToInt(1280 * aspect), 1280);
    }

    public static byte[] Render(Camera source)
    {
        GameObject cameraObject = null;
        RenderTexture target = null;
        Texture2D pixels = null;
        var previous = RenderTexture.active;
        try
        {
            cameraObject = new GameObject("Photo capture camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.CopyFrom(source);
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = LayerMask.GetMask("PhotoDrone");
            if (camera.cullingMask == 0) throw new InvalidOperationException("Не настроен слой PhotoDrone.");
            camera.allowHDR = false;
            camera.allowMSAA = false;
            var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            data.allowXRRendering = false;
            data.renderPostProcessing = false;
            data.renderShadows = false;
            var size = Size(source.aspect);
            camera.aspect = (float)size.x / size.y;
            target = RenderTexture.GetTemporary(size.x, size.y, 24, RenderTextureFormat.ARGB32);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(camera, request)) throw new InvalidOperationException("Рендер снимков недоступен.");
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = target;
            pixels = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0, false);
            return pixels.EncodeToPNG();
        }
        finally
        {
            RenderTexture.active = previous;
            if (target != null) RenderTexture.ReleaseTemporary(target);
            Release(pixels);
            Release(cameraObject);
        }
    }

    internal static void Release(UnityEngine.Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(target);
        else UnityEngine.Object.DestroyImmediate(target);
    }
}

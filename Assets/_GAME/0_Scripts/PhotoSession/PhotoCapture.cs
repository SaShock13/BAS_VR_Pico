using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class PhotoCapture
{
    // Both dimensions are bounded: an unusually tall XR mirror must not multiply capture cost.
    public static Vector2Int Size(float aspect)
    {
        aspect = Mathf.Clamp(aspect, .125f, 8f);
        return aspect >= 1f ? new Vector2Int(1280, Mathf.RoundToInt(1280 / aspect))
            : new Vector2Int(Mathf.RoundToInt(1280 * aspect), 1280);
    }

    public static Rect ViewportBounds(Camera source, RectTransform frame)
    {
        var corners = new Vector3[4];
        frame.GetWorldCorners(corners);
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        foreach (var corner in corners)
        {
            var point = source.WorldToViewportPoint(corner);
            if (point.z <= source.nearClipPlane)
                throw new InvalidOperationException("Повернитесь к дрону перед снимком.");
            min = Vector2.Min(min, new Vector2(point.x, point.y));
            max = Vector2.Max(max, new Vector2(point.x, point.y));
        }
        return ClipRegion(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
    }

    private static Rect ClipRegion(Rect region)
    {
        var clipped = Rect.MinMaxRect(Mathf.Clamp01(region.xMin), Mathf.Clamp01(region.yMin),
            Mathf.Clamp01(region.xMax), Mathf.Clamp01(region.yMax));
        if (clipped.width < .001f || clipped.height < .001f)
            throw new InvalidOperationException("Область снимка вне поля зрения. Повернитесь к дрону.");
        return clipped;
    }

    public static byte[] Render(Camera source, Rect? captureRegion = null)
    {
        var region = ClipRegion(captureRegion ?? new Rect(0, 0, 1, 1));
        var projection = source.projectionMatrix;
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
            float aspect = Mathf.Abs(projection.m11 / projection.m00) * region.width / region.height;
            var size = Size(aspect);
            camera.aspect = (float)size.x / size.y;
            camera.rect = new Rect(0, 0, 1, 1);
            // Map the chosen sub-rectangle of the player's view onto the complete PNG.
            // This renders only the requested region without a full-frame texture/copy pass.
            var crop = Matrix4x4.identity;
            crop.m00 = 1f / region.width;
            crop.m11 = 1f / region.height;
            crop.m03 = (1f - 2f * region.center.x) / region.width;
            crop.m13 = (1f - 2f * region.center.y) / region.height;
            camera.projectionMatrix = crop * projection;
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

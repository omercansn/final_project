using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Bridge C# → PddaCamera.jslib for browser-side webcam capture.
///
/// Usage:
///   - Call <see cref="StartCapture"/> after the player has consented to
///     the camera (i.e. clicked Play with the camera toggle on).
///   - The plugin handles the getUserMedia prompt, periodic frame capture
///     and POSTing the JPEG to /upload_frame on the server.
///   - In Editor / non-WebGL builds every method is a no-op so existing
///     code paths remain untouched.
/// </summary>
public static class PddaWebCamera
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void PddaStartCamera(
        string uploadUrl,
        string sessionToken,
        int intervalMs
    );
    [DllImport("__Internal")] private static extern void PddaStopCamera();
    [DllImport("__Internal")] private static extern int PddaIsCameraActive();
    [DllImport("__Internal")] private static extern string PddaGetCameraError();
#endif

    /// <summary>Begin browser-camera capture and frame upload.</summary>
    /// <param name="uploadUrl">Absolute URL of the /upload_frame endpoint.</param>
    /// <param name="sessionToken">X-Session-Token issued by /start_session.</param>
    /// <param name="intervalMs">Capture cadence in milliseconds (default 2000).</param>
    public static void StartCapture(string uploadUrl, string sessionToken, int intervalMs = 2000)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        PddaStartCamera(uploadUrl, sessionToken, intervalMs);
#endif
    }

    public static void StopCapture()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        PddaStopCamera();
#endif
    }

    public static bool IsActive
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return PddaIsCameraActive() == 1;
#else
            return false;
#endif
        }
    }

    public static string LastError
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return PddaGetCameraError() ?? "";
#else
            return "";
#endif
        }
    }
}

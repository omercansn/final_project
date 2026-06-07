using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Pont C# → PddaCamera.jslib pour la capture webcam côté navigateur.
///
/// Utilisation :
///   - Appeler <see cref="StartCapture"/> après que le joueur a consenti
///     à la caméra (c.-à-d. cliqué sur Jouer avec le toggle caméra activé).
///   - Le plugin gère la demande getUserMedia, la capture périodique de frames
///     et l'envoi en POST du JPEG vers /upload_frame sur le serveur.
///   - En mode Éditeur / builds non-WebGL, chaque méthode est une no-op afin
///     que les chemins de code existants restent intacts.
///
/// Note : en Editeur le serveur Python local utilise cv2.VideoCapture
/// (emotion_analyzer.py, PDDA_EMOTION=on) pour lire la webcam directement —
/// pas besoin d'envoyer des frames depuis Unity.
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

    /// <summary>Démarrer la capture caméra navigateur et l'envoi des frames.</summary>
    /// <param name="uploadUrl">URL absolue du point d'accès /upload_frame.</param>
    /// <param name="sessionToken">X-Session-Token émis par /start_session.</param>
    /// <param name="intervalMs">Cadence de capture en millisecondes (défaut 2000).</param>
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

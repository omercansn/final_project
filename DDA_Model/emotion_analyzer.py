"""
Analyseur d'émotion en temps réel via webcam (Phase 3+).

Ce module utilise OpenCV et MediaPipe Face Mesh pour capturer les
expressions faciales du joueur et calculer un score de valence
émotionnelle v ∈ [0, 1], où :
    - 0.0 = stress élevé / expression négative
    - 0.5 = état neutre
    - 1.0 = état positif / détendu

Le score de valence est exposé via un objet thread-safe
(EmotionState) que le serveur API peut consulter à chaque
cycle de décision, enrichissant ainsi le vecteur d'état PDDA
de R^10 à R^11.

Architecture :
    - Le module s'exécute dans un thread daemon séparé
    - La caméra est lue à ~2 FPS (suffisant pour l'analyse faciale)
    - Aucune image n'est stockée (conformité vie privée)

Utilisation autonome (test) :
    python emotion_analyzer.py
"""

import threading
import time
from dataclasses import dataclass, field

import cv2
import mediapipe as mp
import numpy as np


# =====================================================================
#  1.  ÉTAT PARTAGÉ THREAD-SAFE
# =====================================================================


@dataclass
class EmotionState:
    """État émotionnel partagé entre le thread caméra et l'API.

    Attributs:
        valence: Score de valence émotionnelle [0, 1].
        is_active: Indique si l'analyseur est en cours d'exécution.
        last_update: Timestamp de la dernière mise à jour.
        face_detected: Indique si un visage a été détecté.
    """

    valence: float = 0.5
    is_active: bool = False
    last_update: float = 0.0
    face_detected: bool = False
    _lock: threading.Lock = field(default_factory=threading.Lock, repr=False)

    def update(self, valence: float, face_detected: bool) -> None:
        """Mettre à jour l'état de manière thread-safe.

        Args:
            valence: Nouveau score de valence [0, 1].
            face_detected: True si un visage a été détecté.
        """
        with self._lock:
            self.valence = max(0.0, min(1.0, valence))
            self.face_detected = face_detected
            self.last_update = time.time()

    def get_valence(self) -> float:
        """Obtenir le score de valence courant de manière thread-safe.

        Returns:
            Score de valence [0, 1]. Retourne 0.5 (neutre) si aucune
            mise à jour récente (> 10 secondes) ou pas de visage.
        """
        with self._lock:
            # Si pas de mise à jour récente, retourner valeur neutre
            if time.time() - self.last_update > 10.0:
                return 0.5
            if not self.face_detected:
                return 0.5
            return self.valence


# Instance globale partagée avec le serveur API
emotion_state = EmotionState()


# =====================================================================
#  2.  CALCUL DE LA VALENCE À PARTIR DES LANDMARKS
# =====================================================================

# Indices des landmarks faciaux clés (MediaPipe Face Mesh 468 points)
# Référence : https://github.com/google/mediapipe/blob/master/mediapipe/modules/face_geometry/data/canonical_face_model_uv_visualization.png

# Coins de la bouche
_MOUTH_LEFT = 61
_MOUTH_RIGHT = 291
# Lèvre supérieure (centre haut)
_UPPER_LIP = 13
# Lèvre inférieure (centre bas)
_LOWER_LIP = 14
# Sourcils intérieurs
_LEFT_BROW_INNER = 107
_RIGHT_BROW_INNER = 336
# Yeux (haut)
_LEFT_EYE_TOP = 159
_RIGHT_EYE_TOP = 386


def _compute_valence(landmarks: list, img_h: int, img_w: int) -> float:
    """Calculer le score de valence à partir des landmarks faciaux.

    La valence est estimée via deux signaux combinés :
        1. Ratio d'ouverture de la bouche (sourire → haute valence)
        2. Position des sourcils (sourcils levés → haute valence)

    Args:
        landmarks: Liste des 468 landmarks MediaPipe Face Mesh.
        img_h: Hauteur de l'image en pixels.
        img_w: Largeur de l'image en pixels.

    Returns:
        Score de valence normalisé [0, 1].
    """

    def _get_point(idx: int) -> np.ndarray:
        """Extraire les coordonnées (x, y) d'un landmark."""
        lm = landmarks[idx]
        return np.array([lm.x * img_w, lm.y * img_h])

    # --- Signal 1 : Ratio de sourire ---
    # Largeur de la bouche (distance entre les coins)
    mouth_left = _get_point(_MOUTH_LEFT)
    mouth_right = _get_point(_MOUTH_RIGHT)
    mouth_width = np.linalg.norm(mouth_right - mouth_left)

    # Ouverture de la bouche (distance lèvre sup / inf)
    upper_lip = _get_point(_UPPER_LIP)
    lower_lip = _get_point(_LOWER_LIP)
    mouth_open = np.linalg.norm(lower_lip - upper_lip)

    # Ratio normalisé (bouche fermée ≈ 0.05, sourire large ≈ 0.3+)
    smile_ratio = mouth_open / (mouth_width + 1e-6)
    # Normaliser en [0, 1] avec une plage raisonnable
    smile_score = np.clip((smile_ratio - 0.02) / 0.30, 0.0, 1.0)

    # --- Signal 2 : Position des sourcils ---
    # Distance verticale entre les sourcils et le haut des yeux
    left_brow = _get_point(_LEFT_BROW_INNER)
    right_brow = _get_point(_RIGHT_BROW_INNER)
    left_eye = _get_point(_LEFT_EYE_TOP)
    right_eye = _get_point(_RIGHT_EYE_TOP)

    # Distance verticale sourcil-œil (sourcils levés → grande distance)
    brow_dist_left = abs(left_eye[1] - left_brow[1])
    brow_dist_right = abs(right_eye[1] - right_brow[1])
    brow_dist_avg = (brow_dist_left + brow_dist_right) / 2.0

    # Normaliser (distance typique : 15-40 px sur une image 480p)
    brow_score = np.clip((brow_dist_avg - 10.0) / 35.0, 0.0, 1.0)

    # --- Combinaison pondérée ---
    valence = 0.65 * smile_score + 0.35 * brow_score

    return float(np.clip(valence, 0.0, 1.0))


# =====================================================================
#  3.  BOUCLE DE CAPTURE CAMÉRA (THREAD DAEMON)
# =====================================================================


def _camera_loop(
    camera_index: int = 0,
    target_fps: float = 2.0,
) -> None:
    """Boucle principale de capture et d'analyse faciale.

    Cette fonction est conçue pour s'exécuter dans un thread daemon.
    Elle capture des images de la webcam, détecte les visages via
    MediaPipe Face Mesh, et met à jour l'état émotionnel global.

    Args:
        camera_index: Index de la caméra (0 = webcam par défaut).
        target_fps: Fréquence d'analyse cible en Hz (2 = une
                    analyse toutes les 500 ms).
    """
    interval = 1.0 / target_fps

    # Initialiser MediaPipe Face Mesh
    mp_face_mesh = mp.solutions.face_mesh
    face_mesh = mp_face_mesh.FaceMesh(
        static_image_mode=False,
        max_num_faces=1,
        refine_landmarks=True,
        min_detection_confidence=0.5,
        min_tracking_confidence=0.5,
    )

    cap = cv2.VideoCapture(camera_index)
    if not cap.isOpened():
        print("[EmotionAnalyzer] ERREUR : impossible d'ouvrir la caméra.")
        emotion_state.is_active = False
        return

    emotion_state.is_active = True
    print(f"[EmotionAnalyzer] Caméra ouverte (index={camera_index}, cible={target_fps} FPS)")

    try:
        while emotion_state.is_active:
            start = time.time()

            ret, frame = cap.read()
            if not ret:
                time.sleep(interval)
                continue

            # Convertir BGR → RGB pour MediaPipe
            rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
            results = face_mesh.process(rgb)

            if results.multi_face_landmarks:
                landmarks = results.multi_face_landmarks[0].landmark
                h, w = frame.shape[:2]
                valence = _compute_valence(landmarks, h, w)
                emotion_state.update(valence, face_detected=True)
            else:
                emotion_state.update(0.5, face_detected=False)

            # Respecter la cadence cible
            elapsed = time.time() - start
            if elapsed < interval:
                time.sleep(interval - elapsed)

    except Exception as e:
        print(f"[EmotionAnalyzer] Erreur dans la boucle : {e}")
    finally:
        cap.release()
        face_mesh.close()
        emotion_state.is_active = False
        print("[EmotionAnalyzer] Caméra libérée, thread terminé.")


# =====================================================================
#  4.  FONCTIONS UTILITAIRES
# =====================================================================


def start_emotion_analyzer(camera_index: int = 0) -> threading.Thread:
    """Démarrer l'analyseur d'émotion dans un thread daemon.

    Le thread s'arrête automatiquement si le processus principal
    se termine (daemon=True).

    Args:
        camera_index: Index de la caméra à utiliser.

    Returns:
        Référence au thread démarré.
    """
    thread = threading.Thread(
        target=_camera_loop,
        args=(camera_index,),
        daemon=True,
        name="EmotionAnalyzerThread",
    )
    thread.start()
    return thread


def stop_emotion_analyzer() -> None:
    """Arrêter proprement l'analyseur d'émotion."""
    emotion_state.is_active = False


# =====================================================================
#  5.  POINT D'ENTRÉE AUTONOME (TEST)
# =====================================================================


def main() -> None:
    """Tester l'analyseur en mode autonome avec affichage console."""
    print("=" * 50)
    print("  Test de l'analyseur d'émotion (Ctrl+C pour quitter)")
    print("=" * 50)

    thread = start_emotion_analyzer()

    try:
        while True:
            time.sleep(1.0)
            v = emotion_state.get_valence()
            face = "OUI" if emotion_state.face_detected else "NON"
            bar = "█" * int(v * 20) + "░" * (20 - int(v * 20))
            print(f"  Valence: {v:.3f}  [{bar}]  Visage: {face}")
    except KeyboardInterrupt:
        print("\nArrêt demandé…")
        stop_emotion_analyzer()
        thread.join(timeout=2.0)
        print("Terminé.")


if __name__ == "__main__":
    main()

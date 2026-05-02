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
    latest_signature: list[float] | None = field(default=None, repr=False)
    _lock: threading.Lock = field(default_factory=threading.Lock, repr=False)

    # Calibration baseline : moyenne neutre calculée sur les premières frames
    _baseline_valence: float = field(default=-1.0, repr=False)
    _baseline_samples: list = field(default_factory=list, repr=False)
    _BASELINE_COUNT: int = field(default=10, repr=False)

    def update(self, valence: float, face_detected: bool, signature: list[float] | None = None) -> None:
        """Mettre à jour l'état de manière thread-safe.

        Pendant les premières _BASELINE_COUNT frames, la valence brute
        est collectée pour établir un baseline neutre. Ensuite, la valence
        est recalibrée par rapport à ce baseline pour élargir la plage
        dynamique du signal.

        Args:
            valence: Nouveau score de valence [0, 1].
            face_detected: True si un visage a été détecté.
            signature: Vecteur de caractéristiques faciales pour l'identification.
        """
        with self._lock:
            # Phase de calibration : collecter les premières frames
            if len(self._baseline_samples) < self._BASELINE_COUNT:
                if face_detected:
                    self._baseline_samples.append(valence)
                    if len(self._baseline_samples) == self._BASELINE_COUNT:
                        self._baseline_valence = sum(self._baseline_samples) / len(self._baseline_samples)
                        print(f"[EmotionAnalyzer] Baseline calibré : {self._baseline_valence:.4f}")
                self.valence = 0.5  # Neutre pendant la calibration
            else:
                # Valence calibrée : delta par rapport au baseline,
                # amplifié et recentré autour de 0.5
                delta = valence - self._baseline_valence
                calibrated = 0.5 + delta * 3.0  # Amplification ×3
                self.valence = max(0.0, min(1.0, calibrated))

            self.face_detected = face_detected
            self.last_update = time.time()
            if signature is not None:
                self.latest_signature = signature.copy()

    def get_latest_signature(self) -> list[float] | None:
        with self._lock:
            return self.latest_signature.copy() if self.latest_signature is not None else None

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

def _extract_face_signature(landmarks) -> list[float]:
    """
    Extrait une signature faciale légère basée sur les proportions géométriques.
    Évite l'utilisation de modèles lourds comme DeepFace/TensorFlow.
    """
    import math
    def get_dist(p1, p2):
        return math.sqrt((p1.x - p2.x)**2 + (p1.y - p2.y)**2 + (p1.z - p2.z)**2)

    left_eye = landmarks[33]
    right_eye = landmarks[263]
    nose = landmarks[1]
    chin = landmarks[152]
    left_cheek = landmarks[234]
    right_cheek = landmarks[454]
    forehead = landmarks[10]

    # Distance de référence pour normaliser (largeur du visage)
    ref_dist = get_dist(left_cheek, right_cheek)
    if ref_dist < 0.0001:
        return [0.0] * 6

    # 6 ratios faciaux qui restent relativement constants pour une même personne
    return [
        get_dist(left_eye, right_eye) / ref_dist,
        get_dist(nose, chin) / ref_dist,
        get_dist(forehead, chin) / ref_dist,
        get_dist(left_eye, nose) / ref_dist,
        get_dist(right_eye, nose) / ref_dist,
        get_dist(left_eye, chin) / ref_dist,
    ]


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
                signature = _extract_face_signature(landmarks)
                emotion_state.update(valence, face_detected=True, signature=signature)
            else:
                emotion_state.update(0.5, face_detected=False, signature=None)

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


def identify_player_blocking(session_db, timeout: float = 3.0, camera_index: int = 0, nickname: str | None = None) -> tuple[int | None, str, bool]:
    """
    Tente d'identifier le joueur courant via la webcam (bloquant jusqu'à `timeout` secondes).
    Utilise DeepFace pour extraire un embedding facial et le compare avec
    les joueurs enregistrés dans la BDD.
    
    Args:
        session_db: Instance de SessionDB.
        timeout: Temps maximum d'attente pour trouver un visage.
        camera_index: Index de la webcam.
        nickname: Nom fourni via l'interface Unity.
        
    Returns:
        Un tuple (player_id, player_name, is_new). Retourne (None, "Inconnu", False) si échec.
    """
    import math
    start_time = time.time()
    
    print("[EmotionAnalyzer] Recherche d'un visage pour identification (via MediaPipe)...")

    try:
        while time.time() - start_time < timeout:
            signature = emotion_state.get_latest_signature()
            if signature is None or sum(signature) == 0.0:
                time.sleep(0.1)
                continue
            
            print("[EmotionAnalyzer] Visage capturé pour identification (Signature calculée).")
            
            # 1. Récupérer tous les joueurs
            players = session_db.get_all_players()
            
            # 2. Trouver le plus proche (Distance Euclidienne)
            best_match_id = None
            best_match_name = None
            min_dist = float('inf')
            
            for p in players:
                vec2 = p["embedding"]
                # Assurer la compatibilité si l'ancien modèle avait 128D
                if len(vec2) != len(signature):
                    continue
                    
                # Distance Euclidienne
                dist = math.sqrt(sum((a - b)**2 for a, b in zip(signature, vec2)))
                
                if dist < min_dist:
                    min_dist = dist
                    best_match_id = p["id"]
                    best_match_name = p["name"]
                    
            # Seuil pour la signature MediaPipe
            THRESHOLD = 0.05
            
            if best_match_id is not None and min_dist < THRESHOLD:
                print(f"[EmotionAnalyzer] Correspondance trouvée : {best_match_name} (dist={min_dist:.4f})")
                return best_match_id, best_match_name, False
            else:
                # 3. Enregistrer un nouveau joueur
                new_name = nickname if nickname else f"Player_{len(players) + 1}"
                new_id = session_db.save_player(new_name, signature)
                print(f"[EmotionAnalyzer] Nouveau joueur enregistré : {new_name}")
                return new_id, new_name, True
                
    except Exception as e:
        print(f"[EmotionAnalyzer] Erreur lors de l'identification : {e}")

    print("[EmotionAnalyzer] Aucun visage trouvé ou identification échouée.")
    return None, "Inconnu", False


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

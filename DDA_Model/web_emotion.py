"""
Analyse émotionnelle côté serveur pour les frames envoyées par le navigateur.

Chaque session possède désormais son propre WebEmotionState : les uploads
d'un joueur n'écrasent plus la valence des autres joueurs actifs en même temps.
"""

import threading
import time
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any


# =====================================================================
#  1. ÉTAT PAR SESSION
# =====================================================================

@dataclass
class WebEmotionState:
    """État émotionnel isolé par session de jeu."""

    valence: float = 0.5
    is_active: bool = False
    last_update: float = 0.0
    face_detected: bool = False

    _lock: threading.Lock = field(default_factory=threading.Lock, repr=False)

    _baseline_valence: float = field(default=-1.0, repr=False)
    _baseline_samples: list = field(default_factory=list, repr=False)
    _BASELINE_COUNT: int = field(default=8, repr=False)
    _DEAD_ZONE_THRESHOLD: float = 0.06

    def update(self, valence: float, face_detected: bool) -> None:
        with self._lock:
            if len(self._baseline_samples) < self._BASELINE_COUNT:
                if face_detected:
                    self._baseline_samples.append(valence)
                    if len(self._baseline_samples) == self._BASELINE_COUNT:
                        self._baseline_valence = sum(self._baseline_samples) / len(
                            self._baseline_samples
                        )
                        print(
                            f"[WebEmotion] Baseline calibré : "
                            f"{self._baseline_valence:.4f}"
                        )
                self.valence = 0.5
            else:
                delta = valence - self._baseline_valence
                if abs(delta) < self._DEAD_ZONE_THRESHOLD:
                    self.valence = 0.5
                else:
                    calibrated = 0.5 + delta * 1.5
                    self.valence = max(0.0, min(1.0, calibrated))

            self.face_detected = face_detected
            self.last_update = time.time()

    def get_valence(self) -> float:
        with self._lock:
            if time.time() - self.last_update > 10.0:
                return 0.5
            if not self.face_detected:
                return 0.5
            return self.valence


# Dictionnaires par session_id — protégés par un verrou global léger
_session_states: dict[int, WebEmotionState] = {}
_session_frames: dict[int, bytes] = {}
_registry_lock = threading.Lock()


def get_session_state(session_id: int) -> WebEmotionState:
    """Retourner (ou créer) l'état émotionnel lié à cette session."""
    with _registry_lock:
        if session_id not in _session_states:
            state = WebEmotionState()
            state.is_active = True
            _session_states[session_id] = state
        return _session_states[session_id]


def cleanup_session(session_id: int) -> None:
    """Libérer les ressources d'une session terminée."""
    with _registry_lock:
        _session_states.pop(session_id, None)
        _session_frames.pop(session_id, None)


# =====================================================================
#  2. PIPELINE D'ANALYSE (lazy — MediaPipe Tasks API)
# =====================================================================

_MODEL_PATH = (
    Path(__file__).resolve().parent / "models" / "face_landmarker.task"
)

_cv2: Any = None
_np: Any = None
_mp: Any = None
_detector: Any = None
_analysis_disabled: bool = False
_init_lock = threading.Lock()

_MOUTH_LEFT      = 61
_MOUTH_RIGHT     = 291
_UPPER_LIP       = 13
_LOWER_LIP       = 14
_LEFT_BROW_INNER = 107
_RIGHT_BROW_INNER= 336
_LEFT_EYE_TOP    = 159
_RIGHT_EYE_TOP   = 386


def _ensure_pipeline() -> bool:
    global _cv2, _np, _mp, _detector, _analysis_disabled

    if _analysis_disabled:
        return False
    if _detector is not None:
        return True

    with _init_lock:
        if _detector is not None:
            return True
        if _analysis_disabled:
            return False

        if not _MODEL_PATH.exists():
            _analysis_disabled = True
            print(f"[WebEmotion] Modèle introuvable : {_MODEL_PATH} — analyse désactivée.")
            return False

        try:
            import cv2 as _cv2_mod
            import numpy as _np_mod
            import mediapipe as _mp_mod
            from mediapipe.tasks.python import vision as _vision
            from mediapipe.tasks.python.core.base_options import BaseOptions

            _cv2 = _cv2_mod
            _np  = _np_mod
            _mp  = _mp_mod

            options = _vision.FaceLandmarkerOptions(
                base_options=BaseOptions(model_asset_path=str(_MODEL_PATH)),
                running_mode=_vision.RunningMode.IMAGE,
                num_faces=1,
                output_face_blendshapes=False,
                output_facial_transformation_matrixes=False,
            )
            _detector = _vision.FaceLandmarker.create_from_options(options)
            print("[WebEmotion] Pipeline Tasks API prêt (FaceLandmarker).")
            return True
        except Exception as e:
            _analysis_disabled = True
            print(f"[WebEmotion] Analyse désactivée — dépendance manquante : {e}")
            return False


def _compute_valence(landmarks, img_h: int, img_w: int) -> float:
    np = _np

    def _pt(idx: int):
        lm = landmarks[idx]
        return np.array([lm.x * img_w, lm.y * img_h])

    mouth_left  = _pt(_MOUTH_LEFT)
    mouth_right = _pt(_MOUTH_RIGHT)
    mouth_width = np.linalg.norm(mouth_right - mouth_left)
    upper_lip   = _pt(_UPPER_LIP)
    lower_lip   = _pt(_LOWER_LIP)
    mouth_open  = np.linalg.norm(lower_lip - upper_lip)
    smile_ratio = mouth_open / (mouth_width + 1e-6)
    smile_score = float(np.clip((smile_ratio - 0.02) / 0.30, 0.0, 1.0))

    left_brow  = _pt(_LEFT_BROW_INNER)
    right_brow = _pt(_RIGHT_BROW_INNER)
    left_eye   = _pt(_LEFT_EYE_TOP)
    right_eye  = _pt(_RIGHT_EYE_TOP)
    face_width = np.linalg.norm(mouth_right - mouth_left) + 1e-6
    brow_dist  = (
        abs(left_eye[1] - left_brow[1]) + abs(right_eye[1] - right_brow[1])
    ) / 2.0
    brow_ratio = brow_dist / face_width
    brow_score = float(np.clip((brow_ratio - 0.08) / 0.27, 0.0, 1.0))

    return float(np.clip(0.65 * smile_score + 0.35 * brow_score, 0.0, 1.0))


# =====================================================================
#  3. API PUBLIQUE
# =====================================================================

def start_emotion_analyzer() -> None:
    """Armer le pipeline (init lazy à la première frame uploadée)."""
    print("[PDDA] Web emotion pipeline armé (mode upload, init lazy, par session).")


def feed_frame(jpeg_bytes: bytes, session_id: int) -> None:
    """Stocker la frame et mettre à jour l'état émotionnel de la session."""
    with _registry_lock:
        _session_frames[session_id] = jpeg_bytes

    state = get_session_state(session_id)

    if not _ensure_pipeline():
        state.update(0.5, False)
        return

    try:
        arr = _np.frombuffer(jpeg_bytes, dtype=_np.uint8)
        bgr = _cv2.imdecode(arr, _cv2.IMREAD_COLOR)
        if bgr is None:
            state.update(0.5, False)
            return

        rgb = _cv2.cvtColor(bgr, _cv2.COLOR_BGR2RGB)
        h, w = rgb.shape[:2]
        mp_image = _mp.Image(image_format=_mp.ImageFormat.SRGB, data=rgb)
        result = _detector.detect(mp_image)

        if not result.face_landmarks:
            state.update(0.5, False)
            return

        v = _compute_valence(result.face_landmarks[0], h, w)
        state.update(v, True)
    except Exception as e:
        print(f"[WebEmotion] feed_frame error (session {session_id}): {e}")
        state.update(0.5, False)


def get_latest_frame(session_id: int) -> bytes | None:
    """Retourner la dernière frame JPEG de cette session (ou None)."""
    with _registry_lock:
        return _session_frames.get(session_id)

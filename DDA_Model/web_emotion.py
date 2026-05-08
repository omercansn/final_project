"""
Server-side emotion analysis for browser-uploaded frames.

The WebGL client posts a JPEG to /upload_frame every two seconds. This
module decodes the frame, runs MediaPipe FaceLandmarker (Tasks API) on
it, and updates a shared `emotion_state` object using the same valence
formula as `emotion_analyzer.py` (smile ratio + brow ratio + baseline
calibration + Gamer-Face dead zone). The DDA controller reads
`get_valence()` once per decision window.

All heavy imports (cv2, mediapipe, numpy) are deferred to first-frame
analysis. If those packages or the Face Landmarker .task model are
missing, the analyser silently degrades to a stub — frames are still
buffered for /webcam_frame, but the valence stays at 0.5 so the rest of
the pipeline behaves as in PDDA_EMOTION=off.
"""

import threading
import time
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any


# =====================================================================
#  1. SHARED THREAD-SAFE STATE
# =====================================================================


@dataclass
class WebEmotionState:
    """Mirror of emotion_analyzer.EmotionState, fed by uploaded frames."""

    valence: float = 0.5
    is_active: bool = False
    last_update: float = 0.0
    face_detected: bool = False

    _lock: threading.Lock = field(default_factory=threading.Lock, repr=False)

    # Baseline calibration: average raw valence over the first N frames so
    # subsequent readings are interpreted as deltas relative to the player's
    # neutral resting face rather than absolute geometry.
    _baseline_valence: float = field(default=-1.0, repr=False)
    _baseline_samples: list = field(default_factory=list, repr=False)
    _BASELINE_COUNT: int = field(default=8, repr=False)  # ~16s @ 0.5 Hz

    # Dead zone: |delta| below this threshold collapses to neutral so the
    # silent-concentration "Gamer Face" doesn't get scored as stress.
    # Tighter than emotion_analyzer.py (0.12) because the upload pipeline
    # is sampled at 2s intervals and any usable signal is already smoothed.
    _DEAD_ZONE_THRESHOLD: float = 0.06

    def update(self, valence: float, face_detected: bool) -> None:
        """Mettre a jour l'etat emotionnel en mode thread-safe."""
        with self._lock:
            if len(self._baseline_samples) < self._BASELINE_COUNT:
                if face_detected:
                    self._baseline_samples.append(valence)
                    if len(self._baseline_samples) == self._BASELINE_COUNT:
                        baseline = sum(self._baseline_samples) / len(
                            self._baseline_samples
                        )
                        self._baseline_valence = baseline
                        print(
                            f"[WebEmotion] Baseline calibre : "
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
        """Retourner la valence courante (0.5 si stale ou sans visage)."""
        with self._lock:
            # No frames in the last 10s OR no face → return neutral.
            if time.time() - self.last_update > 10.0:
                return 0.5
            if not self.face_detected:
                return 0.5
            return self.valence


emotion_state = WebEmotionState()

# Latest JPEG bytes (served back to Unity via /webcam_frame).
_latest_frame_jpeg: bytes | None = None
_frame_lock = threading.Lock()


# =====================================================================
#  2. LAZY ANALYSIS PIPELINE (MediaPipe Tasks API)
# =====================================================================

# Path to the FaceLandmarker model bundle. Download once with:
#   wget -O models/face_landmarker.task \
#     https://storage.googleapis.com/mediapipe-models/face_landmarker/
#     face_landmarker/float16/1/face_landmarker.task
_MODEL_PATH = (
    Path(__file__).resolve().parent
    / "models"
    / "face_landmarker.task"
)

_cv2: Any = None
_np: Any = None
_mp: Any = None
_detector: Any = None
_analysis_disabled: bool = False
_init_lock = threading.Lock()


# Face Mesh landmark indices used by the valence formula. The Tasks API
# returns the same 478-point topology, so these indices match the values
# in emotion_analyzer.py.
_MOUTH_LEFT = 61
_MOUTH_RIGHT = 291
_UPPER_LIP = 13
_LOWER_LIP = 14
_LEFT_BROW_INNER = 107
_RIGHT_BROW_INNER = 336
_LEFT_EYE_TOP = 159
_RIGHT_EYE_TOP = 386


def _ensure_pipeline() -> bool:
    """Lazily import cv2 / mediapipe / numpy and build the FaceLandmarker.

    Returns True if the pipeline is ready, False if a dependency or the
    model file is missing (in which case future frames are buffered
    without analysis).
    """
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
            print(
                f"[WebEmotion] Modele introuvable : {_MODEL_PATH} "
                "- analyse desactivee."
            )
            return False

        try:
            import cv2 as _cv2_mod
            import numpy as _np_mod
            import mediapipe as _mp_mod
            from mediapipe.tasks.python import vision as _vision
            from mediapipe.tasks.python.core.base_options import BaseOptions

            _cv2 = _cv2_mod
            _np = _np_mod
            _mp = _mp_mod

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
    """Smile ratio + brow ratio → valence in [0, 1]. Same formula as
    emotion_analyzer.py — only the landmark accessor differs (Tasks API
    returns NormalizedLandmark objects with x/y/z attributes)."""
    np = _np

    def _pt(idx: int):
        lm = landmarks[idx]
        return np.array([lm.x * img_w, lm.y * img_h])

    mouth_left = _pt(_MOUTH_LEFT)
    mouth_right = _pt(_MOUTH_RIGHT)
    mouth_width = np.linalg.norm(mouth_right - mouth_left)

    upper_lip = _pt(_UPPER_LIP)
    lower_lip = _pt(_LOWER_LIP)
    mouth_open = np.linalg.norm(lower_lip - upper_lip)

    smile_ratio = mouth_open / (mouth_width + 1e-6)
    smile_score = float(np.clip((smile_ratio - 0.02) / 0.30, 0.0, 1.0))

    left_brow = _pt(_LEFT_BROW_INNER)
    right_brow = _pt(_RIGHT_BROW_INNER)
    left_eye = _pt(_LEFT_EYE_TOP)
    right_eye = _pt(_RIGHT_EYE_TOP)

    face_width = np.linalg.norm(mouth_right - mouth_left) + 1e-6
    brow_dist = (
        abs(left_eye[1] - left_brow[1])
        + abs(right_eye[1] - right_brow[1])
    ) / 2.0
    brow_ratio = brow_dist / face_width
    brow_score = float(np.clip((brow_ratio - 0.08) / 0.27, 0.0, 1.0))

    return float(np.clip(0.65 * smile_score + 0.35 * brow_score, 0.0, 1.0))


# =====================================================================
#  3. PUBLIC API
# =====================================================================


def start_emotion_analyzer() -> None:
    """Armer le pipeline (init lazy a la premiere frame upload)."""
    emotion_state.is_active = True
    print("[PDDA] Web emotion pipeline armed (upload mode, lazy init).")


def feed_frame(jpeg_bytes: bytes) -> None:
    """Store the latest JPEG and run face analysis on it (best-effort)."""
    global _latest_frame_jpeg
    with _frame_lock:
        _latest_frame_jpeg = jpeg_bytes

    if not _ensure_pipeline():
        emotion_state.update(0.5, False)
        return

    try:
        arr = _np.frombuffer(jpeg_bytes, dtype=_np.uint8)
        bgr = _cv2.imdecode(arr, _cv2.IMREAD_COLOR)
        if bgr is None:
            emotion_state.update(0.5, False)
            return

        rgb = _cv2.cvtColor(bgr, _cv2.COLOR_BGR2RGB)
        h, w = rgb.shape[:2]

        # Tasks API expects an mp.Image wrapper around the numpy array.
        mp_image = _mp.Image(image_format=_mp.ImageFormat.SRGB, data=rgb)
        result = _detector.detect(mp_image)

        if not result.face_landmarks:
            emotion_state.update(0.5, False)
            return

        v = _compute_valence(result.face_landmarks[0], h, w)
        emotion_state.update(v, True)
    except Exception as e:
        # Never let a bad frame take the server down — log and continue.
        print(f"[WebEmotion] feed_frame error: {e}")
        emotion_state.update(0.5, False)


def get_latest_frame() -> bytes | None:
    """Retourner la derniere frame JPEG (ou None si absente)."""
    with _frame_lock:
        return _latest_frame_jpeg

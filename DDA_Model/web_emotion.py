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
    """État émotionnel isolé par session de jeu.

    Pipeline :
        raw_valence  (blendshapes)
          -> baseline soustraction (5 premières frames avec visage)
          -> dead-zone
          -> EMA temporelle (fenêtre ~5 frames)
          -> clip [0,1]

    `valence` stocké est toujours la valeur EMA finale prête à être consommée
    par /decide. La valeur brute et calibrée sont gardées séparément pour le
    log de diagnostic des 30 premières frames de la session.
    """

    valence: float = 0.5                # Valeur EMA finale (consommée par PDDA)
    is_active: bool = False
    last_update: float = 0.0
    face_detected: bool = False

    _lock: threading.Lock = field(default_factory=threading.Lock, repr=False)

    # Baseline (ifade nötr référence du joueur)
    _baseline_valence: float = field(default=-1.0, repr=False)
    _baseline_samples: list = field(default_factory=list, repr=False)
    _BASELINE_COUNT: int = field(default=5, repr=False)  # 5 frames @ 1 Hz = 5 s

    # Dead-zone : sous ce |delta|, on considère que le joueur est neutre
    _DEAD_ZONE_THRESHOLD: float = 0.05

    # EMA temporel : 0.6 = 60 % passé / 40 % nouveau (fenêtre effective ~5)
    _EMA_ALPHA: float = 0.4
    _ema_initialised: bool = field(default=False, repr=False)

    # Diagnostic : on imprime les premières N frames pour vérifier la qualité
    _diag_frames_left: int = field(default=30, repr=False)

    # ─── Détection d'ennui (Russell Circumplex : faible arousal) ───
    # Rolling-window arousal moyenne sur N frames. Si la moyenne tombe sous le
    # seuil, l'utilisateur a une "dead face" prolongée. Plus tolérant aux
    # micro-mouvements (clignements, regard, respiration) qu'un compteur
    # consécutif strict — ces micro-pics gardaient le compteur à zéro même
    # quand le joueur était objectivement immobile.
    _arousal_history: list = field(default_factory=list, repr=False)
    _AROUSAL_WINDOW: int = 10       # 10 frames @ 1 Hz ≈ 10 s rolling — plus tolérant au bruit
    # Seuil plus strict : itération 1 (0.15) sur-détectait l'ennui (39 % des
    # fenêtres) alors que le joueur déclarait du stress (TLX). 0.08 ne se
    # déclenche que pour une vraie inexpressivité prolongée.
    _BOREDOM_AROUSAL_MEAN: float = 0.08
    _is_bored: bool = field(default=False, repr=False)

    def update(self, raw_valence: float, face_detected: bool,
               diag: dict | None = None, arousal: float = 0.0) -> None:
        """Met à jour l'état avec une nouvelle mesure de blendshapes.

        Args:
            raw_valence: Valence calculée à partir des blendshapes [0..1].
            face_detected: Si MediaPipe a vu un visage.
            diag: Dictionnaire de valeurs auxiliaires pour le log diagnostic
                  (smile, frown, brow_down...). Optionnel.
        """
        with self._lock:
            # Pas de visage -> on ne touche pas à l'EMA, valence reste là où elle
            # était. Cela évite les chutes brutales quand le joueur tourne la
            # tête une seconde. On ne progresse pas non plus le compteur
            # d'ennui — l'absence de visage n'est pas un signal d'expressivité.
            if not face_detected:
                self.face_detected = False
                self.last_update = time.time()
                self._log_diag(raw_valence, None, None, diag, face=False)
                return

            self.face_detected = True
            self.last_update = time.time()

            # ─── Ennui : moyenne d'arousal sur fenêtre glissante ───
            self._arousal_history.append(arousal)
            if len(self._arousal_history) > self._AROUSAL_WINDOW:
                self._arousal_history.pop(0)
            was_bored = self._is_bored
            if len(self._arousal_history) >= self._AROUSAL_WINDOW:
                mean_arousal = sum(self._arousal_history) / len(self._arousal_history)
                self._is_bored = mean_arousal < self._BOREDOM_AROUSAL_MEAN
            if self._is_bored and not was_bored:
                print(
                    f"[WebEmotion] Boredom detected — rolling arousal "
                    f"{sum(self._arousal_history)/len(self._arousal_history):.3f}"
                    f" < {self._BOREDOM_AROUSAL_MEAN}, sigma push -0.10"
                )
            elif not self._is_bored and was_bored:
                print("[WebEmotion] Boredom released — visage à nouveau actif")

            # Phase 1 : remplir la baseline
            if len(self._baseline_samples) < self._BASELINE_COUNT:
                self._baseline_samples.append(raw_valence)
                if len(self._baseline_samples) == self._BASELINE_COUNT:
                    self._baseline_valence = sum(self._baseline_samples) / len(
                        self._baseline_samples
                    )
                    print(
                        f"[WebEmotion] Baseline calibré : "
                        f"{self._baseline_valence:.4f} "
                        f"(à partir de {self._BASELINE_COUNT} frames)"
                    )
                # Tant que la baseline n'est pas prête on émet 0.5
                self._log_diag(raw_valence, None, 0.5, diag, face=True,
                               note="baseline_fill")
                return

            # Phase 2 : calibration relative à la baseline
            delta = raw_valence - self._baseline_valence
            if abs(delta) < self._DEAD_ZONE_THRESHOLD:
                calibrated = 0.5
            else:
                # Gain 1.5 : amplifie légèrement pour mieux remplir [0,1]
                calibrated = 0.5 + delta * 1.5
                calibrated = max(0.0, min(1.0, calibrated))

            # Phase 3 : EMA temporel pour lisser le bruit frame-à-frame
            if not self._ema_initialised:
                self.valence = calibrated
                self._ema_initialised = True
            else:
                self.valence = (
                    (1.0 - self._EMA_ALPHA) * self.valence
                    + self._EMA_ALPHA * calibrated
                )
                self.valence = max(0.0, min(1.0, self.valence))

            self._log_diag(raw_valence, calibrated, self.valence, diag, face=True)

    def _log_diag(self, raw: float, calibrated: float | None,
                  ema: float | None, diag: dict | None, *,
                  face: bool, note: str = "") -> None:
        """Imprimer les premières frames pour vérifier la qualité du signal."""
        if self._diag_frames_left <= 0:
            return
        self._diag_frames_left -= 1
        parts = [f"face={int(face)}", f"raw={raw:.3f}"]
        if calibrated is not None:
            parts.append(f"calib={calibrated:.3f}")
        if ema is not None:
            parts.append(f"ema={ema:.3f}")
        if diag:
            parts.append(
                "bs=" + ",".join(f"{k}={v:.2f}" for k, v in diag.items())
            )
        if note:
            parts.append(note)
        print(f"[WebEmotion diag] {' '.join(parts)}")

    def get_valence(self) -> float:
        with self._lock:
            if time.time() - self.last_update > 10.0:
                return 0.5
            if not self.face_detected:
                return 0.5
            return self.valence

    def get_is_bored(self) -> bool:
        """True si le visage est resté inexpressif pendant N secondes (gamer face / sous-stimulation)."""
        with self._lock:
            if time.time() - self.last_update > 10.0:
                return False
            if not self.face_detected:
                return False
            return self._is_bored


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

_BLEND_NAMES = (
    "mouthSmileLeft",
    "mouthSmileRight",
    "mouthFrownLeft",
    "mouthFrownRight",
    "mouthPressLeft",
    "mouthPressRight",
    "jawOpen",
    "eyeWideLeft",
    "eyeWideRight",
    "browInnerUp",
    "eyeBlinkLeft",
    "eyeBlinkRight",
)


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
                # Activé : on lit directement les unités FACS (mouthSmile*,
                # browDown*, mouthFrown*, ...) plutôt que d'inférer la valence
                # à partir de distances de landmarks, qui se sont avérées
                # bruyantes (mouth_open != smile, etc.).
                output_face_blendshapes=True,
                output_facial_transformation_matrixes=False,
            )
            _detector = _vision.FaceLandmarker.create_from_options(options)
            print("[WebEmotion] Pipeline Tasks API prêt (FaceLandmarker).")
            return True
        except Exception as e:
            _analysis_disabled = True
            print(f"[WebEmotion] Analyse désactivée — dépendance manquante : {e}")
            return False


def _extract_blendshapes(blendshape_list) -> dict:
    """Convertir la liste MediaPipe en {name: score} pour les unités utiles."""
    wanted = set(_BLEND_NAMES)
    out = {n: 0.0 for n in _BLEND_NAMES}
    for cat in blendshape_list:
        # cat est un Category(index, score, category_name, display_name)
        name = cat.category_name
        if name in wanted:
            out[name] = float(cat.score)
    return out


def _valence_arousal_from_blendshapes(bs: dict) -> tuple[float, float]:
    """Calculer (valence, arousal) à partir des composites blendshapes spécifiques au FPS.

    Valence (0=stress, 1=positif) : dans nos tests utilisateurs en contexte FPS,
    `browDown` interprétait à tort la « concentration » comme du stress — retiré.
    Remplacé par `jawOpen` (mâchoire qui tombe sous le choc) et `eyeWide`
    (alerte / surprise).

    Arousal (0=inexpressif, 1=très actif) : activation maximale d'une unité FACS
    quelconque. Valeur faible = "gamer face" / signal d'ennui.
    """
    smile        = 0.5 * (bs["mouthSmileLeft"]  + bs["mouthSmileRight"])
    frown        = 0.5 * (bs["mouthFrownLeft"]  + bs["mouthFrownRight"])
    mouth_press  = 0.5 * (bs["mouthPressLeft"]  + bs["mouthPressRight"])
    jaw_open     = bs["jawOpen"]
    eye_wide     = 0.5 * (bs["eyeWideLeft"]     + bs["eyeWideRight"])
    brow_inner_up = bs["browInnerUp"]

    # Valence : sentiment positif − négatif.
    # Poids négatifs adoucis : en gameplay FPS, les micro-activations de jaw /
    # eye-wide (parole, balayage de l'écran) produisaient un « faux stress ».
    # Seules les réactions marquées doivent peser — coefficients divisés par deux.
    raw = (
        0.5
        + 0.45 * smile
        - 0.20 * jaw_open
        - 0.15 * eye_wide
        - 0.20 * frown
        - 0.10 * brow_inner_up
    )
    valence = float(max(0.0, min(1.0, raw)))

    # Arousal : une expression quelconque est-elle active ? (pour la détection d'ennui)
    arousal = float(max(smile, frown, jaw_open, eye_wide, mouth_press, brow_inner_up))

    return valence, arousal


def _is_blink_frame(bs: dict, threshold: float = 0.6) -> bool:
    """Ignorer la frame si les deux yeux sont fermés — bruit d'analyse, baseline contaminée."""
    return bs["eyeBlinkLeft"] > threshold and bs["eyeBlinkRight"] > threshold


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
        mp_image = _mp.Image(image_format=_mp.ImageFormat.SRGB, data=rgb)
        result = _detector.detect(mp_image)

        if not result.face_landmarks or not result.face_blendshapes:
            state.update(0.5, False)
            return

        bs = _extract_blendshapes(result.face_blendshapes[0])

        # Frame de clignement ignorée — bruit d'analyse, contaminerait la baseline.
        if _is_blink_frame(bs):
            return

        v, arousal = _valence_arousal_from_blendshapes(bs)
        diag = {
            "smi": 0.5 * (bs["mouthSmileLeft"] + bs["mouthSmileRight"]),
            "jaw": bs["jawOpen"],
            "eyW": 0.5 * (bs["eyeWideLeft"]    + bs["eyeWideRight"]),
            "frw": 0.5 * (bs["mouthFrownLeft"] + bs["mouthFrownRight"]),
            "aro": arousal,
        }
        state.update(v, True, diag=diag, arousal=arousal)
    except Exception as e:
        print(f"[WebEmotion] feed_frame error (session {session_id}): {e}")
        state.update(0.5, False)


def get_latest_frame(session_id: int) -> bytes | None:
    """Retourner la dernière frame JPEG de cette session (ou None)."""
    with _registry_lock:
        return _session_frames.get(session_id)

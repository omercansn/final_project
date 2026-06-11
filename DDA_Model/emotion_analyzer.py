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
    _BASELINE_COUNT: int = field(default=30, repr=False)  # ~15s @ 2 FPS

    # Zone morte : delta inférieur à ce seuil → valence neutre (Gamer Face).
    # Évite que la concentration silencieuse soit interprétée comme du stress.
    _DEAD_ZONE_THRESHOLD: float = 0.12

    # ─── Détection d'ennui (Russell Circumplex faible-arousal) ───
    # Seuils harmonisés avec web_emotion.py après itération 1 (0.05 / 10 frames)
    # sur-détectait dans le cas réel : on bascule sur une moyenne glissante
    # plus stricte.
    _arousal_history: list = field(default_factory=list, repr=False)
    _AROUSAL_WINDOW: int = 20  # 20 frames @ 2 FPS = 10 s rolling
    _BOREDOM_AROUSAL_MEAN: float = 0.08
    _is_bored: bool = field(default=False, repr=False)

    def update(
        self,
        valence: float,
        face_detected: bool,
        signature: list[float] | None = None,
        arousal: float = 0.0,
    ) -> None:
        """Mettre à jour l'état de manière thread-safe.

        Pendant les premières _BASELINE_COUNT frames, la valence brute
        est collectée pour établir un baseline neutre. Ensuite, la valence
        est recalibrée par rapport au baseline avec une zone morte centrale :
        si le delta est faible (Gamer Face / concentration neutre), la valence
        est fixée à 0.5 pour ne pas parasiter le calcul de σ.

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
                        baseline = sum(self._baseline_samples) / len(self._baseline_samples)
                        self._baseline_valence = baseline
                        print(
                            f"[EmotionAnalyzer] Baseline calibre : "
                            f"{self._baseline_valence:.4f}"
                        )
                self.valence = 0.5  # Neutre pendant la calibration
            else:
                delta = valence - self._baseline_valence

                # Zone morte : expressions neutres (Gamer Face) → 0.5, sans bruit.
                if abs(delta) < self._DEAD_ZONE_THRESHOLD:
                    self.valence = 0.5
                else:
                    # Amplification ×1.5 (réduit de ×3 pour éviter la sur-réaction).
                    calibrated = 0.5 + delta * 1.5
                    self.valence = max(0.0, min(1.0, calibrated))

            self.face_detected = face_detected
            self.last_update = time.time()
            if signature is not None:
                self.latest_signature = signature.copy()

            # ─── Détection d'ennui (moyenne glissante d'arousal) ───
            # Plus tolérant aux micro-mouvements qu'un compteur consécutif strict.
            if face_detected:
                self._arousal_history.append(arousal)
                if len(self._arousal_history) > self._AROUSAL_WINDOW:
                    self._arousal_history.pop(0)
            else:
                # Pas de visage = pas de signal d'expressivité — on ne progresse pas.
                pass
            was_bored = self._is_bored
            if len(self._arousal_history) >= self._AROUSAL_WINDOW:
                mean_arousal = sum(self._arousal_history) / len(self._arousal_history)
                self._is_bored = mean_arousal < self._BOREDOM_AROUSAL_MEAN
            if self._is_bored and not was_bored:
                mean_arousal = sum(self._arousal_history) / len(self._arousal_history)
                print(
                    f"[EmotionAnalyzer] Boredom detected — rolling arousal "
                    f"{mean_arousal:.3f} < {self._BOREDOM_AROUSAL_MEAN}, sigma push -0.10"
                )
            elif not self._is_bored and was_bored:
                print("[EmotionAnalyzer] Boredom released — visage à nouveau actif")

    def get_is_bored(self) -> bool:
        """True si le visage est resté inexpressif pendant N secondes (gamer face)."""
        with self._lock:
            if time.time() - self.last_update > 10.0:
                return False
            if not self.face_detected:
                return False
            return self._is_bored

    def get_latest_signature(self) -> list[float] | None:
        """Retourner la derniere signature faciale, si disponible."""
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

# Dernière frame JPEG exposée à l'endpoint API /webcam_frame
_latest_frame_jpeg: bytes | None = None
_frame_lock = __import__("threading").Lock()


# =====================================================================
#  2.  CALCUL DE LA VALENCE À PARTIR DES BLENDSHAPES (FACS)
# =====================================================================
#
# Ancien chemin : geométrie de landmarks (mouth_open / mouth_width +
# brow / face_width). Probléme : mouth_open mesurait l'ouverture de la
# bouche (parler / surprise) plutôt qu'un sourire, et face_width était
# pris == mouth_width — donc un sourire augmentait mouth_width et
# faisait CHUTER le brow_score, les deux signaux s'annulaient.
#
# Nouveau chemin : MediaPipe Tasks API + blendshapes (52 unités FACS
# normalisées). Mêmes formules que web_emotion.py — la voie webcam locale
# (cv2) et la voie upload (navigateur) calculent désormais la valence
# de manière identique.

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


def _extract_blendshapes(blendshape_list) -> dict:
    """Convertir la liste MediaPipe en {name: score} pour les unités utiles."""
    wanted = set(_BLEND_NAMES)
    out = {n: 0.0 for n in _BLEND_NAMES}
    for cat in blendshape_list:
        if cat.category_name in wanted:
            out[cat.category_name] = float(cat.score)
    return out


def _valence_arousal_from_blendshapes(bs: dict) -> tuple[float, float]:
    """Calculer (valence, arousal) à partir des composites blendshapes FPS.

    Formule identique à web_emotion.py ; voir le docstring là-bas pour la logique.
    """
    smile        = 0.5 * (bs["mouthSmileLeft"]  + bs["mouthSmileRight"])
    frown        = 0.5 * (bs["mouthFrownLeft"]  + bs["mouthFrownRight"])
    mouth_press  = 0.5 * (bs["mouthPressLeft"]  + bs["mouthPressRight"])
    jaw_open     = bs["jawOpen"]
    eye_wide     = 0.5 * (bs["eyeWideLeft"]     + bs["eyeWideRight"])
    brow_inner_up = bs["browInnerUp"]

    raw = (
        0.5
        + 0.40 * smile
        - 0.30 * jaw_open
        - 0.25 * eye_wide
        - 0.20 * frown
        - 0.15 * mouth_press
        - 0.10 * brow_inner_up
    )
    valence = float(max(0.0, min(1.0, raw)))
    arousal = float(max(smile, frown, jaw_open, eye_wide, mouth_press, brow_inner_up))
    return valence, arousal


def _is_blink_frame(bs: dict, threshold: float = 0.6) -> bool:
    return bs["eyeBlinkLeft"] > threshold and bs["eyeBlinkRight"] > threshold

def _extract_face_signature(landmarks) -> list[float]:
    """Extraire une signature faciale legere basee sur les proportions."""
    import math
    def get_dist(p1, p2):
        """Calculer la distance euclidienne 3D entre deux landmarks."""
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


_MODEL_PATH = (
    __import__("pathlib").Path(__file__).resolve().parent
    / "models" / "face_landmarker.task"
)


def _camera_loop(
    camera_index: int = 0,
    target_fps: float = 2.0,
) -> None:
    """Boucle principale de capture et d'analyse faciale (chemin webcam local).

    Conçue pour s'exécuter dans un thread daemon. Capture cv2, détection
    + blendshapes via FaceLandmarker (Tasks API), même formule de valence
    que web_emotion.py.
    """
    interval = 1.0 / target_fps

    # FaceLandmarker (Tasks API) avec blendshapes activés
    if not _MODEL_PATH.exists():
        print(f"[EmotionAnalyzer] Modèle introuvable : {_MODEL_PATH} — désactivé.")
        emotion_state.is_active = False
        return

    try:
        from mediapipe.tasks.python import vision as _vision
        from mediapipe.tasks.python.core.base_options import BaseOptions
        options = _vision.FaceLandmarkerOptions(
            base_options=BaseOptions(model_asset_path=str(_MODEL_PATH)),
            running_mode=_vision.RunningMode.IMAGE,
            num_faces=1,
            output_face_blendshapes=True,
            output_facial_transformation_matrixes=False,
        )
        detector = _vision.FaceLandmarker.create_from_options(options)
        print("[EmotionAnalyzer] Pipeline Tasks API prêt (FaceLandmarker + blendshapes).")
    except Exception as e:
        print(f"[EmotionAnalyzer] Echec init Tasks API ({e}) — analyse désactivée.")
        emotion_state.is_active = False
        return

    cap = cv2.VideoCapture(camera_index)
    if not cap.isOpened():
        print("[EmotionAnalyzer] ERREUR : impossible d'ouvrir la caméra.")
        emotion_state.is_active = False
        return

    emotion_state.is_active = True
    print(
        f"[EmotionAnalyzer] Camera ouverte (index={camera_index}, "
        f"cible={target_fps} FPS)"
    )

    # Diagnostic limité aux premières N frames pour vérifier le pipeline
    diag_left = 20

    try:
        while emotion_state.is_active:
            start = time.time()

            ret, frame = cap.read()
            if not ret:
                time.sleep(interval)
                continue

            rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
            mp_image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)
            result = detector.detect(mp_image)

            if result.face_landmarks and result.face_blendshapes:
                bs = _extract_blendshapes(result.face_blendshapes[0])

                # Ignorer la frame de clignement — bruit d'analyse.
                if _is_blink_frame(bs):
                    pass
                else:
                    valence, arousal = _valence_arousal_from_blendshapes(bs)
                    signature = _extract_face_signature(result.face_landmarks[0])
                    emotion_state.update(
                        valence, face_detected=True, signature=signature,
                        arousal=arousal,
                    )
                    if diag_left > 0:
                        diag_left -= 1
                        smi = 0.5 * (bs["mouthSmileLeft"] + bs["mouthSmileRight"])
                        jaw = bs["jawOpen"]
                        eyw = 0.5 * (bs["eyeWideLeft"]    + bs["eyeWideRight"])
                        frw = 0.5 * (bs["mouthFrownLeft"] + bs["mouthFrownRight"])
                        print(
                            f"[EmotionAnalyzer diag] val={valence:.3f} aro={arousal:.3f} "
                            f"bs=smi={smi:.2f},jaw={jaw:.2f},eyW={eyw:.2f},frw={frw:.2f}"
                        )
            else:
                emotion_state.update(0.5, face_detected=False, signature=None,
                                     arousal=0.0)

            global _latest_frame_jpeg
            ok, buf = cv2.imencode(".jpg", frame, [cv2.IMWRITE_JPEG_QUALITY, 70])
            if ok:
                with _frame_lock:
                    _latest_frame_jpeg = buf.tobytes()

            elapsed = time.time() - start
            if elapsed < interval:
                time.sleep(interval - elapsed)

    except Exception as e:
        print(f"[EmotionAnalyzer] Erreur dans la boucle : {e}")
    finally:
        cap.release()
        try:
            detector.close()
        except Exception:
            pass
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


def identify_player_blocking(
    session_db,
    timeout: float = 3.0,
    camera_index: int = 0,
    nickname: str | None = None,
) -> tuple[int | None, str, bool]:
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

    # Collecte plusieurs échantillons de signature et les agrège par médiane pour la stabilité.
    # Une seule frame est trop sensible à l'angle de la tête et à l'éclairage ; la
    # médiane est plus robuste que la moyenne face aux 1-2 frames où MediaPipe
    # localise mal un repère lors d'une rotation de la tête.
    SAMPLES_NEEDED = 5
    SAMPLE_INTERVAL = 0.3   # secondes entre échantillons
    BASE_THRESHOLD = 0.09   # plafond de distance absolue (assoupli depuis 0.05)
    MIN_GAP_RATIO = 1.35    # le meilleur match doit être 35% plus proche que le 2e (garde anti-ambiguïté)

    try:
        samples = []
        last_sample_time = 0.0

        while time.time() - start_time < timeout:
            now = time.time()
            if now - last_sample_time < SAMPLE_INTERVAL:
                time.sleep(0.05)
                continue

            signature = emotion_state.get_latest_signature()
            if signature is None or sum(signature) == 0.0:
                time.sleep(0.1)
                continue

            samples.append(signature)
            last_sample_time = now

            if len(samples) < SAMPLES_NEEDED:
                continue

            # Médiane sur les échantillons collectés - robuste aux frames aberrantes
            n_dim = len(samples[0])
            avg_signature = []
            for i in range(n_dim):
                col = sorted(s[i] for s in samples)
                avg_signature.append(col[len(col) // 2])
            print(
                f"[EmotionAnalyzer] Signature stabilisee ({len(samples)} frames, "
                "mediane)."
            )

            # 1. Calculer les distances à chaque joueur connu, triées croissantes
            players = session_db.get_all_players()
            distances: list[tuple[float, int, str]] = []
            for p in players:
                vec2 = p["embedding"]
                if len(vec2) != len(avg_signature):
                    continue
                d = math.sqrt(sum((a - b) ** 2 for a, b in zip(avg_signature, vec2)))
                distances.append((d, p["id"], p["name"]))
            distances.sort(key=lambda x: x[0])

            # 2. Règle d'acceptation adaptative :
            #    - 1 joueur connu    -> accepter si distance < BASE_THRESHOLD.
            #    - >1 joueurs connus -> accepter seulement si le meilleur < BASE_THRESHOLD ET
            #      nettement plus proche que le second (test d'écart).
            #      Évite les correspondances ambiguës entre profils similaires.
            best_match_id = None
            best_match_name = None
            min_dist = float("inf")

            if distances:
                min_dist = distances[0][0]
                if min_dist < BASE_THRESHOLD:
                    if len(distances) == 1:
                        best_match_id, best_match_name = distances[0][1], distances[0][2]
                    else:
                        second_dist = distances[1][0]
                        if min_dist * MIN_GAP_RATIO < second_dist:
                            best_match_id, best_match_name = distances[0][1], distances[0][2]
                        else:
                            print(
                                f"[EmotionAnalyzer] Match ambigu rejete "
                                f"(best={min_dist:.4f}, 2nd={second_dist:.4f})"
                            )

            if best_match_id is not None:
                print(
                    f"[EmotionAnalyzer] Correspondance trouvee : {best_match_name} "
                    f"(dist={min_dist:.4f})"
                )
                # Mise à jour en moyenne glissante : fusionne la nouvelle signature
                # dans l'empreinte stockée (90% ancien, 10% nouveau). La dérive lente
                # absorbe les changements d'éclairage / angle de caméra entre sessions
                # sans surajuster à une seule mauvaise frame.
                try:
                    old = next(p["embedding"] for p in players if p["id"] == best_match_id)
                    blended = [0.9 * a + 0.1 * b for a, b in zip(old, avg_signature)]
                    session_db.update_player_embedding(best_match_id, blended)
                except Exception as upd_err:
                    print(f"[EmotionAnalyzer] update_player_embedding skip: {upd_err}")
                return best_match_id, best_match_name, False
            else:
                # 3. Enregistrer un nouveau joueur avec la signature stabilisée par médiane
                new_name = nickname if nickname else f"Player_{len(players) + 1}"
                new_id = session_db.save_player(new_name, avg_signature)
                print(
                    f"[EmotionAnalyzer] Nouveau joueur enregistre : {new_name} "
                    f"(dist_min={min_dist:.4f})"
                )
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

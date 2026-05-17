"""
Serveur API local pour le service de décision PDDA.

Ce module expose deux routes FastAPI :
  - GET  /health  : vérification de l'état du service
  - POST /decide  : point d'entrée principal de la boucle de décision

Le serveur supporte deux contrôleurs interchangeables :
  - Phase 1 : RuleFuzzyController (règles symboliques)
  - Phase 2 : MLController (modèle d'apprentissage supervisé)

Le choix du contrôleur se fait par la variable d'environnement
PDDA_CONTROLLER (valeurs : « rule » ou « ml »). Par défaut, le
serveur tente de charger le modèle ML ; s'il est absent, il
bascule automatiquement sur le contrôleur symbolique.

Analyse émotionnelle (Phase 3+) :
  La variable d'environnement PDDA_EMOTION (valeurs : « on » / « off »)
  active ou désactive la capture webcam via emotion_analyzer.py.
  Par défaut : off.
"""

import os
import secrets
import time as _time_mod
from pathlib import Path

from fastapi import FastAPI, Request, Response, Security, HTTPException, status, Depends
from fastapi.security import APIKeyHeader

from api_contract import DecideRequest, DecideResponse, DecisionModel, MetaModel
from config import PDDAConfig
from data_logger import DataLogger
from schemas import DifficultyParams, TelemetryWindow
from session_db import SessionDB
from dotenv import load_dotenv

# --- Initialisation de l'application et des composants ---

load_dotenv()

# Origin-based protection: only browsers running on these domains can bootstrap
# a session. If the env var is unset (local dev), every origin is accepted.
_RAW_ORIGINS = os.getenv("PDDA_ALLOWED_ORIGINS", "").strip()
ALLOWED_ORIGINS = [o.strip().rstrip("/") for o in _RAW_ORIGINS.split(",") if o.strip()]

# In-memory session token store: {token: (session_id, expiry_unix)}
_TOKEN_TTL_SECONDS = 7200  # 2h
_session_tokens: dict[str, tuple[int, float]] = {}

TOKEN_HEADER_NAME = "X-Session-Token"
token_header = APIKeyHeader(name=TOKEN_HEADER_NAME, auto_error=True)


def _check_origin(request: Request) -> None:
    """Reject requests whose Origin/Referer is not in the allow-list.

    When PDDA_ALLOWED_ORIGINS is empty (local dev), the check is a no-op.
    """
    if not ALLOWED_ORIGINS:
        return
    origin = (request.headers.get("origin") or "").rstrip("/")
    referer = (request.headers.get("referer") or "").rstrip("/")
    for allowed in ALLOWED_ORIGINS:
        if origin == allowed or referer.startswith(allowed):
            return
    raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Forbidden origin")


def _issue_token(session_id: int) -> str:
    """Mint a cryptographically random session token bound to a session row."""
    token = secrets.token_urlsafe(32)
    _session_tokens[token] = (session_id, _time_mod.time() + _TOKEN_TTL_SECONDS)
    # Opportunistic cleanup of expired tokens to keep the dict small
    now = _time_mod.time()
    for t, (_, exp) in list(_session_tokens.items()):
        if exp < now:
            _session_tokens.pop(t, None)
    return token


def get_session_token(token: str = Security(token_header)) -> int:
    """Validate the X-Session-Token header and return the bound session_id."""
    rec = _session_tokens.get(token)
    if rec is None:
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Invalid session token")
    sid, exp = rec
    if _time_mod.time() > exp:
        _session_tokens.pop(token, None)
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Session token expired")
    return sid


app = FastAPI(title="PDDA Local API", version="0.4.0")
_auth = [Depends(get_session_token)]

cfg = PDDAConfig()                     # Configuration centralisée des seuils
logger = DataLogger()                  # Journaliseur JSONL en ajout seul
session_db = SessionDB()               # Base de données SQLite des sessions
_current_session_id: int | None = None # ID de la session en cours

# --- Calibration par session ---
# Anciennement deux globales (_calibration_active / _calibration_end_time) qui
# faisaient basculer TOUS les joueurs en mode "calibration" dès qu'un nouveau
# joueur s'inscrivait. Symptôme : un joueur déjà enregistré voyait son
# contrôleur passer de "q-tabular" à "calibration" pendant 60 s parce qu'un
# ami fraîchement inscrit avait déclenché la calibration sur le même serveur.
#
# On stocke désormais l'instant de fin de calibration par session_id : seules
# les sessions dont la clé est présente (et non expirée) sont en calibration.
_calibration_until: dict[int, float] = {}


def _is_session_calibrating(session_id: int | None) -> bool:
    """Retourne True si la session indiquée est encore en phase de calibration."""
    if session_id is None:
        return False
    end_ts = _calibration_until.get(session_id)
    if end_ts is None:
        return False
    if _time_mod.time() >= end_ts:
        # Calibration terminée : on nettoie pour éviter d'accumuler des entrées.
        _calibration_until.pop(session_id, None)
        return False
    return True

# --- Sélection du contrôleur actif ---

_MODEL_PATH = Path(__file__).resolve().parent / "models" / "dda_model.pkl"
_QTABLE_PATH = Path(__file__).resolve().parent / "models" / "q_table.json"
_CONTROLLER_ENV = os.environ.get("PDDA_CONTROLLER", "auto").lower()


def _init_controller():
    """Initialiser le contrôleur selon la configuration.

    Stratégie de sélection :
        - « rule »  : forcer le contrôleur symbolique (Phase 1)
        - « ml »    : forcer le contrôleur ML supervisé (Phase 2)
        - « ql »    : forcer le contrôleur Q-Learning (Phase 3)
        - « auto »  : QL si q_table.json existe, sinon ML si .pkl
                       existe, sinon symbolique

    Returns:
        Tuple (contrôleur, identifiant_lisible).
    """
    if _CONTROLLER_ENV == "rule":
        from rule_fuzzy_controller import RuleFuzzyController

        print("[PDDA] Contrôleur actif : RuleFuzzyController (Phase 1 — forcé)")
        return RuleFuzzyController(cfg), "rule_fuzzy_v2"

    if _CONTROLLER_ENV == "ml":
        from ml_controller import MLController

        ctrl = MLController(cfg)
        name = f"ml_{ctrl.model_name.lower()}"
        print(f"[PDDA] Contrôleur actif : MLController ({ctrl.model_name} — forcé)")
        return ctrl, name

    if _CONTROLLER_ENV == "ql":
        from ql_controller import QLearningController

        ctrl = QLearningController(cfg, training_mode=True, epsilon=0.05)
        print(
            "[PDDA] Controleur actif : QLearningController "
            "(Phase 3 - force, online learning ON)"
        )
        return ctrl, "ql_tabular"

    # Mode auto : essayer QL d'abord, puis ML, puis symbolique
    if _QTABLE_PATH.exists():
        try:
            from ql_controller import QLearningController

            ctrl = QLearningController(cfg, training_mode=True, epsilon=0.05)
            print(
                "[PDDA] Controleur actif : QLearningController "
                "(Phase 3 - auto, online learning ON)"
            )
            return ctrl, "ql_tabular"
        except Exception as e:
            print(f"[PDDA] Échec du chargement QL ({e}) — tentative ML…")

    if _MODEL_PATH.exists():
        try:
            from ml_controller import MLController

            ctrl = MLController(cfg)
            name = f"ml_{ctrl.model_name.lower()}"
            print(f"[PDDA] Contrôleur actif : MLController ({ctrl.model_name} — auto)")
            return ctrl, name
        except Exception as e:
            print(f"[PDDA] Échec du chargement ML ({e}) — bascule sur symbolique")

    from rule_fuzzy_controller import RuleFuzzyController

    print("[PDDA] Contrôleur actif : RuleFuzzyController (Phase 1 — fallback)")
    return RuleFuzzyController(cfg), "rule_fuzzy_v2"


controller, controller_id = _init_controller()

# --- Analyse émotionnelle optionnelle (Phase 3+) ---

_EMOTION_ENV   = os.environ.get("PDDA_EMOTION",      "off").lower()
_USE_ACCURACY  = os.environ.get("PDDA_USE_ACCURACY", "on").lower()  == "on"
_USE_DAMAGE    = os.environ.get("PDDA_USE_DAMAGE",   "on").lower()  == "on"
_USE_TTK       = os.environ.get("PDDA_USE_TTK",      "on").lower()  == "on"
_emotion_active = False
_emotion_mode = "off"  # "off" | "webcam" | "upload"

if _EMOTION_ENV in ("on", "webcam"):
    # Legacy local-webcam path — opens cv2 capture on the server itself.
    try:
        from emotion_analyzer import start_emotion_analyzer, emotion_state  # noqa: F401

        start_emotion_analyzer()
        _emotion_active = True
        _emotion_mode = "webcam"
        print("[PDDA] Analyse émotionnelle activée (webcam locale)")
    except Exception as e:
        print(f"[PDDA] Échec de l'analyse émotionnelle ({e}) — désactivée")
elif _EMOTION_ENV == "upload":
    # Browser-camera path: frames are POSTed by the WebGL client. No cv2 /
    # mediapipe / deepface imports happen here, so the server stays light.
    from web_emotion import (  # noqa: F401
        start_emotion_analyzer as _start_web,
        get_session_state,
        get_latest_frame,
        cleanup_session as _cleanup_session_emotion,
        feed_frame,
    )

    _start_web()
    _emotion_active = True
    _emotion_mode = "upload"
    print("[PDDA] Analyse émotionnelle activée (frames navigateur)")
else:
    print("[PDDA] Analyse émotionnelle désactivée (PDDA_EMOTION=off)")


# --- Routes ---


@app.get("/webcam_frame")
def webcam_frame(session_id: int = Depends(get_session_token)) -> Response:
    """Return the latest webcam frame as a JPEG image for the calling session.

    Source depends on `_emotion_mode`:
      - "webcam": the cv2 capture loop in emotion_analyzer.py
      - "upload": the buffer fed by /upload_frame from the browser
      - "off"   : 204 No Content
    """
    if not _emotion_active:
        return Response(status_code=204)

    data: bytes | None = None
    if _emotion_mode == "webcam":
        from emotion_analyzer import _latest_frame_jpeg, _frame_lock
        with _frame_lock:
            data = _latest_frame_jpeg
    elif _emotion_mode == "upload":
        data = get_latest_frame(session_id)

    if data is None:
        return Response(status_code=204)
    return Response(content=data, media_type="image/jpeg")


@app.post("/upload_frame")
async def upload_frame(request: Request, session_id: int = Depends(get_session_token)) -> dict:
    """Accept a JPEG frame from the WebGL client (browser-camera mode).

    The body is the raw JPEG bytes (Content-Type: image/jpeg). We deliberately
    avoid multipart parsing to keep the request lightweight — Unity's
    UploadHandlerRaw posts the bytes directly.
    Each frame is stored in the per-session buffer so concurrent players
    never overwrite each other's camera data.
    """
    if _emotion_mode != "upload":
        raise HTTPException(status_code=400, detail="Server is not in upload mode")

    body = await request.body()
    if not body:
        raise HTTPException(status_code=400, detail="Empty frame")
    if len(body) > 2 * 1024 * 1024:  # 2 MB safety cap
        raise HTTPException(status_code=413, detail="Frame too large")

    feed_frame(body, session_id)
    return {"status": "ok", "size": len(body)}


@app.get("/health")
def health() -> dict:
    """Vérifier que le service est opérationnel et identifier le contrôleur actif."""
    result = {"status": "ok", "controller": controller_id}
    if _emotion_active:
        result["emotion"] = {
            "mode": _emotion_mode,
            "active": True,
        }
    return result


@app.get("/start_session")
def start_session(
    request: Request,
    is_restart: bool = False,
    nickname: str | None = None,
    device_id: str | None = None,
    force_new: bool = False,
) -> dict:
    """
    Initialiser une nouvelle session de jeu.

    Identification hybride (priorite : restart > device_id > visage > nickname) :

    1. is_restart       : on conserve l'identite de la session precedente (le
                          joueur vient de mourir et de respawner).
    2. force_new        : le joueur a clique sur "Demarrer comme nouveau joueur"
                          dans le menu, on saute toutes les recherches.
    3. device_id        : cle primaire stable (UUID navigateur ou PlayerPrefs).
                          Si trouve, c'est lui — chemin rapide, sans camera.
                          Le visage sert eventuellement a enrichir
                          l'embedding plus tard (mais ne re-decide pas
                          l'identite).
    4. visage           : si camera active et device_id absent ou inconnu,
                          tentative de match par embedding facial. Si match,
                          on attache le device_id courant a ce joueur (merge
                          a posteriori) pour que les prochaines sessions
                          tombent sur le chemin rapide.
    5. nickname         : derniere chance, lookup par pseudonyme.
    6. Sinon            : creation d'un nouveau joueur (calibration declenchee).

    L'identite resolue alimente avg_stress -> initial_difficulty exactement
    comme avant : un bon joueur historique garde son spawn rapide / 8 ennemis.
    """
    _check_origin(request)

    global _current_session_id
    import time

    player_id: int | None = None
    player_name = "Inconnu"
    is_new = False

    # ── 1. RESTART ──────────────────────────────────────────────
    # On a restart (player died and respawned), the previous session's
    # player_id is by definition the same person — there's no need to redo
    # face identification, which often fails because the player isn't yet
    # facing the camera within the 3s timeout. This was the root cause of
    # NULL player_id values across short restart sessions.
    if is_restart:
        last = session_db.get_last_sessions(5)
        for prev in last:
            if prev.get("player_id") is not None:
                player_id = prev["player_id"]
                for p in session_db.get_all_players():
                    if p["id"] == player_id:
                        player_name = p["name"]
                        break
                print(f"[PDDA] Restart : reprise de l'identité {player_name} (id={player_id})")
                break

    # ── 2. FORCE_NEW (override "je suis un nouveau joueur") ─────
    # Tout court-circuite : pas de lookup, on cree une fiche neuve. Si la
    # camera est active on demarre le tour de calibration faciale.
    elif force_new:
        from emotion_analyzer import identify_player_blocking
        if _emotion_active:
            # On force la creation : identify_player_blocking cree une nouvelle
            # fiche si la signature ne correspond a aucune existante. Pour
            # garantir la creation meme s'il y a un match faible, on enregistre
            # directement avec un nom genere.
            effective_name = (nickname or "").strip() or f"Player_{int(_time_mod.time())}"
            # Tenter de capturer une signature pour la nouvelle fiche.
            from emotion_analyzer import emotion_state as _es
            signature = _es.get_latest_signature() or []
            player_id = session_db.save_player(effective_name, list(signature))
            if device_id:
                session_db.attach_device_to_player(player_id, device_id)
            player_name = effective_name
        else:
            effective_name = (nickname or "").strip() or f"Player_{int(_time_mod.time())}"
            if device_id:
                player_id = session_db.save_player_with_device(effective_name, device_id)
            else:
                player_id = session_db.save_player(effective_name, [])
            player_name = effective_name
        is_new = True
        print(f"[PDDA] force_new : nouveau profil cree -> {player_name} (id={player_id})")

    # ── 3-6. CHEMIN NORMAL ─────────────────────────────────────
    if player_id is None:
        # 3. Lookup par device_id en premier (cle primaire stable).
        if device_id:
            existing = session_db.find_player_by_device_id(device_id)
            if existing is not None:
                player_id = existing["id"]
                player_name = existing["name"]
                is_new = False
                if nickname and nickname.strip() and nickname.strip() != player_name:
                    session_db.update_player_nickname(player_id, nickname.strip())
                    player_name = nickname.strip()
                    print(
                        f"[PDDA] Pseudonyme mis a jour : id={player_id} "
                        f"-> {player_name}"
                    )
                else:
                    print(
                        f"[PDDA] Joueur reconnu par device_id : "
                        f"{player_name} (id={player_id})"
                    )

        # 4. Pas trouve par device : tentative camera (webcam locale uniquement).
        # En mode upload le serveur n'a pas de webcam locale — on saute cette étape.
        if player_id is None and _emotion_active and _emotion_mode == "webcam":
            from emotion_analyzer import identify_player_blocking
            face_id, face_name, face_is_new = identify_player_blocking(
                session_db,
                nickname=nickname,
            )
            if face_id is not None:
                player_id = face_id
                player_name = face_name
                is_new = face_is_new
                # Merge : si le visage a matche un joueur connu et que ce
                # joueur n'avait pas encore de device_id, on le lie au device
                # courant pour que la prochaine session tombe sur le chemin rapide.
                if not face_is_new and device_id:
                    existing_player = session_db.find_player_by_device_id(device_id)
                    if existing_player is None:
                        session_db.attach_device_to_player(player_id, device_id)
                        print(f"[PDDA] Merge : device_id rattache a id={player_id} ({player_name})")

        # 5. Pas de camera, pas de match device : fallback nickname.
        if player_id is None and nickname:
            existing = session_db.find_player_by_name(nickname)
            if existing is not None:
                player_id = existing["id"]
                player_name = existing["name"]
                is_new = False
                if device_id:
                    session_db.attach_device_to_player(player_id, device_id)
                print(f"[PDDA] Joueur reconnu par nickname : {player_name} (id={player_id})")

        # 6. Tout a echoue : creation neuve.
        if player_id is None:
            effective_name = (nickname or "").strip() or f"Player_{int(_time_mod.time())}"
            if device_id:
                player_id = session_db.save_player_with_device(effective_name, device_id)
            else:
                player_id = session_db.save_player(effective_name, [])
            player_name = effective_name
            is_new = True
            print(f"[PDDA] Nouveau joueur enregistre : {player_name} (id={player_id})")

    # Créer la session en BDD
    _current_session_id = session_db.start_session(
        camera_on=_emotion_active,
        player_id=player_id,
        dda_accuracy=_USE_ACCURACY,
        dda_damage=_USE_DAMAGE,
        dda_ttk=_USE_TTK,
    )

    # Déclencher la calibration UNIQUEMENT pour la session courante (et seulement
    # si c'est un nouveau joueur). Avant on flippait un global → toutes les
    # sessions en cours basculaient en "calibration" en même temps.
    session_calibrating = False
    if is_new and not is_restart:
        _calibration_until[_current_session_id] = time.time() + 60.0
        session_calibrating = True
        print(
            f"[PDDA] Nouveau joueur detecte ({player_name}). "
            f"Calibration de 60s activee pour session "
            f"#{_current_session_id}."
        )
    
    # Mint a per-session token: the client uses this for every subsequent
    # call instead of a static API key, so nothing sensitive is baked into
    # the WebGL build.
    session_token = _issue_token(_current_session_id)

    # --- Cas restart (mort du joueur) : conserver la difficulté ---
    if is_restart:
        print(f"[PDDA] Restart détecté — difficulté conservée (session #{_current_session_id})")
        return {
            "status": "ok",
            "session_id": _current_session_id,
            "session_token": session_token,
            "player": {"id": player_id, "name": player_name},
            "initial_difficulty": None,  # Signal : ne rien changer
            "calibrating": session_calibrating
        }
    
    # --- Premier lancement : calculer la difficulté initiale ---
    avg_stress = 0.5
    if player_id is not None:
        avg_stress = session_db.get_player_avg_stress(player_id=player_id, n=5)
        print(f"[PDDA] Joueur reconnu : {player_name} (Stress historique: {avg_stress:.3f})")
    
    # Règles de difficulté initiale
    if is_new and not is_restart:
        # Pour la calibration d'un nouveau joueur : difficulté neutre standard
        diff = {"spawn_interval": 2.0, "max_active_enemies": 6, "active_spawn_points": 3}
    elif avg_stress < 0.35:
        # Trop facile -> Difficile
        diff = {"spawn_interval": 1.5, "max_active_enemies": 8, "active_spawn_points": 4}
    elif avg_stress > 0.65:
        # Trop difficile -> Facile
        diff = {"spawn_interval": 3.0, "max_active_enemies": 3, "active_spawn_points": 2}
    else:
        # Neutre -> Moyen
        diff = {"spawn_interval": 2.0, "max_active_enemies": 6, "active_spawn_points": 3}
        
    return {
        "status": "ok",
        "session_id": _current_session_id,
        "session_token": session_token,
        "player": {"id": player_id, "name": player_name},
        "initial_difficulty": diff,
        "calibrating": session_calibrating
    }


@app.post("/end_session")
def end_session(session_id: int = Depends(get_session_token), payload: dict | None = None) -> dict:
    """Mark the current session as ended (sets ended_at timestamp).

    Called by Unity from GameManager.PlayerDied() and from the pause-menu
    Quit button so that closed sessions get a real ended_at instead of NULL.
    """
    session_db.end_session(session_id)
    _calibration_until.pop(session_id, None)
    if _emotion_mode == "upload":
        _cleanup_session_emotion(session_id)
    return {"status": "ok", "session_id": session_id}


@app.post("/nasa_tlx")
def nasa_tlx(payload: dict, session_id: int = Depends(get_session_token)) -> dict:
    """Save the NASA-TLX questionnaire response submitted by Unity after death.

    Expected payload keys (each integer 0-100):
        mental_demand, physical_demand, temporal_demand,
        performance, effort, frustration
    """
    session_db.save_nasa_tlx(session_id, payload)
    return {"status": "ok", "session_id": session_id}


@app.post("/decide", response_model=DecideResponse)
def decide(payload: DecideRequest, session_id: int = Depends(get_session_token)) -> DecideResponse:
    """
    Point d'entrée principal de la boucle de décision PDDA.

    Reçoit un instantané de télémétrie et les paramètres de difficulté
    courants, calcule les nouveaux paramètres via le contrôleur actif,
    journalise l'événement et retourne la décision à Unity.
    """
    # --- Mode Calibration (par session) ---
    # Auparavant on lisait un flag global, ce qui faisait basculer tous les
    # joueurs en "calibration" dès qu'un nouveau joueur s'inscrivait. La
    # calibration est désormais scoped par session_id et n'affecte que
    # le joueur qui vient d'être enregistré.
    if _is_session_calibrating(session_id):
        end_ts = _calibration_until.get(session_id, 0.0)
        remaining = max(0, int(end_ts - _time_mod.time()))
        print(
            f"[PDDA] Session #{session_id} en calibration "
            f"({remaining}s restantes) - difficulte maintenue."
        )
        return DecideResponse(
            window_id=payload.window_id,
            decision=DecisionModel(
                spawn_interval=payload.current_difficulty.spawn_interval,
                max_active_enemies=payload.current_difficulty.max_active_enemies,
                active_spawn_points=payload.current_difficulty.active_spawn_points
            ),
            meta=MetaModel(
                controller="calibration",
                sigma=0.5,
                action="maintenir"
            )
        )

    # --- Gestion des morts répétées (Survival Time < 4.5s sur une fenêtre de 5.0s) ---
    if payload.state.survival_time < 4.5:
        # Joueur mort : allègement immédiat. On réduit de 2× le delta ennemis
        # (1 ennemi par mort était trop lent pour sortir d'une spirale de défaites).
        spawn = payload.current_difficulty.spawn_interval + cfg.max_spawn_delta * 1.5
        enemies = payload.current_difficulty.max_active_enemies - cfg.max_enemy_delta * 2
        spawns = payload.current_difficulty.active_spawn_points - 1

        spawn = max(cfg.min_spawn_interval, min(cfg.max_spawn_interval, spawn))
        enemies = max(cfg.min_active_enemies, min(cfg.max_active_enemies, enemies))
        spawns = max(cfg.min_active_spawn_points, min(cfg.max_active_spawn_points, spawns))

        # Propager le gel post-allègement au contrôleur pour éviter la
        # re-intensification immédiate après la mort (bug ping-pong).
        if hasattr(controller, '_post_allege_cooldown'):
            controller._post_allege_cooldown = max(
                getattr(controller, '_post_allege_cooldown', 0),
                getattr(controller, '_post_allege_freeze', 3),
            )

        return DecideResponse(
            window_id=payload.window_id,
            decision=DecisionModel(
                spawn_interval=round(float(spawn), 3),
                max_active_enemies=int(enemies),
                active_spawn_points=int(spawns)
            ),
            meta=MetaModel(
                controller=f"{controller_id}_fallback",
                sigma=1.0,
                action="alleger (fallback death)"
            )
        )

    # Convertir la charge utile Pydantic en structures internes
    current_valence = 0.5
    if _emotion_active and _emotion_mode == "upload":
        current_valence = get_session_state(session_id).get_valence()
    elif _emotion_active and _emotion_mode == "webcam":
        from emotion_analyzer import emotion_state as _es
        current_valence = _es.get_valence()

    state = TelemetryWindow(
        accuracy=payload.state.accuracy,
        damage_taken=payload.state.damage_taken,
        time_to_kill=payload.state.time_to_kill,
        survival_time=payload.state.survival_time,
        valence=current_valence,
    )
    current = DifficultyParams(
        spawn_interval=payload.current_difficulty.spawn_interval,
        max_active_enemies=payload.current_difficulty.max_active_enemies,
        active_spawn_points=payload.current_difficulty.active_spawn_points,
    )

    # Calculer la décision via le contrôleur actif
    decided = controller.decide(state, current)

    # Calculer le stress pour le logging (EMA state géré par le contrôleur)
    if hasattr(controller, '_smoothed_sigma'):
        sigma = controller._smoothed_sigma
    else:
        from ql_controller import compute_sigma
        sigma, _ = compute_sigma(state, 0.5)

    # Construire l'enregistrement de journal
    log_entry = {
        "session_id": session_id,
        "window": payload.window_id,
        "state": payload.state.model_dump(),
        "before": payload.current_difficulty.model_dump(),
        "after": {
            "spawn_interval": decided.spawn_interval,
            "max_active_enemies": decided.max_active_enemies,
            "active_spawn_points": decided.active_spawn_points,
        },
        "source": controller_id,
        "stress": round(sigma, 4),
    }

    meta_dict = {"controller": controller_id}
    if hasattr(controller, "last_decision_info"):
        meta_dict.update(controller.last_decision_info)
        log_entry.update(controller.last_decision_info)

    # Ajouter la valence émotionnelle si l'analyseur est actif
    if _emotion_active:
        log_entry["valence"] = current_valence

    # Ajouter les données cumulatives de session si présentes
    if payload.session is not None:
        log_entry["session"] = payload.session.model_dump()

        # Mettre à jour la base de données SQLite
        session_db.update_session(
            session_id,
            windows=payload.window_id,
            kills=payload.session.kills,
            total_shots=payload.session.shots,
            total_hits=payload.session.hits,
            accuracy=payload.session.accuracy,
            total_dmg=payload.session.damage_taken,
            avg_ttk=payload.session.avg_ttk,
            survival_s=payload.session.survival_time,
            avg_stress=sigma,
            score=payload.session.score,
        )

    # Per-window granular log: required to reproduce the flow-zone /
    # action-distribution / ΔQ confidence charts from the third report.
    info = getattr(controller, "last_decision_info", {}) or {}
    try:
        session_db.log_decision_window(
            session_id,
            payload.window_id,
            sigma=sigma,
            action=info.get("action"),
            reward=info.get("reward"),
            state_idx=info.get("state_idx"),
            diff_idx=info.get("diff_idx"),
            accuracy=payload.state.accuracy,
            damage_taken=payload.state.damage_taken,
            time_to_kill=payload.state.time_to_kill,
            survival_time=payload.state.survival_time,
            valence=current_valence if _emotion_active else None,
            before=payload.current_difficulty.model_dump(),
            after={
                "spawn_interval": decided.spawn_interval,
                "max_active_enemies": decided.max_active_enemies,
                "active_spawn_points": decided.active_spawn_points,
            },
        )
    except Exception as e:
        print(f"[PDDA] log_decision_window échoué : {e}")

    # Journaliser l'événement complet (avant/après) pour la traçabilité
    logger.log(log_entry)

    # --- Affichage console en temps réel ---
    sess_acc = ""
    if payload.session is not None:
        sess_acc = f" | S.acc={payload.session.accuracy:.2f} S.kills={payload.session.kills}"

    valence_str = ""
    if _emotion_active and _emotion_mode == "upload":
        sess_state = get_session_state(session_id)
        face = "Y" if sess_state.face_detected else "N"
        valence_str = f" | valence={current_valence:.2f} face={face}"
    elif _emotion_active and _emotion_mode == "webcam":
        from emotion_analyzer import emotion_state as _es
        face = "Y" if _es.face_detected else "N"
        valence_str = f" | valence={current_valence:.2f} face={face}"

    print(
        f"[W{payload.window_id:3d}] "
        f"acc={state.accuracy:.2f} dmg={state.damage_taken:.0f} "
        f"ttk={state.time_to_kill:.1f} stress={sigma:.2f} | "
        f"spawn={decided.spawn_interval:.1f}s "
        f"enemies={decided.max_active_enemies} "
        f"fronts={decided.active_spawn_points} "
        f"[{controller_id}]"
        f"{sess_acc}"
        f"{valence_str}"
    )

    # Construire et retourner la réponse
    return DecideResponse(
        window_id=payload.window_id,
        decision=DecisionModel(
            spawn_interval=decided.spawn_interval,
            max_active_enemies=decided.max_active_enemies,
            active_spawn_points=decided.active_spawn_points,
        ),
        meta=MetaModel(**meta_dict),
    )


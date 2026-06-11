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
import threading
import time as _time_mod
from pathlib import Path

from fastapi import FastAPI, Request, Response, Security, HTTPException, status, Depends
from fastapi.security import APIKeyHeader

from api_contract import DecideRequest, DecideResponse, DecisionModel, MetaModel
from config import PDDAConfig
from data_logger import DataLogger
from schemas import DifficultyParams, SignalFlags, TelemetryWindow
from session_db import SessionDB
from dotenv import load_dotenv

# --- Initialisation de l'application et des composants ---

load_dotenv()

# Protection par origine : seuls les navigateurs sur ces domaines peuvent
# initialiser une session. Si la variable d'environnement est vide (dev local),
# toute origine est acceptée.
_RAW_ORIGINS = os.getenv("PDDA_ALLOWED_ORIGINS", "").strip()
ALLOWED_ORIGINS = [o.strip().rstrip("/") for o in _RAW_ORIGINS.split(",") if o.strip()]

# Stockage en mémoire des jetons de session : {jeton: (session_id, expiration_unix)}
# Protégé par _token_lock car /start_session (écriture) et tous les points d'accès
# authentifiés (lecture) y accèdent depuis le pool de threads FastAPI.
# Les opérations sont courtes — émission / recherche / expiration — la contention est négligeable.
_TOKEN_TTL_SECONDS = 7200  # 2h
_session_tokens: dict[str, tuple[int, float]] = {}
_token_lock = threading.Lock()

TOKEN_HEADER_NAME = "X-Session-Token"
token_header = APIKeyHeader(name=TOKEN_HEADER_NAME, auto_error=True)

# --- Bornes de validation des entrées ---
# Limites strictes sur les chaînes fournies par l'utilisateur pour protéger
# la base de données et empêcher un client malveillant de gonfler la table
# players avec des noms de plusieurs mégaoctets.
_MAX_NICKNAME_LEN = 32
_MAX_DEVICE_ID_LEN = 128

# --- Limitation de débit pour /start_session (par IP, en mémoire) ---
# /start_session est le seul point d'accès qui délivre des jetons d'auth sans
# en exiger un, c'est donc la cible naturelle d'abus. On autorise un petit burst
# (relances légitimes / boucles de redémarrage) mais on plafonne le débit continu.
# Clé : IP du client — fenêtre glissante d'horodatages.
_START_RATE_WINDOW_SEC = 60.0
_START_RATE_MAX_REQUESTS = 10  # 10 starts / minute / IP
_start_request_log: dict[str, list[float]] = {}
_start_rate_lock = threading.Lock()


def _client_ip(request: Request) -> str:
    """IP client au mieux — respecte X-Forwarded-For du proxy nginx."""
    fwd = request.headers.get("x-forwarded-for", "")
    if fwd:
        # X-Forwarded-For : client, proxy1, proxy2 → le premier saut est le vrai client
        return fwd.split(",")[0].strip()
    return request.client.host if request.client else "unknown"


def _enforce_start_rate_limit(request: Request) -> None:
    """Rejeter la requête si cette IP a dépassé le quota start_session.

    Balayage O(N) bon marché par appel ; N est borné par _START_RATE_MAX_REQUESTS,
    le coût est donc constant en pratique.
    """
    ip = _client_ip(request)
    now = _time_mod.time()
    cutoff = now - _START_RATE_WINDOW_SEC

    # Verrouiller toute la séquence lecture-vérification-écriture — sinon deux requêtes
    # simultanées depuis la même IP pourraient toutes les deux voir len(hits) sous
    # la limite et toutes les deux passer.
    with _start_rate_lock:
        hits = _start_request_log.get(ip, [])
        hits = [t for t in hits if t >= cutoff]
        if len(hits) >= _START_RATE_MAX_REQUESTS:
            raise HTTPException(
                status_code=status.HTTP_429_TOO_MANY_REQUESTS,
                detail=f"Trop de sessions demandees (>{_START_RATE_MAX_REQUESTS}/min). Reessayez plus tard.",
            )
        hits.append(now)
        _start_request_log[ip] = hits

        # Nettoyage opportuniste des IP inactives pour éviter la croissance non bornée du dictionnaire.
        if len(_start_request_log) > 1024:
            for k in list(_start_request_log.keys()):
                if not _start_request_log[k] or _start_request_log[k][-1] < cutoff:
                    _start_request_log.pop(k, None)


def _sanitize_string(value: str | None, max_len: int) -> str | None:
    """Supprimer les espaces et rejeter les entrées vides ou surdimensionnées."""
    if value is None:
        return None
    cleaned = value.strip()
    if not cleaned:
        return None
    if len(cleaned) > max_len:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail=f"Champ trop long (max {max_len} caracteres).",
        )
    return cleaned


def _check_origin(request: Request) -> None:
    """Rejeter les requêtes dont l'Origin/Referer n'est pas dans la liste autorisée.

    Quand PDDA_ALLOWED_ORIGINS est vide (dev local), la vérification est sans effet.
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
    """Générer un jeton de session cryptographiquement aléatoire lié à une ligne de session."""
    token = secrets.token_urlsafe(32)
    now = _time_mod.time()
    with _token_lock:
        _session_tokens[token] = (session_id, now + _TOKEN_TTL_SECONDS)
        # Nettoyage opportuniste des jetons expirés pour garder le dictionnaire compact
        for t, (_, exp) in list(_session_tokens.items()):
            if exp < now:
                _session_tokens.pop(t, None)
    return token


def get_session_token(token: str = Security(token_header)) -> int:
    """Valider l'en-tête X-Session-Token et retourner le session_id associé."""
    with _token_lock:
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
_db_path = Path(os.environ["PDDA_DB_PATH"]) if "PDDA_DB_PATH" in os.environ else None
session_db = SessionDB(db_path=_db_path)  # Base de données SQLite des sessions
_current_session_id: int | None = None # ID de la session en cours

# --- Drapeaux expérimentaux par session ---
# Stocke les signaux actifs pour chaque session afin que le calcul de σ
# respecte le groupe sélectionné par le joueur (caméra / comportement / combiné).
# Format : {session_id: {"camera": bool, "dda_accuracy": bool, "dda_damage": bool, "dda_ttk": bool}}
_session_flags: dict[int, dict] = {}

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


# =====================================================================
#  Q-tables par groupe (isolation de la conception de recherche)
# =====================================================================
# Chaque groupe expérimental dispose de sa PROPRE Q-table afin que
# l'apprentissage du groupe 0 (caméra seule) ne soit pas contaminé par
# les signaux de récompense du groupe 1 (comportement seul) ou du groupe 2
# (combiné). Sinon la politique servie à une session caméra-seule serait
# partiellement entraînée par des signaux comportementaux — méthodologiquement
# incorrect quand la thèse compare les trois groupes.
#
# Les fichiers résident dans DDA_Model/models/q_table_g{0,1,2}_*.json.
# Au démarrage :
#   - si un fichier de groupe existe → le charger (préserve l'apprentissage cumulé)
#   - sinon → initialiser avec les priors et sauvegarder immédiatement
# Le fichier q_table.json hérité est laissé intact ; il peut être supprimé
# manuellement une fois les nouveaux fichiers par groupe en usage.
_GROUP_NAMES = {0: "camera", 1: "behaviour", 2: "combined"}
_GROUP_QTABLE_PATHS: dict[int, Path] = {
    g: Path(__file__).resolve().parent / "models" / f"q_table_g{g}_{name}.json"
    for g, name in _GROUP_NAMES.items()
}
# Tableau numpy par groupe, partagé entre tous les forks actifs de ce groupe.
_q_tables_by_group: dict[int, object] = {}


def _init_per_group_qtables() -> None:
    """Remplir _q_tables_by_group au démarrage du serveur. QL uniquement — sans effet pour ML / symbolique."""
    if controller.__class__.__name__ != "QLearningController":
        return
    from ql_controller import QLearningController
    for g, path in _GROUP_QTABLE_PATHS.items():
        # Construction d'un contrôleur temporaire sur le chemin par groupe :
        # charge le fichier existant ou initialise une table fraîche avec les priors
        # (la logique charge-vs-init réside dans QLearningController.__init__).
        tmp = QLearningController(
            cfg,
            qtable_path=path,
            alpha=controller._alpha,
            gamma=controller._gamma,
            epsilon=controller._epsilon,
            training_mode=controller._training_mode,
        )
        _q_tables_by_group[g] = tmp.q_table
        if not path.exists():
            tmp.save_qtable()  # Sauvegarder immédiatement les priors fraîchement initialisés
        action = "chargée" if path.exists() else "initialisée"
        print(f"[PDDA] Q-table groupe {g} ({_GROUP_NAMES[g]}) : {action} depuis {path.name}")


_init_per_group_qtables()


# =====================================================================
#  Fork de contrôleur par session
# =====================================================================
# Le `controller` au niveau module est l'instance DE BASE : il contient les
# artefacts d'apprentissage partagés (Q-table pour QL, bundle sklearn pour ML)
# chargés depuis le disque une seule fois au démarrage. On N'APPELLE PLUS
# son `decide()` directement.
#
# À la place, chaque session active obtient sa propre instance forkée qui partage
# la référence à l'artefact d'apprentissage de la base mais dispose de son propre
# état éphémère (EMA `_smoothed_sigma`, Q-learning `_prev_state_idx` / `_prev_action`,
# compteurs d'hystérésis `_high_stress_count` / `_ceiling_hold_count` /
# `_post_allege_cooldown`, ML `_prev_damage` / `_accuracy_history`,
# symbolique `_cooldown_remaining`).
#
# Pourquoi : la conception précédente utilisait un contrôleur unique partagé entre
# toutes les sessions, si bien que deux joueurs simultanés mélangeaient leur EMA /
# prev_state / cooldowns — la récompense du joueur A était parfois créditée
# au dernier (état, action) du joueur B dans la Q-table.
_session_controllers: dict[int, object] = {}
_session_controllers_lock = threading.Lock()


def _build_session_controller(experiment_group: int):
    """Construire un contrôleur par session qui partage l'artefact d'apprentissage
    *par groupe* (Q-table pour QL, bundle de modèle pour ML) mais démarre avec
    un état éphémère vierge. Chaque groupe expérimental est lié à sa propre
    Q-table — les groupes 0, 1 et 2 évoluent indépendamment.
    """
    from rule_fuzzy_controller import RuleFuzzyController
    # Imports tardifs pour ne pas inclure les modules ML / QL optionnels
    # dans le graphe d'imports quand leurs dépendances sont absentes.
    if controller.__class__.__name__ == "QLearningController":
        from ql_controller import QLearningController
        # Par défaut sur le groupe 2 (combiné) pour toute valeur de groupe inattendue —
        # plus sûr que de faire planter la requête.
        group = experiment_group if experiment_group in _GROUP_QTABLE_PATHS else 2
        return QLearningController(
            cfg,
            qtable_path=_GROUP_QTABLE_PATHS[group],   # cible de sauvegarde par groupe
            alpha=controller._alpha,
            gamma=controller._gamma,
            epsilon=controller._epsilon,
            training_mode=controller._training_mode,
            shared_q_table=_q_tables_by_group[group], # matrice partagée par groupe
        )
    if controller.__class__.__name__ == "MLController":
        from ml_controller import MLController
        return MLController(cfg, shared_bundle=getattr(controller, "_bundle", None))
    # Le contrôleur symbolique a un état minimal, une instance fraîche est quasi-gratuite.
    return RuleFuzzyController(cfg)


def get_session_controller(session_id: int):
    """Retourner le contrôleur de la session, en le créant à la demande.

    Lit experiment_group depuis `_session_flags[session_id]` pour que
    le fork soit lié à la bonne Q-table par groupe.
    """
    with _session_controllers_lock:
        inst = _session_controllers.get(session_id)
        if inst is None:
            sess_flags = _session_flags.get(session_id, {})
            group = sess_flags.get("experiment_group", 2)
            inst = _build_session_controller(group)
            _session_controllers[session_id] = inst
        return inst


def drop_session_controller(session_id: int) -> None:
    """Libérer le contrôleur d'une session quand elle se termine."""
    with _session_controllers_lock:
        _session_controllers.pop(session_id, None)

# --- Analyse émotionnelle optionnelle (Phase 3+) ---

_EMOTION_ENV   = os.environ.get("PDDA_EMOTION",      "off").lower()
_USE_ACCURACY  = os.environ.get("PDDA_USE_ACCURACY", "on").lower()  == "on"
_USE_DAMAGE    = os.environ.get("PDDA_USE_DAMAGE",   "on").lower()  == "on"
_USE_TTK       = os.environ.get("PDDA_USE_TTK",      "on").lower()  == "on"
_emotion_active = False
_emotion_mode = "off"  # "off" | "webcam" | "upload"

if _EMOTION_ENV in ("on", "webcam"):
    # Chemin webcam local hérité — ouvre la capture cv2 sur le serveur lui-même.
    try:
        from emotion_analyzer import start_emotion_analyzer, emotion_state  # noqa: F401

        start_emotion_analyzer()
        _emotion_active = True
        _emotion_mode = "webcam"
        print("[PDDA] Analyse émotionnelle activée (webcam locale)")
    except Exception as e:
        print(f"[PDDA] Échec de l'analyse émotionnelle ({e}) — désactivée")
elif _EMOTION_ENV == "upload":
    # Chemin caméra navigateur : les frames sont envoyées via POST par le client WebGL.
    # Aucun import cv2 / mediapipe / deepface ici, le serveur reste léger.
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
    """Retourner la dernière frame webcam en JPEG pour la session appelante.

    La source dépend de `_emotion_mode` :
      - "webcam" : la boucle de capture cv2 dans emotion_analyzer.py
      - "upload" : le tampon alimenté par /upload_frame depuis le navigateur
      - "off"    : 204 Pas de contenu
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
    """Accepter une frame JPEG du client WebGL (mode caméra navigateur).

    Le corps est les octets JPEG bruts (Content-Type: image/jpeg). On évite
    délibérément l'analyse multipart pour garder la requête légère — le
    UploadHandlerRaw de Unity envoie les octets directement.
    Chaque frame est stockée dans le tampon de la session pour que les joueurs
    simultanés ne s'écrasent jamais les données caméra de l'autre.
    """
    if _emotion_mode != "upload":
        raise HTTPException(status_code=400, detail="Server is not in upload mode")

    # Défense en profondeur : PddaCamera.jslib envoie toujours "image/jpeg",
    # donc tout autre type provient d'un client malformé ou hostile.
    # On ne tente pas d'analyser du non-JPEG — cv2.imdecode échouerait et
    # gaspillerait des cycles.
    content_type = (request.headers.get("content-type") or "").split(";", 1)[0].strip().lower()
    if content_type != "image/jpeg":
        raise HTTPException(status_code=415, detail="Content-Type must be image/jpeg")

    body = await request.body()
    if not body:
        raise HTTPException(status_code=400, detail="Empty frame")
    if len(body) > 2 * 1024 * 1024:  # 2 Mo limite de sécurité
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
    experiment_group: int = 2,  # 0=caméra seule, 1=comportement seul, 2=combiné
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
    _enforce_start_rate_limit(request)

    # Valider et tronquer les chaînes fournies par l'utilisateur avant toute
    # écriture en BDD pour éviter des noms de plusieurs mégaoctets.
    nickname = _sanitize_string(nickname, _MAX_NICKNAME_LEN)
    device_id = _sanitize_string(device_id, _MAX_DEVICE_ID_LEN)

    global _current_session_id
    import time

    player_id: int | None = None
    player_name = "Inconnu"
    is_new = False

    # ── 1. RESTART ──────────────────────────────────────────────
    # Lors d'un restart (le joueur est mort et a réapparu), le player_id
    # de la session précédente est par définition la même personne — inutile
    # de refaire l'identification faciale, qui échoue souvent car le joueur
    # ne fait pas encore face à la caméra dans le délai de 3s. C'était
    # la cause première des valeurs player_id NULL dans les sessions courtes.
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

    # Mapper le groupe expérimental vers les drapeaux de signaux actifs
    # 0 = caméra seule, 1 = comportement seul, 2 = combiné
    _use_cam = _emotion_active and experiment_group != 1
    _use_beh = experiment_group != 0

    # Créer la session en BDD
    _current_session_id = session_db.start_session(
        camera_on=_use_cam,
        player_id=player_id,
        dda_accuracy=_use_beh,
        dda_damage=_use_beh,
        dda_ttk=_use_beh,
    )

    # Stocker les drapeaux en mémoire pour le calcul de σ dans /decide.
    # experiment_group est aussi conservé ici : il sert à router le fork
    # de contrôleur vers la bonne Q-table par groupe.
    _session_flags[_current_session_id] = {
        "camera": _use_cam,
        "dda_accuracy": _use_beh,
        "dda_damage": _use_beh,
        "dda_ttk": _use_beh,
        "experiment_group": experiment_group,
    }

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

    # Émettre un jeton par session : le client l'utilise pour chaque appel
    # suivant au lieu d'une clé API statique, rien de sensible n'est donc
    # intégré dans le build WebGL.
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


@app.post("/set_mode")
def set_mode(mode: int, session_id: int = Depends(get_session_token)) -> dict:
    """Basculer le mode σ de la session en cours (0=caméra, 1=comportement, 2=combiné).

    Déclenché par les touches 1/2/3 dans Unity. Le serveur :
      1. Sauvegarde la Q-table du groupe courant pour ne pas perdre l'apprentissage.
      2. Met à jour les drapeaux de signaux (camera / accuracy / damage / ttk).
      3. Libère le contrôleur de session — le prochain /decide reconstruira un
         fork avec la Q-table du nouveau groupe et un état éphémère neuf (EMA
         repart à 0.5, prev_state effacé, cooldowns remis à zéro).

    Le changement n'écrit pas dans la BDD : la table sessions enregistre la
    configuration de DÉBUT de session (audit historique). Les fenêtres
    (windows) gardent la trace du mode dans le JSONL via le champ sigma_mode.
    """
    if mode not in (0, 1, 2):
        raise HTTPException(status_code=400, detail="mode must be 0, 1, or 2")

    sess_flags = _session_flags.setdefault(session_id, {})
    old_group = sess_flags.get("experiment_group", 2)

    # Sauvegarder la Q-table du groupe courant avant la bascule pour ne pas
    # perdre les updates en ligne accumulés depuis le début de session.
    with _session_controllers_lock:
        old_ctrl = _session_controllers.get(session_id)
    if old_ctrl is not None and hasattr(old_ctrl, "save_qtable"):
        try:
            old_ctrl.save_qtable()
        except Exception as e:
            print(f"[PDDA] save_qtable lors de set_mode échoué : {e}")

    # Recalculer les drapeaux de signaux (même mapping que /start_session).
    _use_cam = _emotion_active and mode != 1
    _use_beh = mode != 0
    sess_flags.update({
        "camera": _use_cam,
        "dda_accuracy": _use_beh,
        "dda_damage": _use_beh,
        "dda_ttk": _use_beh,
        "experiment_group": mode,
    })

    # Libérer le fork ; get_session_controller en construira un neuf au prochain
    # /decide avec la bonne Q-table partagée et un EMA / prev_state réinitialisés.
    drop_session_controller(session_id)

    print(
        f"[PDDA] Session #{session_id} : mode {old_group} ({_GROUP_NAMES.get(old_group, '?')}) "
        f"-> {mode} ({_GROUP_NAMES[mode]})"
    )
    return {
        "status": "ok",
        "session_id": session_id,
        "mode": mode,
        "mode_name": _GROUP_NAMES[mode],
    }


@app.post("/end_session")
def end_session(session_id: int = Depends(get_session_token), payload: dict | None = None) -> dict:
    """Marquer la session en cours comme terminée (définit l'horodatage ended_at).

    Appelé par Unity depuis GameManager.PlayerDied() et depuis le bouton
    Quitter du menu pause pour que les sessions fermées aient un vrai ended_at
    plutôt que NULL.
    """
    session_db.end_session(session_id)
    _calibration_until.pop(session_id, None)

    # Sauvegarder l'apprentissage dans la Q-table par groupe de cette session
    # avant de libérer le fork. Le _qtable_path du fork est lié au fichier par
    # groupe correct dans _build_session_controller, donc save_qtable écrit dans
    # ex. q_table_g0_camera.json pour une session de groupe 0 — pas le fichier hérité.
    with _session_controllers_lock:
        sess_ctrl = _session_controllers.get(session_id)
    if sess_ctrl is not None and hasattr(sess_ctrl, "save_qtable"):
        try:
            sess_ctrl.save_qtable()
        except Exception as e:
            print(f"[PDDA] save_qtable lors de end_session échoué : {e}")

    _session_flags.pop(session_id, None)
    drop_session_controller(session_id)
    if _emotion_mode == "upload":
        _cleanup_session_emotion(session_id)
    return {"status": "ok", "session_id": session_id}


_TLX_KEYS = (
    "difficulty_calibration",
    "stress_reflection",
    "adaptation_awareness",
    "emotion_accuracy",
    "behavior_accuracy",
    "music_effect",
    # 1 = caméra seule, 2 = comportement seul, 3 = combiné.
    # Permet de corréler la préférence subjective du joueur avec les sigma
    # moyens enregistrés par mode dans la session.
    "best_mode",
)


@app.post("/nasa_tlx")
def nasa_tlx(payload: dict, session_id: int = Depends(get_session_token)) -> dict:
    """Sauvegarder les réponses au questionnaire NASA-TLX soumises par Unity après la mort.

    Chaque champ doit être un entier dans {1, 2, 3} (Faible / Moyen / Élevé). Tout
    champ hors limites est ramené à 2 (neutre) pour qu'un client malformé ne puisse
    pas corrompre les tables d'analyse — la couche BDD met aussi 2 par défaut pour
    les clés manquantes, mais on assainit ici pour la défense en profondeur.
    """
    sanitised: dict[str, int] = {}
    for key in _TLX_KEYS:
        raw = payload.get(key, 2)
        try:
            v = int(raw)
        except (TypeError, ValueError):
            v = 2
        if v < 1 or v > 3:
            v = 2
        sanitised[key] = v

    session_db.save_nasa_tlx(session_id, sanitised)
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

    # Récupérer le contrôleur propre à cette session.
    sess_ctrl = get_session_controller(session_id)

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

        # Propager le gel post-allègement au contrôleur de CETTE session
        # (pas au base global, sinon on contaminerait les autres joueurs).
        if hasattr(sess_ctrl, '_post_allege_cooldown'):
            sess_ctrl._post_allege_cooldown = max(
                getattr(sess_ctrl, '_post_allege_cooldown', 0),
                getattr(sess_ctrl, '_post_allege_freeze', 3),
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

    # Appliquer les drapeaux expérimentaux de la session courante.
    # IMPORTANT : on construit un SignalFlags local et on le passe explicitement
    # au contrôleur. Avant on mutait os.environ pendant la requête puis on
    # restaurait — race condition garantie dès qu'il y avait deux joueurs
    # simultanés (les flags du premier joueur étaient lus par le second pendant
    # la fenêtre où l'environnement était modifié). Le bug s'est manifesté
    # quand le prof et l'étudiant ont testé simultanément : les deux caméras
    # remontaient mais la σ du second était calculée avec les flags du premier.
    sess_flags = _session_flags.get(session_id, {})
    flags = SignalFlags(
        use_camera=sess_flags.get("camera", _emotion_active),
        use_accuracy=sess_flags.get("dda_accuracy", _USE_ACCURACY),
        use_damage=sess_flags.get("dda_damage", _USE_DAMAGE),
        use_ttk=sess_flags.get("dda_ttk", _USE_TTK),
    )

    # Convertir la charge utile Pydantic en structures internes
    current_valence = 0.5
    current_is_bored = False
    if flags.use_camera and _emotion_mode == "upload":
        _sess_es = get_session_state(session_id)
        current_valence = _sess_es.get_valence()
        current_is_bored = _sess_es.get_is_bored()
    elif flags.use_camera and _emotion_mode == "webcam":
        from emotion_analyzer import emotion_state as _es
        current_valence = _es.get_valence()
        current_is_bored = _es.get_is_bored()

    state = TelemetryWindow(
        accuracy=payload.state.accuracy,
        damage_taken=payload.state.damage_taken,
        time_to_kill=payload.state.time_to_kill,
        survival_time=payload.state.survival_time,
        valence=current_valence,
        is_bored=current_is_bored,
    )
    current = DifficultyParams(
        spawn_interval=payload.current_difficulty.spawn_interval,
        max_active_enemies=payload.current_difficulty.max_active_enemies,
        active_spawn_points=payload.current_difficulty.active_spawn_points,
    )

    # Calculer la décision via le contrôleur DE CETTE SESSION (état EMA,
    # prev_state, cooldowns isolés). La Q-table sous-jacente est partagée
    # avec les autres sessions actives — c'est l'apprentissage qui doit
    # rester global, pas l'historique éphémère.
    decided = sess_ctrl.decide(state, current, flags=flags)

    # Calculer le stress pour le logging (EMA state géré par le contrôleur)
    if hasattr(sess_ctrl, '_smoothed_sigma'):
        sigma = sess_ctrl._smoothed_sigma
    else:
        from ql_controller import compute_sigma
        sigma, _ = compute_sigma(state, 0.5, flags=flags)

    # Construire l'enregistrement de journal
    # sigma_mode : capture le mode actif lors du calcul de σ. Permet l'analyse
    # ablation a posteriori (filtrer les fenêtres par mode) sans avoir besoin
    # d'ajouter une colonne à la table decision_windows.
    _mode_idx = sess_flags.get("experiment_group", 2)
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
        "sigma_mode": _GROUP_NAMES.get(_mode_idx, "combined"),
    }

    meta_dict = {"controller": controller_id}
    if hasattr(sess_ctrl, "last_decision_info"):
        meta_dict.update(sess_ctrl.last_decision_info)
        log_entry.update(sess_ctrl.last_decision_info)

    # Ajouter la valence émotionnelle si la caméra est active pour cette session.
    # On utilise flags.use_camera (per-session) et non _emotion_active (process-wide)
    # pour que les logs reflètent ce qui a vraiment compté dans le σ de cette session.
    if flags.use_camera:
        log_entry["valence"] = current_valence
        log_entry["is_bored"] = current_is_bored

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

    # Journal granulaire par fenêtre : nécessaire pour reproduire les graphiques
    # zone de flow / distribution des actions / confiance ΔQ du troisième rapport.
    info = getattr(sess_ctrl, "last_decision_info", {}) or {}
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
            valence=current_valence if flags.use_camera else None,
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
    if flags.use_camera and _emotion_mode == "upload":
        sess_state = get_session_state(session_id)
        face = "Y" if sess_state.face_detected else "N"
        valence_str = f" | valence={current_valence:.2f} face={face}"
    elif flags.use_camera and _emotion_mode == "webcam":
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

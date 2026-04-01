"""
Serveur API local pour le service de décision PDDA.

Ce module expose deux routes FastAPI :
  - GET  /health  : vérification de l'état du service
  - POST /decide  : point d'entrée principal de la boucle de décision

Le serveur reçoit les instantanés de télémétrie envoyés par Unity,
délègue la décision au contrôleur hybride (règles + lissage flou),
journalise l'événement complet et retourne les nouveaux paramètres
de difficulté au moteur de jeu.
"""

from fastapi import FastAPI

from api_contract import DecideRequest, DecideResponse, DecisionModel, MetaModel
from config import PDDAConfig
from data_logger import DataLogger
from rule_fuzzy_controller import RuleFuzzyController
from schemas import DifficultyParams, TelemetryWindow

# --- Initialisation de l'application et des composants ---

app = FastAPI(title="PDDA Local API", version="0.1.0")

cfg = PDDAConfig()                     # Configuration centralisée des seuils
controller = RuleFuzzyController(cfg)  # Contrôleur de décision hybride
logger = DataLogger()                  # Journaliseur JSONL en ajout seul


@app.get("/health")
def health() -> dict:
    """Vérifier que le service est opérationnel et identifier le contrôleur actif."""
    return {"status": "ok", "controller": "rule_fuzzy_v1"}


@app.post("/decide", response_model=DecideResponse)
def decide(payload: DecideRequest) -> DecideResponse:
    """
    Point d'entrée principal de la boucle de décision PDDA.

    Reçoit un instantané de télémétrie et les paramètres de difficulté
    courants, calcule les nouveaux paramètres via le contrôleur hybride,
    journalise l'événement et retourne la décision à Unity.

    Args:
        payload: Corps JSON contenant l'état de télémétrie et la
                 difficulté courante (validé par Pydantic).

    Returns:
        DecideResponse contenant les nouveaux paramètres de difficulté
        écrêtés et les métadonnées du contrôleur.
    """
    # Convertir la charge utile Pydantic en structures internes
    state = TelemetryWindow(
        accuracy=payload.state.accuracy,
        damage_taken=payload.state.damage_taken,
        time_to_kill=payload.state.time_to_kill,
        survival_time=payload.state.survival_time,
    )
    current = DifficultyParams(
        spawn_interval=payload.current_difficulty.spawn_interval,
        max_active_enemies=payload.current_difficulty.max_active_enemies,
        active_spawn_points=payload.current_difficulty.active_spawn_points,
    )

    # Calculer la décision via le contrôleur hybride
    decided = controller.decide(state, current)

    # Journaliser l'événement complet (avant/après) pour la traçabilité
    logger.log(
        {
            "window": payload.window_id,
            "state": payload.state.model_dump(),
            "before": payload.current_difficulty.model_dump(),
            "after": {
                "spawn_interval": decided.spawn_interval,
                "max_active_enemies": decided.max_active_enemies,
                "active_spawn_points": decided.active_spawn_points,
            },
            "source": "api",
        }
    )

    # Construire et retourner la réponse
    return DecideResponse(
        window_id=payload.window_id,
        decision=DecisionModel(
            spawn_interval=decided.spawn_interval,
            max_active_enemies=decided.max_active_enemies,
            active_spawn_points=decided.active_spawn_points,
        ),
        meta=MetaModel(controller="rule_fuzzy_v1"),
    )

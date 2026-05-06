"""
Contrat d'interface HTTP entre Unity et le service Python PDDA.

Ce module définit les modèles Pydantic v2 utilisés pour la validation
automatique des requêtes et réponses de l'endpoint POST /decide.
Les contraintes de validation (Field) garantissent l'intégrité des
données à la frontière du système.
"""

from pydantic import BaseModel, Field


class StateModel(BaseModel):
    """État de télémétrie agrégé pour une fenêtre de décision.

    Champs:
        accuracy: Précision du joueur, ratio [0, 1].
        damage_taken: Dégâts subis pendant la fenêtre (≥ 0).
        time_to_kill: TTK moyen en secondes (≥ 0).
        survival_time: Temps de survie en secondes (≥ 0).
    """
    accuracy: float = Field(ge=0.0, le=1.0)
    damage_taken: float = Field(ge=0.0)
    time_to_kill: float = Field(ge=0.0)
    survival_time: float = Field(ge=0.0)


class CurrentDifficultyModel(BaseModel):
    """Paramètres de difficulté courants envoyés par Unity.

    Champs:
        spawn_interval: Intervalle d'apparition actuel (> 0 s).
        max_active_enemies: Plafond d'ennemis actifs (≥ 1).
        active_spawn_points: Nombre de points d'apparition actifs (≥ 2).
    """
    spawn_interval: float = Field(gt=0.0)
    max_active_enemies: int = Field(ge=1)
    active_spawn_points: int = Field(ge=2)


class SessionModel(BaseModel):
    """Données cumulatives de la session entière (ne se réinitialisent pas).

    Champs:
        accuracy: Précision cumulée de la session [0, 1].
        damage_taken: Total des dégâts subis depuis le début (≥ 0).
        avg_ttk: TTK moyen sur toutes les éliminations (≥ 0).
        kills: Nombre total d'éliminations (≥ 0).
        survival_time: Temps de survie total (≥ 0).
    """
    accuracy: float = Field(ge=0.0, le=1.0, default=0.5)
    damage_taken: float = Field(ge=0.0, default=0.0)
    avg_ttk: float = Field(ge=0.0, default=2.5)
    kills: int = Field(ge=0, default=0)
    survival_time: float = Field(ge=0.0, default=0.0)
    # Cumulative raw counters: previously missing, caused total_shots=0 in DB.
    shots: int = Field(ge=0, default=0)
    hits: int = Field(ge=0, default=0)


class DecideRequest(BaseModel):
    """Corps de la requête POST /decide envoyée par Unity.

    Champs:
        window_id: Identifiant incrémental de la fenêtre (≥ 1).
        ts: Horodatage optionnel au format UTC+03.
        state: Télémétrie agrégée de la fenêtre (5 secondes).
        session: Données cumulatives de la session entière.
        current_difficulty: Paramètres de difficulté avant décision.
    """
    window_id: int = Field(ge=1)
    ts: str | None = None
    state: StateModel
    session: SessionModel | None = None
    current_difficulty: CurrentDifficultyModel


class DecisionModel(BaseModel):
    """Paramètres de difficulté décidés par le contrôleur PDDA."""
    spawn_interval: float
    max_active_enemies: int
    active_spawn_points: int


class MetaModel(BaseModel):
    """Métadonnées de la décision (identification du contrôleur actif)."""
    controller: str
    sigma: float | None = None
    state_idx: int | None = None
    action: str | None = None
    reward: float | None = None
    diff_idx: int | None = None


class DecideResponse(BaseModel):
    """Réponse retournée par POST /decide.

    Champs:
        window_id: Miroir de l'identifiant de fenêtre (corrélation logs).
        decision: Nouveaux paramètres de difficulté à appliquer.
        meta: Métadonnées du contrôleur ayant pris la décision.
    """
    window_id: int
    decision: DecisionModel
    meta: MetaModel

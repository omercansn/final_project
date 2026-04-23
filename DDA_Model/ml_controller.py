"""
Contrôleur PDDA basé sur l'apprentissage automatique (Phase 2).

Ce module charge le modèle .pkl exporté par train_offline.py et
l'utilise pour prédire les paramètres de difficulté à partir du
vecteur d'état enrichi à 10 dimensions. Les prédictions sont
systématiquement écrêtées par les bornes de sécurité de PDDAConfig.

Le contrôleur ML remplace la logique symbolique (RuleFuzzyController)
tout en conservant exactement la même interface decide(state, current),
ce qui garantit un remplacement transparent sans modification du
moteur de jeu (Unity) ni de l'API (FastAPI).
"""

from dataclasses import replace
from pathlib import Path

import joblib
import numpy as np

from config import PDDAConfig
from schemas import DifficultyParams, TelemetryWindow


# Chemin par défaut du modèle exporté
_DEFAULT_MODEL_PATH = Path(__file__).resolve().parent / "models" / "dda_model.pkl"


class MLController:
    """Contrôleur PDDA utilisant un modèle d'apprentissage supervisé.

    Ce contrôleur maintient un historique glissant des dernières
    fenêtres de télémétrie pour calculer les caractéristiques
    dérivées (delta_damage, accuracy_ma3) nécessaires au modèle.
    """

    def __init__(
        self,
        config: PDDAConfig,
        model_path: Path | None = None,
    ):
        """Initialiser le contrôleur ML.

        Args:
            config: Bornes et paramètres statiques du contrôle PDDA.
            model_path: Chemin optionnel vers le fichier .pkl du modèle.
                        Par défaut : DDA_Model/models/dda_model.pkl.

        Raises:
            FileNotFoundError: Si le fichier .pkl est introuvable.
        """
        self.cfg = config
        self._model_path = model_path or _DEFAULT_MODEL_PATH

        if not self._model_path.exists():
            raise FileNotFoundError(
                f"Modèle ML introuvable : {self._model_path}\n"
                "Exécutez d'abord : python train_offline.py"
            )

        # Charger le bundle exporté
        bundle = joblib.load(self._model_path)
        self._model = bundle["model"]
        self._model_name: str = bundle["model_name"]
        self._feature_names: list[str] = bundle["feature_names"]
        self._target_names: list[str] = bundle["target_names"]

        # Historique glissant pour les caractéristiques dérivées
        self._prev_damage: float = 0.0
        self._accuracy_history: list[float] = []

    @property
    def model_name(self) -> str:
        """Nom lisible du modèle chargé (ex. 'RandomForest')."""
        return self._model_name

    def decide(
        self,
        state: TelemetryWindow,
        current: DifficultyParams,
    ) -> DifficultyParams:
        """Prédire les paramètres de difficulté via le modèle ML.

        Construit le vecteur d'état à 10 dimensions, effectue la
        prédiction, écrête les résultats et met à jour l'historique.

        Args:
            state: Télémétrie agrégée de la fenêtre courante.
            current: Paramètres de difficulté actifs avant l'ajustement.

        Returns:
            Paramètres de difficulté prédits et écrêtés.
        """
        # --- Garde : fenêtre fantôme (mort du joueur) ---
        if state.survival_time < 0.5:
            return current

        # --- Calcul des caractéristiques dérivées ---
        sigma = (
            0.45 * min(1.0, state.damage_taken / 50.0)
            + 0.30 * min(1.0, state.time_to_kill / 8.0)
            + 0.25 * max(0.0, 1.0 - state.accuracy)
        )
        delta_damage = state.damage_taken - self._prev_damage

        self._accuracy_history.append(state.accuracy)
        # Conserver uniquement les 3 dernières valeurs
        if len(self._accuracy_history) > 3:
            self._accuracy_history = self._accuracy_history[-3:]
        accuracy_ma3 = float(np.mean(self._accuracy_history))

        # --- Construction du vecteur d'entrée (ordre identique à l'entraînement) ---
        features = np.array(
            [[
                state.accuracy,
                state.damage_taken,
                state.time_to_kill,
                state.survival_time,
                current.spawn_interval,
                current.max_active_enemies,
                current.active_spawn_points,
                sigma,
                delta_damage,
                accuracy_ma3,
            ]],
            dtype=np.float64,
        )

        # --- Prédiction ---
        prediction = self._model.predict(features)[0]
        # prediction = [spawn_interval, max_active_enemies, active_spawn_points]

        pred_spawn = float(prediction[0])
        pred_enemies = int(round(prediction[1]))
        pred_spawns = int(round(prediction[2]))

        # --- Écrêtage par les bornes de sécurité ---
        pred_spawn = max(
            self.cfg.min_spawn_interval,
            min(self.cfg.max_spawn_interval, pred_spawn),
        )
        pred_enemies = max(
            self.cfg.min_active_enemies,
            min(self.cfg.max_active_enemies, pred_enemies),
        )
        pred_spawns = max(2, min(6, pred_spawns))

        # --- Mettre à jour l'historique ---
        self._prev_damage = state.damage_taken

        return replace(
            current,
            spawn_interval=pred_spawn,
            max_active_enemies=pred_enemies,
            active_spawn_points=pred_spawns,
        )

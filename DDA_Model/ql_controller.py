"""
Contrôleur PDDA basé sur le Q-Learning tabulaire (Phase 3).

Ce module implémente un agent de Q-Learning avec espace d'états
discrétisé et espace d'actions compact, conformément à l'approche
décrite par Damastuti et al. (2024) — « Dynamic Level of Difficulties
Using Q-Learning and Fuzzy Logic ».

Architecture de l'espace de décision :
    États (15) : σ discrétisé (5 niveaux) × difficulté courante (3 niveaux)
    Actions (3) : alléger / maintenir / intensifier

Fonction de récompense (issue du 2ème rapport) :
    r_t = w1 · S_norm − w2 · 𝟙_mort + w3 · α − w4 · |σ − 0,50|

Le Q-Learning apprend une politique optimale π(s) → a qui maximise
le temps passé dans la « zone de flow » (σ ≈ 0,50), contrairement
au RandomForest qui se contente d'imiter les décisions passées.
"""

import json
from dataclasses import replace
from pathlib import Path

import numpy as np

from config import PDDAConfig
from schemas import DifficultyParams, TelemetryWindow


# Chemin par défaut de la Q-table exportée
_DEFAULT_QTABLE_PATH = Path(__file__).resolve().parent / "models" / "q_table.json"

# --- Constantes de discrétisation ---

# Seuils du score de stress σ (5 niveaux)
_SIGMA_BINS = [0.0, 0.20, 0.40, 0.60, 0.80, 1.01]
_SIGMA_LABELS = ["tres_faible", "faible", "neutre", "eleve", "critique"]

# Seuils de la difficulté courante normalisée (3 niveaux)
# basés sur le spawn_interval : bas (rapide) → moyen → haut (lent)
_DIFF_BINS = [0.0, 0.35, 0.65, 1.01]
_DIFF_LABELS = ["facile", "moyen", "difficile"]

# Espace d'actions (3 actions composées)
ACTIONS = {
    0: "alleger",      # Réduire la pression
    1: "maintenir",    # Conserver les paramètres
    2: "intensifier",  # Augmenter la pression
}

# Nombre total d'états et d'actions
N_SIGMA = len(_SIGMA_LABELS)      # 5
N_DIFF = len(_DIFF_LABELS)         # 3
N_STATES = N_SIGMA * N_DIFF        # 15
N_ACTIONS = len(ACTIONS)            # 3

# --- Hyperparamètres par défaut ---
DEFAULT_ALPHA = 0.10        # Taux d'apprentissage
DEFAULT_GAMMA = 0.90        # Facteur d'actualisation
DEFAULT_EPSILON = 0.15      # Taux d'exploration (ε-greedy)

# Poids de la fonction de récompense (mis à jour pour éviter le Reward Hacking)
W_SURVIVAL = 0.20           # w1 — récompense la survie
W_DEATH = 0.30              # w2 — pénalise la mort
W_ACCURACY = 0.10           # w3 — récompense l'engagement (précision)
W_FLOW = 0.50               # w4 — pénalise l'écart au flow (|σ − 0,50|) (Priorité MAX)


# =====================================================================
#  1.  FONCTIONS UTILITAIRES
# =====================================================================


_last_smoothed_sigma = 0.5

def compute_sigma(
    state: TelemetryWindow,
    session_accuracy: float = 0.5,
    session_damage: float = 0.0,
    session_avg_ttk: float = 2.5,
    session_survival: float = 0.0,
    smoothing_factor: float = 0.6,
) -> float:
    """Calculer le score de stress composite σ ∈ [0, 1] (hybride fenêtre+session).

    Le stress est calculé en combinant 50% données instantanées (fenêtre 5s)
    et 50% données cumulatives (session entière). Ceci empêche la perte de
    contexte causée par la réinitialisation des compteurs à chaque fenêtre.

    Formule par composante : 30% Caméra + 35% Dégâts + 20% TTK + 15% Précision.
    """
    global _last_smoothed_sigma

    # Si la fenêtre est une "fenêtre fantôme" (mort), conserver l'ancien stress
    if state.survival_time < 0.5:
        return _last_smoothed_sigma

    # --- Stress instantané (fenêtre 5s) ---
    window_sigma = (
        0.30 * (1.0 - state.valence)
        + 0.35 * min(1.0, state.damage_taken / 50.0)
        + 0.20 * min(1.0, state.time_to_kill / 8.0)
        + 0.15 * max(0.0, 1.0 - state.accuracy)
    )

    # --- Stress cumulatif (session entière) ---
    # Normaliser les dégâts cumulatifs par le temps de survie
    # pour obtenir un taux de dégâts par seconde comparable
    if session_survival > 1.0:
        dmg_per_sec = session_damage / session_survival
        session_dmg_norm = min(1.0, dmg_per_sec / 10.0)  # 10 dps = stress max
    else:
        session_dmg_norm = 0.0

    session_sigma = (
        0.30 * (1.0 - state.valence)
        + 0.35 * session_dmg_norm
        + 0.20 * min(1.0, session_avg_ttk / 8.0)
        + 0.15 * max(0.0, 1.0 - session_accuracy)
    )

    # --- Combinaison hybride : 50% instantané + 50% cumulatif ---
    raw_sigma = 0.50 * window_sigma + 0.50 * session_sigma

    # Appliquer le lissage exponentiel (EMA)
    _last_smoothed_sigma = smoothing_factor * _last_smoothed_sigma + (1.0 - smoothing_factor) * raw_sigma
    return _last_smoothed_sigma


def discretize_sigma(sigma: float) -> int:
    """Convertir σ continu en indice d'état discret [0, 4]."""
    for i in range(N_SIGMA):
        if sigma < _SIGMA_BINS[i + 1]:
            return i
    return N_SIGMA - 1


def discretize_difficulty(current: DifficultyParams, cfg: PDDAConfig) -> int:
    """Convertir la difficulté courante en indice discret [0, 2].

    La normalisation est basée sur le spawn_interval :
        0.0 = difficulté max (spawn rapide)
        1.0 = difficulté min (spawn lent)
    """
    norm = (current.spawn_interval - cfg.min_spawn_interval) / (
        cfg.max_spawn_interval - cfg.min_spawn_interval + 1e-9
    )
    norm = max(0.0, min(1.0, norm))
    for i in range(N_DIFF):
        if norm < _DIFF_BINS[i + 1]:
            return i
    return N_DIFF - 1


def state_index(sigma_idx: int, diff_idx: int) -> int:
    """Combiner les deux indices en un indice d'état unique [0, 14]."""
    return sigma_idx * N_DIFF + diff_idx


def compute_reward(
    state: TelemetryWindow,
    sigma: float,
    is_dead: bool,
) -> float:
    """Calculer la récompense selon la formule du 2ème rapport.

    r_t = w1 · S_norm − w2 · 𝟙_mort + w3 · α − w4 · |σ − 0,50|
         − w5 · max(0, σ − 0,60)

    Le dernier terme (w5) est une pénalité supplémentaire pour
    le stress élevé (σ > 0,60), empêchant le système de rester
    bloqué à difficulté maximale quand le joueur est en difficulté
    (problème de "Ceiling Lock" observé dans les logs).

    Args:
        state: Télémétrie de la fenêtre courante.
        sigma: Score de stress calculé.
        is_dead: True si le joueur est mort (survival_time < 0.5s).

    Returns:
        Valeur de récompense (plus élevée = meilleur état de jeu).
    """
    # Survie normalisée sur la fenêtre de 5 secondes
    s_norm = min(1.0, state.survival_time / 5.0)

    # Pénalité de bande supérieure : croit linéairement au-delà de σ=0.60
    upper_band_penalty = max(0.0, sigma - 0.60) * 0.40

    reward = (
        W_SURVIVAL * s_norm
        - W_DEATH * (1.0 if is_dead else 0.0)
        + W_ACCURACY * state.accuracy
        - W_FLOW * abs(sigma - 0.50)
        - upper_band_penalty
    )
    return reward


# =====================================================================
#  2.  CONTRÔLEUR Q-LEARNING
# =====================================================================


class QLearningController:
    """Contrôleur PDDA utilisant le Q-Learning tabulaire.

    Ce contrôleur maintient une Q-table de dimension (N_STATES × N_ACTIONS)
    et sélectionne l'action par politique ε-greedy. La Q-table peut être
    entraînée hors-ligne à partir des logs JSONL, puis chargée pour
    l'inférence en temps réel.
    """

    def __init__(
        self,
        config: PDDAConfig,
        qtable_path: Path | None = None,
        alpha: float = DEFAULT_ALPHA,
        gamma: float = DEFAULT_GAMMA,
        epsilon: float = DEFAULT_EPSILON,
        training_mode: bool = False,
    ):
        """Initialiser le contrôleur Q-Learning.

        Args:
            config: Bornes et paramètres statiques PDDA.
            qtable_path: Chemin vers la Q-table JSON sauvegardée.
            alpha: Taux d'apprentissage.
            gamma: Facteur d'actualisation.
            epsilon: Taux d'exploration (ε-greedy).
            training_mode: Si True, active l'exploration et la mise
                           à jour de la Q-table. Si False (inférence),
                           utilise la politique gloutonne pure.
        """
        self.cfg = config
        self._alpha = alpha
        self._gamma = gamma
        self._epsilon = epsilon
        self._training_mode = training_mode
        self._qtable_path = qtable_path or _DEFAULT_QTABLE_PATH

        # Compteur anti-Ceiling-Lock : nombre de fenêtres consécutives
        # où le système a choisi "maintenir" alors que la difficulté
        # est à son maximum et le stress est élevé.
        self._ceiling_hold_count: int = 0
        _CEILING_HOLD_LIMIT = 5  # Seuil de déclenchement
        self._ceiling_limit = _CEILING_HOLD_LIMIT

        # État précédent pour la mise à jour Q
        self._prev_state_idx: int | None = None
        self._prev_action: int | None = None

        # Charger ou initialiser la Q-table
        if self._qtable_path.exists() and not training_mode:
            self._load_qtable()
        else:
            # Initialisation optimiste pour encourager l'exploration
            self.q_table = np.full((N_STATES, N_ACTIONS), 0.5)
            print(f"[QLearning] Q-table initialisée ({N_STATES}×{N_ACTIONS})")

    def _load_qtable(self) -> None:
        """Charger la Q-table depuis un fichier JSON."""
        with self._qtable_path.open("r", encoding="utf-8") as f:
            data = json.load(f)
        self.q_table = np.array(data["q_table"])
        print(
            f"[QLearning] Q-table chargée : {self._qtable_path.name} "
            f"({self.q_table.shape[0]}×{self.q_table.shape[1]})"
        )

    def save_qtable(self) -> Path:
        """Sauvegarder la Q-table en JSON.

        Returns:
            Chemin du fichier sauvegardé.
        """
        self._qtable_path.parent.mkdir(parents=True, exist_ok=True)
        data = {
            "q_table": self.q_table.tolist(),
            "n_states": N_STATES,
            "n_actions": N_ACTIONS,
            "sigma_bins": _SIGMA_BINS,
            "diff_bins": _DIFF_BINS,
            "hyperparams": {
                "alpha": self._alpha,
                "gamma": self._gamma,
                "epsilon": self._epsilon,
            },
        }
        with self._qtable_path.open("w", encoding="utf-8") as f:
            json.dump(data, f, indent=2)
        print(f"[QLearning] Q-table sauvegardée : {self._qtable_path}")
        return self._qtable_path

    def _select_action(self, state_idx: int) -> int:
        """Sélectionner une action par politique ε-greedy.

        En mode entraînement : exploration aléatoire avec probabilité ε.
        En mode inférence : toujours l'action gloutonne (greedy).

        Args:
            state_idx: Indice de l'état courant [0, 14].

        Returns:
            Indice de l'action sélectionnée [0, 2].
        """
        if self._training_mode and np.random.random() < self._epsilon:
            return np.random.randint(N_ACTIONS)
        return int(np.argmax(self.q_table[state_idx]))

    def _apply_action(
        self, action: int, current: DifficultyParams
    ) -> DifficultyParams:
        """Appliquer l'action choisie aux paramètres de difficulté.

        Actions :
            0 (alléger)    : +Δ spawn, −Δ enemies, −1 spawn_point
            1 (maintenir)  : aucun changement
            2 (intensifier): −Δ spawn, +Δ enemies, +1 spawn_point

        Args:
            action: Indice de l'action [0, 2].
            current: Paramètres de difficulté courants.

        Returns:
            Paramètres mis à jour et écrêtés.
        """
        if action == 0:  # Alléger
            spawn = current.spawn_interval + self.cfg.max_spawn_delta
            enemies = current.max_active_enemies - self.cfg.max_enemy_delta
            spawns = current.active_spawn_points - 1
        elif action == 2:  # Intensifier
            spawn = current.spawn_interval - self.cfg.max_spawn_delta
            enemies = current.max_active_enemies + self.cfg.max_enemy_delta
            spawns = current.active_spawn_points + 1
        else:  # Maintenir
            spawn = current.spawn_interval
            enemies = current.max_active_enemies
            spawns = current.active_spawn_points

        # Écrêtage par les bornes de sécurité
        spawn = max(self.cfg.min_spawn_interval, min(self.cfg.max_spawn_interval, spawn))
        enemies = max(self.cfg.min_active_enemies, min(self.cfg.max_active_enemies, enemies))
        spawns = max(2, min(6, spawns))

        return replace(
            current,
            spawn_interval=spawn,
            max_active_enemies=enemies,
            active_spawn_points=spawns,
        )

    def update(self, reward: float, next_state_idx: int) -> None:
        """Mettre à jour la Q-table avec la règle de Bellman.

        Q(s, a) ← Q(s, a) + α · [r + γ · max_a' Q(s', a') − Q(s, a)]

        Args:
            reward: Récompense obtenue après la transition.
            next_state_idx: Indice de l'état suivant.
        """
        if self._prev_state_idx is None or self._prev_action is None:
            return

        s = self._prev_state_idx
        a = self._prev_action
        best_next = np.max(self.q_table[next_state_idx])

        td_error = reward + self._gamma * best_next - self.q_table[s, a]
        self.q_table[s, a] += self._alpha * td_error

    def decide(
        self,
        state: TelemetryWindow,
        current: DifficultyParams,
        session_accuracy: float = 0.5,
        session_damage: float = 0.0,
        session_avg_ttk: float = 2.5,
        session_survival: float = 0.0,
    ) -> DifficultyParams:
        """Prendre une décision via la politique Q-Learning.

        En mode entraînement, met à jour la Q-table à chaque appel.
        En mode inférence, utilise uniquement la politique apprise.

        Inclut un mécanisme anti-Ceiling-Lock : si le système maintient
        la difficulté maximale pendant trop de fenêtres consécutives
        alors que le stress est élevé (σ > 0.55), l'action est
        forcée à "alléger" pour briser le blocage.

        Args:
            state: Télémétrie agrégée de la fenêtre courante.
            current: Paramètres de difficulté actifs.
            session_accuracy: Précision cumulée de la session.
            session_damage: Dégâts cumulés de la session.
            session_avg_ttk: TTK moyen cumulé de la session.
            session_survival: Temps de survie total de la session.

        Returns:
            Paramètres de difficulté mis à jour.
        """
        # --- Garde : fenêtre fantôme ---
        if state.survival_time < 0.5:
            return current

        # Calculer σ avec données hybrides (fenêtre + session)
        sigma = compute_sigma(
            state,
            session_accuracy=session_accuracy,
            session_damage=session_damage,
            session_avg_ttk=session_avg_ttk,
            session_survival=session_survival,
        )
        s_idx = discretize_sigma(sigma)
        d_idx = discretize_difficulty(current, self.cfg)
        current_state = state_index(s_idx, d_idx)

        # En mode entraînement : mettre à jour Q avec la récompense
        if self._training_mode and self._prev_state_idx is not None:
            is_dead = state.survival_time < 0.5
            reward = compute_reward(state, sigma, is_dead)
            self.update(reward, current_state)

        # Sélectionner l'action via la politique
        action = self._select_action(current_state)

        # --- Anti-Ceiling-Lock amélioré ---
        at_max_difficulty = (d_idx == N_DIFF - 1)  # "difficile"

        if at_max_difficulty:
            if sigma > 0.65:
                # Urgence : Le joueur est en souffrance extrême. On force l'allègement immédiat !
                action = 0
                self._ceiling_hold_count = 0
                print(f"[QLearning] Override d'urgence : Stress critique (σ={sigma:.2f}). Forçage à ALLEGER.")
            elif sigma > 0.55 and action != 0:
                # Si le stress est élevé et que l'IA ne veut pas alléger (action 1 ou 2)
                self._ceiling_hold_count += 1
                if self._ceiling_hold_count >= self._ceiling_limit:
                    action = 0
                    self._ceiling_hold_count = 0
                    print(f"[QLearning] Anti-Ceiling-Lock déclenché après stagnation (σ={sigma:.2f}).")
            else:
                self._ceiling_hold_count = 0
        else:
            self._ceiling_hold_count = 0

        result = self._apply_action(action, current)

        # Mémoriser pour la prochaine mise à jour
        self._prev_state_idx = current_state
        self._prev_action = action

        return result

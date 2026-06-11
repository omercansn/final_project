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
from schemas import DifficultyParams, SignalFlags, TelemetryWindow


# Chemin par défaut de la Q-table exportée
_DEFAULT_QTABLE_PATH = Path(__file__).resolve().parent / "models" / "q_table.json"

# Version de la Q-table — incrémenter à chaque changement de discrétisation.
# Un fichier q_table.json avec une version différente est réinitialisé automatiquement.
QTABLE_VERSION = "3.0"

# --- Constantes de discrétisation ---

# Seuils du score de stress σ (5 niveaux)
_SIGMA_BINS = [0.0, 0.20, 0.40, 0.60, 0.80, 1.01]
_SIGMA_LABELS = ["tres_faible", "faible", "neutre", "eleve", "critique"]

# Seuils de la difficulté courante normalisée (3 niveaux)
# basés sur une combinaison pondérée des 3 paramètres (spawn + enemies + spawns)
_DIFF_BINS = [0.0, 0.30, 0.48, 1.01]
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
W_LOW_BAND = 0.20           # w6 — pénalise σ trop bas (<0.30), empêche alléger en sous-stimulation


# =====================================================================
#  1.  FONCTIONS UTILITAIRES
# =====================================================================


def compute_sigma(
    state: TelemetryWindow,
    smoothed_sigma: float,
    smoothing_factor: float = 0.5,
    flags: SignalFlags | None = None,
) -> float:
    """Calculer le score de stress composite σ ∈ [0, 1] avec lissage (EMA).

    Le lissage est appliqué sur la valeur précédente passée en paramètre
    (évite le module-level global qui polluait l'état entre sessions).

    En cas de mort (survival_time < 4.5s), retourne 1.0 sans contaminer
    l'historique EMA : la prochaine fenêtre repartira de raw_sigma.

    Args:
        state: Fenêtre de télémétrie courante.
        smoothed_sigma: Valeur EMA de la fenêtre précédente.
        smoothing_factor: Poids de l'historique (0.6 = 60% passé, 40% nouveau).
        flags: Drapeaux de signaux actifs pour cette session (camera/acc/dmg/ttk).
               Si None, fallback sur les variables d'environnement.

    Returns:
        Tuple (sigma_retourné, nouvel_état_EMA).
    """
    raw_sigma = PDDAConfig.get_dynamic_sigma(state, 0.30, 0.35, 0.20, 0.15, flags=flags)

    # Mort détectée : retourner 1.0 pour forcer l'allègement immédiat,
    # mais NE PAS injecter 1.0 dans l'EMA — on repart de raw_sigma la prochaine fois.
    if state.survival_time < 4.5:
        return 1.0, raw_sigma

    new_smoothed = (
        smoothing_factor * smoothed_sigma
        + (1.0 - smoothing_factor) * raw_sigma
    )
    return new_smoothed, new_smoothed


def discretize_sigma(sigma: float) -> int:
    """Convertir σ continu en indice d'état discret [0, 4]."""
    for i in range(N_SIGMA):
        if sigma < _SIGMA_BINS[i + 1]:
            return i
    return N_SIGMA - 1


def discretize_difficulty(current: DifficultyParams, cfg: PDDAConfig) -> int:
    """Convertir la difficulté courante en indice discret [0, 2].

    Utilise une combinaison pondérée des 3 paramètres pour refléter la
    difficulté ressentie par le joueur — l'ancienne version (spawn seul)
    classait 10 ennemis + spawn moyen comme « moyen » et court-circuitait
    le Ceiling-Lock.

    Poids : spawn_interval 40% · max_enemies 45% · spawn_points 15%
    """
    norm_spawn = 1.0 - (current.spawn_interval - cfg.min_spawn_interval) / (
        cfg.max_spawn_interval - cfg.min_spawn_interval + 1e-9
    )
    norm_enemies = (current.max_active_enemies - cfg.min_active_enemies) / (
        cfg.max_active_enemies - cfg.min_active_enemies + 1e-9
    )
    norm_spawns = (current.active_spawn_points - cfg.min_active_spawn_points) / (
        cfg.max_active_spawn_points - cfg.min_active_spawn_points + 1e-9
    )

    norm = 0.40 * norm_spawn + 0.45 * norm_enemies + 0.15 * norm_spawns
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
    """Calculer la récompense.

    r_t = w1·S_norm − w2·𝟙_mort + w3·α − w4·|σ−0.50|
         − w5·max(0, σ−0.60) − w6·max(0, 0.30−σ)

    w5 (upper_band): empêche le Ceiling Lock (σ trop haut à diff max).
    w6 (lower_band): empêche d'alléger quand le joueur est sous-stimulé
                     (σ < 0.30), corrige le biais "alléger par défaut".
    """
    s_norm = min(1.0, state.survival_time / 5.0)
    upper_band_penalty = max(0.0, sigma - 0.60) * 0.40
    lower_band_penalty = max(0.0, 0.30 - sigma) * W_LOW_BAND

    reward = (
        W_SURVIVAL * s_norm
        - W_DEATH * (1.0 if is_dead else 0.0)
        + W_ACCURACY * state.accuracy
        - W_FLOW * abs(sigma - 0.50)
        - upper_band_penalty
        - lower_band_penalty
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
        shared_q_table: np.ndarray | None = None,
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
            shared_q_table: Si fourni, on réutilise cette matrice au lieu
                            de charger / initialiser une nouvelle. Permet
                            à api_server de forker une instance par session
                            (avec EMA / prev_state / cooldowns isolés) tout
                            en laissant tous les joueurs apprendre dans la
                            même Q-table. Sans ce paramètre, comportement
                            historique : load disque ou init + priors.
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

        # Gel post-allègement : interdit d'intensifier pendant N fenêtres
        # après un allègement pour éviter l'oscillation ping-pong.
        self._post_allege_cooldown: int = 0
        self._post_allege_freeze: int = 2

        # Hysteresis anti-spike : à difficulté élevée, exige N fenêtres
        # consécutives de stress élevé avant d'alléger réellement.
        # Un seul coup reçu ne doit pas faire chuter la difficulté.
        self._high_stress_count: int = 0
        self._high_stress_needed: int = 2  # 2 × 5s = 10s de stress soutenu

        # EMA state — instance-level pour éviter la pollution entre sessions.
        self._smoothed_sigma: float = 0.5

        # État précédent pour la mise à jour Q
        self._prev_state_idx: int | None = None
        self._prev_action: int | None = None
        
        # Compteur pour la sauvegarde périodique
        self._update_count: int = 0

        # Charger ou initialiser la Q-table
        if shared_q_table is not None:
            # Fork par session : on partage la même matrice numpy avec
            # toutes les autres sessions actives. Les updates atomiques
            # (q_table[s, a] += ...) sont protégés par le GIL ; aucun
            # verrou nécessaire car on n'a qu'une lecture-écriture sur
            # une cellule à la fois et le bruit éventuel d'une collision
            # est négligeable à l'échelle d'un Q-learning.
            self.q_table = shared_q_table
        elif self._qtable_path.exists():
            # Bug historique : on ne chargeait pas le fichier disque
            # quand training_mode=True, ce qui réinitialisait la Q-table
            # à chaque redémarrage du serveur. Désormais on charge si le
            # fichier existe, peu importe le mode — l'apprentissage en
            # ligne s'accumule entre redémarrages.
            self._load_qtable()
        else:
            self.q_table = np.full((N_STATES, N_ACTIONS), 0.5)
            self._inject_priors()
            print(f"[QLearning] Q-table initialisée ({N_STATES}×{N_ACTIONS})")

    def _inject_priors(self) -> None:
        """Injecter des connaissances métiers dans la Q-table fraîche.

        Logique basée sur la discrétisation v3.0 :
          sigma très_faible/faible + facile/moyen/difficile → intensifier
          sigma neutre + facile → intensifier légèrement
          sigma neutre + moyen  → maintenir (flow zone)
          sigma neutre + difficile → alléger légèrement
          sigma élevé/critique  → alléger (plus fort à diff haute)
        """
        # très_faible (0): toujours intensifier, peu importe la difficulté courante
        self.q_table[state_index(0, 0), 2] += 2.0
        self.q_table[state_index(0, 1), 2] += 2.0
        self.q_table[state_index(0, 2), 2] += 1.5  # FIXE: intensifier même à diff haute

        # faible (1): intensifier dans tous les cas
        self.q_table[state_index(1, 0), 2] += 1.5
        self.q_table[state_index(1, 1), 2] += 1.0  # était 0.5 → renforcé
        self.q_table[state_index(1, 2), 2] += 0.8  # CORRECTIF : était MAINTENIR → désormais intensifier

        # neutre (2): zone de flow — adapter selon la difficulté courante
        self.q_table[state_index(2, 0), 2] += 0.5  # facile → pousser un peu
        self.q_table[state_index(2, 1), 1] += 1.0  # moyen  → maintenir (optimal)
        self.q_table[state_index(2, 2), 0] += 0.5  # difficile → alléger légèrement

        # élevé (3) et critique (4) → alléger, force croissante avec difficulté
        for d in range(N_DIFF):
            self.q_table[state_index(3, d), 0] += 1.0 + d * 0.5
            self.q_table[state_index(4, d), 0] += 2.0 + d * 0.5

        print("[QLearning] Priors injectes (v3.0).")

    def _load_qtable(self) -> None:
        """Charger la Q-table depuis un fichier JSON.

        Si la version enregistrée ne correspond pas à QTABLE_VERSION
        (ex : après un changement de discrétisation), la Q-table est
        réinitialisée avec les priors actuels plutôt que chargée.
        """
        with self._qtable_path.open("r", encoding="utf-8") as f:
            data = json.load(f)

        saved_version = data.get("version", "1.0")
        if saved_version != QTABLE_VERSION:
            print(
                f"[QLearning] Version Q-table obsolete ({saved_version} -> {QTABLE_VERSION}). "
                "Reinitialisation avec priors v2.0."
            )
            self.q_table = np.full((N_STATES, N_ACTIONS), 0.5)
            self._inject_priors()
            return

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
            "version": QTABLE_VERSION,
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
        En mode inférence : très faible exploration pour éviter les blocages.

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

        Chaque paramètre change de façon stochastique indépendante (70 %)
        pour varier le ressenti en jeu : parfois seuls les ennemis bougent,
        parfois seul l'intervalle de spawn, etc. Au moins 1 paramètre
        est garanti de changer sur alléger/intensifier.

        Actions :
            0 (alléger)    : +Δ spawn, −Δ enemies, −1 spawn_point (stochastique)
            1 (maintenir)  : aucun changement
            2 (intensifier): −Δ spawn, +Δ enemies, +1 spawn_point (stochastique)
        """
        if action == 1:
            return current

        # Sélection stochastique des paramètres à modifier
        rng = np.random.random
        p = 0.70
        ch_spawn = rng() < p
        ch_enemies = rng() < p
        ch_spawns = rng() < p
        # Au moins un paramètre doit changer
        if not (ch_spawn or ch_enemies or ch_spawns):
            ch_enemies = True

        spawn = current.spawn_interval
        enemies = current.max_active_enemies
        spawns = current.active_spawn_points

        if action == 0:  # Alléger
            if ch_spawn:
                spawn += self.cfg.max_spawn_delta
            if ch_enemies:
                enemies -= self.cfg.max_enemy_delta
            if ch_spawns:
                spawns -= 1
        else:  # Intensifier
            if ch_spawn:
                spawn -= self.cfg.max_spawn_delta
            if ch_enemies:
                enemies += self.cfg.max_enemy_delta
            if ch_spawns:
                spawns += 1

        spawn = max(
            self.cfg.min_spawn_interval,
            min(self.cfg.max_spawn_interval, spawn),
        )
        enemies = max(
            self.cfg.min_active_enemies,
            min(self.cfg.max_active_enemies, enemies),
        )
        spawns = max(
            self.cfg.min_active_spawn_points,
            min(self.cfg.max_active_spawn_points, spawns),
        )

        return replace(
            current,
            spawn_interval=round(spawn, 3),
            max_active_enemies=int(enemies),
            active_spawn_points=int(spawns),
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
        
        # En mode online learning, on sauvegarde périodiquement la matrice
        # pour éviter la surcharge d'I/O (ex: toutes les 10 updates = ~50s de jeu).
        if self._training_mode:
            self._update_count += 1
            if self._update_count % 10 == 0:
                self.save_qtable()

    def decide(
        self,
        state: TelemetryWindow,
        current: DifficultyParams,
        flags: SignalFlags | None = None,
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

        Returns:
            Paramètres de difficulté mis à jour.
        """
        # --- Garde : fenêtre fantôme ---
        if state.survival_time < 0.5:
            return current

        # Calculer σ et discrétiser l'état
        sigma, self._smoothed_sigma = compute_sigma(state, self._smoothed_sigma, flags=flags)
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

        # --- Gel post-allègement (anti ping-pong) ---
        if self._post_allege_cooldown > 0:
            if action == 2:  # Bloquer "intensifier" pendant le gel
                action = 1   # Forcer "maintenir"
            self._post_allege_cooldown -= 1

        # --- Hystérésis + Anti-Ceiling-Lock ---
        # Activé pour "moyen" ET "difficile" : un joueur stressé à 8 ennemis
        # mérite la même protection anti-spike qu'un joueur stressé à 12.
        # Sigma est déjà relatif au joueur (il mesure l'expérience réelle),
        # donc seule la difficulté absolue ≥ moyen est nécessaire comme seuil.
        at_challenging_difficulty = (d_idx >= 1)  # "moyen" ou "difficile"

        if at_challenging_difficulty:
            if action == 0:  # Q-table veut alléger
                if sigma > 0.75:
                    # Stress vraiment critique (>0.75) : alléger immédiatement
                    # sans hysteresis — le joueur souffre vraiment.
                    self._high_stress_count = 0
                    self._ceiling_hold_count = 0
                    print(
                        f"[QLearning] Stress critique a diff max "
                        f"(s={sigma:.2f}) -> ALLEGER immediat."
                    )
                else:
                    # Stress élevé mais pas critique : attendre N fenêtres
                    # consécutives avant d'alléger (anti-spike).
                    self._high_stress_count += 1
                    if self._high_stress_count >= self._high_stress_needed:
                        self._high_stress_count = 0
                        self._ceiling_hold_count = 0
                        print(
                            f"[QLearning] Stress soutenu "
                            f"({self._high_stress_needed} fenetres, "
                            f"s={sigma:.2f}) -> ALLEGER."
                        )
                    else:
                        action = 1  # Pas encore — forcer maintenir
                        print(
                            f"[QLearning] Spike stress a diff max "
                            f"(s={sigma:.2f}, {self._high_stress_count}/"
                            f"{self._high_stress_needed}) -> MAINTENIR."
                        )
            else:
                self._high_stress_count = 0  # Reset si pas d'intention d'alléger

            # Anti-Ceiling-Lock : si Q-table veut maintenir trop longtemps
            # alors que le stress est très élevé, forcer l'allègement.
            if action != 0 and sigma > 0.55:
                self._ceiling_hold_count += 1
                if self._ceiling_hold_count >= self._ceiling_limit:
                    action = 0
                    self._ceiling_hold_count = 0
                    self._high_stress_count = 0
                    print(
                        f"[QLearning] Anti-Ceiling-Lock declenche "
                        f"(s={sigma:.2f})."
                    )
            else:
                self._ceiling_hold_count = 0
        else:
            self._high_stress_count = 0
            self._ceiling_hold_count = 0

        # Déclencher le gel si on vient d'alléger
        if action == 0:
            self._post_allege_cooldown = self._post_allege_freeze

        result = self._apply_action(action, current)

        # Mémoriser pour la prochaine mise à jour
        self._prev_state_idx = current_state
        self._prev_action = action

        self.last_decision_info = {
            "sigma": round(sigma, 3),
            "state_idx": current_state,
            "action": ACTIONS[action],
            "reward": round(reward, 3) if 'reward' in locals() else None,
            "diff_idx": d_idx
        }

        return result

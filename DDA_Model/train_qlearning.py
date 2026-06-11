"""
Entraînement hors-ligne de la Q-table à partir des logs JSONL.

Ce script rejoue les fenêtres de décision enregistrées par le
contrôleur symbolique (Phase 1) et entraîne un agent Q-Learning
tabulaire en simulant les transitions état → action → récompense.

La Q-table résultante est sauvegardée en JSON pour être chargée
par le QLearningController en mode inférence.

Utilisation :
    python train_qlearning.py
    python train_qlearning.py --episodes 50 --alpha 0.1 --gamma 0.9
"""

import argparse
import json
import sys
from pathlib import Path

import numpy as np

from config import PDDAConfig
from ql_controller import (
    QLearningController,
    compute_sigma,
    compute_reward,
    discretize_sigma,
    discretize_difficulty,
    state_index,
    N_STATES,
    N_ACTIONS,
    ACTIONS,
)
from schemas import DifficultyParams, TelemetryWindow


_LOG_PATH = Path(__file__).resolve().parent / "logs" / "pdda_windows.jsonl"


def load_transitions(path: Path) -> list[dict]:
    """Charger et filtrer les fenêtres de décision depuis le journal JSONL.

    Filtering rules:
      - Skip records where reward=None (inference-mode QL records carry no
        useful learning signal — the controller was not updating its Q-table).
      - Skip records produced by ql_tabular with action='maintenir' and
        stress < 0.35: these are the buggy "hold difficulty when understressed"
        decisions we just fixed — training on them would re-teach the bug.

    Returns:
        Liste de dictionnaires contenant state, before, after, stress.
    """
    rows = []
    skipped = 0
    with path.open("r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            obj = json.loads(line)

            # Ignorer les enregistrements QL en mode inférence (récompense non calculée)
            if obj.get("source") == "ql_tabular" and obj.get("reward") is None:
                skipped += 1
                continue

            # Ignorer le comportement erroné spécifique que nous avons corrigé
            stress = obj.get("stress", obj.get("sigma", None))
            if (
                obj.get("source") == "ql_tabular"
                and obj.get("action") == "maintenir"
                and stress is not None
                and stress < 0.35
            ):
                skipped += 1
                continue

            state = obj.get("state", {})
            before = obj.get("before", {})
            after = obj.get("after", {})
            before.setdefault("active_spawn_points", 3)
            after.setdefault("active_spawn_points", 3)

            rows.append({
                "state": state,
                "before": before,
                "after": after,
                "stress": stress,
                "valence": obj.get("valence", 0.5),
            })

    print(f"  (Filtrees : {skipped} entrees invalides ou decisions erronees ignorees)")
    return rows


def correct_action(sigma: float) -> int:
    """Calculer l'action CORRECTE à partir de sigma (ce qui AURAIT dû se produire).

    S'appuyer sur ce que l'ancien système a réellement fait n'est pas fiable —
    il a pu journaliser des décisions erronées (p. ex. « maintenir » alors que
    le stress était faible). On dérive donc l'action idéale (enseignant)
    directement du score de stress, afin que le modèle apprenne la bonne
    politique et non les erreurs enregistrées.

    Args:
        sigma : Score de stress calculé pour cette fenêtre.

    Returns:
        Indice de l'action idéale [0, 2].
    """
    if sigma < 0.35:
        return 2   # Intensifier — joueur sous-stimulé
    elif sigma > 0.65:
        return 0   # Alléger — joueur sur-stressé
    else:
        return 1   # Maintenir — joueur dans la zone de flow


def train(
    transitions: list[dict],
    n_episodes: int = 30,
    alpha: float = 0.10,
    gamma: float = 0.90,
    epsilon_start: float = 0.30,
    epsilon_end: float = 0.05,
) -> QLearningController:
    """Entraîner l'agent Q-Learning par rejeu hors-ligne.

    L'entraînement se fait en deux phases :
        1. Imitation : l'agent observe les actions du Teacher (RuleFuzzy)
           et met à jour sa Q-table en fonction des récompenses.
        2. Exploration : sur plusieurs épisodes, ε décroît linéairement
           pour affiner la politique.

    Args:
        transitions: Liste des fenêtres chargées depuis le JSONL.
        n_episodes: Nombre de passages sur les données.
        alpha: Taux d'apprentissage.
        gamma: Facteur d'actualisation.
        epsilon_start: Exploration initiale.
        epsilon_end: Exploration finale.

    Returns:
        Agent Q-Learning entraîné.
    """
    cfg = PDDAConfig()
    agent = QLearningController(
        config=cfg,
        alpha=alpha,
        gamma=gamma,
        epsilon=epsilon_start,
        training_mode=True,
    )

    total_rewards = []

    for episode in range(n_episodes):
        # Décroissance linéaire de ε
        progress = episode / max(1, n_episodes - 1)
        agent._epsilon = epsilon_start + (epsilon_end - epsilon_start) * progress

        episode_reward = 0.0
        agent._prev_state_idx = None
        agent._prev_action = None
        agent._smoothed_sigma = 0.5  # Réinitialiser l'EMA à chaque épisode

        ema_sigma = 0.5

        for i, t in enumerate(transitions):
            tel = TelemetryWindow(
                accuracy=t["state"].get("accuracy", 0.5),
                damage_taken=t["state"].get("damage_taken", 0.0),
                time_to_kill=t["state"].get("time_to_kill", 3.0),
                survival_time=t["state"].get("survival_time", 5.0),
                valence=t.get("valence", 0.5),
            )
            current = DifficultyParams(
                spawn_interval=t["before"].get("spawn_interval", 2.0),
                max_active_enemies=t["before"].get("max_active_enemies", 6),
                active_spawn_points=t["before"].get("active_spawn_points", 3),
            )

            sigma, ema_sigma = compute_sigma(tel, ema_sigma)
            s_idx = discretize_sigma(sigma)
            d_idx = discretize_difficulty(current, cfg)
            curr_state = state_index(s_idx, d_idx)
            is_dead = tel.survival_time < 0.5
            reward = compute_reward(tel, sigma, is_dead)
            episode_reward += reward

            if agent._prev_state_idx is not None:
                agent.update(reward, curr_state)

            # Utiliser l'action CORRECTE dérivée de sigma, pas celle de l'ancien système.
            # Les premiers épisodes suivent de près la politique idéale ; les suivants
            # laissent l'agent explorer autour à mesure que epsilon décroît.
            ideal_action = correct_action(sigma)
            if np.random.random() < 0.7 * (1 - progress):
                action = ideal_action
            else:
                action = agent._select_action(curr_state)

            agent._prev_state_idx = curr_state
            agent._prev_action = action

        total_rewards.append(episode_reward / len(transitions))

        if (episode + 1) % 5 == 0 or episode == 0:
            avg_r = total_rewards[-1]
            print(
                f"  Episode {episode + 1:3d}/{n_episodes}  |  "
                f"eps = {agent._epsilon:.3f}  |  "
                f"recompense moy. = {avg_r:.4f}"
            )

    # Injection de connaissances métiers (Prior Knowledge)
    # Les logs hors-ligne peuvent manquer d'exploration dans certains
    # états. On injecte des préférences d'actions basées sur l'expertise :
    #
    #   - Stress très faible/faible → intensifier (le joueur s'ennuie)
    #   - Stress élevé/critique + difficulté haute → alléger (Ceiling Lock)
    #
    for d in range(3):  # 3 niveaux de difficulté
        # Sigma = tres_faible (0) => Force intensifier
        idx_tf = state_index(0, d)
        agent.q_table[idx_tf, 2] = np.max(agent.q_table[idx_tf]) + 2.0

        # Sigma = faible (1) => Force intensifier si pas déjà "difficile"
        if d < 2:
            idx_f = state_index(1, d)
            agent.q_table[idx_f, 2] = np.max(agent.q_table[idx_f]) + 1.0

    # --- Anti-Ceiling-Lock : forcer alléger quand stress élevé/critique
    #     et difficulté déjà au maximum ---
    # Sigma = eleve (3) + difficile (2) => Force alléger
    idx_ed = state_index(3, 2)
    agent.q_table[idx_ed, 0] = np.max(agent.q_table[idx_ed]) + 1.5

    # Sigma = critique (4) + difficile (2) => Force alléger (priorité max)
    idx_cd = state_index(4, 2)
    agent.q_table[idx_cd, 0] = np.max(agent.q_table[idx_cd]) + 2.5

    # Sigma = critique (4) + moyen (1) => Force alléger
    idx_cm = state_index(4, 1)
    agent.q_table[idx_cm, 0] = np.max(agent.q_table[idx_cm]) + 1.5

    return agent


def print_policy(agent: QLearningController) -> None:
    """Afficher la politique apprise sous forme de tableau lisible."""
    from ql_controller import _SIGMA_LABELS, _DIFF_LABELS

    print("\n  Politique apprise (Q-table -> action optimale) :")
    print(f"  {'':20s}  {'FACILE':^12s}  {'MOYEN':^12s}  {'DIFFICILE':^12s}")
    print("  " + "-" * 58)

    for s in range(len(_SIGMA_LABELS)):
        row = f"  sigma={_SIGMA_LABELS[s]:15s}"
        for d in range(len(_DIFF_LABELS)):
            idx = state_index(s, d)
            best_action = int(np.argmax(agent.q_table[idx]))
            action_name = ACTIONS[best_action]
            row += f"  {action_name:^12s}"
        print(row)


def main() -> None:
    """Point d'entrée principal."""
    parser = argparse.ArgumentParser(description="Entraînement Q-Learning hors-ligne")
    parser.add_argument("--episodes", type=int, default=30, help="Nombre d'épisodes")
    parser.add_argument("--alpha", type=float, default=0.10, help="Taux d'apprentissage")
    parser.add_argument("--gamma", type=float, default=0.90, help="Facteur d'actualisation")
    args = parser.parse_args()

    print("=" * 60)
    print("  PDDA -- Entrainement Q-Learning hors-ligne (Phase 3)")
    print("=" * 60)

    if not _LOG_PATH.exists():
        print(f"[ERREUR] Fichier introuvable : {_LOG_PATH}")
        sys.exit(1)

    # 1. Charger les données
    transitions = load_transitions(_LOG_PATH)
    print(f"\n[1/3] Transitions chargees : {len(transitions)} fenetres")

    if len(transitions) < 20:
        print(f"[ERREUR] Seulement {len(transitions)} transitions -- minimum requis : 20")
        sys.exit(1)

    # 2. Entraîner
    print(
        f"\n[2/3] Entrainement ({args.episodes} episodes, "
        f"alpha={args.alpha}, gamma={args.gamma})...\n"
    )
    agent = train(
        transitions,
        n_episodes=args.episodes,
        alpha=args.alpha,
        gamma=args.gamma,
    )

    # 3. Sauvegarder et afficher
    print(f"\n[3/3] Sauvegarde de la Q-table...")
    path = agent.save_qtable()
    print_policy(agent)

    print("\n" + "=" * 60)
    print("  Entrainement Q-Learning termine avec succes !")
    print(f"  Q-table : {path}")
    print("=" * 60)


if __name__ == "__main__":
    main()

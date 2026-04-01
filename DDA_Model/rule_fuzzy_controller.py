"""
Contrôleur PDDA hybride : règles explicites avec lissage de type flou.

Ce module implémente la Phase 1 du contrôleur de difficulté dynamique.
Il calcule un score de stress composite à partir de trois indicateurs
de performance (dégâts, TTK, précision) et ajuste les paramètres de
difficulté de manière incrémentale et bornée.

Améliorations v2 :
  - Seuil de saturation TTK élargi (3 → 8) pour un signal plus fin.
  - Pas d'ajustement doublé en cas de stress extrême (σ > 0,80).
  - Refroidissement de 2 fenêtres après un allègement pour empêcher
    l'oscillation ping-pong.
"""

from dataclasses import replace

from config import PDDAConfig
from schemas import DifficultyParams, TelemetryWindow


class RuleFuzzyController:
    """Contrôleur PDDA de base avec lissage de type flou par règles."""

    def __init__(self, config: PDDAConfig):
        """Initialiser le contrôleur avec sa configuration.

        Args:
            config: Bornes et paramètres statiques du contrôle PDDA.
        """
        self.cfg = config

        # Compteur de refroidissement : nombre de fenêtres restantes
        # pendant lesquelles le système ne peut pas augmenter la
        # difficulté après un allègement. Ceci empêche l'oscillation
        # ping-pong observée dans les logs (v1).
        self._cooldown_remaining: int = 0

    def decide(
        self,
        state: TelemetryWindow,
        current: DifficultyParams,
    ) -> DifficultyParams:
        """Calculer les paramètres de difficulté suivants à partir de la télémétrie.

        Le score de stress composite σ est calculé comme suit :
            σ = 0,45 · min(1, d/50)
              + 0,30 · min(1, τ/8)
              + 0,25 · max(0, 1 − α)

        Quatre branches conditionnelles déterminent l'ajustement :
            - σ > 0,80 : stress extrême → allègement accéléré (double pas)
            - σ > 0,65 : joueur en difficulté → alléger la pression
            - σ < 0,35 : joueur à l'aise → augmenter (si hors refroidissement)
            - sinon    : zone neutre → maintenir les paramètres

        Args:
            state: Télémétrie agrégée de la fenêtre courante.
            current: Paramètres de difficulté actifs avant l'ajustement.

        Returns:
            Paramètres de difficulté mis à jour et écrêtés.
        """
        # --- Garde : fenêtre fantôme (mort du joueur) ---
        # Si le temps de survie est quasi nul, la fenêtre provient d'un
        # instant où le joueur était mort. Retourner les paramètres
        # inchangés pour éviter un ajustement erroné de la difficulté.
        if state.survival_time < 0.5:
            return current

        # Calcul du score de stress composite (plus élevé = joueur en difficulté)
        stress = 0.0
        stress += min(1.0, state.damage_taken / 50.0) * 0.45   # Dégâts reçus
        stress += min(1.0, state.time_to_kill / 8.0) * 0.30    # Lenteur d'élimination
        stress += max(0.0, 1.0 - state.accuracy) * 0.25        # Manque de précision

        # Déterminer la direction et l'amplitude d'ajustement
        if stress > 0.80:
            # Stress extrême : allègement accéléré (double pas)
            spawn_delta = self.cfg.max_spawn_delta * 2
            enemy_delta = self.cfg.max_enemy_delta * 2
            spawn = current.spawn_interval + spawn_delta
            max_enemies = current.max_active_enemies - enemy_delta
            spawns = current.active_spawn_points - 1

            # Activer le refroidissement après un allègement
            self._cooldown_remaining = 2

        elif stress > 0.65:
            # Joueur en difficulté : alléger la pression (pas normal)
            spawn = current.spawn_interval + self.cfg.max_spawn_delta
            max_enemies = current.max_active_enemies - self.cfg.max_enemy_delta
            spawns = current.active_spawn_points - 1

            # Activer le refroidissement après un allègement
            self._cooldown_remaining = 2

        elif stress < 0.35:
            # Joueur à l'aise : augmenter la pression
            # Seulement si le refroidissement est écoulé
            if self._cooldown_remaining > 0:
                self._cooldown_remaining -= 1
                spawn = current.spawn_interval
                max_enemies = current.max_active_enemies
                spawns = current.active_spawn_points
            else:
                spawn = current.spawn_interval - self.cfg.max_spawn_delta
                max_enemies = current.max_active_enemies + self.cfg.max_enemy_delta
                spawns = current.active_spawn_points + 1
        else:
            # Zone neutre : maintenir les paramètres inchangés
            # Décrémenter le refroidissement s'il est actif
            if self._cooldown_remaining > 0:
                self._cooldown_remaining -= 1
            spawn = current.spawn_interval
            max_enemies = current.max_active_enemies
            spawns = current.active_spawn_points

        # Écrêtage par les bornes de sécurité pour un gameplay stable
        spawn = max(
            self.cfg.min_spawn_interval,
            min(self.cfg.max_spawn_interval, spawn),
        )
        max_enemies = max(
            self.cfg.min_active_enemies,
            min(self.cfg.max_active_enemies, max_enemies),
        )
        spawns = max(2, min(6, spawns))

        return replace(
            current,
            spawn_interval=spawn,
            max_active_enemies=max_enemies,
            active_spawn_points=spawns,
        )

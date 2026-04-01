"""
Configuration centralisée du système PDDA.

Définit tous les seuils, bornes et paramètres par défaut utilisés
par le contrôleur de difficulté dynamique. Ces valeurs garantissent
un ajustement incrémental et borné qui préserve la stabilité du gameplay.
"""

from dataclasses import dataclass


@dataclass
class PDDAConfig:
    """Paramètres de contrôle du système PDDA."""

    # Cadence de décision en secondes
    decision_interval_s: float = 5.0

    # Variation maximale autorisée par étape de décision
    max_spawn_delta: float = 0.2   # Pas d'ajustement de l'intervalle (s)
    max_enemy_delta: int = 1       # Pas d'ajustement du nombre d'ennemis

    # Paramètres de base par défaut (premier lancement)
    default_spawn_interval: float = 2.0
    default_max_active_enemies: int = 6

    # Bornes absolues de sécurité (écrêtage systématique)
    min_spawn_interval: float = 0.8    # Intervalle minimal d'apparition (s)
    max_spawn_interval: float = 3.0    # Intervalle maximal d'apparition (s)
    min_active_enemies: int = 2        # Nombre minimal d'ennemis actifs
    max_active_enemies: int = 15       # Nombre maximal d'ennemis actifs

"""
Structures de données internes du système PDDA.

Définit les deux classes de données principales utilisées dans la
couche de décision : la fenêtre de télémétrie (entrée) et les
paramètres de difficulté (sortie).
"""

from dataclasses import dataclass


@dataclass
class TelemetryWindow:
    """Télémétrie agrégée du joueur sur une fenêtre de décision.

    Attributs:
        accuracy: Ratio tirs réussis / tirs effectués [0, 1].
        damage_taken: Total des dégâts subis (points de vie).
        time_to_kill: Temps moyen d'élimination d'un ennemi (secondes).
        survival_time: Durée de survie sur la fenêtre (secondes).
    """

    accuracy: float
    damage_taken: float
    time_to_kill: float
    survival_time: float
    valence: float = 0.5  # Kamera duygu analizi skoru (0.0=Stresli, 1.0=Rahat)


@dataclass
class DifficultyParams:
    """Paramètres de difficulté contrôlés par le PDDA à l'exécution.

    Attributs:
        spawn_interval: Intervalle entre deux apparitions d'ennemis (s).
        max_active_enemies: Nombre maximal d'ennemis actifs simultanément.
        active_spawn_points: Nombre de points d'apparition utilisés.
    """

    spawn_interval: float
    max_active_enemies: int
    active_spawn_points: int

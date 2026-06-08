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
    valence: float = 0.5  # Score d'analyse émotionnelle caméra (0.0=stressé, 1.0=détendu).
    # Signal d'ennui (boredom) — True si l'inexpressivité faciale dépasse 5 s.
    # Correspond au coin « faible arousal » du modèle Circumplex de Russell.
    # Si actif, abaisse σ pour pousser le DDA à intensifier (sous-stimulation).
    is_bored: bool = False


@dataclass
class SignalFlags:
    """Bascules de signaux par requête pour le calcul de sigma.

    Transmises explicitement dans la chaîne du contrôleur pour éviter la
    situation de compétition qui existait quand /decide mutait os.environ :
    deux requêtes concurrentes avec des experiment_group différents pouvaient
    lire les flags de l'autre et contaminer le calcul du stress.
    """

    use_camera: bool = False
    use_accuracy: bool = True
    use_damage: bool = True
    use_ttk: bool = True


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

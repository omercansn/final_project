"""
Fonctions utilitaires — source de vérité unique pour les contrôles d'état PDDA.

Ce module centralise la logique de contrôle mort/fenêtre dispersée dans
le système. Auparavant, les mêmes seuils (0.5 et 4.5) étaient copiés en
4 endroits distincts dans `api_server.py`, `ql_controller.py`,
`ml_controller.py` et `rule_fuzzy_controller.py` — créant un risque de bug.

Deux concepts distincts sont définis :

1. **Fenêtre fantôme** (survival_time < PHANTOM_WINDOW_THRESHOLD)
   Le joueur n'était presque pas en vie pendant cette fenêtre (ex. rechargement
   de scène, mort instantanée). La télémétrie est sans signification → la prise
   de décision doit être ignorée, la difficulté courante conservée.

2. **Mort récente** (survival_time < RECENT_DEATH_THRESHOLD)
   Le joueur est mort et a réapparu pendant la fenêtre (majoritairement hors jeu
   sur les 5s). Le signal reste informatif mais il faut réduire immédiatement
   la difficulté (allègement d'urgence).

Les seuils sont définis par rapport à `decision_interval_s = 5.0` dans `config.py` ;
si la taille de la fenêtre change, les constantes ici doivent aussi être mises à jour.
"""

from schemas import TelemetryWindow

# Fenêtre de décision = 5.0s. Les seuils sont définis proportionnellement :
#   PHANTOM_WINDOW_THRESHOLD / decision_interval_s ≈ 0.10  (≤ 10 % en vie)
#   RECENT_DEATH_THRESHOLD   / decision_interval_s ≈ 0.90  (≤ 90 % en vie)
PHANTOM_WINDOW_THRESHOLD: float = 0.5
RECENT_DEATH_THRESHOLD: float = 4.5


def is_phantom_window(state: TelemetryWindow) -> bool:
    """
    Le joueur n'a pratiquement pas joué pendant cette fenêtre ?

    Dans ce cas, la télémétrie (accuracy, damage_taken, ttk) est sans
    signification — la prise de décision doit être ignorée et la difficulté
    courante conservée.

    Causes typiques :
        - Rechargement de scène (restart)
        - Mort instantanée à l'entrée
        - Mort en début de fenêtre

    Args:
        state: Fenêtre de télémétrie à évaluer.

    Returns:
        True si la fenêtre doit être ignorée.
    """
    return state.survival_time < PHANTOM_WINDOW_THRESHOLD


def is_recent_death(state: TelemetryWindow) -> bool:
    """
    Le joueur est-il mort / réapparu récemment pendant cette fenêtre ?

    Cela signifie que la fenêtre entière (≥ 90 %) n'a pas été passée debout.
    Le signal reste valide mais il faut alléger immédiatement la difficulté.

    Note : les fenêtres fantômes satisfont aussi cette condition, donc
    `is_phantom_window` doit être vérifié avant `is_recent_death`.

    Args:
        state: Fenêtre de télémétrie à évaluer.

    Returns:
        True si la difficulté doit être réduite en urgence.
    """
    return state.survival_time < RECENT_DEATH_THRESHOLD


def is_likely_afk(state: TelemetryWindow) -> bool:
    """
    Le joueur est-il probablement passif / en train de se cacher ?

    Les trois conditions doivent être remplies simultanément :
        1. En vie pendant toute la fenêtre (survival_time >= RECENT_DEATH_THRESHOLD)
           → n'est pas mort, peut être simplement passif
        2. Aucun dégât reçu (damage_taken == 0)
           → les ennemis n'ont pas pu s'approcher ou le joueur est loin
        3. Aucun ennemi tué (time_to_kill == 0)
           → n'a pas engagé le combat

    La version précédente ne vérifiait que (2) et (3), ce qui produisait
    des **faux positifs** pour les nouveaux joueurs (les ennemis peuvent
    ne pas encore être à portée à la première fenêtre, et le joueur n'est
    pas considéré comme mort).

    Avec la troisième condition (toute la fenêtre passée debout) :
        - Joueur mort/réapparu → capturé par is_recent_death (en premier)
        - A passé toute la fenêtre debout sans engager → AFK
        - Pour les nouveaux joueurs, le mécanisme de **calibration** dans
          api_server.py (60 premières secondes en mode « maintenir ») assure
          une protection de secours.

    Args:
        state: Fenêtre de télémétrie à évaluer.

    Returns:
        True si le joueur est très probablement AFK / passif.
    """
    return (
        state.damage_taken == 0.0
        and state.time_to_kill == 0.0
        and state.survival_time >= RECENT_DEATH_THRESHOLD
    )

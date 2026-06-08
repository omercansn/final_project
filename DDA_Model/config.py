"""
Configuration centralisée du système PDDA.

Définit tous les seuils, bornes et paramètres par défaut utilisés
par le contrôleur de difficulté dynamique. Ces valeurs garantissent
un ajustement incrémental et borné qui préserve la stabilité du gameplay.
"""

from dataclasses import dataclass
import os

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
    max_active_enemies: int = 25       # Nombre maximal d'ennemis actifs
    min_active_spawn_points: int = 2   # Fronts actifs minimum
    max_active_spawn_points: int = 6   # Fronts actifs maximum

    # Calibration : durée d'observation sans ajustement pour un nouveau joueur
    calibration_duration_s: float = 60.0

    # Seuils de stress pour la difficulté initiale (basée sur l'historique)
    stress_easy_threshold: float = 0.35   # Stress < seuil → démarrer en Difficile
    stress_hard_threshold: float = 0.65   # Stress > seuil → démarrer en Facile

    # Présets de difficulté initiale
    init_easy_spawn_interval: float = 3.0    # Joueur stressé → niveau facile
    init_easy_max_enemies: int = 3
    init_easy_spawn_points: int = 2
    init_medium_spawn_interval: float = 2.0  # Stress neutre → niveau moyen
    init_medium_max_enemies: int = 6
    init_medium_spawn_points: int = 3
    init_hard_spawn_interval: float = 1.5    # Joueur détendu → niveau difficile
    init_hard_max_enemies: int = 8
    init_hard_spawn_points: int = 4

    @staticmethod
    def get_dynamic_sigma(
        state,
        use_camera_weight: float = 0.30,
        use_damage_weight: float = 0.35,
        use_ttk_weight: float = 0.20,
        use_acc_weight: float = 0.15,
        flags: "SignalFlags | None" = None,
    ) -> float:
        """
        Calcule le score de stress σ en ajustant dynamiquement les poids
        selon les fonctionnalités activées.

        Si `flags` est fourni (chemin requête API), on l'utilise tel quel —
        garantit l'isolation entre sessions concurrentes. Sinon (scripts
        d'entraînement CLI), fallback sur les variables d'environnement
        définies au démarrage du processus.
        """
        if flags is not None:
            use_camera = flags.use_camera
            use_acc = flags.use_accuracy
            use_dmg = flags.use_damage
            use_ttk = flags.use_ttk
        else:
            use_camera = os.environ.get("PDDA_EMOTION", "off") in ("on", "upload", "webcam")
            use_acc = os.environ.get("PDDA_USE_ACCURACY", "on") == "on"
            use_dmg = os.environ.get("PDDA_USE_DAMAGE", "on") == "on"
            use_ttk = os.environ.get("PDDA_USE_TTK", "on") == "on"

        weight_camera = use_camera_weight if use_camera else 0.0
        weight_acc = use_acc_weight if use_acc else 0.0
        weight_dmg = use_damage_weight if use_dmg else 0.0
        weight_ttk = use_ttk_weight if use_ttk else 0.0

        total_weight = weight_camera + weight_acc + weight_dmg + weight_ttk
        if total_weight == 0.0:
            return 0.5  # Valeur neutre si tout est désactivé

        # Normalisation des poids pour garder une somme à 1.0
        w_cam = weight_camera / total_weight
        w_acc = weight_acc / total_weight
        w_dmg = weight_dmg / total_weight
        w_ttk = weight_ttk / total_weight

        # 1. Détection AFK / passivité
        # Si le joueur a passé la fenêtre entière sans engager — aucun dégât
        # subi et aucun ennemi tué — il se cache peut-être. On force le stress
        # à 1.0 (critique) pour signaler au DDA « réduis la difficulté pour
        # que le joueur ré-engage ». Détails dans le docstring de
        # `dda_utils.is_likely_afk`.
        from dda_utils import is_likely_afk, RECENT_DEATH_THRESHOLD
        if is_likely_afk(state):
            return 1.0

        # 2. Logique du multiplicateur / override caméra
        base_stress = 0.0
        base_weight = w_acc + w_dmg + w_ttk

        if base_weight > 0:
            # Zone morte de 5 HP : les égratignures (≤5 HP) sont totalement ignorées.
            # Normalisation sur 20 HP au lieu de 15 pour qu'un dégât modéré en
            # difficulté élevée ne fasse pas immédiatement bondir σ vers « élevé ».
            raw_dmg = max(0.0, state.damage_taken - 5.0)
            val_dmg = min(1.0, raw_dmg / 20.0) if use_dmg else 0.0
            if use_ttk and state.time_to_kill > 0:
                val_ttk = min(1.0, state.time_to_kill / 4.0)
            else:
                val_ttk = 0.0
            val_acc = max(0.0, 1.0 - state.accuracy) if use_acc else 0.0
            base_stress = (w_dmg * val_dmg + w_ttk * val_ttk + w_acc * val_acc) / base_weight

        # Détecteur de fuite / panique : vivant + dégâts subis + aucun kill + faible précision
        if (
            state.survival_time >= RECENT_DEATH_THRESHOLD
            and state.damage_taken > 0.0
            and state.time_to_kill == 0.0
            and state.accuracy < 0.25
        ):
            base_stress = min(1.0, base_stress * 1.25 + 0.10)

        # Effet caméra : moyenne pondérée (symétrique, pas de coefficient agressif).
        # val_cam = 0.0 → très heureux / détendu (σ baisse légèrement).
        # val_cam = 1.0 → très tendu / nerveux (σ monte légèrement).
        final_stress = base_stress

        if use_camera:
            val_cam = 1.0 - state.valence
            final_stress = base_stress * (1 - w_cam) + val_cam * w_cam

            # ─── Ennui / sous-stimulation (Russell faible-arousal) ───
            # Si la caméra détecte une inexpressivité prolongée (≥ 10 s avec
            # le seuil v2), on diminue σ pour pousser le DDA à intensifier.
            # Flow theory de Csíkszentmihályi : la sous-stimulation est aussi
            # délétère que le sur-stress. Push réduit de 0.25 → 0.10 :
            # l'itération 1 sur-pushait σ vers le bas et le DDA intensifiait
            # à tort un joueur qui ressentait déjà du stress (TLX = hard).
            if getattr(state, "is_bored", False):
                final_stress = max(0.0, final_stress - 0.10)

        return min(1.0, max(0.0, final_stress))


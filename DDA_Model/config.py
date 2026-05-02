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
    max_active_enemies: int = 15       # Nombre maximal d'ennemis actifs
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
    def get_dynamic_sigma(state, use_camera_weight: float = 0.30, use_damage_weight: float = 0.35, use_ttk_weight: float = 0.20, use_acc_weight: float = 0.15) -> float:
        """
        Calcule le score de stress σ en ajustant dynamiquement les poids
        selon les fonctionnalités activées via l'interface Unity.
        """
        use_camera = os.environ.get("PDDA_EMOTION", "off") == "on"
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

        # 1. AFK / Pasiflik Kontrolü
        # Oyuncu pencerenin tümünü ayakta geçirip hiç engage etmediyse
        # (hiç hasar almadan ve hiç düşman öldürmeden) saklanıyor olabilir.
        # Stresi 1.0 (kritik) yaparak DDA sistemine "zorluğu düşür ki oyuncu
        # yeniden engage etsin" sinyali veriyoruz. Detaylar için
        # `dda_utils.is_likely_afk` docstring'i.
        from dda_utils import is_likely_afk, RECENT_DEATH_THRESHOLD
        if is_likely_afk(state):
            return 1.0

        # 2. Kamera Çarpanı / Override Mantığı
        base_stress = 0.0
        base_weight = w_acc + w_dmg + w_ttk

        if base_weight > 0:
            # 25→15 hp: küçük kaçma hasarları (5-10 hp) daha güçlü sinyal üretiyor
            val_dmg = min(1.0, state.damage_taken / 15.0) if use_dmg else 0.0
            val_ttk = min(1.0, state.time_to_kill / 4.0) if (use_ttk and state.time_to_kill > 0) else 0.0
            val_acc = max(0.0, 1.0 - state.accuracy) if use_acc else 0.0
            base_stress = (w_dmg * val_dmg + w_ttk * val_ttk + w_acc * val_acc) / base_weight

        # Kaçma/panik dedektörü: hayatta + hasar var + kill yok + düşük isabet
        if (
            state.survival_time >= RECENT_DEATH_THRESHOLD
            and state.damage_taken > 0.0
            and state.time_to_kill == 0.0
            and state.accuracy < 0.25
        ):
            base_stress = min(1.0, base_stress * 1.25 + 0.10)

        # Kamera etkisini bir Multiplier/Additive olarak ekleme
        final_stress = base_stress
        
        if use_camera:
            # Valence: 1.0 (Çok mutlu/Rahat), 0.0 (Kızgın/Gergin)
            # Eğer valence 0.4'ün altındaysa (Gergin/Fruste), stresi %50 artır
            if state.valence < 0.4:
                final_stress = base_stress * 1.5 + 0.2
            # Eğer valence 0.6'nın üzerindeyse (Çok rahat/Mutlu), stresi %30 azalt
            elif state.valence > 0.6:
                final_stress = base_stress * 0.7 - 0.1
            else:
                # Nötr ise ufak kameranın kendi ham ağırlığını baz al
                val_cam = 1.0 - state.valence
                final_stress = base_stress * (1 - w_cam) + val_cam * w_cam
                
        return min(1.0, max(0.0, final_stress))


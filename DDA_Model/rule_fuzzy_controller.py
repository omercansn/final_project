from dataclasses import replace

from config import PDDAConfig
from schemas import DifficultyParams, TelemetryWindow


class RuleFuzzyController:
    """Baseline PDDA controller with rule-based fuzzy-like smoothing."""

    def __init__(self, config: PDDAConfig):
        """Store controller configuration.

        Args:
            config: Static control bounds and defaults.
        """
        self.cfg = config

    def decide(
        self,
        state: TelemetryWindow,
        current: DifficultyParams,
    ) -> DifficultyParams:
        """Compute next difficulty parameters from current telemetry.

        Args:
            state: Aggregated player telemetry for the current window.
            current: Active difficulty values before adjustment.

        Returns:
            Updated and clamped difficulty parameters.
        """
        # Simple stress score: higher means player is struggling.
        stress = 0.0
        stress += min(1.0, state.damage_taken / 50.0) * 0.45
        stress += min(1.0, state.time_to_kill / 3.0) * 0.30
        stress += max(0.0, 1.0 - state.accuracy) * 0.25

        # Map stress to target direction with soft response.
        if stress > 0.65:
            spawn = current.spawn_interval + self.cfg.max_spawn_delta
            max_enemies = current.max_active_enemies - self.cfg.max_enemy_delta
            spawns = current.active_spawn_points - 1
        elif stress < 0.35:
            spawn = current.spawn_interval - self.cfg.max_spawn_delta
            max_enemies = current.max_active_enemies + self.cfg.max_enemy_delta
            spawns = current.active_spawn_points + 1
        else:
            spawn = current.spawn_interval
            max_enemies = current.max_active_enemies
            spawns = current.active_spawn_points

        # Clamp bounds for stable gameplay.
        spawn = max(
            self.cfg.min_spawn_interval,
            min(self.cfg.max_spawn_interval, spawn),
        )
        max_enemies = max(
            self.cfg.min_active_enemies,
            min(self.cfg.max_active_enemies, max_enemies),
        )
        spawns = max(2, min(6, spawns))

        return replace(current, spawn_interval=spawn, max_active_enemies=max_enemies, active_spawn_points=spawns)

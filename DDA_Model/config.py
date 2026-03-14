from dataclasses import dataclass


@dataclass
class PDDAConfig:
    # Decision cadence in seconds.
    decision_interval_s: float = 5.0

    # Bounded adjustment per decision step.
    max_spawn_delta: float = 0.2
    max_enemy_delta: int = 1

    # Default baseline parameters.
    default_spawn_interval: float = 2.0
    default_max_active_enemies: int = 6

    # Safety bounds.
    min_spawn_interval: float = 0.8
    max_spawn_interval: float = 3.0
    min_active_enemies: int = 2
    max_active_enemies: int = 15

from dataclasses import dataclass


@dataclass
class TelemetryWindow:
    """Aggregated player telemetry over one decision window."""

    accuracy: float
    damage_taken: float
    time_to_kill: float
    survival_time: float


@dataclass
class DifficultyParams:
    """Runtime difficulty knobs controlled by PDDA."""

    spawn_interval: float
    max_active_enemies: int
    active_spawn_points: int

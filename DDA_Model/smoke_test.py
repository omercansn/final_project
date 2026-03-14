from config import PDDAConfig
from data_logger import DataLogger
from rule_fuzzy_controller import RuleFuzzyController
from schemas import DifficultyParams, TelemetryWindow


def main() -> None:
    cfg = PDDAConfig()
    controller = RuleFuzzyController(cfg)
    logger = DataLogger()

    current = DifficultyParams(
        spawn_interval=cfg.default_spawn_interval,
        max_active_enemies=cfg.default_max_active_enemies,
    )

    windows = [
        TelemetryWindow(accuracy=0.82, damage_taken=10, time_to_kill=0.9, survival_time=45),
        TelemetryWindow(accuracy=0.78, damage_taken=15, time_to_kill=1.1, survival_time=50),
        TelemetryWindow(accuracy=0.42, damage_taken=55, time_to_kill=2.9, survival_time=20),
        TelemetryWindow(accuracy=0.38, damage_taken=62, time_to_kill=3.2, survival_time=17),
        TelemetryWindow(accuracy=0.67, damage_taken=25, time_to_kill=1.6, survival_time=35),
    ]

    print("== PDDA smoke test ==")
    for i, state in enumerate(windows, start=1):
        decided = controller.decide(state, current)

        logger.log(
            {
                "window": i,
                "state": {
                    "accuracy": state.accuracy,
                    "damage_taken": state.damage_taken,
                    "time_to_kill": state.time_to_kill,
                    "survival_time": state.survival_time,
                },
                "before": {
                    "spawn_interval": current.spawn_interval,
                    "max_active_enemies": current.max_active_enemies,
                },
                "after": {
                    "spawn_interval": decided.spawn_interval,
                    "max_active_enemies": decided.max_active_enemies,
                },
            }
        )

        print(
            f"window {i}: spawn {current.spawn_interval:.2f} -> {decided.spawn_interval:.2f}, "
            f"enemies {current.max_active_enemies} -> {decided.max_active_enemies}"
        )

        current = decided

    print("Logs written to DDA_Model/logs/pdda_windows.jsonl")


if __name__ == "__main__":
    main()

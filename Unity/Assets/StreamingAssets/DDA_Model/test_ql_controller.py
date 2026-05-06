import numpy as np
from config import PDDAConfig
from ql_controller import QLearningController, compute_sigma
from schemas import DifficultyParams, TelemetryWindow

def test_window_stress():
    cfg = PDDAConfig()
    controller = QLearningController(cfg)
    
    current = DifficultyParams(
        spawn_interval=2.0,
        max_active_enemies=6,
        active_spawn_points=3
    )
    
    state1 = TelemetryWindow(
        accuracy=0.5,
        damage_taken=60.0,
        time_to_kill=2.5,
        survival_time=5.0,
        valence=0.5
    )
    
    decided1 = controller.decide(state1, current)
    sigma1, _ = compute_sigma(state1, 0.5)

    print(f"Test 1 Stress: {sigma1:.4f}")
    assert 0.0 <= sigma1 <= 1.0
    print("Window Stress Tests Passed!")

if __name__ == "__main__":
    test_window_stress()

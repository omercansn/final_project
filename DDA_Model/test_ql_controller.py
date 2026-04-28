import numpy as np
from config import PDDAConfig
from ql_controller import QLearningController, compute_sigma
from schemas import DifficultyParams, TelemetryWindow

def test_hybrid_stress():
    cfg = PDDAConfig()
    controller = QLearningController(cfg)
    
    current = DifficultyParams(
        spawn_interval=2.0,
        max_active_enemies=6,
        active_spawn_points=3
    )
    
    # Window 1: High damage, medium accuracy (High window stress, low session stress)
    state1 = TelemetryWindow(
        accuracy=0.5,
        damage_taken=60.0,
        time_to_kill=2.5,
        survival_time=5.0,
        valence=0.5
    )
    
    # 5 seconds survival, no damage in session
    decided1 = controller.decide(
        state1,
        current,
        session_accuracy=0.5,
        session_damage=60.0,
        session_avg_ttk=2.5,
        session_survival=5.0
    )
    
    sigma1 = compute_sigma(
        state1,
        session_accuracy=0.5,
        session_damage=60.0,
        session_avg_ttk=2.5,
        session_survival=5.0
    )
    
    print(f"Test 1 Stress: {sigma1:.4f}")
    assert 0.0 <= sigma1 <= 1.0
    
    # Window 2: High damage, high session survival
    decided2 = controller.decide(
        state1,
        decided1,
        session_accuracy=0.5,
        session_damage=120.0,
        session_avg_ttk=2.5,
        session_survival=120.0  # Long survival, low DPS
    )
    
    sigma2 = compute_sigma(
        state1,
        session_accuracy=0.5,
        session_damage=120.0,
        session_avg_ttk=2.5,
        session_survival=120.0
    )
    print(f"Test 2 Stress: {sigma2:.4f}")
    # Stress should be lower in Test 2 because the long session dilutes the DPS
    assert sigma2 < sigma1
    print("Hybrid Stress Tests Passed!")

if __name__ == "__main__":
    test_hybrid_stress()

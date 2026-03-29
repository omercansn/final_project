from fastapi import FastAPI

from api_contract import DecideRequest, DecideResponse, DecisionModel, MetaModel
from config import PDDAConfig
from data_logger import DataLogger
from rule_fuzzy_controller import RuleFuzzyController
from schemas import DifficultyParams, TelemetryWindow


app = FastAPI(title="PDDA Local API", version="0.1.0")

cfg = PDDAConfig()
controller = RuleFuzzyController(cfg)
logger = DataLogger()


@app.get("/health")
def health() -> dict:
    return {"status": "ok", "controller": "rule_fuzzy_v1"}


@app.post("/decide", response_model=DecideResponse)
def decide(payload: DecideRequest) -> DecideResponse:
    state = TelemetryWindow(
        accuracy=payload.state.accuracy,
        damage_taken=payload.state.damage_taken,
        time_to_kill=payload.state.time_to_kill,
        survival_time=payload.state.survival_time,
    )
    current = DifficultyParams(
        spawn_interval=payload.current_difficulty.spawn_interval,
        max_active_enemies=payload.current_difficulty.max_active_enemies,
        active_spawn_points=payload.current_difficulty.active_spawn_points,
    )

    decided = controller.decide(state, current)

    logger.log(
        {
            "window": payload.window_id,
            "state": payload.state.model_dump(),
            "before": payload.current_difficulty.model_dump(),
            "after": {
                "spawn_interval": decided.spawn_interval,
                "max_active_enemies": decided.max_active_enemies,
                "active_spawn_points": decided.active_spawn_points,
            },
            "source": "api",
        }
    )

    return DecideResponse(
        window_id=payload.window_id,
        decision=DecisionModel(
            spawn_interval=decided.spawn_interval,
            max_active_enemies=decided.max_active_enemies,
            active_spawn_points=decided.active_spawn_points,
        ),
        meta=MetaModel(controller="rule_fuzzy_v1"),
    )

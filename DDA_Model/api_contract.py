from pydantic import BaseModel, Field


class StateModel(BaseModel):
    accuracy: float = Field(ge=0.0, le=1.0)
    damage_taken: float = Field(ge=0.0)
    time_to_kill: float = Field(ge=0.0)
    survival_time: float = Field(ge=0.0)


class CurrentDifficultyModel(BaseModel):
    spawn_interval: float = Field(gt=0.0)
    max_active_enemies: int = Field(ge=1)
    active_spawn_points: int = Field(ge=2)


class DecideRequest(BaseModel):
    window_id: int = Field(ge=1)
    ts: str | None = None
    state: StateModel
    current_difficulty: CurrentDifficultyModel


class DecisionModel(BaseModel):
    spawn_interval: float
    max_active_enemies: int
    active_spawn_points: int


class MetaModel(BaseModel):
    controller: str


class DecideResponse(BaseModel):
    window_id: int
    decision: DecisionModel
    meta: MetaModel

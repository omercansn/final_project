# DDA_Model

This folder contains the AI/ML side of the PDDA project.

## Scope
- Baseline controller: rule-based and fuzzy-style smoothing.
- Data logging for offline training.
- Offline training scripts for later learning-based upgrades.

## Suggested flow
1. Unity exports telemetry windows as JSON.
2. `rule_fuzzy_controller.py` computes bounded difficulty adjustments.
3. `data_logger.py` stores (state, action, outcome) tuples.
4. `train_offline.py` consumes logs to train/update a learning policy.

## Files
- `config.py`: model and control parameters.
- `schemas.py`: data structures for telemetry and actions.
- `rule_fuzzy_controller.py`: baseline PDDA decision engine.
- `data_logger.py`: append-only JSONL logger.
- `train_offline.py`: placeholder for offline training pipeline.

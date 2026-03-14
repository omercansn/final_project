import json
from datetime import datetime, timedelta, timezone
from pathlib import Path


class DataLogger:
    def __init__(self, path: str | None = None):
        """Initialize append-only JSONL logger.

        Args:
            path: Optional custom output path. If omitted, logs are written
                to DDA_Model/logs/pdda_windows.jsonl.
        """
        default_path = Path(__file__).resolve().parent / "logs" / "pdda_windows.jsonl"
        self.path = Path(path) if path else default_path
        self.path.parent.mkdir(parents=True, exist_ok=True)

    def log(self, payload: dict) -> None:
        """Append one timestamped telemetry/decision record."""
        utc_plus_3 = timezone(timedelta(hours=3))
        ts_readable = datetime.now(utc_plus_3).strftime("%Y-%m-%d %H:%M:%S UTC+03")
        row = {
            "ts": ts_readable,
            **payload,
        }
        with self.path.open("a", encoding="utf-8") as f:
            f.write(json.dumps(row, ensure_ascii=True) + "\n")

import sqlite3
from pathlib import Path

DB = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"
db = sqlite3.connect(DB)
db.row_factory = sqlite3.Row

print("--- 2026-05-07 sessions (full day) ---")
for r in db.execute(
    "SELECT id, player_id, started_at, ended_at, kills, windows, camera_on "
    "FROM sessions WHERE started_at LIKE '2026-05-07%' ORDER BY started_at"
):
    started = (r["started_at"] or "").replace(" UTC+03", "")
    ended = (r["ended_at"] or "").replace(" UTC+03", "") if r["ended_at"] else "-"
    print(f"  sid={r['id']:>3}  pid={r['player_id']}  {started}  end={ended}  "
          f"kills={r['kills']}  windows={r['windows']}  cam={r['camera_on']}")

print()
print("--- 2026-05-07 decision_windows count ---")
r = db.execute(
    "SELECT COUNT(*) AS n, MIN(ts) AS first, MAX(ts) AS last "
    "FROM decision_windows WHERE ts LIKE '2026-05-07%'"
).fetchone()
print(f"  total={r['n']}  first={r['first']}  last={r['last']}")

print()
print("--- All sessions per day ---")
for r in db.execute(
    "SELECT substr(started_at,1,10) AS day, COUNT(*) AS n "
    "FROM sessions GROUP BY day ORDER BY day"
):
    print(f"  {r['day']}  count={r['n']}")

print()
print("--- DB file mtime ---")
import datetime
mtime = datetime.datetime.fromtimestamp(DB.stat().st_mtime)
print(f"  {DB.name} : last modified {mtime}")

db.close()

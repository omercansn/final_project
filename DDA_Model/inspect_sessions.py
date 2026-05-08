"""Detailed session breakdown grouped by player (+ orphans).

Read-only. For each session: started_at, kills, accuracy, total_dmg,
survival_s, avg_stress, camera_on, ended_at, n_decision_windows.

Usage : python DDA_Model/inspect_sessions.py
"""
import sqlite3
from pathlib import Path

DB_PATH = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"


def fmt_row(r: sqlite3.Row, n_dw: int) -> str:
    """Formatter une ligne de session pour l'affichage console."""
    started = (r["started_at"] or "").replace(" UTC+03", "")
    ended = (r["ended_at"] or "").replace(" UTC+03", "") if r["ended_at"] else "-"
    cam = "CAM" if r["camera_on"] else "   "
    return (
        f"  sid={r['id']:>4}  {started:<19}  {cam}  "
        f"kills={r['kills']:>3}  acc={r['accuracy']:>4.2f}  "
        f"dmg={r['total_dmg']:>5.0f}  surv={r['survival_s']:>5.0f}s  "
        f"sigma={r['avg_stress']:>4.2f}  windows={r['windows']:>3}  "
        f"dw={n_dw:>3}"
    )


def main() -> None:
    """Afficher les sessions par joueur et les sessions orphelines."""
    if not DB_PATH.exists():
        print(f"DB introuvable : {DB_PATH}")
        return

    db = sqlite3.connect(DB_PATH)
    db.row_factory = sqlite3.Row

    players = list(db.execute("SELECT id, name FROM players ORDER BY id"))

    for p in players:
        sessions = list(db.execute(
            "SELECT * FROM sessions WHERE player_id = ? ORDER BY id",
            (p["id"],),
        ))
        print(
            f"\n=== PLAYER id={p['id']} name={p['name']} "
            f"({len(sessions)} sessions) ==="
        )
        for s in sessions:
            n_dw = db.execute(
                "SELECT COUNT(*) FROM decision_windows WHERE session_id = ?",
                (s["id"],),
            ).fetchone()[0]
            print(fmt_row(s, n_dw))

    # Orphans
    orphans = list(db.execute(
        "SELECT * FROM sessions WHERE player_id IS NULL ORDER BY id"
    ))
    print(f"\n=== ORPHANS (player_id NULL) — {len(orphans)} sessions ===")
    for s in orphans:
        n_dw = db.execute(
            "SELECT COUNT(*) FROM decision_windows WHERE session_id = ?",
            (s["id"],),
        ).fetchone()[0]
        print(fmt_row(s, n_dw))

    db.close()


if __name__ == "__main__":
    main()

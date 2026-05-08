"""Liste toutes les sessions et fenetres de decision pour une date donnee.

Usage : python DDA_Model/inspect_date.py 2026-05-07
"""
import sqlite3
import sys
from pathlib import Path

DB_PATH = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"


def main(date_str: str) -> None:
    """Afficher les sessions et fenetres de decision pour une date donnee."""
    if not DB_PATH.exists():
        print(f"DB introuvable : {DB_PATH}")
        return

    db = sqlite3.connect(DB_PATH)
    db.row_factory = sqlite3.Row

    sessions = list(db.execute(
        "SELECT * FROM sessions WHERE started_at LIKE ? ORDER BY id",
        (f"{date_str}%",),
    ))
    print(f"=== SESSIONS du {date_str} ({len(sessions)}) ===")
    if not sessions:
        print("  aucune")
    for s in sessions:
        started = (s["started_at"] or "").replace(" UTC+03", "")
        ended = (s["ended_at"] or "").replace(" UTC+03", "") if s["ended_at"] else "-"
        cam = "CAM" if s["camera_on"] else "   "
        n_dw = db.execute(
            "SELECT COUNT(*) FROM decision_windows WHERE session_id = ?",
            (s["id"],),
        ).fetchone()[0]
        print(
            f"  sid={s['id']:>3}  player_id={s['player_id']}  "
            f"start={started}  end={ended}  {cam}  "
            f"kills={s['kills']:>3}  acc={s['accuracy']:>4.2f}  "
            f"dmg={s['total_dmg']:>5.0f}  surv={s['survival_s']:>5.0f}s  "
            f"sigma={s['avg_stress']:>4.2f}  windows={s['windows']}  "
            f"dw_rows={n_dw}"
        )
    print()

    # Decision windows liees a ces sessions
    if sessions:
        sids = ",".join(str(s["id"]) for s in sessions)
        n_dw_total = db.execute(
            f"SELECT COUNT(*) FROM decision_windows WHERE session_id IN ({sids})"
        ).fetchone()[0]
        print(f"=== DECISION_WINDOWS lies ({n_dw_total} lignes) ===")
        rows = list(db.execute(
            f"SELECT id, session_id, ts, sigma, action, accuracy, damage_taken "
            f"FROM decision_windows WHERE session_id IN ({sids}) ORDER BY id"
        ))
        for r in rows:
            ts = (r["ts"] or "").replace(" UTC+03", "")
            print(
                f"  dw_id={r['id']:>4}  sid={r['session_id']:>3}  ts={ts}  "
                f"sigma={r['sigma'] if r['sigma'] is not None else '-':>5}  "
                f"action={r['action'] or '-':<22}  "
                f"acc={r['accuracy'] if r['accuracy'] is not None else '-'}  "
                f"dmg={r['damage_taken'] if r['damage_taken'] is not None else '-'}"
            )
        print()

        # NASA-TLX rattachees ?
        n_tlx = db.execute(
            f"SELECT COUNT(*) FROM nasa_tlx WHERE session_id IN ({sids})"
        ).fetchone()[0]
        print(f"=== NASA-TLX lies ({n_tlx} reponses) ===")
        if n_tlx:
            for r in db.execute(
                f"SELECT * FROM nasa_tlx WHERE session_id IN ({sids}) ORDER BY id"
            ):
                print(
                    f"  sid={r['session_id']}  M={r['mental_demand']} "
                    f"P={r['physical_demand']} T={r['temporal_demand']} "
                    f"Pf={r['performance']} E={r['effort']} "
                    f"F={r['frustration']}"
                )

    db.close()


if __name__ == "__main__":
    date = sys.argv[1] if len(sys.argv) > 1 else "2026-05-07"
    main(date)

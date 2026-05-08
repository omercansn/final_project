"""Diagnostic d'integrite : detecte les profils dupliques dans pdda_sessions.db.

Lecture seule. Affiche :
  - le total de joueurs / sessions
  - les joueurs (id, sessions, longueur embedding, device_id, name)
  - les groupes de noms en collision (insensibles a la casse)
  - les paires d'embeddings proches (distance < seuil)
  - les sessions orphelines (player_id IS NULL)

Usage : python DDA_Model/inspect_players.py
"""
import json
import math
import sqlite3
from pathlib import Path

DB_PATH = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"
EMBED_DIST_THRESHOLD = 0.12  # legerement plus permissif que la reco (0.09)


def emb_distance(a: list[float], b: list[float]) -> float:
    """Calculer la distance euclidienne entre deux embeddings."""
    if not a or not b or len(a) != len(b):
        return float("inf")
    return math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b)))


def main() -> None:
    """Afficher un diagnostic des profils et sessions dupliquees."""
    if not DB_PATH.exists():
        print(f"DB introuvable : {DB_PATH}")
        return

    db = sqlite3.connect(DB_PATH)
    db.row_factory = sqlite3.Row

    n_players = db.execute("SELECT COUNT(*) FROM players").fetchone()[0]
    n_sessions = db.execute("SELECT COUNT(*) FROM sessions").fetchone()[0]
    print("=== TOTAUX ===")
    print(f"  players  : {n_players}")
    print(f"  sessions : {n_sessions}")
    print()

    rows = list(db.execute(
        """
        SELECT p.id, p.name, p.device_id, p.embedding,
               (SELECT COUNT(*) FROM sessions s WHERE s.player_id = p.id) AS n_sessions
        FROM players p
        ORDER BY p.id
        """
    ))
    players = []
    for r in rows:
        try:
            emb = json.loads(r["embedding"]) if r["embedding"] else []
        except Exception:
            emb = []
        players.append(
            {
                "id": r["id"],
                "name": r["name"],
                "device_id": r["device_id"],
                "embedding": emb,
                "n_sessions": r["n_sessions"],
            }
        )

    print("=== PLAYERS ===")
    for p in players:
        dev = (p["device_id"] or "")[:14]
        print(
            f"  id={p['id']:>3}  sess={p['n_sessions']:>3}  "
            f"emb_len={len(p['embedding']):>4}  dev={dev:<14}  "
            f"name={p['name']}"
        )
    print()

    # Doublons par nom
    print("=== DOUBLONS PAR NOM (case-insensitive) ===")
    by_name: dict[str, list[int]] = {}
    for p in players:
        by_name.setdefault((p["name"] or "").strip().lower(), []).append(p["id"])
    name_dups = {n: ids for n, ids in by_name.items() if len(ids) > 1}
    if not name_dups:
        print("  aucun")
    else:
        for n, ids in name_dups.items():
            print(f"  name='{n}'  ids={ids}")
    print()

    # Doublons par embedding proche
    print(f"=== EMBEDDINGS PROCHES (dist < {EMBED_DIST_THRESHOLD}) ===")
    pairs = []
    for i, a in enumerate(players):
        if not a["embedding"]:
            continue
        for b in players[i + 1:]:
            if not b["embedding"]:
                continue
            d = emb_distance(a["embedding"], b["embedding"])
            if d < EMBED_DIST_THRESHOLD:
                pairs.append((d, a["id"], a["name"], b["id"], b["name"]))
    pairs.sort()
    if not pairs:
        print("  aucun")
    else:
        for d, ai, an, bi, bn in pairs:
            print(f"  dist={d:.4f}  id={ai} ({an})  <->  id={bi} ({bn})")
    print()

    # Sessions orphelines
    n_orphan = db.execute(
        "SELECT COUNT(*) FROM sessions WHERE player_id IS NULL"
    ).fetchone()[0]
    print("=== SESSIONS ORPHELINES (player_id IS NULL) ===")
    print(f"  count : {n_orphan}")

    db.close()


if __name__ == "__main__":
    main()

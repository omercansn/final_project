"""One-time migration : consolide tous les joueurs et orphelins dans un
profil canonique unique nomme 'omercansn'.

Etapes (transaction unique) :
  1. Renommer le joueur canonique (id=1 actuellement 'Player_1') en 'omercansn'.
  2. Reattribuer toutes les sessions de l'autre profil (id=2 'omercansn' vide)
     au profil canonique.
  3. Reattribuer toutes les sessions orphelines (player_id NULL) au canonique.
  4. Supprimer l'ancien profil 'omercansn' (id=2) devenu inutile.

Le device_id du profil canonique reste NULL : le prochain demarrage du client
generera son UUID PlayerPrefs et le serveur l'attachera automatiquement via
le chemin "match facial -> attach_device_to_player".

Usage :
    python DDA_Model/migrate_consolidate_player.py        # dry-run
    python DDA_Model/migrate_consolidate_player.py --apply # execute la migration
"""
import sqlite3
import sys
from pathlib import Path

DB_PATH = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"

CANONICAL_ID = 1            # Player_1 (sera renomme)
DUPLICATE_ID = 2            # omercansn vide (sera supprime)
NEW_NAME = "omercansn"


def main(apply: bool) -> None:
    """Executer la migration de consolidation des joueurs."""
    if not DB_PATH.exists():
        print(f"DB introuvable : {DB_PATH}")
        return

    db = sqlite3.connect(DB_PATH)
    db.row_factory = sqlite3.Row

    # Sanity checks
    canonical = db.execute(
        "SELECT id, name FROM players WHERE id = ?",
        (CANONICAL_ID,),
    ).fetchone()
    duplicate = db.execute(
        "SELECT id, name FROM players WHERE id = ?",
        (DUPLICATE_ID,),
    ).fetchone()
    if canonical is None:
        print(f"Profil canonique id={CANONICAL_ID} introuvable. Abandon.")
        return
    if duplicate is None:
        print(f"Profil doublon id={DUPLICATE_ID} introuvable. Abandon.")
        return

    n_dup_sessions = db.execute(
        "SELECT COUNT(*) FROM sessions WHERE player_id = ?",
        (DUPLICATE_ID,),
    ).fetchone()[0]
    n_orphan = db.execute(
        "SELECT COUNT(*) FROM sessions WHERE player_id IS NULL"
    ).fetchone()[0]
    n_canonical_pre = db.execute(
        "SELECT COUNT(*) FROM sessions WHERE player_id = ?",
        (CANONICAL_ID,),
    ).fetchone()[0]

    print("=== PLAN DE MIGRATION ===")
    print(f"  Canonique  : id={CANONICAL_ID}  '{canonical['name']}'  -> renomme '{NEW_NAME}'")
    print(f"               sessions actuelles : {n_canonical_pre}")
    print(f"  Doublon    : id={DUPLICATE_ID}  '{duplicate['name']}'  -> supprime")
    print(f"               sessions a transferer : {n_dup_sessions}")
    print(f"  Orphelins  : {n_orphan} sessions player_id IS NULL  -> attribuees au canonique")
    print(
        f"  TOTAL final pour id={CANONICAL_ID} : "
        f"{n_canonical_pre + n_dup_sessions + n_orphan} sessions"
    )
    print()

    if not apply:
        print("Mode DRY-RUN : aucune modification. Relance avec --apply pour executer.")
        db.close()
        return

    print("Application de la migration...")
    try:
        with db:  # transaction
            db.execute("UPDATE players SET name = ? WHERE id = ?", (NEW_NAME, CANONICAL_ID))
            db.execute(
                "UPDATE sessions SET player_id = ? WHERE player_id = ?",
                (CANONICAL_ID, DUPLICATE_ID),
            )
            db.execute("UPDATE sessions SET player_id = ? WHERE player_id IS NULL", (CANONICAL_ID,))
            db.execute("DELETE FROM players WHERE id = ?", (DUPLICATE_ID,))
        print("OK. Verification post-migration :")
        rows = db.execute(
            """
            SELECT p.id, p.name, p.device_id,
                   (SELECT COUNT(*) FROM sessions s WHERE s.player_id = p.id) AS n_sess
            FROM players p ORDER BY p.id
            """
        ).fetchall()
        for r in rows:
            print(
                f"  id={r['id']}  name='{r['name']}'  "
                f"device_id={r['device_id']}  sessions={r['n_sess']}"
            )
        n_orphan_after = db.execute(
            "SELECT COUNT(*) FROM sessions WHERE player_id IS NULL"
        ).fetchone()[0]
        print(f"  orphelins restants : {n_orphan_after}")
    except Exception as e:
        print(f"Erreur durant la migration : {e}")
    finally:
        db.close()


if __name__ == "__main__":
    main(apply="--apply" in sys.argv)

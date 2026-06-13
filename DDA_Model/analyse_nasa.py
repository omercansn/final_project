"""Réponses et moyennes NASA-TLX du corpus (section 6.5 du rapport).

Sources : data/pdda_sessions_0.db et data/pdda_production.db, mêmes bases et
même filtre que analyse_corpus.py (sessions >= 5 fenêtres et >= 20 s de survie).

Le questionnaire utilise six dimensions personnalisées, notées de 1 (Faible)
à 3 (Élevé). On affiche une ligne par questionnaire (joueur, session, sigma
moyen, précision, six dimensions) puis la moyenne de chaque dimension.
"""
import sqlite3
from pathlib import Path

DATA = Path(__file__).resolve().parent / "data"
BASES = ["pdda_sessions_0.db", "pdda_production.db"]
FILTRE = "s.windows >= 5 AND s.survival_s >= 20"

DIMENSIONS = ["difficulty_calibration", "stress_reflection", "adaptation_awareness",
              "emotion_accuracy", "behavior_accuracy", "music_effect"]


def main():
    cumul = {d: [] for d in DIMENSIONS}
    sigmas, precisions, joueurs = [], [], set()
    en_tete = " ".join(d[:4] for d in DIMENSIONS)
    print(f"{'joueur':18} {'sess':>5} {'sigma':>6} {'prec':>6} | {en_tete}")

    for nom_base in BASES:
        cx = sqlite3.connect(str(DATA / nom_base))
        cx.row_factory = sqlite3.Row
        ids = [r["id"] for r in cx.execute(f"SELECT id FROM sessions s WHERE {FILTRE}")]
        marqueurs = ",".join("?" * len(ids))
        colonnes = ",".join("n." + d for d in DIMENSIONS)

        requete = (f"SELECT p.name AS nom, n.session_id AS sid, s.avg_stress AS sigma, "
                   f"s.accuracy AS prec, {colonnes} "
                   f"FROM nasa_tlx n "
                   f"JOIN sessions s ON s.id = n.session_id "
                   f"JOIN players p ON p.id = s.player_id "
                   f"WHERE n.session_id IN ({marqueurs}) ORDER BY p.name")
        for r in cx.execute(requete, ids):
            joueurs.add(r["nom"])
            sg = f"{r['sigma']:.3f}" if r["sigma"] is not None else "--"
            pr = f"{r['prec']:.3f}" if (r["prec"] is not None and 0 < r["prec"] < 1) else "--"
            vals = " ".join(str(r[d]) if r[d] is not None else "-" for d in DIMENSIONS)
            print(f"{r['nom'][:18]:18} {r['sid']:>5} {sg:>6} {pr:>6} | {vals}")
            for d in DIMENSIONS:
                if r[d] is not None:
                    cumul[d].append(r[d])
            if r["sigma"] is not None:
                sigmas.append(r["sigma"])
            if r["prec"] is not None and 0 < r["prec"] < 1:
                precisions.append(r["prec"])

    nb = sum(len(cumul[d]) for d in DIMENSIONS) // len(DIMENSIONS)
    print(f"\nMoyennes par dimension ({nb} questionnaires, {len(joueurs)} joueurs) :")
    for d in DIMENSIONS:
        v = cumul[d]
        print(f"  {d:24} {sum(v)/len(v):.2f}" if v else f"  {d:24} --")
    print(f"sigma moyen = {sum(sigmas)/len(sigmas):.3f} | "
          f"precision moyenne = {sum(precisions)/len(precisions):.3f}")


if __name__ == "__main__":
    main()

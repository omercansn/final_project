"""Statistiques du corpus d'analyse (chapitre 6 du rapport).

Sources de données
------------------
- data/pdda_sessions_0.db  : sessions de mai 2026 (base de production brute)
- data/pdda_production.db   : sessions de juin 2026 (base de production)
Les deux périodes sont disjointes dans le temps : le corpus est leur union.

Filtre de qualité (identique à analyse_data.py)
-----------------------------------------------
Une session est retenue si elle compte au moins 5 fenêtres de décision
ET au moins 20 secondes de survie. Cela écarte les sessions de test trop
courtes ou interrompues immédiatement.

Encodage de l'état Q-Learning
-----------------------------
La colonne decision_windows.state_idx est un indice combiné 0..14 :
    niveau_stress = state_idx // 3   (0=TF, 1=F, 2=N, 3=E, 4=C)
    niveau_diff   = state_idx %  3   (0=Facile, 1=Moyen, 2=Difficile)

Sortie : compteurs et moyennes utilisés dans les sections 6.1 à 6.3
(distribution de sigma, distribution des actions par état, plages de
difficulté, récompense, profils de joueurs).
"""
import sqlite3
import collections
from pathlib import Path

DATA = Path(__file__).resolve().parent / "data"
BASES = [DATA / "pdda_sessions_0.db", DATA / "pdda_production.db"]
FILTRE = "s.windows >= 5 AND s.survival_s >= 20"

NIVEAUX_STRESS = {0: "TF", 1: "F", 2: "N", 3: "E", 4: "C"}
NIVEAUX_DIFF = {0: "F", 1: "M", 2: "D"}


def precision_valide(accuracy, total_shots):
    """Vrai si la précision de la session est exploitable.

    On exclut les sessions dégénérées : aucun tir, ou précision exactement
    0 ou 1 (valeurs non représentatives de l'adresse réelle du joueur).
    """
    return accuracy is not None and total_shots and 0 < accuracy < 1


def main():
    nb_sessions = nb_fenetres = 0
    bas = neutre = eleve = 0          # distribution de sigma (3 zones)
    somme_sigma = 0.0
    grille = collections.defaultdict(collections.Counter)   # (etat) -> {action: n}
    actions = collections.Counter()
    profils = {}                       # pseudonyme -> {sessions, sigma[], precision[]}
    spawn, ennemis, fronts, recompenses, sigma_session = [], [], [], [], []
    nb_degenerees = 0
    precisions = []

    for base in BASES:
        cx = sqlite3.connect(str(base))
        cx.row_factory = sqlite3.Row
        ids = [r["id"] for r in cx.execute(f"SELECT id FROM sessions s WHERE {FILTRE}")]
        marqueurs = ",".join("?" * len(ids))
        cond = f"session_id IN ({marqueurs})"

        nb_sessions += len(ids)
        nb_fenetres += cx.execute(f"SELECT COUNT(*) FROM decision_windows WHERE {cond}", ids).fetchone()[0]

        for r in cx.execute(f"SELECT sigma, action, state_idx, reward, "
                            f"spawn_after, enemies_after, fronts_after "
                            f"FROM decision_windows WHERE {cond}", ids):
            s = r["sigma"]
            somme_sigma += s
            if s < 0.35:
                bas += 1
            elif s <= 0.65:
                neutre += 1
            else:
                eleve += 1
            actions[r["action"]] += 1
            grille[r["state_idx"]][r["action"]] += 1
            if r["spawn_after"] is not None:
                spawn.append(r["spawn_after"])
            if r["enemies_after"] is not None:
                ennemis.append(r["enemies_after"])
            if r["fronts_after"] is not None:
                fronts.append(r["fronts_after"])
            if r["reward"] is not None:
                recompenses.append(r["reward"])

        # Profils : on regroupe par pseudonyme (un même joueur peut avoir
        # plusieurs player_id selon l'appareil / la reconnaissance faciale).
        for r in cx.execute(f"SELECT p.name AS nom, s.avg_stress AS sigma, "
                            f"s.accuracy AS prec, s.total_shots AS tirs "
                            f"FROM sessions s JOIN players p ON p.id = s.player_id "
                            f"WHERE {FILTRE}"):
            d = profils.setdefault(r["nom"], {"sessions": 0, "sigma": [], "precision": []})
            d["sessions"] += 1
            if r["sigma"] is not None:
                d["sigma"].append(r["sigma"])
                sigma_session.append(r["sigma"])
            if precision_valide(r["prec"], r["tirs"]):
                d["precision"].append(r["prec"])
                precisions.append(r["prec"])
            else:
                nb_degenerees += 1

    total = bas + neutre + eleve

    print("=== CORPUS ===")
    print(f"sessions = {nb_sessions} | fenetres = {nb_fenetres} | "
          f"profils (par nom) = {len(profils)} | precision dégénérées = {nb_degenerees}")
    print(f"precision (valide) : {min(precisions):.3f} a {max(precisions):.3f}")

    print("\n=== DISTRIBUTION DE SIGMA ===")
    print(f"bas (<0.35)   : {bas} ({round(100*bas/total)} %)")
    print(f"flow (0.35-65): {neutre} ({round(100*neutre/total)} %)")
    print(f"eleve (>0.65) : {eleve} ({round(100*eleve/total)} %)")
    print(f"moyenne = {somme_sigma/total:.3f} | bande sigma/session = "
          f"[{min(sigma_session):.3f}, {max(sigma_session):.3f}]")

    print("\n=== ACTIONS PAR ETAT (state_idx 0..14) ===")
    print(f"totaux : {dict(actions)}")
    for etat in range(15):
        g = grille[etat]
        s, diff = NIVEAUX_STRESS[etat // 3], NIVEAUX_DIFF[etat % 3]
        print(f"  {s}-{diff} : alleger={g.get('alleger', 0)} "
              f"maintenir={g.get('maintenir', 0)} intensifier={g.get('intensifier', 0)}")

    print("\n=== PARAMETRES DE DIFFICULTE (plages) ===")
    print(f"spawn   : {min(spawn)} a {max(spawn)} s")
    print(f"ennemis : {min(ennemis)} a {max(ennemis)}")
    print(f"fronts  : {min(fronts)} a {max(fronts)}")

    print("\n=== RECOMPENSE ===")
    neg = sum(1 for x in recompenses if x < 0)
    print(f"moyenne = {sum(recompenses)/len(recompenses):.3f} | "
          f"min = {min(recompenses):.3f} | max = {max(recompenses):.3f} | negatives = {neg}")

    print("\n=== PROFILS (>= 3 sessions) ===")
    for nom, d in sorted(profils.items(), key=lambda kv: -kv[1]["sessions"]):
        if d["sessions"] >= 3:
            sg = sum(d["sigma"]) / len(d["sigma"]) if d["sigma"] else 0
            pr = sum(d["precision"]) / len(d["precision"]) if d["precision"] else 0
            print(f"  {nom:22} sessions={d['sessions']:2} sigma={sg:.3f} precision={pr:.3f}")


if __name__ == "__main__":
    main()

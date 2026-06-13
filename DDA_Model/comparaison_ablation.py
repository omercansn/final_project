"""Comparaison des trois sources de signal (section 6.6 du rapport).

Le mode de signal actif (caméra seule / comportement seul / fusion) n'est
journalisé que dans le fichier JSONL (champ « sigma_mode »), pas dans la base
SQLite. Ce script lit donc data/pdda_windows_prod.jsonl, regroupe les fenêtres
par mode et calcule, pour chacun :
    - n           : nombre de fenêtres journalisées avec ce mode,
    - sigma moyen : niveau de stress moyen,
    - flow %      : part des fenêtres dans la zone de flow (0.35 <= sigma <= 0.65),
    - récompense  : moyenne (et médiane) de la récompense,
    - A / M / I   : répartition alléger / maintenir / intensifier.

Les fenêtres sans mode explicite (sigma_mode absent) sont ignorées.
"""
import json
import collections
import statistics
from pathlib import Path

JOURNAL = Path(__file__).resolve().parent / "data" / "pdda_windows_prod.jsonl"
MODES = ["camera", "behaviour", "combined"]


def main():
    par_mode = {m: {"sigma": [], "reward": [], "actions": collections.Counter()} for m in MODES}

    with open(JOURNAL, encoding="utf-8") as fichier:
        for ligne in fichier:
            ligne = ligne.strip()
            if not ligne:
                continue
            try:
                fenetre = json.loads(ligne)
            except json.JSONDecodeError:
                continue
            mode = fenetre.get("sigma_mode")
            if mode not in MODES:
                continue
            agg = par_mode[mode]
            if fenetre.get("sigma") is not None:
                agg["sigma"].append(fenetre["sigma"])
            if fenetre.get("reward") is not None:
                agg["reward"].append(fenetre["reward"])
            if fenetre.get("action"):
                agg["actions"][fenetre["action"]] += 1

    print(f"{'mode':12} {'n':>5} {'sigma':>6} {'flow%':>6} {'recomp':>7} {'mediane':>8}  A/M/I (%)")
    for mode in MODES:
        agg = par_mode[mode]
        sigma = agg["sigma"]
        if not sigma:
            print(f"{mode:12} (aucune fenetre)")
            continue
        flow = sum(1 for x in sigma if 0.35 <= x <= 0.65) / len(sigma) * 100
        a = agg["actions"]
        total = sum(a.values()) or 1
        al, ma, it = a.get("alleger", 0), a.get("maintenir", 0), a.get("intensifier", 0)
        print(f"{mode:12} {len(sigma):>5} {statistics.mean(sigma):>6.3f} {flow:>5.0f}% "
              f"{statistics.mean(agg['reward']):>7.3f} {statistics.median(agg['reward']):>8.3f}  "
              f"{round(100*al/total)}/{round(100*ma/total)}/{round(100*it/total)}")


if __name__ == "__main__":
    main()

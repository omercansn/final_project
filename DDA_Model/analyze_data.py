"""
PDDA Analyse de Données
Extrait les résultats de base à partir des données SQLite existantes.
Çalıştır: python3 analyze_data.py
"""

import sqlite3
from pathlib import Path

DB_PATH = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"
conn = sqlite3.connect(str(DB_PATH))
conn.row_factory = sqlite3.Row

SEP = "=" * 60


def section(title):
    print(f"\n{SEP}")
    print(f"  {title}")
    print(SEP)


# ── 1. Résumé Général ─────────────────────────────────────────────
section("1. GENEL ÖZET")

total_sessions = conn.execute("SELECT COUNT(*) FROM sessions").fetchone()[0]
valid_sessions = conn.execute(
    "SELECT COUNT(*) FROM sessions WHERE windows >= 5 AND survival_s >= 20"
).fetchone()[0]
total_windows = conn.execute("SELECT COUNT(*) FROM decision_windows").fetchone()[0]
total_players = conn.execute("SELECT COUNT(*) FROM players").fetchone()[0]

print(f"Toplam oturum        : {total_sessions}")
print(f"Anlamlı oturum       : {valid_sessions}  (≥5 window ve ≥20s)")
print(f"Toplam decision win. : {total_windows}")
print(f"Toplam oyuncu        : {total_players}")


# ── 2. Résumé par Joueur ──────────────────────────────────────
section("2. OYUNCU BAZLI ÖZET")

rows = conn.execute("""
    SELECT p.name, COUNT(s.id) as sess_count,
           ROUND(AVG(s.survival_s), 1) as avg_surv,
           ROUND(AVG(s.accuracy), 3) as avg_acc,
           ROUND(AVG(s.avg_stress), 3) as avg_stress,
           SUM(s.kills) as total_kills
    FROM players p
    JOIN sessions s ON s.player_id = p.id
    WHERE s.windows >= 5 AND s.survival_s >= 20
    GROUP BY p.id
    ORDER BY sess_count DESC
""").fetchall()

print(f"{'Oyuncu':<25} {'Oturum':>6} {'Ort.Süre':>9} {'Ort.Acc':>8} {'Ort.Stress':>11} {'Kills':>6}")
print("-" * 70)
for r in rows:
    print(f"{r['name']:<25} {r['sess_count']:>6} {r['avg_surv']:>9.1f}s {r['avg_acc']:>8.3f} {r['avg_stress']:>11.3f} {r['total_kills']:>6}")


# ── 3. Distribution du Stress ─────────────────────────────────────────
section("3. STRES DAĞILIMI (anlamlı oturumlar)")

rows = conn.execute("""
    SELECT avg_stress FROM sessions
    WHERE windows >= 5 AND survival_s >= 20
    ORDER BY avg_stress
""").fetchall()

stresses = [r["avg_stress"] for r in rows]
if stresses:
    n = len(stresses)
    mean = sum(stresses) / n
    stresses_sorted = sorted(stresses)
    median = stresses_sorted[n // 2]
    low = sum(1 for s in stresses if s < 0.35)
    mid = sum(1 for s in stresses if 0.35 <= s <= 0.65)
    high = sum(1 for s in stresses if s > 0.65)

    print(f"Ortalama sigma  : {mean:.3f}")
    print(f"Medyan sigma    : {median:.3f}")
    print(f"Min / Max       : {min(stresses):.3f} / {max(stresses):.3f}")
    print(f"")
    print(f"Düşük  (<0.35)  : {low:>3} oturum  ({100*low/n:.0f}%)")
    print(f"Nötr   (0.35-0.65): {mid:>3} oturum  ({100*mid/n:.0f}%)")
    print(f"Yüksek (>0.65)  : {high:>3} oturum  ({100*high/n:.0f}%)")


# ── 4. Efficacité du DDA : Sigma au Fil du Temps ──────────────────────
section("4. DDA ETKİNLİĞİ — SIGMA ZAMAN İÇİNDE")
print("(Sadece Player_1 ve omercansn — birden fazla oturumu olanlar)\n")

for player_name in ["Player_1", "omercansn"]:
    pid = conn.execute(
        "SELECT id FROM players WHERE name=? ORDER BY id LIMIT 1", (player_name,)
    ).fetchone()
    if not pid:
        continue
    pid = pid[0]
    sessions = conn.execute("""
        SELECT id, started_at, avg_stress, survival_s, accuracy, kills
        FROM sessions
        WHERE player_id=? AND windows >= 5 AND survival_s >= 20
        ORDER BY started_at
    """, (pid,)).fetchall()

    if not sessions:
        continue

    print(f"  {player_name} ({len(sessions)} oturum):")
    print(f"  {'#':<4} {'Tarih':<20} {'Sigma':>6} {'Süre':>7} {'Acc':>6} {'Kills':>6}")
    print("  " + "-" * 52)
    for i, s in enumerate(sessions, 1):
        print(f"  {i:<4} {s['started_at'][:19]:<20} {s['avg_stress']:>6.3f} "
              f"{s['survival_s']:>7.1f}s {s['accuracy']:>6.3f} {s['kills']:>6}")

    # Tendance : première moitié vs seconde moitié
    if len(sessions) >= 4:
        half = len(sessions) // 2
        first_half_stress = sum(s["avg_stress"] for s in sessions[:half]) / half
        second_half_stress = sum(s["avg_stress"] for s in sessions[half:]) / (len(sessions) - half)
        first_half_surv = sum(s["survival_s"] for s in sessions[:half]) / half
        second_half_surv = sum(s["survival_s"] for s in sessions[half:]) / (len(sessions) - half)
        trend_s = "↑ arttı" if second_half_stress > first_half_stress else "↓ azaldı"
        trend_v = "↑ arttı" if second_half_surv > first_half_surv else "↓ azaldı"
        print(f"\n  Stres trendi  : {first_half_stress:.3f} → {second_half_stress:.3f}  {trend_s}")
        print(f"  Hayatta kalma : {first_half_surv:.1f}s → {second_half_surv:.1f}s  {trend_v}")
    print()


# ── 5. Actions DDA ────────────────────────────────────────
section("5. DDA AKSİYON DAĞILIMI (decision_windows)")

rows = conn.execute("""
    SELECT action, COUNT(*) as cnt
    FROM decision_windows
    WHERE action IS NOT NULL
    GROUP BY action
    ORDER BY cnt DESC
""").fetchall()

total_w = sum(r["cnt"] for r in rows)
print(f"{'Aksiyon':<30} {'Sayı':>6} {'Oran':>7}")
print("-" * 46)
for r in rows:
    print(f"{r['action']:<30} {r['cnt']:>6} {100*r['cnt']/total_w:>6.1f}%")


# ── 6. Corrélation Sigma → Action ────────────────────────────
section("6. SİGMA → AKSİYON KORELASYONu")

rows = conn.execute("""
    SELECT action,
           ROUND(AVG(sigma), 3) as avg_sigma,
           ROUND(MIN(sigma), 3) as min_sigma,
           ROUND(MAX(sigma), 3) as max_sigma,
           COUNT(*) as cnt
    FROM decision_windows
    WHERE action IS NOT NULL AND sigma IS NOT NULL
    GROUP BY action
    ORDER BY avg_sigma DESC
""").fetchall()

print(f"{'Aksiyon':<30} {'Ort.Sigma':>10} {'Min':>6} {'Max':>6} {'N':>5}")
print("-" * 60)
for r in rows:
    print(f"{r['action']:<30} {r['avg_sigma']:>10.3f} {r['min_sigma']:>6.3f} {r['max_sigma']:>6.3f} {r['cnt']:>5}")


# ── 7. Distribution des Paramètres de Difficulté ──────────────────────────
section("7. ZORLUK PARAMETRELERİ — BEFORE vs AFTER")

rows = conn.execute("""
    SELECT
        ROUND(AVG(spawn_before), 2)   as avg_spawn_b,
        ROUND(AVG(spawn_after), 2)    as avg_spawn_a,
        ROUND(AVG(enemies_before), 2) as avg_enem_b,
        ROUND(AVG(enemies_after), 2)  as avg_enem_a,
        ROUND(AVG(fronts_before), 2)  as avg_front_b,
        ROUND(AVG(fronts_after), 2)   as avg_front_a
    FROM decision_windows
    WHERE spawn_before IS NOT NULL
""").fetchone()

if rows["avg_spawn_b"]:
    print(f"{'Parametre':<20} {'Before':>8} {'After':>8} {'Delta':>8}")
    print("-" * 46)
    spawn_d = (rows["avg_spawn_a"] or 0) - (rows["avg_spawn_b"] or 0)
    enem_d  = (rows["avg_enem_a"]  or 0) - (rows["avg_enem_b"]  or 0)
    front_d = (rows["avg_front_a"] or 0) - (rows["avg_front_b"] or 0)
    print(f"{'Spawn interval (s)':<20} {rows['avg_spawn_b']:>8.2f} {rows['avg_spawn_a']:>8.2f} {spawn_d:>+8.2f}")
    print(f"{'Max enemies':<20} {rows['avg_enem_b']:>8.2f} {rows['avg_enem_a']:>8.2f} {enem_d:>+8.2f}")
    print(f"{'Active fronts':<20} {rows['avg_front_b']:>8.2f} {rows['avg_front_a']:>8.2f} {front_d:>+8.2f}")


# ── 8. Distribution de la Durée de Session ─────────────────────────────────
section("8. OTURUM SÜRESİ DAĞILIMI")

buckets = [
    ("< 30s  (çok kısa)", 0, 30),
    ("30-120s (kısa)",   30, 120),
    ("2-5 dk  (orta)",  120, 300),
    ("> 5 dk  (uzun)",  300, 99999),
]
valid = conn.execute(
    "SELECT survival_s FROM sessions WHERE windows >= 5"
).fetchall()
surv = [r["survival_s"] for r in valid]

print(f"{'Kategori':<25} {'Sayı':>6} {'Oran':>7}")
print("-" * 40)
for label, lo, hi in buckets:
    cnt = sum(1 for s in surv if lo <= s < hi)
    pct = 100 * cnt / len(surv) if surv else 0
    print(f"{label:<25} {cnt:>6} {pct:>6.0f}%")


# ── 9. Q-Learning : Tendance de la Récompense ──────────────────────────────
section("9. Q-LEARNING REWARD TRENDİ")

rows = conn.execute("""
    SELECT dw.reward, dw.ts
    FROM decision_windows dw
    WHERE dw.reward IS NOT NULL
    ORDER BY dw.ts
""").fetchall()

if rows:
    rewards = [r["reward"] for r in rows]
    n = len(rewards)
    chunk = max(1, n // 5)
    print(f"Toplam reward kaydı: {n}")
    print(f"\nZaman içinde ortalama reward (5 eşit dilim):")
    for i in range(5):
        chunk_r = rewards[i * chunk: (i + 1) * chunk]
        if chunk_r:
            avg = sum(chunk_r) / len(chunk_r)
            bar = "█" * int(abs(avg) * 20)
            sign = "+" if avg >= 0 else "-"
            print(f"  Dilim {i+1}: {avg:>+7.3f}  {sign}{bar}")


print(f"\n{SEP}")
print("  Analiz tamamlandı.")
print(SEP)


# ── 10. COMPARAISON DES GROUPES EXPÉRIMENTAUX ─────────────────
section("10. COMPARAISON DES GROUPES — Caméra / Comportement / Combiné")

GROUP_DEFS = [
    ("Caméra seule",    "camera_on=1 AND dda_accuracy=0 AND dda_damage=0 AND dda_ttk=0"),
    ("Comportement",    "camera_on=0 AND (dda_accuracy=1 OR dda_damage=1 OR dda_ttk=1)"),
    ("Combiné",         "camera_on=1 AND (dda_accuracy=1 OR dda_damage=1 OR dda_ttk=1)"),
]

print(f"\n{'Groupe':<20} {'N':>4} {'Moy.Sigma':>10} {'Moy.Durée':>10} {'Moy.Acc':>8} {'Flow%':>7} {'Kills':>6}")
print("-" * 68)

for label, cond in GROUP_DEFS:
    row = conn.execute(f"""
        SELECT
            COUNT(*) as n,
            ROUND(AVG(avg_stress), 3) as avg_sigma,
            ROUND(AVG(survival_s), 1) as avg_surv,
            ROUND(AVG(accuracy), 3)   as avg_acc,
            SUM(kills)                as total_kills,
            SUM(CASE WHEN avg_stress BETWEEN 0.35 AND 0.65 THEN 1 ELSE 0 END) as flow_n
        FROM sessions
        WHERE {cond} AND windows >= 5 AND survival_s >= 20
    """).fetchone()

    n = row["n"] or 0
    if n == 0:
        print(f"{label:<20} {'—':>4}  (aucune donnée)")
        continue

    flow_pct = 100 * row["flow_n"] / n if n else 0
    print(f"{label:<20} {n:>4} {row['avg_sigma']:>10.3f} {row['avg_surv']:>9.1f}s "
          f"{row['avg_acc']:>8.3f} {flow_pct:>6.0f}% {row['total_kills']:>6}")

# Comparaison NASA-TLX par groupe
print(f"\n── Moyennes NASA-TLX par groupe ──")
print(f"{'Groupe':<20} {'N':>4} {'Difficulté':>11} {'Stress':>7} {'Adapt.':>7} {'Émotion':>8} {'Comport.':>9} {'Musique':>8}")
print("-" * 77)

for label, cond in GROUP_DEFS:
    rows = conn.execute(f"""
        SELECT t.difficulty_calibration, t.stress_reflection,
               t.adaptation_awareness, t.emotion_accuracy,
               t.behavior_accuracy, t.music_effect
        FROM nasa_tlx t
        JOIN sessions s ON t.session_id = s.id
        WHERE {cond} AND s.windows >= 5 AND s.survival_s >= 20
    """).fetchall()

    n = len(rows)
    if n == 0:
        print(f"{label:<20} {'—':>4}  (aucune donnée)")
        continue

    def avg_col(col):
        vals = [r[col] for r in rows if r[col] is not None]
        return sum(vals) / len(vals) if vals else 0.0

    print(f"{label:<20} {n:>4} "
          f"{avg_col('difficulty_calibration'):>11.1f} "
          f"{avg_col('stress_reflection'):>7.1f} "
          f"{avg_col('adaptation_awareness'):>7.1f} "
          f"{avg_col('emotion_accuracy'):>8.1f} "
          f"{avg_col('behavior_accuracy'):>9.1f} "
          f"{avg_col('music_effect'):>8.1f}")

# Variance de sigma par groupe (stabilité du DDA)
print(f"\n── Variance de sigma par groupe (stabilité du DDA) ──")
print(f"{'Groupe':<20} {'Moy.σ':>7} {'Éc.σ':>7} {'Min':>6} {'Max':>6}")
print("-" * 50)

for label, cond in GROUP_DEFS:
    vals = conn.execute(f"""
        SELECT avg_stress FROM sessions
        WHERE {cond} AND windows >= 5 AND survival_s >= 20 AND avg_stress IS NOT NULL
    """).fetchall()

    sigmas = [r["avg_stress"] for r in vals]
    n = len(sigmas)
    if n == 0:
        print(f"{label:<20}  (aucune donnée)")
        continue

    mean = sum(sigmas) / n
    variance = sum((x - mean) ** 2 for x in sigmas) / n
    std = variance ** 0.5
    print(f"{label:<20} {mean:>7.3f} {std:>7.3f} {min(sigmas):>6.3f} {max(sigmas):>6.3f}")

print()
conn.close()

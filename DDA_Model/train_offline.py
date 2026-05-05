"""
Entraînement hors-ligne du modèle d'apprentissage supervisé (Phase 2).

Ce script charge le journal JSONL produit par le contrôleur symbolique
(Phase 1 — Teacher), construit un vecteur d'état enrichi à 10 dimensions,
entraîne un Random Forest et un XGBoost en validation croisée (k-fold),
sélectionne le meilleur modèle selon la MAE moyenne, puis l'exporte
sous forme de fichier .pkl prêt à être chargé par le contrôleur ML.

Utilisation :
    python train_offline.py
"""

import json
import sys
from pathlib import Path

import joblib
import numpy as np
import pandas as pd
from sklearn.ensemble import RandomForestRegressor
from sklearn.metrics import mean_absolute_error
from sklearn.model_selection import cross_val_predict, KFold
from sklearn.multioutput import MultiOutputRegressor

# Tentative d'importation de XGBoost (optionnelle mais recommandée)
try:
    from xgboost import XGBRegressor

    _HAS_XGBOOST = True
except ImportError:
    _HAS_XGBOOST = False
    print("[AVERTISSEMENT] xgboost non installé — seul Random Forest sera entraîné.")

# --- Chemins par défaut ---
_LOG_PATH = Path(__file__).resolve().parent / "logs" / "pdda_windows.jsonl"
_MODEL_DIR = Path(__file__).resolve().parent / "models"


# =====================================================================
#  1.  CHARGEMENT DES DONNÉES JSONL
# =====================================================================


def load_jsonl(path: Path) -> pd.DataFrame:
    """Charger le journal JSONL en DataFrame pandas — Phase 1 uniquement.

    Seules les fenêtres produites par le contrôleur symbolique Phase 1
    (source='api') sont retenues comme corpus d'entraînement. Ce filtre
    garantit que les étiquettes (before/after) sont cohérentes et issues
    d'une politique déterministe unique, évitant le biais d'un mélange
    avec les décisions Q-Learning (Phase 3).

    Chaque ligne contient : ts, window, state{accuracy, damage_taken,
    time_to_kill, survival_time}, before{spawn_interval,
    max_active_enemies, active_spawn_points?}, after{…}, source.

    Returns:
        DataFrame avec les colonnes aplaties (préfixe state_, before_, after_).
    """
    rows: list[dict] = []
    skipped = 0
    with path.open("r", encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            obj = json.loads(line)
            # Filtrer : conserver uniquement les décisions Phase 1 (contrôleur symbolique)
            if obj.get("source") != "api":
                skipped += 1
                continue
            flat: dict = {
                "window": obj.get("window", 0),
            }
            # Aplatir les sous-dictionnaires
            for prefix in ("state", "before", "after"):
                sub = obj.get(prefix, {})
                for k, v in sub.items():
                    flat[f"{prefix}_{k}"] = v
            rows.append(flat)

    print(f"       Fenêtres ignorées (non Phase 1) : {skipped}")

    df = pd.DataFrame(rows)

    # Assurer que active_spawn_points existe (absent dans les anciennes entrées)
    for col in ("before_active_spawn_points", "after_active_spawn_points"):
        if col not in df.columns:
            df[col] = 3  # Valeur par défaut raisonnable

    # Remplacer les NaN restants
    df["before_active_spawn_points"] = df["before_active_spawn_points"].fillna(3).astype(int)
    df["after_active_spawn_points"] = df["after_active_spawn_points"].fillna(3).astype(int)

    return df


# =====================================================================
#  2.  INGÉNIERIE DES CARACTÉRISTIQUES (Feature Engineering)
# =====================================================================


def build_features(df: pd.DataFrame) -> tuple[np.ndarray, np.ndarray, list[str], list[str]]:
    """Construire le vecteur d'état enrichi à 10 dimensions.

    Caractéristiques (features) :
        0. accuracy            — précision du joueur [0,1]
        1. damage_taken        — dégâts subis (PV)
        2. time_to_kill        — TTK moyen (s)
        3. survival_time       — durée de survie (s)
        4. spawn_interval      — intervalle courant (s)
        5. max_active_enemies  — plafond courant
        6. active_spawn_points — points d'apparition actifs
        7. sigma               — score de stress recalculé
        8. delta_damage        — variation des dégâts vs fenêtre précédente
        9. accuracy_ma3        — moyenne glissante précision (3 fenêtres)

    Cibles (targets) :
        0. after_spawn_interval
        1. after_max_active_enemies
        2. after_active_spawn_points

    Returns:
        (X, Y, feature_names, target_names)
    """
    # --- Caractéristiques de base ---
    df = df.copy()
    # Formule sigma v3 — cohérente avec third_report.tex (eq. sigma)
    # w_dmg=0.35 (d/15), w_ttk=0.20 (τ/4), w_acc=0.15 ; normalisé par la somme
    w_dmg, w_ttk, w_acc = 0.35, 0.20, 0.15
    df["sigma"] = (
        w_dmg * np.minimum(1.0, df["state_damage_taken"] / 15.0)
        + w_ttk * np.minimum(1.0, df["state_time_to_kill"] / 4.0)
        + w_acc * np.maximum(0.0, 1.0 - df["state_accuracy"])
    ) / (w_dmg + w_ttk + w_acc)

    # Variation des dégâts par rapport à la fenêtre précédente
    df["delta_damage"] = df["state_damage_taken"].diff().fillna(0.0)

    # Moyenne glissante de la précision sur 3 fenêtres
    df["accuracy_ma3"] = (
        df["state_accuracy"].rolling(window=3, min_periods=1).mean()
    )

    feature_cols = [
        "state_accuracy",
        "state_damage_taken",
        "state_time_to_kill",
        "state_survival_time",
        "before_spawn_interval",
        "before_max_active_enemies",
        "before_active_spawn_points",
        "sigma",
        "delta_damage",
        "accuracy_ma3",
    ]

    target_cols = [
        "after_spawn_interval",
        "after_max_active_enemies",
        "after_active_spawn_points",
    ]

    # Supprimer les lignes avec des NaN résiduels
    df = df.dropna(subset=feature_cols + target_cols)

    X = df[feature_cols].values.astype(np.float64)
    Y = df[target_cols].values.astype(np.float64)

    return X, Y, feature_cols, target_cols


# =====================================================================
#  3.  ENTRAÎNEMENT ET ÉVALUATION PAR VALIDATION CROISÉE
# =====================================================================


def train_and_evaluate(
    X: np.ndarray,
    Y: np.ndarray,
    feature_names: list[str],
    target_names: list[str],
) -> tuple[object, str, dict]:
    """Entraîner Random Forest et XGBoost, retourner le meilleur.

    L'évaluation est effectuée par validation croisée k-fold (k=5)
    avec la MAE (Mean Absolute Error) comme métrique principale.

    Returns:
        (meilleur_modèle, nom_du_modèle, dictionnaire_des_métriques)
    """
    kf = KFold(n_splits=5, shuffle=True, random_state=42)
    candidates: dict[str, object] = {}
    results: dict[str, dict] = {}

    # --- Random Forest ---
    rf = MultiOutputRegressor(
        RandomForestRegressor(
            n_estimators=200,
            max_depth=12,
            min_samples_leaf=4,
            random_state=42,
            n_jobs=-1,
        )
    )
    rf_pred = cross_val_predict(rf, X, Y, cv=kf)
    rf_mae = {
        target_names[i]: round(mean_absolute_error(Y[:, i], rf_pred[:, i]), 4)
        for i in range(Y.shape[1])
    }
    rf_mae_avg = round(np.mean(list(rf_mae.values())), 4)
    results["RandomForest"] = {"per_target": rf_mae, "mae_avg": rf_mae_avg}
    candidates["RandomForest"] = rf
    print(f"  [RandomForest]  MAE moyenne = {rf_mae_avg}  |  {rf_mae}")

    # --- XGBoost (si disponible) ---
    if _HAS_XGBOOST:
        xgb = MultiOutputRegressor(
            XGBRegressor(
                n_estimators=300,
                max_depth=6,
                learning_rate=0.08,
                subsample=0.8,
                colsample_bytree=0.8,
                random_state=42,
                n_jobs=-1,
                verbosity=0,
            )
        )
        xgb_pred = cross_val_predict(xgb, X, Y, cv=kf)
        xgb_mae = {
            target_names[i]: round(mean_absolute_error(Y[:, i], xgb_pred[:, i]), 4)
            for i in range(Y.shape[1])
        }
        xgb_mae_avg = round(np.mean(list(xgb_mae.values())), 4)
        results["XGBoost"] = {"per_target": xgb_mae, "mae_avg": xgb_mae_avg}
        candidates["XGBoost"] = xgb
        print(f"  [XGBoost]       MAE moyenne = {xgb_mae_avg}  |  {xgb_mae}")

    # --- Sélection du meilleur modèle ---
    best_name = min(results, key=lambda k: results[k]["mae_avg"])
    best_model = candidates[best_name]

    # Réentraîner sur 100% des données pour l'export
    print(f"\n>>> Meilleur modèle : {best_name}")
    print(">>> Réentraînement sur l'ensemble complet des données…")
    best_model.fit(X, Y)

    return best_model, best_name, results


# =====================================================================
#  4.  EXPORT DU MODÈLE
# =====================================================================


def export_model(
    model: object,
    model_name: str,
    feature_names: list[str],
    target_names: list[str],
    metrics: dict,
) -> Path:
    """Sauvegarder le modèle entraîné et ses métadonnées en .pkl.

    Le fichier exporté contient :
        - model : l'objet scikit-learn entraîné
        - model_name : identifiant lisible (ex. « RandomForest »)
        - feature_names : liste ordonnée des 10 caractéristiques d'entrée
        - target_names : liste ordonnée des 3 cibles de sortie
        - metrics : résultats de la validation croisée

    Returns:
        Chemin du fichier .pkl sauvegardé.
    """
    _MODEL_DIR.mkdir(parents=True, exist_ok=True)
    out_path = _MODEL_DIR / "dda_model.pkl"

    bundle = {
        "model": model,
        "model_name": model_name,
        "feature_names": feature_names,
        "target_names": target_names,
        "metrics": metrics,
    }
    joblib.dump(bundle, out_path)
    print(f">>> Modèle exporté : {out_path}  ({out_path.stat().st_size / 1024:.1f} Ko)")
    return out_path


# =====================================================================
#  5.  POINT D'ENTRÉE PRINCIPAL
# =====================================================================


def main() -> None:
    """Exécuter le pipeline complet : chargement → features → entraînement → export."""
    print("=" * 60)
    print("  PDDA — Entraînement hors-ligne (Phase 2)")
    print("=" * 60)

    # 1. Charger les données
    if not _LOG_PATH.exists():
        print(f"[ERREUR] Fichier introuvable : {_LOG_PATH}")
        sys.exit(1)

    df = load_jsonl(_LOG_PATH)
    print(f"\n[1/4] Données chargées : {len(df)} fenêtres depuis {_LOG_PATH.name}")

    # 2. Construire les caractéristiques
    X, Y, feat_names, tgt_names = build_features(df)
    print(f"[2/4] Caractéristiques construites : X={X.shape}, Y={Y.shape}")
    print(f"       Features : {feat_names}")
    print(f"       Cibles   : {tgt_names}")

    # Vérifier qu'il y a assez de données
    if X.shape[0] < 30:
        print(f"[ERREUR] Seulement {X.shape[0]} échantillons valides — minimum requis : 30.")
        sys.exit(1)

    # 3. Entraîner et évaluer
    print(f"\n[3/4] Entraînement par validation croisée (5-fold)…\n")
    model, name, metrics = train_and_evaluate(X, Y, feat_names, tgt_names)

    # 4. Exporter
    print(f"\n[4/4] Export du modèle…")
    path = export_model(model, name, feat_names, tgt_names, metrics)

    print("\n" + "=" * 60)
    print("  Entraînement terminé avec succès !")
    print(f"  Modèle : {name}")
    print(f"  Fichier : {path}")
    print("=" * 60)


if __name__ == "__main__":
    main()

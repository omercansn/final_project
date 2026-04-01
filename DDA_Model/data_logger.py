"""
Journaliseur de données PDDA en mode ajout seul (append-only JSONL).

Chaque décision du contrôleur produit une ligne JSON horodatée dans
le fichier de journal. Ce format permet un audit complet des décisions
et constitue le corpus d'entraînement pour les phases ultérieures
(apprentissage supervisé et par renforcement).
"""

import json
from datetime import datetime, timedelta, timezone
from pathlib import Path


class DataLogger:
    """Journaliseur JSONL pour l'enregistrement des décisions PDDA."""

    def __init__(self, path: str | None = None):
        """Initialiser le journaliseur en mode ajout seul.

        Args:
            path: Chemin personnalisé optionnel pour le fichier de sortie.
                  Par défaut : DDA_Model/logs/pdda_windows.jsonl.
        """
        default_path = (
            Path(__file__).resolve().parent / "logs" / "pdda_windows.jsonl"
        )
        self.path = Path(path) if path else default_path
        self.path.parent.mkdir(parents=True, exist_ok=True)

    def log(self, payload: dict) -> None:
        """Ajouter un enregistrement horodaté de télémétrie/décision.

        Chaque entrée contient un horodatage UTC+03 et les données
        fournies par l'appelant (état, paramètres avant/après, source).

        Args:
            payload: Dictionnaire contenant les données de la décision.
        """
        # Générer un horodatage lisible au fuseau UTC+03
        utc_plus_3 = timezone(timedelta(hours=3))
        ts_readable = datetime.now(utc_plus_3).strftime(
            "%Y-%m-%d %H:%M:%S UTC+03"
        )

        # Assembler la ligne avec l'horodatage en tête
        row = {
            "ts": ts_readable,
            **payload,
        }

        # Écrire en mode ajout (une ligne JSON par décision)
        with self.path.open("a", encoding="utf-8") as f:
            f.write(json.dumps(row, ensure_ascii=True) + "\n")

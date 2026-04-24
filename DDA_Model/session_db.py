"""
Gestionnaire de base de données de sessions PDDA (SQLite).

Ce module fournit un stockage léger et persistant pour les sessions
de jeu via SQLite. Chaque session enregistre les statistiques
cumulatives du joueur, permettant :
    - L'analyse longitudinale des performances
    - L'ajustement initial de la difficulté basé sur l'historique
    - La génération de rapports académiques

Aucune installation supplémentaire n'est requise : sqlite3 est
inclus dans la bibliothèque standard de Python.
"""

import sqlite3
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Optional


_DEFAULT_DB_PATH = Path(__file__).resolve().parent / "data" / "pdda_sessions.db"


class SessionDB:
    """Gestionnaire de base de données SQLite pour les sessions PDDA."""

    def __init__(self, db_path: Path | None = None):
        """Initialiser la connexion et créer les tables si nécessaire.

        Args:
            db_path: Chemin vers le fichier SQLite. Par défaut :
                     DDA_Model/data/pdda_sessions.db.
        """
        self.db_path = db_path or _DEFAULT_DB_PATH
        self.db_path.parent.mkdir(parents=True, exist_ok=True)
        self.conn = sqlite3.connect(str(self.db_path), check_same_thread=False)
        self.conn.row_factory = sqlite3.Row
        self._create_tables()

    def _create_tables(self) -> None:
        """Créer les tables si elles n'existent pas."""
        self.conn.execute("""
            CREATE TABLE IF NOT EXISTS sessions (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                started_at  TEXT    NOT NULL,
                ended_at    TEXT,
                windows     INTEGER DEFAULT 0,
                kills       INTEGER DEFAULT 0,
                total_shots INTEGER DEFAULT 0,
                total_hits  INTEGER DEFAULT 0,
                accuracy    REAL    DEFAULT 0.5,
                total_dmg   REAL    DEFAULT 0.0,
                avg_ttk     REAL    DEFAULT 2.5,
                survival_s  REAL    DEFAULT 0.0,
                avg_stress  REAL    DEFAULT 0.5,
                camera_on   INTEGER DEFAULT 0
            )
        """)
        self.conn.commit()

    def start_session(self, camera_on: bool = False) -> int:
        """Enregistrer le début d'une nouvelle session.

        Args:
            camera_on: True si l'analyse émotionnelle est activée.

        Returns:
            Identifiant de la session créée.
        """
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        cursor = self.conn.execute(
            "INSERT INTO sessions (started_at, camera_on) VALUES (?, ?)",
            (ts, int(camera_on)),
        )
        self.conn.commit()
        session_id = cursor.lastrowid
        print(f"[SessionDB] Nouvelle session #{session_id} démarrée.")
        return session_id

    def update_session(
        self,
        session_id: int,
        *,
        windows: int = 0,
        kills: int = 0,
        total_shots: int = 0,
        total_hits: int = 0,
        accuracy: float = 0.5,
        total_dmg: float = 0.0,
        avg_ttk: float = 2.5,
        survival_s: float = 0.0,
        avg_stress: float = 0.5,
    ) -> None:
        """Mettre à jour les statistiques cumulatives d'une session.

        Appelée à chaque fenêtre de décision pour maintenir les
        statistiques à jour.

        Args:
            session_id: Identifiant de la session à mettre à jour.
            (tous les autres paramètres sont les métriques cumulatives)
        """
        self.conn.execute(
            """UPDATE sessions SET
                windows = ?, kills = ?, total_shots = ?, total_hits = ?,
                accuracy = ?, total_dmg = ?, avg_ttk = ?,
                survival_s = ?, avg_stress = ?
            WHERE id = ?""",
            (
                windows, kills, total_shots, total_hits,
                round(accuracy, 4), round(total_dmg, 1), round(avg_ttk, 2),
                round(survival_s, 1), round(avg_stress, 4),
                session_id,
            ),
        )
        self.conn.commit()

    def end_session(self, session_id: int) -> None:
        """Marquer la fin d'une session.

        Args:
            session_id: Identifiant de la session à terminer.
        """
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        self.conn.execute(
            "UPDATE sessions SET ended_at = ? WHERE id = ?",
            (ts, session_id),
        )
        self.conn.commit()
        print(f"[SessionDB] Session #{session_id} terminée.")

    def get_last_sessions(self, n: int = 5) -> list[dict]:
        """Récupérer les N dernières sessions.

        Args:
            n: Nombre de sessions à récupérer.

        Returns:
            Liste de dictionnaires contenant les statistiques.
        """
        cursor = self.conn.execute(
            "SELECT * FROM sessions ORDER BY id DESC LIMIT ?", (n,)
        )
        return [dict(row) for row in cursor.fetchall()]

    def get_player_avg_stress(self, n: int = 5) -> float:
        """Calculer le stress moyen sur les N dernières sessions.

        Utile pour ajuster la difficulté initiale d'une nouvelle partie.

        Args:
            n: Nombre de sessions à considérer.

        Returns:
            Stress moyen [0, 1]. Retourne 0.5 si pas de données.
        """
        cursor = self.conn.execute(
            "SELECT AVG(avg_stress) FROM sessions ORDER BY id DESC LIMIT ?",
            (n,),
        )
        result = cursor.fetchone()[0]
        return result if result is not None else 0.5

    def close(self) -> None:
        """Fermer la connexion à la base de données."""
        self.conn.close()

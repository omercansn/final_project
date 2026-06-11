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

import json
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
            CREATE TABLE IF NOT EXISTS players (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                name        TEXT    NOT NULL,
                embedding   TEXT    NOT NULL,
                created_at  TEXT    NOT NULL,
                device_id   TEXT
            )
        """)
        # Idempotent migration for legacy databases created before device_id existed.
        try:
            self.conn.execute("ALTER TABLE players ADD COLUMN device_id TEXT")
        except sqlite3.OperationalError:
            pass  # column already exists
        try:
            self.conn.execute(
                "CREATE UNIQUE INDEX IF NOT EXISTS idx_players_device_id "
                "ON players(device_id) WHERE device_id IS NOT NULL"
            )
        except sqlite3.OperationalError:
            pass
        self.conn.execute("""
            CREATE TABLE IF NOT EXISTS sessions (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                player_id   INTEGER,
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
                camera_on    INTEGER DEFAULT 0,
                dda_accuracy INTEGER DEFAULT 1,
                dda_damage   INTEGER DEFAULT 1,
                dda_ttk      INTEGER DEFAULT 1,
                score        INTEGER DEFAULT 0,
                FOREIGN KEY(player_id) REFERENCES players(id)
            )
        """)
        # Journal granulaire par décision : une ligne toutes les 5 secondes en jeu.
        # Nécessaire pour reproduire les graphiques de zone de flow /
        # distribution des actions présentés dans le troisième rapport intermédiaire.
        self.conn.execute("""
            CREATE TABLE IF NOT EXISTS decision_windows (
                id                   INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id           INTEGER NOT NULL,
                window_id            INTEGER NOT NULL,
                ts                   TEXT    NOT NULL,
                sigma                REAL,
                action               TEXT,
                reward               REAL,
                state_idx            INTEGER,
                diff_idx             INTEGER,
                accuracy             REAL,
                damage_taken         REAL,
                time_to_kill         REAL,
                survival_time        REAL,
                valence              REAL,
                spawn_before         REAL,
                enemies_before       INTEGER,
                fronts_before        INTEGER,
                spawn_after          REAL,
                enemies_after        INTEGER,
                fronts_after         INTEGER,
                FOREIGN KEY(session_id) REFERENCES sessions(id)
            )
        """)
        # Questionnaire de stress subjectif NASA-TLX (rempli après la mort).
        # Chaque session ne peut avoir qu'une seule réponse TLX.
        self.conn.execute("""
            CREATE TABLE IF NOT EXISTS nasa_tlx (
                id                      INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id              INTEGER NOT NULL UNIQUE,
                ts                      TEXT    NOT NULL,
                difficulty_calibration  INTEGER,
                stress_reflection       INTEGER,
                adaptation_awareness    INTEGER,
                emotion_accuracy        INTEGER,
                behavior_accuracy       INTEGER,
                music_effect            INTEGER,
                best_mode               INTEGER,
                FOREIGN KEY(session_id) REFERENCES sessions(id)
            )
        """)
        # Migration: ajouter les nouvelles colonnes si la table existe déjà.
        for col in ("difficulty_calibration  INTEGER",
                    "stress_reflection       INTEGER",
                    "adaptation_awareness    INTEGER",
                    "emotion_accuracy        INTEGER",
                    "behavior_accuracy       INTEGER",
                    "music_effect            INTEGER",
                    "best_mode               INTEGER"):
            try:
                self.conn.execute(f"ALTER TABLE nasa_tlx ADD COLUMN {col}")
            except Exception:
                pass
        # Migration: add dda_* and score columns to sessions if they don't exist yet.
        for col in ("dda_accuracy INTEGER DEFAULT 1",
                    "dda_damage   INTEGER DEFAULT 1",
                    "dda_ttk      INTEGER DEFAULT 1",
                    "score        INTEGER DEFAULT 0"):
            try:
                self.conn.execute(f"ALTER TABLE sessions ADD COLUMN {col}")
            except Exception:
                pass
        self.conn.commit()

    def start_session(
        self,
        camera_on: bool = False,
        player_id: int | None = None,
        dda_accuracy: bool = True,
        dda_damage: bool = True,
        dda_ttk: bool = True,
    ) -> int:
        """Enregistrer le début d'une nouvelle session.

        Args:
            camera_on: True si l'analyse émotionnelle est activée.
            player_id: Identifiant du joueur (s'il a été reconnu).
            dda_accuracy / dda_damage / dda_ttk: signaux DDA actifs.

        Returns:
            Identifiant de la session créée.
        """
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        cursor = self.conn.execute(
            """INSERT INTO sessions
               (started_at, camera_on, player_id, dda_accuracy, dda_damage, dda_ttk)
               VALUES (?, ?, ?, ?, ?, ?)""",
            (ts, int(camera_on), player_id,
             int(dda_accuracy), int(dda_damage), int(dda_ttk)),
        )
        self.conn.commit()
        session_id = cursor.lastrowid
        print(f"[SessionDB] Nouvelle session #{session_id} démarrée (Player: {player_id}).")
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
        score: int = 0,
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
                survival_s = ?, avg_stress = ?, score = ?
            WHERE id = ?""",
            (
                windows, kills, total_shots, total_hits,
                round(accuracy, 4), round(total_dmg, 1), round(avg_ttk, 2),
                round(survival_s, 1), round(avg_stress, 4),
                score,
                session_id,
            ),
        )
        self.conn.commit()

    def log_decision_window(
        self,
        session_id: int,
        window_id: int,
        *,
        sigma: float,
        action: str | None,
        reward: float | None,
        state_idx: int | None,
        diff_idx: int | None,
        accuracy: float,
        damage_taken: float,
        time_to_kill: float,
        survival_time: float,
        valence: float | None,
        before: dict,
        after: dict,
    ) -> None:
        """Persiste une fenêtre de décision pour l'analyse hors-ligne (zone de flow, mix d'actions, etc.)."""
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        self.conn.execute(
            """INSERT INTO decision_windows (
                session_id, window_id, ts, sigma, action, reward,
                state_idx, diff_idx, accuracy, damage_taken, time_to_kill,
                survival_time, valence,
                spawn_before, enemies_before, fronts_before,
                spawn_after,  enemies_after,  fronts_after
            ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)""",
            (
                session_id, window_id, ts,
                round(sigma, 4) if sigma is not None else None,
                action,
                round(reward, 4) if reward is not None else None,
                state_idx, diff_idx,
                round(accuracy, 4), round(damage_taken, 2),
                round(time_to_kill, 2), round(survival_time, 2),
                round(valence, 4) if valence is not None else None,
                round(float(before.get("spawn_interval", 0.0)), 3),
                int(before.get("max_active_enemies", 0)),
                int(before.get("active_spawn_points", 0)),
                round(float(after.get("spawn_interval", 0.0)), 3),
                int(after.get("max_active_enemies", 0)),
                int(after.get("active_spawn_points", 0)),
            ),
        )
        self.conn.commit()

    def save_nasa_tlx(
        self,
        session_id: int,
        scores: dict,
    ) -> None:
        """Enregistrer les réponses au questionnaire d'évaluation après la mort du joueur.

        Args:
            session_id: Identifiant de la session concernée.
            scores: dict avec les clés difficulty_calibration, stress_reflection,
                    adaptation_awareness, emotion_accuracy, behavior_accuracy,
                    music_effect, best_mode. Les six premières prennent des valeurs
                    de 1 à 3 (1=Non/Facile, 2=Partiel/Idéal, 3=Oui/Difficile) ;
                    best_mode indique le mode σ préféré
                    (1=caméra seule, 2=comportement seul, 3=combiné).
        """
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        self.conn.execute(
            """INSERT OR REPLACE INTO nasa_tlx
               (session_id, ts,
                difficulty_calibration, stress_reflection, adaptation_awareness,
                emotion_accuracy, behavior_accuracy, music_effect, best_mode)
               VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)""",
            (
                session_id, ts,
                int(scores.get("difficulty_calibration", 2)),
                int(scores.get("stress_reflection", 2)),
                int(scores.get("adaptation_awareness", 2)),
                int(scores.get("emotion_accuracy", 2)),
                int(scores.get("behavior_accuracy", 2)),
                int(scores.get("music_effect", 2)),
                int(scores.get("best_mode", 3)),
            ),
        )
        self.conn.commit()
        print(f"[SessionDB] Questionnaire enregistré pour session #{session_id}.")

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

    def get_player_avg_stress(self, player_id: int | None = None, n: int = 5) -> float:
        """Calculer le stress moyen sur les N dernières sessions.

        Utile pour ajuster la difficulté initiale d'une nouvelle partie.
        Si player_id est spécifié, ne prend que les sessions de ce joueur.

        Args:
            player_id: Identifiant du joueur (optionnel).
            n: Nombre de sessions à considérer.

        Returns:
            Stress moyen [0, 1]. Retourne 0.5 si pas de données.
        """
        if player_id is not None:
            cursor = self.conn.execute(
                "SELECT AVG(avg_stress) FROM ("
                "SELECT avg_stress FROM sessions "
                "WHERE player_id = ? AND avg_stress > 0 "
                "ORDER BY id DESC LIMIT ?)",
                (player_id, n),
            )
            result = cursor.fetchone()[0]
            # Fallback : si c'est un nouveau joueur mais qu'il y a des sessions globales sans ID
            if result is None:
                cursor = self.conn.execute(
                    "SELECT AVG(avg_stress) FROM ("
                    "SELECT avg_stress FROM sessions "
                    "WHERE avg_stress > 0 ORDER BY id DESC LIMIT ?)",
                    (n,),
                )
                result = cursor.fetchone()[0]
        else:
            cursor = self.conn.execute(
                "SELECT AVG(avg_stress) FROM ("
                "SELECT avg_stress FROM sessions "
                "WHERE avg_stress > 0 ORDER BY id DESC LIMIT ?)",
                (n,),
            )
            result = cursor.fetchone()[0]
            
        return result if result is not None else 0.5

    def save_player(self, name: str, embedding: list[float]) -> int:
        """Enregistrer un nouveau joueur.
        
        Args:
            name: Nom généré (ex: Player_1).
            embedding: Vecteur de caractéristiques faciales.
            
        Returns:
            L'ID du joueur.
        """
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        emb_str = json.dumps(embedding)
        cursor = self.conn.execute(
            "INSERT INTO players (name, embedding, created_at) VALUES (?, ?, ?)",
            (name, emb_str, ts)
        )
        self.conn.commit()
        return cursor.lastrowid

    def update_player_embedding(self, player_id: int, embedding: list[float]) -> None:
        """Remplace l'empreinte stockée d'un joueur par une version fusionnée/affinée.

        Utilisée par la mise à jour en moyenne glissante de
        identify_player_blocking : la signature stockée dérive lentement vers
        l'apparence courante du joueur, rendant la reconnaissance plus robuste
        aux changements d'éclairage ou d'angle de caméra.
        """
        emb_str = json.dumps(embedding)
        self.conn.execute(
            "UPDATE players SET embedding = ? WHERE id = ?",
            (emb_str, player_id),
        )
        self.conn.commit()

    def find_player_by_device_id(self, device_id: str) -> dict | None:
        """Rechercher un joueur existant par son UUID navigateur/appareil."""
        if not device_id:
            return None
        cursor = self.conn.execute(
            "SELECT id, name, device_id FROM players WHERE device_id = ? LIMIT 1",
            (device_id,),
        )
        row = cursor.fetchone()
        return dict(row) if row else None

    def save_player_with_device(self, name: str, device_id: str) -> int:
        """Enregistrer un nouveau joueur lié à un appareil (sans empreinte faciale)."""
        utc3 = timezone(timedelta(hours=3))
        ts = datetime.now(utc3).strftime("%Y-%m-%d %H:%M:%S")
        cursor = self.conn.execute(
            "INSERT INTO players (name, embedding, created_at, device_id) "
            "VALUES (?, ?, ?, ?)",
            (name, json.dumps([]), ts, device_id),
        )
        self.conn.commit()
        return cursor.lastrowid

    def attach_device_to_player(self, player_id: int, device_id: str) -> None:
        """Lier (a posteriori) un device_id a un joueur existant.

        Utilise le cas ou le joueur a d'abord ete identifie par son visage et
        ne possedait pas encore de device_id en base : on lui colle l'ID
        navigateur courant pour que les prochaines sessions le retrouvent
        directement par device_id (chemin rapide, sans camera).
        """
        if not device_id:
            return
        self.conn.execute(
            "UPDATE players SET device_id = ? WHERE id = ?",
            (device_id, player_id),
        )
        self.conn.commit()

    def update_player_nickname(self, player_id: int, name: str) -> None:
        """Renommer un joueur existant en préservant son identité."""
        if not name:
            return
        self.conn.execute(
            "UPDATE players SET name = ? WHERE id = ?",
            (name.strip(), player_id),
        )
        self.conn.commit()

    def find_player_by_name(self, name: str) -> dict | None:
        """Rechercher un joueur existant par son pseudonyme (insensible à la casse)."""
        if not name:
            return None
        cursor = self.conn.execute(
            "SELECT id, name FROM players WHERE LOWER(name) = LOWER(?) LIMIT 1",
            (name.strip(),),
        )
        row = cursor.fetchone()
        return dict(row) if row else None

    def get_all_players(self) -> list[dict]:
        """Récupérer tous les profils de joueurs enregistrés.
        
        Returns:
            Liste des joueurs avec leurs embeddings désérialisés.
        """
        cursor = self.conn.execute("SELECT * FROM players")
        players = []
        for row in cursor.fetchall():
            d = dict(row)
            d["embedding"] = json.loads(d["embedding"])
            players.append(d)
        return players

    def close(self) -> None:
        """Fermer la connexion à la base de données."""
        self.conn.close()

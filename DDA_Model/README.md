# DDA_Model

Ce dossier contient la partie Python du projet PDDA : le service de décision
d'ajustement dynamique de la difficulté, exposé via une API FastAPI.

## Périmètre
- **Contrôleur principal** : Q-Learning tabulaire (15 états = 5 niveaux de stress
  × 3 niveaux de difficulté), explicable et entraînable hors-ligne.
- **Contrôleur de référence** : moteur à règles / logique floue (lissage borné).
- **Indice de stress (σ)** : combinaison pondérée des métriques de jeu
  (précision, dégâts, TTK, survie), avec lissage EMA.
- **Analyse émotionnelle optionnelle** (MediaPipe FaceLandmarker) : valence
  faciale et détection d'ennui, fusionnées à σ lorsque la webcam est active.
- **Ablation en cours de session** : bascule caméra / comportement / fusion
  avec une Q-table dédiée par mode.
- **Persistance** : base SQLite (sessions, joueurs, fenêtres, NASA-TLX) et
  journal JSONL en ajout seul.

## Flux de décision
1. Unity envoie une fenêtre de télémétrie toutes les 5 s via `POST /decide`.
2. Le serveur calcule σ, sélectionne une action (alléger / maintenir /
   intensifier) avec le contrôleur actif et applique des ajustements bornés.
3. La décision est renvoyée à Unity, puis journalisée (SQLite + JSONL).
4. La Q-table peut être réentraînée hors-ligne à partir des journaux.

## Fichiers principaux
- `api_server.py` : service FastAPI (endpoints `/decide`, `/start_session`,
  `/set_mode`, `/upload_frame`, etc.).
- `ql_controller.py` : contrôleur Q-Learning tabulaire et priors.
- `train_qlearning.py` : entraînement hors-ligne par rejeu des journaux.
- `rule_fuzzy_controller.py` : contrôleur de référence à règles / flou.
- `config.py` : paramètres du modèle et bornes de difficulté.
- `api_contract.py` : schémas de télémétrie et de décision (Pydantic).
- `emotion_analyzer.py` / `web_emotion.py` : analyse faciale (webcam locale / WebGL).
- `session_db.py` : gestionnaire SQLite des sessions.
- `data_logger.py` : journaliseur JSONL en ajout seul.
- `analyze_data.py` : script d'analyse hors-ligne (statistiques du corpus).

## Remarque
Les fichiers de données (`data/*.db`, `logs/*.jsonl`) ne doivent pas être
versionnés : ils contiennent des données de session, dont des empreintes
faciales dérivées. Voir le contrat des endpoints dans `API.md`.

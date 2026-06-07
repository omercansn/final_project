# PDDA - Documentation de l'API

Ce document decrit le contrat HTTP entre le client Unity et le service Python FastAPI.

## Informations de base
- URL de base : `http://127.0.0.1:8000`
- En-tete d'authentification : `X-Session-Token: <session_token>`
- La plupart des requetes exigent un jeton de session. Exceptions : `GET /health` et `GET /start_session`.

## Endpoints

### `GET /health`
Verifie que le service est operationnel.

Exemple de reponse :
```json
{
  "status": "ok",
  "controller": "ql_tabular",
  "emotion": {
    "active": true,
    "valence": 0.5,
    "face_detected": false
  }
}
```

### `GET /start_session`
Demarre une nouvelle session et identifie le joueur.

Parametres de requete :
- `is_restart` - si `true`, l'identite du joueur courant est preservee.
- `nickname` - nom du joueur optionnel.
- `device_id` - identifiant du navigateur ou de l'appareil.
- `force_new` - si `true`, cree de force un nouveau joueur.

Exemple de reponse :
```json
{
  "status": "ok",
  "session_id": 12,
  "session_token": "...",
  "player": { "id": 4, "name": "omercansn" },
  "initial_difficulty": {
    "spawn_interval": 2.0,
    "max_active_enemies": 6,
    "active_spawn_points": 3
  },
  "calibrating": false
}
```

### `POST /decide`
Point de decision principal du PDDA. Unity appelle cet endpoint a chaque fenetre de decision.

Auth : `X-Session-Token`

Modele de requete :
- `window_id` : numero de fenetre
- `ts` : horodatage optionnel
- `state` : metriques resumees de la fenetre
- `session` : cumuls de session
- `current_difficulty` : valeurs de difficulte actuelles

Champs utilises :
- `state.accuracy`
- `state.damage_taken`
- `state.time_to_kill`
- `state.survival_time`

Modele de reponse :
- `window_id`
- `decision.spawn_interval`
- `decision.max_active_enemies`
- `decision.active_spawn_points`
- `meta.controller`
- `meta.sigma`
- `meta.state_idx`
- `meta.action`
- `meta.reward`
- `meta.diff_idx`

Exemple de reponse :
```json
{
  "window_id": 18,
  "decision": {
    "spawn_interval": 1.8,
    "max_active_enemies": 7,
    "active_spawn_points": 3
  },
  "meta": {
    "controller": "ql_tabular",
    "sigma": 0.62,
    "state_idx": 7,
    "action": "maintenir",
    "reward": 0.14,
    "diff_idx": 1
  }
}
```

### `POST /set_mode`
Bascule le mode σ pour la session en cours. Déclenché par les touches **1/2/3** dans Unity.

Auth : `X-Session-Token`

Paramètre de requête :
- `mode` : entier — `0` (caméra seule), `1` (comportement seul), `2` (combiné).

Effets côté serveur :
- Sauvegarde la Q-table du groupe courant (pas de perte d'apprentissage).
- Met à jour les drapeaux de signaux pour cette session (camera / accuracy / damage / ttk).
- Libère le contrôleur forké ; le prochain `/decide` en construit un neuf avec la Q-table du nouveau groupe et un état éphémère réinitialisé (EMA → 0.5, prev_state → null, cooldowns → 0).

Exemple de réponse :
```json
{ "status": "ok", "session_id": 12, "mode": 1, "mode_name": "behaviour" }
```

### `POST /end_session`
Ferme la session active et ecrit le champ `ended_at`.

Auth : `X-Session-Token`

Exemple de reponse :
```json
{ "status": "ok", "session_id": 12 }
```

### `POST /nasa_tlx`
Enregistre les reponses du questionnaire NASA-TLX en fin de session.

Auth : `X-Session-Token`

Champs attendus :
- `mental_demand`
- `physical_demand`
- `temporal_demand`
- `performance`
- `effort`
- `frustration`

### `GET /webcam_frame`
Renvoie la derniere image de la camera au format JPEG.

Auth : `X-Session-Token`

- Si la reponse est `204 No Content`, aucune image n'est disponible.
- En mode `webcam`, le service utilise le buffer de la camera locale.
- En mode `upload`, le service utilise le buffer alimente par le navigateur.

### `POST /upload_frame`
Recoit une image JPEG brute envoyee depuis le navigateur WebGL.

Auth : `X-Session-Token`

Requete :
- Body : octets JPEG bruts
- Content-Type : `image/jpeg`

Exemple de reponse :
```json
{ "status": "ok", "size": 48231 }
```

## Notes pour Unity
- `PddaApiClient` appelle d'abord `/start_session`.
- Puis chaque fenetre de decision utilise `/decide`.
- A la fin de la partie, Unity appelle `/end_session` et, si necessaire, `/nasa_tlx`.
- Si le flux camera WebGL est actif, Unity envoie les images JPEG via `/upload_frame`.

## Modes d'environnement
- `PDDA_CONTROLLER=rule|ml|ql|auto`
- `PDDA_EMOTION=off|webcam|upload`
- `PDDA_USE_ACCURACY=on|off`
- `PDDA_USE_DAMAGE=on|off`
- `PDDA_USE_TTK=on|off`

## Sequence de test rapide
1. `GET /health`
2. `GET /start_session`
3. `POST /decide`
4. `POST /end_session`
5. `POST /nasa_tlx`

Ce document sert a maintenir un contrat minimal et stable entre le client Unity et le service.
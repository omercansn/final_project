# FPS Arena PDDA Project

Ce depot contient le projet de fin d'etudes. La partie Unity gere l'interface joueur et la boucle de jeu, tandis que le dossier `DDA_Model/` contient la partie Python du service d'ajustement dynamique de difficulte (PDDA).

## Structure du projet
- `Unity/` : client du jeu, interface utilisateur, collecte de telemetrie et client API.
- `DDA_Model/` : serveur FastAPI, controleurs, entrainement des modeles et journalisation des donnees.
- `Documentation_FinalProject/` : rapports, poster et documents de projet.
- `All .md Files/` : notes de travail, feuille de route et textes de soutien.

## Flux rapide
1. Unity genere des fenetres de jeu et envoie une telemetrie periodique.
2. Le service Python recoit cette telemetrie et calcule une decision via le controleur actif.
3. La decision est appliquee cote Unity ; la session, les logs et le flux camera optionnel sont suivis avec le meme identifiant de session.

## Resume de demarrage
- Pour la partie backend, utiliser les fichiers `DDA_Model/README.md` et `DDA_Model/API.md`.
- Cote Unity, le menu principal, le HUD en jeu et le flux de calibration sont construits par code.
- Pendant le developpement, le serveur local et le build Unity doivent partager le meme flux de jeton de session.

## Documents
- Demarrage backend et resume du modele : [DDA_Model/README.md](DDA_Model/README.md)
- Contrat des endpoints HTTP : [DDA_Model/API.md](DDA_Model/API.md)
- Reference des standards de code : [Documentation_FinalProject/Bitirme-Projesi-Kod-Standartlari.extracted.txt](Documentation_FinalProject/Bitirme-Projesi-Kod-Standartlari.extracted.txt)
- Guide du contenu des rapports : [Documentation_FinalProject/0-Bitirme-Projesi-Ara-Rapor-Icerikleri.extracted.txt](Documentation_FinalProject/0-Bitirme-Projesi-Ara-Rapor-Icerikleri.extracted.txt)

## Note
Ce depot est volontairement modulaire. La documentation backend, le client Unity et les rapports academiques sont separes de facon a se referencer mutuellement.
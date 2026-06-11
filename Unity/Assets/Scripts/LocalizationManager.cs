using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestionnaire de localisation simple et léger (FR / EN / TR).
///
/// Utilisation :
///   string label = LocalizationManager.Get("menu.play");
///   LocalizationManager.SetLanguage(LocalizationManager.Language.English);
///
/// La langue active est persistée via PlayerPrefs ("Language"). Toute
/// modification déclenche l'événement <see cref="OnLanguageChanged"/> que
/// les écrans (MainMenu, Pause) peuvent écouter pour reconstruire leur UI.
///
/// Le français est la langue par défaut (langue principale du projet).
/// Si une clé est absente, on retombe sur FR puis sur la clé brute.
/// </summary>
public static class LocalizationManager
{
    public enum Language { French = 0, English = 1, Turkish = 2 }

    private const string PrefKey = "Language";
    private static Language _current = Language.French;

    /// <summary>Langue actuellement active.</summary>
    public static Language CurrentLanguage => _current;

    /// <summary>Déclenché à chaque changement de langue.</summary>
    public static event Action OnLanguageChanged;

    // ─── Init ───
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadFromPrefs()
    {
        int v = PlayerPrefs.GetInt(PrefKey, (int)Language.French);
        _current = (Language)Mathf.Clamp(v, 0, 2);
    }

    public static void SetLanguage(Language lang)
    {
        if (_current == lang) return;
        _current = lang;
        PlayerPrefs.SetInt(PrefKey, (int)lang);
        PlayerPrefs.Save();
        OnLanguageChanged?.Invoke();
    }

    /// <summary>Code court : "fr", "en" ou "tr".</summary>
    public static string CurrentCode
    {
        get
        {
            switch (_current)
            {
                case Language.English: return "en";
                case Language.Turkish: return "tr";
                default: return "fr";
            }
        }
    }

    /// <summary>Récupérer la traduction d'une clé pour la langue active.</summary>
    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;

        if (_strings.TryGetValue(key, out var entry))
        {
            switch (_current)
            {
                case Language.English: if (!string.IsNullOrEmpty(entry.en)) return entry.en; break;
                case Language.Turkish: if (!string.IsNullOrEmpty(entry.tr)) return entry.tr; break;
            }
            // Fallback FR
            return entry.fr ?? key;
        }
        return key;
    }

    private struct Entry
    {
        public string fr, en, tr;
        public Entry(string fr, string en, string tr) { this.fr = fr; this.en = en; this.tr = tr; }
    }

    // ─────────────────────────────────────────────
    //  TABLEAU DE TRADUCTION
    // ─────────────────────────────────────────────
    // Ajouter une nouvelle clé : insérer une ligne dans ce dictionnaire.
    // Les ordres sont toujours (fr, en, tr).
    private static readonly Dictionary<string, Entry> _strings = new Dictionary<string, Entry>
    {
        // ─── Menu principal ───
        { "menu.title",       new Entry("FPS ARENA", "FPS ARENA", "FPS ARENA") },
        {
            "menu.subtitle",
            new Entry(
                "Ajustement Dynamique de Difficulté  ·  Q-Learning  ·  Analyse d'émotions",
                "Dynamic Difficulty Adjustment  ·  Q-Learning  ·  Emotion Analysis",
                "Dinamik Zorluk Ayarı  ·  Q-Öğrenme  ·  Duygu Analizi"
            )
        },
        { "menu.play",        new Entry("▶  JOUER", "▶  PLAY", "▶  OYNA") },
        { "menu.howto",       new Entry("?  COMMENT JOUER", "?  HOW TO PLAY", "?  NASIL OYNANIR") },
        { "menu.quit",        new Entry("✕  QUITTER", "✕  QUIT", "✕  ÇIKIŞ") },
        {
            "menu.nickname.placeholder",
            new Entry(
                "Entrez un pseudo… (Optionnel)",
                "Enter a nickname… (Optional)",
                "Bir kullanıcı adı girin… (Opsiyonel)"
            )
        },
        {
            "menu.nickname.limit",
            new Entry(
                "Pseudo trop long — maximum 32 caractères.",
                "Nickname too long — maximum 32 characters.",
                "Kullanıcı adı çok uzun — maksimum 32 karakter."
            )
        },
        {
            "menu.nickname.near",
            new Entry(
                "{0} caractère(s) restant(s).",
                "{0} character(s) remaining.",
                "{0} karakter kaldı."
            )
        },
        { "menu.dda.title",   new Entry("GROUPE EXPÉRIMENTAL :",
                                       "EXPERIMENTAL GROUP:",
                                       "DENEY GRUBU:") },
        { "menu.dda.camera",  new Entry("Analyse faciale (Caméra / Valence)",
                                       "Facial analysis (Camera / Valence)",
                                       "Yüz analizi (Kamera / Valans)") },
        { "menu.dda.accuracy", new Entry("Précision (Accuracy)", "Accuracy", "İsabet (Accuracy)") },
        {
            "menu.dda.damage",
            new Entry("Dégâts subis (Damage)", "Damage taken", "Alınan hasar (Damage)")
        },
        {
            "menu.dda.ttk",
            new Entry(
                "Style de jeu (Time-To-Kill)",
                "Playstyle (Time-To-Kill)",
                "Oyun tarzı (Time-To-Kill)"
            )
        },
        {
            "menu.group.emotion",
            new Entry(
                "Émotion\n(Caméra uniquement)",
                "Emotion\n(Camera only)",
                "Duygu\n(Yalnızca kamera)"
            )
        },
        {
            "menu.group.behavior",
            new Entry(
                "Comportement\n(Stats de jeu)",
                "Behavior\n(Gameplay stats)",
                "Davranış\n(Oyun istatistikleri)"
            )
        },
        {
            "menu.group.combined",
            new Entry(
                "Combiné\n(Émotion + Stats)",
                "Combined\n(Emotion + Stats)",
                "Kombine\n(Duygu + İstatistik)"
            )
        },
        {
            "menu.newplayer",
            new Entry(
                "Démarrer comme nouveau joueur (réinitialiser le profil)",
                "Start as new player (reset profile)",
                "Yeni oyuncu olarak başla (profili sıfırla)"
            )
        },
        {
            "menu.topdown",
            new Entry(
                "Vue Plongeante (Top-Down)",
                "Top-Down View",
                "Kuş Bakışı Görünümü"
            )
        },
        {
            "menu.camera.consent",
            new Entry(
                "Autoriser la caméra (analyse émotionnelle)",
                "Allow camera (emotion analysis)",
                "Kameraya izin ver (duygu analizi)"
            )
        },
        {
            "menu.status.ready",
            new Entry(
                "Prêt. Sélectionnez un mode de jeu.",
                "Ready. Select a game mode.",
                "Hazır. Bir oyun modu seçin."
            )
        },
        {
            "menu.consent",
            new Entry(
                "ⓘ  La caméra analyse uniquement les expressions faciales en temps réel.\n"
                + "    Aucune image n'est enregistrée, stockée ou transmise.",
                "ⓘ  The camera only analyzes facial expressions in real time.\n"
                + "    No image is recorded, stored or transmitted.",
                "ⓘ  Kamera yalnızca yüz ifadelerini gerçek zamanlı analiz eder.\n"
                + "    Hiçbir görüntü kaydedilmez, depolanmaz veya iletilmez."
            )
        },
        {
            "menu.footer",
            new Entry(
                "PDDA v3.0  ·  Projet de fin d'études 2025-2026",
                "PDDA v3.0  ·  Capstone Project 2025-2026",
                "PDDA v3.0  ·  Bitirme Projesi 2025-2026"
            )
        },

        // ─── Statut / chargement ───
        {
            "status.starting.cam",
            new Entry(
                "Démarrage du serveur PDDA (caméra activée)…",
                "Starting PDDA server (camera enabled)…",
                "PDDA sunucusu başlatılıyor (kamera açık)…"
            )
        },
        {
            "status.starting.nocam",
            new Entry(
                "Démarrage du serveur PDDA (sans caméra)…",
                "Starting PDDA server (no camera)…",
                "PDDA sunucusu başlatılıyor (kamera kapalı)…"
            )
        },
        {
            "status.ready",
            new Entry(
                "Serveur prêt ! Chargement de la partie…",
                "Server ready! Loading the game…",
                "Sunucu hazır! Oyun yükleniyor…"
            )
        },
        { "status.error",        new Entry("Erreur : {0}", "Error: {0}", "Hata: {0}") },

        // ─── Comment jouer (overlay) ───
        { "howto.title",      new Entry("CONTRÔLES", "CONTROLS", "KONTROLLER") },
        {
            "howto.subtitle",
            new Entry(
                "Survivez en détruisant les virus.",
                "Survive by destroying the viruses.",
                "Hayatta kalmak için virüsleri yok et."
            )
        },
        { "howto.move",       new Entry("Déplacement", "Movement", "Hareket") },
        {
            "howto.look",
            new Entry("Regard / Visée", "Look / Aim", "Bakış / Nişan alma")
        },
        { "howto.fire",       new Entry("Tirer", "Fire", "Ateş et") },
        { "howto.jump",       new Entry("Sauter", "Jump", "Zıpla") },
        {
            "howto.cam",
            new Entry(
                "Activer / désactiver la caméra",
                "Toggle camera",
                "Kamerayı aç / kapat"
            )
        },
        { "howto.mode",       new Entry(
                                       "Mode σ : Caméra / Comportement / Combiné",
                                       "σ Mode: Camera / Behaviour / Combined",
                                       "σ Modu: Kamera / Davranış / Kombine") },
        { "howto.minimap",    new Entry("Mini-carte (afficher / cacher)",
                                       "Minimap (show / hide)",
                                       "Mini harita (göster / gizle)") },
        { "howto.fall",       new Entry("Chuter hors de l'arène = mort instantanée",
                                       "Falling off the arena = instant death",
                                       "Arenadan düşmek = anında ölüm") },
        { "howto.pause",      new Entry("Pause / Menu", "Pause / Menu", "Duraklat / Menü") },
        {
            "howto.debug",
            new Entry(
                "Panneau de debug (PDDA)",
                "Debug panel (PDDA)",
                "Debug paneli (PDDA)"
            )
        },
        { "howto.close",      new Entry("▶  FERMER", "▶  CLOSE", "▶  KAPAT") },
        { "howto.key.leftclick", new Entry("CLIC G.", "LEFT CLICK", "SOL TIK") },

        // ─── Pause ───
        { "pause.title",      new Entry("PAUSE", "PAUSED", "DURAKLATILDI") },
        { "pause.resume",     new Entry("Reprendre", "Resume Game", "Devam Et") },
        {
            "pause.quit",
            new Entry(
                "Retour au menu principal",
                "Back to Main Menu",
                "Ana Menüye Dön"
            )
        },
        { "pause.master",     new Entry("Volume principal", "Master Volume", "Genel Ses") },
        { "pause.music",      new Entry("Musique", "Music Volume", "Müzik") },
        { "pause.sfx",        new Entry("Effets sonores", "SFX Volume", "Efekt Sesi") },
        { "pause.cam.hint",   new Entry("[C] Caméra", "[C] Camera", "[C] Kamera") },
        {
            "pause.cam.label",
            new Entry("Analyse en direct", "Live Affect Analysis", "Canlı Analiz")
        },
        {
            "pause.cam.error.notactive",
            new Entry(
                "Caméra inactive sur le serveur.",
                "Camera not active on server.",
                "Sunucuda kamera aktif değil."
            )
        },

        // ─── Sélecteur de langue ───
        { "lang.label",       new Entry("Langue", "Language", "Dil") },

        // ─── HUD : compteurs / boutons ───
        { "hud.kills",        new Entry("ÉLIMS", "KILLS", "ÖLDÜRME") },
        { "hud.escmenu",      new Entry("ECHAP  MENU", "ESC  MENU", "ESC  MENÜ") },

        // ─── Écran de mort ───
        { "death.title",      new Entry("SESSION TERMINÉE", "SESSION ENDED", "OYUN BİTTİ") },
        { "death.gameover.title", new Entry("GAME OVER", "GAME OVER", "OYUN BİTTİ") },
        { "death.life.lost",  new Entry("VIE PERDUE", "LIFE LOST", "CAN KAYBETTİN") },
        {
            "death.restart",
            new Entry(
                "[ ESPACE ]  ou  [ ENTRÉE ]  pour recommencer",
                "[ SPACE ]  or  [ ENTER ]  to restart",
                "[ BOŞLUK ]  veya  [ ENTER ]  ile yeniden başla"
            )
        },
        {
            "death.gameover.hint",
            new Entry(
                "[ ESPACE ]  ou  [ ENTRÉE ]  — Retour au menu",
                "[ SPACE ]  or  [ ENTER ]  — Back to menu",
                "[ BOŞLUK ]  veya  [ ENTER ]  — Ana menü"
            )
        },
        {
            "death.respawn.hint",
            new Entry(
                "Réapparition dans 3s…  ({0} vie(s) restante(s))",
                "Respawning in 3s…  ({0} life/lives remaining)",
                "3s içinde yeniden doğuyor…  ({0} can kaldı)"
            )
        },
        { "death.lives",      new Entry("Vies restantes",   "Lives remaining", "Kalan can") },
        { "death.survival",   new Entry("Temps de survie",  "Survival time",   "Hayatta kalma") },
        { "death.kills",      new Entry("Éliminations",     "Eliminations",    "Eliminasyon") },
        { "death.shots",      new Entry("Tirs / Touchés",   "Shots / Hits",    "Atış / İsabet") },
        { "death.precision",  new Entry("précision",        "accuracy",        "isabet") },
        { "death.damage",     new Entry("Dégâts subis",     "Damage taken",    "Alınan hasar") },
        {
            "death.ttk",
            new Entry(
                "Time-to-kill moy.",
                "Avg. time-to-kill",
                "Ort. öldürme süresi"
            )
        },
        { "death.stress",     new Entry("Stress (sigma)",   "Stress (sigma)",  "Stres (sigma)") },

        // ─── Zones de stress (sigma) ───
        { "stress.zone.low",      new Entry("FAIBLE",   "LOW",      "DÜŞÜK") },
        { "stress.zone.flow",     new Entry("FLOW",     "FLOW",     "AKIŞ") },
        { "stress.zone.neutral",  new Entry("NEUTRE",   "NEUTRAL",  "NÖTR") },
        { "stress.zone.high",     new Entry("ÉLEVÉ",    "HIGH",     "YÜKSEK") },
        { "stress.zone.critical", new Entry("CRITIQUE", "CRITICAL", "KRİTİK") },

        // ─── Panneau PDDA Monitor ───
        {
            "pdda.title",
            new Entry("MONITEUR PDDA", "PDDA MONITOR", "PDDA MONİTÖR")
        },
        { "pdda.stress.prefix", new Entry("STRESS",     "STRESS",        "STRES") },
        {
            "pdda.waiting",
            new Entry(
                "En attente du serveur…",
                "Waiting for backend…",
                "Sunucu bekleniyor…"
            )
        },
        { "pdda.acc",         new Entry("Préc",  "Acc",  "İsab") },
        { "pdda.dmg",         new Entry("Dgts",  "Dmg",  "Hsr") },
        { "pdda.ttk",         new Entry("TTK",   "TTK",  "ÖldS") },
        { "pdda.spawn",       new Entry("Spawn", "Spawn", "Spawn") },
        { "pdda.enemies",     new Entry("Ennemis", "Enemies", "Düşman") },
        { "pdda.fronts",      new Entry("Fronts",  "Fronts",  "Yön") },
        { "pdda.qstate",      new Entry("État-Q",  "Q-State", "Q-Durum") },
        { "pdda.diffidx",     new Entry("Diff",    "Diff",    "Zorl") },
        { "pdda.reward",      new Entry("Réc",     "Rew",     "Ödül") },
        { "pdda.action",      new Entry("Act",     "Act",     "Aks") },
        { "pdda.bsigma",      new Entry("B-Sigma", "B-Sigma", "B-Sigma") },
        { "pdda.mode",        new Entry("Mode",    "Mode",    "Mod") },
        { "pdda.calib",       new Entry("CALIB",   "CALIB",   "KALİB") },

        // ─── Overlay debug Sigma (F3) ───
        { "debug.hint",       new Entry("[F3] Debug", "[F3] Debug", "[F3] Debug") },
        { "debug.title",      new Entry("Debug PDDA",   "PDDA Debug",   "PDDA Debug") },
        { "debug.sigma",      new Entry("sigma",        "sigma",        "sigma") },
        { "debug.zone",       new Entry("zone",         "zone",         "bölge") },
        { "debug.action",     new Entry("action",       "action",       "aksiyon") },
        { "debug.reward",     new Entry("récompense",   "reward",       "ödül") },
        { "debug.session",    new Entry("Session",      "Session",      "Oturum") },
        { "debug.acc",        new Entry("préc",         "acc",          "isab") },
        { "debug.shots",      new Entry("tirs",         "shots",        "atış") },
        { "debug.kills",      new Entry("élims",        "kills",        "ölüm") },
        { "debug.ttk",        new Entry("ttk",          "ttk",          "ölds") },
        { "debug.dmg",        new Entry("dégâts subis", "dmg taken",    "hasar") },
        { "debug.surv",       new Entry("survie",       "surv",         "ykalış") },

        // ─── Calibration ───
        { "calib.title",      new Entry("Calibration en cours…",
                                       "Calibration in progress…",
                                       "Kalibrasyon yapılıyor…") },
        {
            "calib.instr1",
            new Entry(
                "Regardez la caméra — le système enregistre votre profil facial.",
                "Look at the camera — the system is recording your facial profile.",
                "Kameraya bakın — sistem yüz profilinizi kaydediyor."
            )
        },
        {
            "calib.instr2",
            new Entry(
                "Ne vous éloignez pas et gardez un éclairage stable.",
                "Stay close and keep stable lighting.",
                "Uzaklaşmayın ve sabit aydınlatma sağlayın."
            )
        },
        {
            "calib.footer",
            new Entry(
                "Le jeu démarrera automatiquement à la fin du compte à rebours.",
                "The game will start automatically when the countdown ends.",
                "Geri sayım bitince oyun otomatik olarak başlayacak."
            )
        },

        // ─── Calibration info panel (in-game) ───
        {
            "calib.panel.title",
            new Entry("MODE CALIBRATION", "CALIBRATION MODE", "KALİBRASYON MODU")
        },
        {
            "calib.panel.body",
            new Entry(
                "Bienvenue ! Le système apprend à vous connaître.\n\n"
                + "Jouez normalement pendant 60 secondes — la difficulté\n"
                + "restera stable pendant cette période, puis s'adaptera\n"
                + "automatiquement à votre style de jeu.",
                "Welcome! The system is learning about you.\n\n"
                + "Play normally for 60 seconds — difficulty will stay\n"
                + "fixed during this period, then automatically adapt\n"
                + "to your playstyle.",
                "Hoş geldiniz! Sistem sizi tanımayı öğreniyor.\n\n"
                + "60 saniye boyunca normal oyna — bu sürede zorluk\n"
                + "sabit kalacak, ardından oyun tarzına göre\n"
                + "otomatik olarak ayarlanacak."
            )
        },
        {
            "calib.panel.ok",
            new Entry("▶  COMPRIS !", "▶  GOT IT!", "▶  ANLADIM!")
        },

        // ─── NASA-TLX ───
        {
            "tlx.title",
            new Entry("Questionnaire d'évaluation", "Evaluation Questionnaire", "Değerlendirme Anketi")
        },
        {
            "tlx.subtitle",
            new Entry(
                "Évaluez la performance du système d'adaptation.",
                "Rate the performance of the adaptive system.",
                "Adaptasyon sisteminin performansını değerlendirin."
            )
        },
        { "tlx.submit", new Entry("Envoyer", "Submit", "Gönder") },
        { "tlx.skip",   new Entry("Passer (ÉCHAP)", "Skip (ESC)", "Geç (ESC)") },
        {
            "tlx.difficulty",
            new Entry("La difficulté était-elle bien calibrée ?", "Was the difficulty well calibrated?", "Zorluk iyi ayarlandı mı?")
        },
        {
            "tlx.emotion_accuracy",
            new Entry("Le système a-t-il bien analysé vos émotions ?", "Did the system correctly analyse your emotions?", "Sistem duygu durumunuzu doğru analiz etti mi?")
        },
        {
            "tlx.behavior_accuracy",
            new Entry("Le système a-t-il bien analysé votre comportement ?", "Did the system correctly analyse your behaviour?", "Sistem oyun davranışınızı doğru analiz etti mi?")
        },
        {
            "tlx.music_effect",
            new Entry("Impact de la musique / sons sur l'expérience", "Impact of music / sound effects on experience", "Müzik / ses efektlerinin deneyime etkisi")
        },
        { "tlx.anchor.low",     new Entry("Faible",     "Low",      "Düşük") },
        { "tlx.anchor.medium",  new Entry("Moyen",      "Medium",   "Orta") },
        { "tlx.anchor.high",    new Entry("Élevé",      "High",     "Yüksek") },
        { "tlx.anchor.no",      new Entry("Non",        "No",       "Hayır") },
        { "tlx.anchor.partial", new Entry("Partiellement", "Partly","Kısmen") },
        { "tlx.anchor.yes",     new Entry("Oui",        "Yes",      "Evet") },
        { "tlx.anchor.easy",    new Entry("Trop facile","Too easy", "Çok kolay") },
        { "tlx.anchor.ideal",   new Entry("Idéal",      "Ideal",    "İdeal") },
        { "tlx.anchor.hard",    new Entry("Trop dur",   "Too hard", "Çok zor") },
        { "tlx.anchor.rarely",  new Entry("Rarement",   "Rarely",   "Çok az") },
        { "tlx.anchor.appropriate", new Entry("Approprié", "Appropriate", "Uygun") },
        { "tlx.anchor.often",   new Entry("Souvent",    "Often",    "Çok sık") },
        {
            "tlx.stress_reflection",
            new Entry("Le système a-t-il bien reflété votre niveau de stress ?", "Did the system correctly reflect your stress level?", "Sistem stres seviyenizi doğru yansıttı mı?")
        },
        {
            "tlx.adaptation_awareness",
            new Entry("Avez-vous perçu les changements de difficulté ?", "Were you aware of the difficulty changes?", "Zorluk değişimlerinin farkında mıydınız?")
        },
        {
            "tlx.best_mode",
            new Entry(
                "Quel mode σ a donné la meilleure expérience ?",
                "Which σ mode gave the best experience?",
                "Hangi σ modu en iyi deneyimi verdi?")
        },
        { "tlx.anchor.mode.camera",    new Entry("Caméra",      "Camera",      "Kamera") },
        { "tlx.anchor.mode.behaviour", new Entry("Comportement", "Behaviour",  "Davranış") },
        { "tlx.anchor.mode.combined",  new Entry("Combiné",     "Combined",    "Kombine") },
    };

    /// <summary>Format multi-arguments d'une clé localisée (string.Format).</summary>
    public static string Format(string key, params object[] args)
    {
        return string.Format(Get(key), args);
    }
}

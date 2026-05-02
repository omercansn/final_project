"""
Yardımcı fonksiyonlar — PDDA durum kontrolü için tek doğruluk kaynağı.

Bu modül, sistemde dağılmış olan ölüm/pencere kontrolü mantığını tek
bir yerde toplar. Önceden aynı eşikler (0.5 ve 4.5) `api_server.py`,
`ql_controller.py`, `ml_controller.py` ve `rule_fuzzy_controller.py`
dosyalarında 4 ayrı yerde kopyalanıyordu — bu da bug riski yaratıyordu.

İki farklı kavram tanımlıdır:

1. **Phantom Window** (survival_time < PHANTOM_WINDOW_THRESHOLD)
   Oyuncu o pencerede neredeyse hiç hayatta değildi (örn. scene
   reload, mort instantanée). Telemetri verisi anlamsız → karar
   verme atlanmalı, mevcut zorluk korunmalı.

2. **Recent Death** (survival_time < RECENT_DEATH_THRESHOLD)
   Oyuncu pencerede öldü ve respawn oldu (5s'lik fenêtre içinde
   çoğunluğu ayakta değil). Sinyal yine de bilgi taşır ama
   zorluğu derhal düşürmek gerekir (acil hafifletme).

Eşikler `config.py`'deki `decision_interval_s = 5.0` baz alınarak
belirlenmiştir; pencere boyutu değişirse buradaki sabitleri de
güncellemek gerekir.
"""

from schemas import TelemetryWindow

# Karar penceresi 5.0s. Bu eşikler oranlı tanımlanmıştır:
#   PHANTOM_WINDOW_THRESHOLD / decision_interval_s ≈ 0.10  (≤ %10 hayatta)
#   RECENT_DEATH_THRESHOLD   / decision_interval_s ≈ 0.90  (≤ %90 hayatta)
PHANTOM_WINDOW_THRESHOLD: float = 0.5
RECENT_DEATH_THRESHOLD: float = 4.5


def is_phantom_window(state: TelemetryWindow) -> bool:
    """
    Pencere boyunca oyuncu fiilen oynamadı mı?

    Bu durumda telemetri verisi (accuracy, damage_taken, ttk)
    anlamsızdır — karar verme atlanmalı, mevcut zorluk korunmalıdır.

    Tipik nedenler:
        - Sahne yeniden yüklenmesi (restart)
        - Karşılaşılma anında ölüm
        - Pencere başında ölüm

    Args:
        state: Karar verilecek telemetri penceresi.

    Returns:
        True ise pencere yok sayılmalı.
    """
    return state.survival_time < PHANTOM_WINDOW_THRESHOLD


def is_recent_death(state: TelemetryWindow) -> bool:
    """
    Oyuncu bu pencerede yakın zamanda öldü/respawn oldu mu?

    Pencerenin tamamı (≥ %90'ı) ayakta geçmemiş demektir. Sinyal
    geçerlidir ama zorluğu derhal hafifletmek (override) gerekir.

    Not: Phantom pencereler de bu koşulu sağlar, bu yüzden
    `is_phantom_window` kontrolü `is_recent_death`'ten önce
    yapılmalıdır.

    Args:
        state: Karar verilecek telemetri penceresi.

    Returns:
        True ise zorluk acilen azaltılmalı.
    """
    return state.survival_time < RECENT_DEATH_THRESHOLD


def is_likely_afk(state: TelemetryWindow) -> bool:
    """
    Oyuncu pencere boyunca pasif/saklanıyor olabilir mi?

    Üç koşul birlikte sağlanmalıdır:
        1. Pencere boyunca ayakta (survival_time >= RECENT_DEATH_THRESHOLD)
           → ölmemiş demek, sadece pasif olabilir
        2. Hiç hasar almamış (damage_taken == 0)
           → düşmanlar saldırı menziline gelememiş veya oyuncu uzakta
        3. Hiç düşman öldürmemiş (time_to_kill == 0)
           → engage etmemiş

    Önceki sürüm sadece (2) ve (3)'ü kontrol ediyordu, bu da yeni
    başlayan oyuncularda **yanlış pozitif** üretiyordu (ilk pencerede
    düşmanlar henüz menzile gelmemiş olabilir + ölmemiş kabul ediliyordu).

    Üçüncü koşul (survival_time tam pencere) eklendiğinde:
        - Ölü/respawn olmuş oyuncu → is_recent_death yakalar (önce)
        - Pencerenin tümünü ayakta geçirip hiç engage olmayan → AFK
        - Yeni oyuncu için api_server.py'deki **calibration** mekanizması
          (ilk 60 saniye kararları « maintain »'de tutar) yedek koruma sağlar.

    Args:
        state: Karar verilecek telemetri penceresi.

    Returns:
        True ise oyuncu büyük ihtimalle AFK/pasif.
    """
    return (
        state.damage_taken == 0.0
        and state.time_to_kill == 0.0
        and state.survival_time >= RECENT_DEATH_THRESHOLD
    )

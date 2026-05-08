AUDIO ASSETS — PDDA FPS
=======================

Bu klasor Unity'nin Resources mekanizmasi ile yuklenir. AudioManager
calisma aninda buradaki dosyalari arar; dosya yoksa o ses sessizce
atlanir, oyun calismaya devam eder.

Desteklenen formatlar: .wav, .ogg (Unity her ikisini de okur).
Dosya adlari ASAGIDAKI listedeki gibi olmalidir (uzantisiz cagrilir).

----------------------------------------------------------
KLASOR YAPISI
----------------------------------------------------------

Resources/Audio/
  Music/
    calm.ogg          <-  Sigma < 0.35  (sakin, ambient, dusuk yogunluk)
    tense.ogg         <-  0.35 - 0.65   (orta yogunluk, ritm artiyor)
    panic.ogg         <-  Sigma > 0.65  (yuksek tempo, agresif)

  SFX/
    shot.wav          <-  Silah atesi (her klikte)
    hit.wav           <-  Mermi dusmana isabet etti
    kill.wav          <-  Dusman olumu (hit-marker kirmizi)
    player_hurt.wav   <-  Oyuncu hasar aldi
    player_death.wav  <-  Oyuncu olumu
    heartbeat.wav     <-  PV <= 25 oldugunda kalp atisi
    jump.wav          <-  Zipladigimda
    ui_click.wav      <-  Menu / pause buton tiklamasi

----------------------------------------------------------
ADAPTIF MUZIK NASIL CALISIR
----------------------------------------------------------

Uc katman ayni anda loop olur ve ayni timeline uzerinde calar.
Stres seviyesi (sigma) degistikce katmanlarin volume degerleri
cross-fade ile gecis yapar:

  sigma <= 0.35   -> calm: 1.0   tense: 0.0   panic: 0.0
  sigma == 0.50   -> calm: 0.0   tense: 1.0   panic: 0.0
  sigma >= 0.65   -> calm: 0.0   tense: 0.0   panic: 1.0

Idealde uc katmani ayni BPM'de besteleyin/secin ki gecisler
musical olsun. (Free kaynaklar: incompetech.com, pixabay.com,
freesound.org, kenney.nl/assets/music-loop-bundle)

----------------------------------------------------------
SFX ICIN ONERILER
----------------------------------------------------------

- kenney.nl/assets/sci-fi-sounds   (UI + silah + impact)
- kenney.nl/assets/impact-sounds   (hit / kill)
- freesound.org                     (genel SFX)
- pixabay.com/sound-effects/        (lisans gerektirmez)

Sesler genelde 0.5 - 2 sn olmali, normalize edilmeli (-3 dB civari).

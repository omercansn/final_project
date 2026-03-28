# PDDA FPS Arena Yol Haritasi

## Proje Sinirlari
Bu yol haritasi, Sistem Cokusu / Antivirus temasina bagli kalir.
Gorsel stil (Tron/Siber Ag) korunur ancak bu planda oncelik altyapidir.
Dis model kullanmadan Unity temel objeleriyle ilerlenir.

## Faz 1 - Altyapi Stabilizasyonu (Tamamlanana Kadar UI/Gorsel Ertele)
Hedef: Oyun dongusunu teknik olarak ayaga kaldirmak.

- Arena + NavMesh + temel kamera akisi sabitlenir.
- Spawn parametreleri (spawn_interval, max_active_enemies) runtime degisebilir hale getirilir.
- Unity tarafinda olculen temel metrikler tek bir telemetri akisina baglanir.
- Python PDDA API karar dondurur ve Unity bu karari uygular.

Bitis kriteri:
- Unity -> Python -> karar -> Unity uygulama zinciri en az 10 ardışik pencere boyunca hatasiz calisir.
- Log dosyasinda API kaynakli satirlar duzenli artar.

## Faz 2 - Gercek Oyun Verisi Entegrasyonu
Hedef: Fake telemetry kaldirilip tamamen gercek oyun verisine gecmek.

- Atis/isabet sayaci ile accuracy hesaplanir.
- Alinan hasar pencere bazli toplanir.
- Dusman oldurme surelerinden pencere ortalama TTK uretilir.
- Pencere sonu reset/rolling mekanizmasi standartlastirilir.

Bitis kriteri:
- PDDA state alanlari oyundaki davranisa gore degisir.
- Logdaki degerler test verisi degil, oynanisa bagli dinamik degerler olur.

## Faz 3 - Baseline PDDA Iyilestirme
Hedef: Kural/fuzzy motorunu kontrollu sekilde iyilestirmek.

- Karar limitleri ve yumusatma (ani sicrama engeli) ayarlanir.
- Zorluk degisimi oyuncuya adil ve hissedilir ama rahatsiz etmeyen seviyeye getirilir.
- Karar frekansi (5-10 sn) ve parametre etkisi kalibre edilir.

Bitis kriteri:
- Oynanista belirgin dalgalanma var ama kirici zorluk sicrama yok.
- Ayri testlerde benzer girdilere benzer kararlar uretilir.

## Faz 4 - Ogrenmeye Hazir Veri Boru Hatti
Hedef: Sonradan ogrenme icin temiz veri seti olusturmak.

- JSONL kayit semasi final hale getirilir.
- Session/level etiketleri eklenir.
- Veri temizleme ve export adimi tanimlanir.

Bitis kriteri:
- Offline egitim icin yeterli kalite ve formatta veri cikisi alinabilir.

## Faz 5 - Kamera Tabanli Duygu Analizi (Sonra)
Hedef: Multimodal PDDA katmanina gecmek.

- Webcam tarafinda valence/arousal veya sinif tabanli duygu cikisi uretilir.
- Gamer Face etkisi icin dead-zone filtresi uygulanir.
- Telemetri + duygu birlestirme stratejisi devreye alinir.

Bitis kriteri:
- Duygu sinyali tek basina degil, oyun metrikleriyle birlikte karar mekanizmasina girer.
- Yanlis pozitifleri azaltan dead-zone davranisi testte gozlenir.

## Faz 6 - Ogrenme Katmani (Q-Learning/RL)
Hedef: Baseline karar motorunu ogrenebilir modele evirmek.

- Baslangicta offline egitim yapilir.
- Model once karar onerisi verir, sonra kontrollu sekilde aktif karara gecilir.
- Guvenlik sinirlari (minimum/maximum degisim) korunur.

Bitis kriteri:
- Ogrenme katmani aktif oldugunda sistem stabil kalir.
- Baseline ile karsilastirmada en az bir metrikte iyilesme gorulur.

## Gunluk Calisma Sirasi (Pratik)
1. API acik mi kontrol et.
2. Unity Play modunda telemetri akisini dogrula.
3. Loglardan karar zincirini kontrol et.
4. Sadece bir parametreyi kalibre et (dagilmamak icin).
5. Degisikligi kisa not olarak rapor dokumanina isle.

## Not
Bu planin ana ilkesi: Once calisan ve olculebilir altyapi, sonra duygu analizi ve ogrenme.

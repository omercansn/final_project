# 2. Ara Rapor Uyum Plani

Bu dosya, resmi 2. ara rapor isterlerini projedeki mevcut durumla eslestirir.

## Resmi Isterler (Zorunlu)
1. Tasarim asamasinda goz onunde bulundurulan gercekci kisitlar ve kosullar
2. Kavramsal tasarim (mockup/wireframe/storyboard vb.)
3. Teknik tasarim (UML, akis semasi vb.)
4. Maliyet analizi (ekonomik + CPU/GPU/zaman/bellek gibi teknik kaynaklar)
5. (Varsa) ilk ciktilar

## Mevcut Durum ve Aksiyonlar

### 1) Gercekci kisitlar ve kosullar
Durum: Baslandi ve rapora eklendi.
- Dosya: Documentation_FinalProject/second_report.tex
- Bolum: Exigences, Contraintes et Conditions Reelles

Kapanis kriteri:
- Ekonomi, olceklenebilirlik, etik, performans, guvenlik, sosyal boyut acikca yer almali.

### 2) Kavramsal tasarim
Durum: Hazirlanacak.

Yapilacaklar:
- Oyun dongusu (arena/wave/survive) akisi
- PDDA kapali dongu mantigi (Telemetry -> Controller -> AI Director)
- Theme baglantisi: Sistem Cokusu / Antivirus baglaminda konsept anlatimi

Kapanis kriteri:
- En az 1 diyagram + 1 aciklayici metin

### 3) Teknik tasarim
Durum: Hazirlanacak.

Yapilacaklar:
- Unity tarafi script katmanlari
- Python tarafi API ve karar motoru katmanlari
- Veri sozlesmesi (request/response JSON)
- UML veya bileşen diyagrami + veri akis semasi

Kapanis kriteri:
- Mimari net, modul bagimliliklari acik, veri akisi takip edilebilir.

### 4) Maliyet analizi
Durum: Hazirlanacak.

Yapilacaklar:
- Ekonomik maliyet: yazilim/araclar (varsa)
- Hesaplama maliyeti: CPU/GPU, karar frekansi, bellek
- Gelistirme maliyeti: modul bazli efor tahmini

Kapanis kriteri:
- Tablo formatinda olculebilir ve acik bir maliyet bolumu.

### 5) Ilk ciktilar
Durum: Mevcut.

Mevcut ciktilar:
- Arena + NavMesh + neon ortam kurulumu
- Unity <-> Python PDDA API entegrasyonu
- JSONL log kaydi

Kanit dosyalari:
- DDA_Model/logs/pdda_windows.jsonl
- Unity sahne ekran goruntuleri (eklencek)

Kapanis kriteri:
- Ciktilar ekran goruntusu/log ile dogrulanmis olmali.

## Onerilen Teslim Sirası
1. Kavramsal tasarim bolumunu yaz ve diyagram ekle
2. Teknik tasarimi UML/akis ile tamamla
3. Maliyet analiz tablosunu doldur
4. Ilk ciktilari ekran goruntusu + kisa yorumla ekle
5. Son okuma: ister-madde checklistine gore capraz kontrol

## Son Kontrol Checklist
- [ ] 1. madde tam
- [ ] 2. madde tam
- [ ] 3. madde tam
- [ ] 4. madde tam
- [ ] 5. madde tam
- [ ] Tum bolumler theme ile tutarli
- [ ] Dosya adlari ve gorsel referanslari dogru

# PDDA Projesi — Değişiklik Özeti ve Çalıştırma Kılavuzu

**Tarih:** 23 Nisan 2026  
**Proje:** FPS Arena — Dinamik Zorluk Ayarlaması (DDA)

---

## 1. Yapılan Değişiklikler

### Yeni Eklenen Dosyalar

| Dosya | Faz | Açıklama |
|-------|-----|----------|
| `ml_controller.py` | Phase 2 | RandomForest modeli ile tahmin yapan kontrolcü |
| `ql_controller.py` | Phase 3 | Q-Learning tabulaire kontrolcü (15 durum x 3 aksiyon) |
| `train_qlearning.py` | Phase 3 | Q-table'ı JSONL loglarından offline eğiten script |
| `emotion_analyzer.py` | Phase 3+ | OpenCV + MediaPipe ile webcam'den yüz ifadesi analizi |
| `models/dda_model.pkl` | Phase 2 | Eğitilmiş RandomForest modeli (4.3 MB) |
| `models/q_table.json` | Phase 3 | Eğitilmiş Q-table |

### Güncellenen Dosyalar

| Dosya | Ne Değişti |
|-------|------------|
| `train_offline.py` | Tamamen yeniden yazıldı: 10 boyutlu feature engineering + RF/XGBoost eğitimi + k-fold CV |
| `api_server.py` | 3 kontrolcü desteği (`rule` / `ml` / `ql` / `auto`) + opsiyonel kamera entegrasyonu |
| `requirements.txt` | Yeni bağımlılıklar: `xgboost`, `joblib`, `opencv-python`, `mediapipe` |

---

## 2. Sistem Mimarisi

```
  Unity (C#)                              Python (FastAPI)
 +-----------------+     HTTP POST       +---------------------------+
 | PddaApiClient   | -----------------> | api_server.py             |
 | Telemetry       |     /decide         |                           |
 | Collector       | <----------------- | PDDA_CONTROLLER = ?       |
 +-----------------+     JSON response   |                           |
                                         |  +------+ +----+ +----+  |
                                         |  | rule | | ml | | ql |  |
                                         |  |  v2  | | RF | | QL |  |
                                         |  +------+ +----+ +----+  |
                                         |          |               |
                                         |    PDDAConfig (sinirlar) |
                                         |    DataLogger  (JSONL)   |
                                         |                           |
                                         |  [opsiyonel]              |
                                         |  EmotionAnalyzer (kamera) |
                                         +---------------------------+
```

### Kontrolcü Karşılaştırması

| Faz | Kontrolcü | Yöntem | Avantajı |
|-----|-----------|--------|----------|
| Phase 1 | `rule_fuzzy_v2` | Kural tabanlı sigma stress skoru | Basit, anlaşılır, baseline |
| Phase 2 | `ml_randomforest` | RandomForest (Teacher-Student) | Kural sistemini öğrenir, genelleştirir |
| Phase 3 | `ql_tabular` | Q-Learning (ödül fonksiyonuyla) | Kendi deneyiminden öğrenir, flow zone optimize eder |
| Phase 3+ | Kamera | OpenCV + MediaPipe valence skoru | Oyuncunun gerçek duygusunu ölçer |

---

## 3. Çalıştırma Talimatları

### Adım 1 — Bağımlılıkları Kur (ilk seferde)

```powershell
cd "c:\Users\ASUS\Desktop\les notes de la classe 4\final_project\DDA_Model"
pip install -r requirements.txt
```

### Adım 2 — Modelleri Eğit (ilk seferde veya yeni veri topladıktan sonra)

```powershell
# Phase 2: RandomForest modeli egit
python train_offline.py

# Phase 3: Q-Learning tablosunu egit
python train_qlearning.py --episodes 30
```

### Adım 3 — API Sunucusunu Başlat (Unity'den önce)

```powershell
# Otomatik secim (q_table varsa QL, yoksa ML, yoksa Rule)
python -m uvicorn api_server:app --host 127.0.0.1 --port 8000

# Belirli bir kontrolcuyu zorlamak icin:
$env:PDDA_CONTROLLER='rule'; python -m uvicorn api_server:app --host 127.0.0.1 --port 8000
$env:PDDA_CONTROLLER='ml';   python -m uvicorn api_server:app --host 127.0.0.1 --port 8000
$env:PDDA_CONTROLLER='ql';   python -m uvicorn api_server:app --host 127.0.0.1 --port 8000

# Kamera (duygu analizi) ile birlikte:
$env:PDDA_EMOTION='on'; python -m uvicorn api_server:app --host 127.0.0.1 --port 8000
```

### Adım 4 — Unity Oyununu Aç

- Unity Editor'da Play'e bas
- Oyun otomatik olarak `http://127.0.0.1:8000/decide` adresine 5 saniyede bir istek atar
- Terminalde hangi kontrolcünün aktif olduğunu görürsün

### Adım 5 — Kamerayı Test Et (opsiyonel)

```powershell
python emotion_analyzer.py
# Konsolda valence [0-1] degerlerini gorursun, Ctrl+C ile kapat
```

---

## 4. Test Sonuçları

### RandomForest (Phase 2)

- Veri: 791 pencere, 10 boyutlu feature vektörü
- Yöntem: 5-fold cross validation
- Sonuç: **MAE = 0.1122** (çok düşük hata)

### Q-Learning (Phase 3)

- Veri: 792 geçiş, 30 episod eğitim
- Öğrenilen politika:

| Stres Seviyesi | Kolay Oyunda | Orta Oyunda | Zor Oyunda |
|:-:|:-:|:-:|:-:|
| Çok düşük (rahat) | Zorlaştır | Zorlaştır | Zorlaştır |
| Düşük | Kolaylaştır | Koru | Koru |
| Nötr | Kolaylaştır | Kolaylaştır | Kolaylaştır |
| Yüksek | Kolaylaştır | Zorlaştır | Kolaylaştır |
| Kritik | Kolaylaştır | Kolaylaştır | Kolaylaştır |

---

## 5. Klasör Yapısı

```
DDA_Model/
├── api_server.py              <- API sunucusu (3 kontrolcu + kamera)
├── api_contract.py            <- Pydantic modelleri
├── config.py                  <- PDDAConfig sinirlar
├── data_logger.py             <- JSONL logger
├── schemas.py                 <- TelemetryWindow, DifficultyParams
├── rule_fuzzy_controller.py   <- Phase 1: Kural tabanli
├── ml_controller.py           <- Phase 2: RandomForest (YENI)
├── ql_controller.py           <- Phase 3: Q-Learning (YENI)
├── emotion_analyzer.py        <- Phase 3+: Kamera (YENI)
├── train_offline.py           <- RF/XGBoost egitim (YENIDEN YAZILDI)
├── train_qlearning.py         <- Q-Learning egitim (YENI)
├── smoke_test.py              <- Eski test scripti
├── requirements.txt           <- Bagimliliklar (GUNCELLENDI)
├── WALKTHROUGH.md             <- Bu dosya
├── models/
│   ├── dda_model.pkl          <- Egitilmis RandomForest (4.3 MB)
│   └── q_table.json           <- Egitilmis Q-table
└── logs/
    └── pdda_windows.jsonl     <- 792 pencere (~280 KB)
```

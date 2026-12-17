# HOI4 Mechanics Reference — General Inspiration Notes

**Date:** 2026-12-17  
**Source:** HOI4 (Clausewitz engine) plain-text script files  
**Purpose:** High-level mechanic concepts only — **NO HOI4-specific names, numeric values, focus IDs, wargoal types, or text copied.** All content for Rogue World will be original (formulas, names, numbers, assets).

> ⚠️ **GENEL MEKANİK İLHAM NOTU — İÇERİK KOPYALANMAZ**  
> Bu belge sadece HOI4'ün *genel mekanik fikirlerini* (ör. "wargoal justification maliyeti vardır", "doktrin milestone'ları taktik açar") özetler.  
> Rogue World için: **tüm isimler, rakamlar, formüller, odak ağacı içeriği, wargoal tipleri, ideoloji adları, görev isimleri ORJİNALDİR.**  
> Görseller Blender'da üretiliyor; HOI4 asset/veri dosyası (province bitmap, definition.csv, state tanımları) **yayın öncesi orijinal veriyle değiştirilecek.**

---

## 📂 Mekanik Kategorileri (Yüksek Seviye)

| Kategori | Genel Konsept | Rogue World'da Durumu |
|---|---|---|
| **Temel Tanımlar** | Tüm sayısal balans değerleri tek dosyada (defines) | Kendi `formulas.json` / `balance.yaml` yapısı var |
| **Diplomasi** | İlişki/opinion, güven, ateşkes, dünya gerginliği, savaş gerekçesi (wargoal), barış konferansı (teklif/pazarlık) | `DiplomacySystem` + `CasusBelliSystem` var; **barış konferansı YOK** |
| **İdeoloji** | 4 ana ideoloji, her biri farklı diplomatik kural/çarpana sahip | Kendi ideoloji/sistem tasarımı yapılacak |
| **Teknoloji** | Ağaç yapısı, yıl-önce cezası, lisans üretimi, ittifak paylaşımı, breakthrough (raslantısal ilerleme) | `TechnologySystem` var; **lisans/paylaşım/breakthrough KISMEN** |
| **Ulusal Odak** | Grid tabanlı ağaç, önkoşul (AND) / karşılıklı dışlama (XOR), tamamlama ödülü (XP, bina, tech bonus, fikir, kural) | `FocusSystem` var; **XOR dallanma, ai_will_do dinamik ağırlık, ödül çeşitliliği EKSİK** |
| **Doktrin** | 4 ana doktrin × 4 track × 4 milestone = 64 milestone; milestone taktik/istatistik bonusu verir | **TAMAMEN YOK** |
| **İstihbarat** | Ajans seviyesi → operatif slotu; 7 görev tipi; intel network (büyüme/çürüme/komşu yayılma); kriptografi/aktif şifre kırması; 6 dinamik intel kaynağı | `EspionageSystem` var; **ajans upgrade, network dinamikleri, kripto, 7 görev tipi EKSİK** |
| **Askerî/Combat** | Bölük tasarımcısı (slot grid), combat width, zar tabanlı hasar, zırh delme eşikleri, lojistik/attrition, XP/komuta hiyerarşisi | `ArmySystem`/`Division` var; **combat width, piercing, supply/attrition detayları KISMEN** |
| **Direniş/İşgal** | Direniş hedefi (VP/istikrar/claim/compliance), compliance büyüme, garnizon baskın ihtiyacı, işbirliği→compliance | `OccupationSystem` + `ResistanceSystem` var; **formül detayları KISMEN** |
| **Ekonomi/Üretim** | Fabrika tipleri (sivil/askeri/liman), inşaat verimliliği, kaynak/konvoy, ekipman varyant/upgrade | `BuildingSystem`/`Production` var; **detaylar KISMEN** |
| **Hava/Deniz** | Görev tipleri (hava hakimiyeti, CAS, stratejik bombalama, deniz bombalama, paradrop, konvoy koruma), carrier sortie, deniz hakimiyeti | **YOK** (harita katmanı desteklemiyorsa) |

---

## 🎯 ROGUE WORLD ENTEGRASYON HARİTASI

| Mevcut Sistem | HOI4 Karşılığı | Eksik / Yapılacaklar |
|---|---|---|
| `DiplomacySystem.cs` | İlişkiler, gerginlik, wargoal justification | Barış konferansı teklif/pazarlık sistemi **YOK** |
| `CasusBelliSystem.cs` | Savaş gerekçesi, tehdit üretimi | Wargoal tipleri (toprak alma, kukla, serbest bırakma, tam ilhak, hükümet değiştirme) **YOK** |
| `EspionageSystem.cs` | Temel operatif/görev | Ajans seviyesi/slot, intel network büyüme/çürüme/komşu yayılma, kriptografi, 7 görev tipi **EKSİK** |
| `FocusSystem.cs` + `FocusPanel.cs` | Grid ağaç, önkoşul, ödül | Karşılıklı dışlama (XOR), dinamik AI ağırlığı, ödül çeşitliliği (bina/tech bonus/doktrin indirimi/fikir/kural) **EKSİK** |
| `TechnologySystem.cs` | Tech tree, araştırma slotu | Lisans üretimi, ittifak tech paylaşımı, breakthrough, yıl-önce cezası formülü **EKSİK** |
| `OccupationSystem.cs` + `ResistanceSystem.cs` | İşgal yasası, direniş | Compliance büyüme/çürüme, garnizon baskın formülü, işbirliği etkisi **EKSİK** |
| — | Doktrin sistemi | **TAMAMEN YOK** — 4 ana doktrin × domain (kara/hava/deniz), track/milestone, taktik açma |
| — | Barış konferansı | **TAMAMEN YOK** — savaş skoru, teklif maliyeti, contest/refund, timed effect (askerîsiz bölge, tazminat, kaynak hakkı) |
| — | Hava/Deniz görev sistemleri | **YOK** — map v6 province tabanlıysa opsiyonel |

---

## 🔑 GENEL MEKANİK FİKİRLERİ (Sayısız, İsimler)

### Diplomasi Çerçevesi
- **İki taraflı ilişkiler:** Opinion (-/+) ve Trust (-/+) ayrı skorlar
- **Ateşkes süresi:** Savaş sonrası belirli gün yeniden savaş ilanı engeli
- **Dünya gerginliği:** Küresel 0-100 ölçek; eylemlerin maliyetini/izin verilenlerini etkiler
- **Savaş gerekçesi (wargoal):** PP/gün maliyeti, major'a karşı indirim, gerginlik etkisi, süre limiti
- **Barış konferansı:** Kazananlar savaş skoru ile teklif verir;争夺 (contested) teklifler maliyet artırır; zamanlı efektler (askerîsiz bölge, tazminat, kaynak hakkı, endüstri demontajı)

### Teknoloji Sistemi
- **Kategori bazlı ağaç:** Önkoşul (OR/AND), yıl-önce cezası (ör. 2^yıl_farkı çarpanı)
- **Lisans üretimi:** Başka ülkenin ekipmanını sivil fabrika zamanı karşılığında üretme; tech bonusu verir
- **İttifak paylaşımı:** İttifak arkadaşı teksipli ise anında araştırma bonusu (plafonlu)
- **Breakthrough:** Araştırma sırasında raslantısal büyük ilerleme şansı

### Ulusal Odak / Politik Ağaç
- **Grid konumlu düğümler:** x,y koordinatları, maliyet (odak puanı), simge
- **Önkoşul (prerequisite):** Birden fazla olabilir (AND mantığı)
- **Karşılıklı dışlama (mutually_exclusive):** İki yol birbirini engeller (XOR) — stratejik seçim
- **Bypass:** Koşul sağlanırsa (ör. tech sahip) odak atlanır
- **Tamamlama ödülü:** XP, PP, araştırma slotu, tech bonus (hız/ahead reduction), doktrin indirimi, ulusal ruh (fikir), bina inşaat, kural değişikliği, değişken set/artır (milestone takibi için)
- **AI ağırlığı:** `ai_will_do` bloğu; tarih/ideoloji/komşu/ülke tagına göre dinamik çarpanlar

### Doktrin / Askerî Teori
- **Ana doktrin seçimi:** XP maliyeti, domain (kara/hava/deniz), 4 track
- **Track'ler:** Örn. Piyade, Destek, Zırhlı, Operasyon
- **Milestone (4 per track):** Her biri stat bonusu + taktik açar
- **Taktik:** Savaşta general/field marshal tarafından seçilen durum bazlı bonus (ör. blitz, elastic defense, overwhelming fire)
- **Değişken takibi:** Her milestone bir variable set eder (UI progress, AI karar, sonraki bonus kilidi)

### İstihbarat / Operatifler
- **Ajans:** Kurma/upgrade gün/sivil fabrika maliyeti; seviye → operatif slotu
- **Operatif:** Ajansadan işe alma; 7 görev tipi; detection riski; XP kazanır
- **Görev tipleri:** Ağ kur (gizli/gürültülü), karşı-istihbarat, ideoloji kaydırma, propaganda (istikrar/savaş desteği düşür), direniş bastırma, ticaret etkisi, diplomatik baskı
- **İntel Network:** Güç (0-100), hedef (counter-intelligence'e bağlı), komşu yayılma (azalan), millî kapsama (kontrol/çekirdek/VP ağırlıklı)
- **Kriptografi:** Baz seviye + upgrade başına artış; aktif şifre kırma bonusu (süreli, progress sıfırlar)
- **Dinamik intel kaynakları:** Olay, kara/hava/deniz savaş, hava keşfi, ele geçirilen operatif → günlük decay/aggregation formülü

### Askerî / Combat
- **Bölük tasarımcısı:** Regiment (5×5 grid) + Support (1×5) + Regimental support (per regiment satırı); slot açma maliyeti (XP/PP)
- **Combat width:** Kendi width × engagement factor (ör. 2.0) kadar düşman width ile çatışır; çok yönlü saldırı cezası
- **Zar tabanlı hasar:** Strength/Org için ayrı zar boyutu; zırh üstünlüğünde ekstra zar
- **Zırh delme (piercing):** Bizim piercing / onların zırh oranı → eşik tablosundan hasar katsayısı (1.0, 0.8, 0.65, 0.5)
- **Org hareket kaybı:** Saat başı sabit + infrastructure ile azaltma; 0 org'da hız cezası
- **Lojistik:** Grace period (saat), tam kesintide org tavanı, attrition (org/ekipman), güvenilirlik modifiyeleri
- **Deneyim/XP:** Birim/savaş/ülke/lider XP; eğitim seviyesi; lend-lease/expeditionary çarpanları
- **Komuta hiyerarşisi:** Corps commander (bölüm limiti) → Field marshal (ordu limiti); trait XP eşiği

### Direniş / İşgal
- **Direniş hedefi:** Baz + VP/istikrar/claim/compliance/barış/çıkmaziyet/ exile legitimacy modifiyeleri; alt taban (non-compliance için)
- **Büyüme/Çürüme:** Baz oran + claim/komşu yayılma (bir kez) modifiyeleri; claim'de çürüme artar
- **Compliance:** Baz büyüme + barış/claim bonusu; max compliance'da çürüme dengeleyici; exil legitimacy çürüme artırır
- **Garnizon:** Baskın ihtiyacı = direniş × katsayı (alt/üst tavanlı); verimlilik = (1 - manpower_eksikliği^2) × (1 - ekipman_eksikliği^3)
- **İşbirliği:** Her % işbirliği → teslim limitini azaltır; teslimde compliance'a dönüşür

---

## 📝 UYGULAMA ÖNCELİK SIRASI (Öneri)

| Aşama | Sistem | Neden |
|---|---|---|
| **1** | **Barış Konferansı Sistemi** | Savaş sonucu mekanizması; mevcut `Diplomacy`/`CasusBelli`/`ProvinceManager`/`WarSystem` altyapısı hazır; test kolay (`--peace-conference-test`) |
| **2** | **Doktrin Sistemi** | Askerî derinlik; `ArmySystem`/`Division` genişletmesiyle entegre |
| **3** | **Tam İstihbarat Sistemi** | `EspionageSystem`/`RecognitionSystem` genişletmesi; 7 görev, network dinamikleri, kripto |
| **4** | **Ulusal Odak Genişletme** | XOR dallanma, dinamik AI, ödül çeşitliliği; `FocusSystem` üzerine inşa |
| **5** | **Lisans/Tech Paylaşımı/Breakthrough** | `TechnologySystem` genişletmesi |
| **6** | **Direniş/İşgal Formül Derinleştirme** | `OccupationSystem`/`ResistanceSystem` formül tamamlama |

---

## 💾 SAVE/LOAD VE DETERMİNİZM GEREKSİNİMLERİ

Yeni her sistem için:
- **DTO** in `SaveSystem.cs` (ör. `PeaceConferenceSaveData`, `DoctrineSaveData`, `IntelligenceSaveData`, `OperativeSaveData`, `IntelNetworkSaveData`)
- **Reset** in `GameManager.ResetForNewGame()`
- **Özet** in `SaveLoadTest.BuildSummaryCore()` (kayıt sayısı hash'e katkı)
- **Deterministic RNG:** Sadece `DeterministicRNG` (xorshift64*); `new Random()` **YASAK**
- **Collection Cap:** List/Array serialization boyutu sınırlı (testlerde collection cap test var)

---

## 🧪 TEST PLANI ŞABLONU

Her yeni sistem için headless test flag:
```
--<system>-test [--scenario=modern_world|historical_1936]
```
Kriterler:
1. Sistem başlatılır, veri yüklenir, log doğrulaması
2. Belirli senaryo çalıştırılır (ör. savaş → barış konferansı → save → load → A==B)
3. `--save-load-test` ile birlikte A==B determinizm PASS
4. Collection cap / memory soak / balance testlerle uyumlu

---

## 🗺️ M59 HARİTA VERİSİ DEĞİŞİM PLANI (Ayrı Belge)

Bkz: `docs/design/original_map_data.md` — Orijinal province/harita verisi için 2-3 seçenek (procedural, Natural Earth tabanlı, elle çizim), iş yükü, kod değişikliği, öneri.

---

**Son Not:** Bu belge sadece *genel mekanik ilham* içindir. Rogue World'un kendi formülleri, isimleri, dengeleri, görselleri (Blender), odak ağaçları, wargoal tipleri, ideoloji kuralları, doktrin adları, görev isimleri **tamamen orijinal** olacaktır.
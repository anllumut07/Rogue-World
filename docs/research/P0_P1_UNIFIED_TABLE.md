# Unified P0/P1 Findings Table (Categories 01-03)

**Tarih:** 2026-12-09  
**Kaynak:** 01_harita.md, 02_insaat_altyapi.md, 03_ekonomi_ticaret.md

---

## Birleşik P0/P1 Bulgu Listesi

| # | Kategori | Bulgu | Tür | Efor | Risk | Önerilen Sıra | Açıklama |
|---|----------|-------|-----|------|------|---------------|----------|
| **1** | 01 Harita | **P0-1: Shader uniform boyut uyuşmazlığı (YANLIŞ ALARM)** | — | — | — | — | Runtime `set_shader_parameter` ile override ediliyor; düzeltme gerekmez |
| **2** | 01 Harita | **P0-2: CPU/GPU world_size mismatch (DOĞRULANDI)** | YARIM ÖZELLİK | S | Düşük | 1 | GPU default=85.2, CPU=108.0; runtime override çalışıyor, görsel test 6/6 PASS. Shader default'ları güncelleme opsiyonel temizlik. |
| **3** | 01 Harita | **Province ID CPU→GPU decode tutarsızlığı riski** | — | — | — | — | Kod seviyesinde doğrulandı: her ikisi de `R*255 + G*255*256`; max ID 65535 > 4608. Sorun yok. |
| **4** | 02 İnşaat | **Altyapı (Infrastructure) binası etkisiz — TODO M7** | YARIM ÖZELLİK | M | Düşük | 2 | `EconomySystem.cs:298` — inşaat yapılır ama slot/supply/hız etkisi yok. C1 planı: InfrastructureLevel alanı, FactoryW bonusu, Supply entegrasyonu, motorized hız bonusu. |
| **5** | 02 İnşaat | **İl bazında bina slotı limiti yok** | TASARIM FARKI | L | Orta | 6 (P2) | Merkezi fabrika modeli; coğrafya stratejisi yok. C2: `MaxFactories = 6 + InfrastructureLevel`, UI il seçici, AI priority. P2 olarak sınıflandırıldı. |
| **6** | 02 İnşaat | **Altyapı/Supply etkisi yok** | YARIM ÖZELLİK | M | Orta | 3 | SupplyNetworkManager var ama Infrastructure bağlı değil. C1/C3/C5 ile birleştirilebilir. |
| **7** | 02 İnşaat | **Construction Efficiency (inşaat verimliliği) InfrastructureLevel etkisi yok** | YARIM ÖZELLİK | S | Düşük | 4 | `EconomySystem.cs:179` `constructionMult` var, InfrastructureLevel okunmuyor. C3: InfrastructureLevel çarpanı ekle. |
| **8** | 03 Ekonomi | **Bütçe sistemi (Gelir/Gider/Borç) yok** | YARIM ÖZELLİK | L | Yüksek | 5 (Post-v1.0) | PP sadece siyasi para; Gold/₺ ekonomik para yok. Vergi, orduları/inşaat/bakım giderleri, borçlanma (bond/faiz) hesaplanmıyor. E1. |
| **9** | 03 Ekonomi | **Enflasyon mekanizması inaktif** | YARIM ÖZELLİK | M | Orta | 6 | `CountryData.InflationRate = 2` veri alanı var ama `DailyTick`'te hiç kullanılmıyor. E2: tick'e bağla (para arzı - reel GSYİH büyümesi). |
| **10** | 03 Ekonomi | **Dünya Piyasa Fiyatı (World Market Price) yok** | YARIM ÖZELLİK | M | Orta | 7 | 6 kaynak için global arz/talep dengesi yok; ithalat fiyatı sadece yerel açığa bağlı. E3: basit arz/talep fiyat güncellemesi. |
| **11** | 03 Ekonomi | **Vergi türleri ve borçlanma yok** | YARIM ÖZELLİK | M | Orta | 8 (E1 ile) | Income/Land/Consumption/Tariff vergi yok; Bond (faizli borç) yok. E5/E6. |
| **12** | 03 Ekonomi | **Market Access (Vic3 Railway/Port) yok** | TASARIM FARKI | L | Yüksek | 9 (P2) | Ticaret mesafe/altyapıdan bağımsız. Railway/Port binaları + MarketAccess (0-1) alanı. E4/C4. |
| **13** | 03 Ekonomi | **Diplomatik ticaret anlaşmaları (manuel) yok** | YARIM ÖZELLİK | M | Düşük | 10 | Sadece otomatik (stok threshold). Manuel/diplomatik katman: `ProposeTradeDeal`. E7. |

---

## Öncelikli Uygulama Sırası (Tavsiye)

| Sıra | Bulgu | Kategori | Öncelik | Efor | Risk | Not |
|------|-------|----------|---------|------|------|-----|
| **1** | Shader default temizliği (opsiyonel) | 01 | P2 | S | Düşük | Editor preview için; runtime çalışıyor |
| **2** | **Altyapı binası işlevsel hale getir (C1)** | 02 | **P1** | **M** | **Düşük** | **En yüksek ROI** — oyuncu aldatılmaz, M7 ile birleşir |
| **3** | **Altyapı/Supply entegrasyonu** | 02 | **P1** | **M** | **Orta** | C1 sonrası; SupplyNetworkManager'a bonus |
| **4** | **Construction Efficiency InfrastructureLevel çarpanı (C3)** | 02 | **P1** | **S** | **Düşük** | Kodda yer var (`constructionMult`), sadece okuma ekle |
| **5** | **Enflasyonu aktif et (E2)** | 03 | **P1** | **M** | **Orta** | InflationRate zaten var; DailyTick'te formül ekle |
| **6** | **Dünya Piyasa Fiyatı (E3)** | 03 | **P1** | **M** | **Orta** | 6 kaynak için basit arz/talep; ImportPrice formülü genişlet |
| **7** | **Diplomatik ticaret anlaşmaları (E7)** | 03 | **P1** | **M** | **Düşük** | Mevcut otomatik sistem üzerine; DiplomacySystem entegrasyonu |
| **8** | **Bütçe sistemi (E1)** | 03 | **P1** | **L** | **Yüksek** | Post-v1.0 (Milestone 65+); PP vs Gold ayrımı |
| **9** | **İl bazlı slot limiti (C2)** | 02 | **P2** | **L** | **Orta** | Tasarım farkı; M7 ile birleştirilebilir |
| **10** | **Market Access / Railway/Port (E4/C4)** | 02/03 | **P2** | **L** | **Yüksek** | Vic3 derinliği; yeni bina tipleri, UI, AI |
| **11** | **Vergi/Borç (E5/E6)** | 03 | **P2** | **M** | **Orta** | E1 bütçe sisteminin parçası |
| **12** | **Synthetic/Nuclear binaları (C7)** | 02 | **P2** | **M** | **Düşük** | HoI4 parvazını tamamlar; BuildType enum genişletme |
| **13** | **Konvoy/denizaltı detaylandırma (E9)** | 03 | **P2** | **M** | **Orta** | M43.x genişletmesi; modüller, eskort gemisi |

---

## Notlar

1. **P0 bulgu YOK** — Kategoriler 01-03'te çökme/veri kaybı/save-load bozulması/oyun oynanamaz kılan hata bulunamadı.
2. **P1 bulgular (7 adet):** Oynanışı belirgin bozan yarım kalmış özellikler. Bunlar Milestone 7-8 (M7: Supply/Logistics, M8: Economy Depth) kapsamında yapılmalı.
3. **P2 bulgular (6 adet):** Tasarım farkları / uzun vadeli progression eksikleri. Post-v1.0 (Milestone 65+) backlog.
4. **Save/Load Riski:** Tüm P1 önerileri mevcut save/load altyapısıyla uyumlu (Weight, CountryData, EconomySystem zaten save ediliyor). Yeni alanlar `int`/`float`/`bool` primitive olmalı.
5. **Test Kapsamı:** Her P1 düzeltmesinde `--save-load-test --scenario=modern_world` (A==B), `--balance-test`, `--soak-test` çalıştırılmalı.

## Kaynak Doğrulama Özeti (C Adımı)

| Kategori | Çekilen Sayfa | Başarılı | Başarısız (404/403) | Doğrulama Yöntemi |
|----------|---------------|----------|---------------------|-------------------|
| 01 Harita | 6 | 6 | 0 | Görsel test (6 lokasyon × 3 zoom = 18 test PASS) |
| 02 İnşaat | 11 | 10 | 1 (AoH2 403) | jina.ai fetch + kod doğrulaması |
| 03 Ekonomi | 12 | 10 | 2 (CK3 Economy 404, AoH2 403) | jina.ai fetch + kod doğrulaması |
| **TOPLAM** | **29** | **26** | **3** | — |

**Önemli Bulgu:** Vic3 resmi olarak **enflasyon YOK** — "There are no direct inflationary effects over time; thus, a pound in 1836 is equal to a pound in 1936" (https://victoria3.paradoxwikis.com/Money). RogueWorld'deki `InflationRate` alanı Vic3 mekaniğine uygun DEĞİL; HoI4 PP sistemi veya CK3 Gold sistemine daha yakın.
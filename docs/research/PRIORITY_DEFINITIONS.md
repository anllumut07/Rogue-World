# Priority Definitions (Öncelik Tanımları)

## P0 — Critical (Kritik)
**Tanım:** Çökme, veri kaybı, save-load bozulması, oyunu oynanamaz kılan hata.
**Örnekler:**
- Save/load loopu bozuk (A ≠ B determinizm hatası)
- Oyun çökmesi (crash, exception)
- Veri kaybı (ülke, ordu, ili kayboluyor)
- Core loop (günlük tick) çalışmıyor
- Export/build başarısız

**Aksiyon:** Hemen düzeltilmeli, başka hiçbir işten önce.

---

## P1 — High (Yüksek)
**Tanım:** Oynanışı belirgin bozan hata veya yarım kalmış özellik.
**Örnekler:**
- Altyapı (Infrastructure) binası inşaat yapılabiliyor ama etkisiz (`TODO M7`)
- Building slot limiti yok → stratejik derinlik sıfır
- Market Access / ticaret fiyat mekanizması yok
- UI'da bilgi eksikliği (hangi ilde fabrika kurulduğu belli değil)
- AI karar veremiyor (eksik veri)
- Özellik kodda var ama hook'lanmamış

**Aksiyon:** Sonraki milestone'da (M7/M8) planlanıp yapılmalı.

---

## P2 — Medium/Low (İyileştirme / Tasarım Farkı)
**Tanım:** HOI4/CK3/Vic3'e göre iyileştirme, tasarım farkı, uzun vadeli progression eksikliği.
**Örnekler:**
- Building upgrade/seviye sistemi yok (Vic3 Production Method)
- Development/Gelişme skoru yok (CK3)
- Synthetic Refinery / Nuclear Reactor yok (HoI4)
- Construction Sector (Vic3: builders + tools)
- Railway/Port = Market Access (Vic3)
- Slot limiti yok — bu bir **tasarım farkı**, hata değil (RogueWorld merkezi fabrika modeli seçmiş)

**Aksiyon:** Post-v1.0 (Milestone 65+) backlog'a girer. Dengeye etkisi ölçülüp eklenir.

---

## Finding Types (Bulgu Türleri)

| Tür | Tanım | Örnek |
|-----|-------|-------|
| **BUG** | Kod hatası, yanlış davranış, crash, veri tutarsızlığı | Infrastructure inşaatı yapılıyor ama etkisi yok (TODO) |
| **YARIM ÖZELLİK** | Kodda var, API/hook var, ama tamamlanmamış/etkisiz | BuildType.Infrastructure enum'da var, ApplyBuildCompletion'da TODO |
| **TASARIM FARKI** | Kasten farklı yapılmış, hata değil, tercih/strateji farkı | İl bazında bina slotı limiti yok (merkezi fabrika modeli) |

---

## Reclassification Rules (Yeniden Sınıflandırma Kuralları)

1. **Önce türü belirle:** BUG / YARIM ÖZELLİK / TASARIM FARKI
2. **Sonra önceliği ver:**
   - BUG + save-load/crash → **P0**
   - BUG + oynanış bozucu → **P1**
   - YARIM ÖZELLİK → **P1** (eğer core loop etkiliyorsa P0)
   - TASARIM FARKI → **P2** (asla P0/P1 olmaz)
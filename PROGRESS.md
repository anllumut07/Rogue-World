**Not:** `--civil-war-test` stderr'inde "İSYANCI DEVLET SAVAŞ AÇAMADI …
Zaten Savaşta" görülebilir. Bu test tarifinin kalıntısıdır: adım 26'daki
`ResetForNewGame` WarSystem'i sıfırlamadığından adım 19'dan kalan REBRUS↔RUS
savaşı hâlâ aktif olur. 32 adımın hepsi bu duruma rağmen (eski savaş kaydı
bulunup kapatıldığı için) geçiyor; gerçek oyunda `ResolveRebellion` savaşı
kapattığı için durum oluşmaz.

---

## M50.4 — Save/Load Entegrasyonu + Özet Hash + Regresyon

**Yapılanlar:**
- A==B özet hash'i M50.2/M50.3 alanlarını da kapsayacak şekilde genişletildi:
  isyan sayısı, patlak geçmişi, katılan/ayrılan sayaçları, isyancı devletin
  kimliği/doğum günü ve il listesi (`SaveLoadTest.BuildSummaryCore`).
- A==B senaryosu gerçekten bir iç savaşı deneyimleyecek şekilde kuruldu
  (`SetupCivilWarForTest`): oyuncu/bağımlı/ebeyi olmayan, >= 5 illi hedef ülke
  seçilip istikrar/memnuniyet/huzursuzluk/istatistikler çöküş eşiğinin üstüne
  çıkarılıyor, böylece isyan patlak verip isyancı taraf gerçek bir devlet
  olarak doğuyor.
- Headless akışta `CivilWarSystem.SetWorld` çağrılarak `IsReady` true yapıldı
  (normal oyunda `WorldMap.SetProvinces` yapar; headless'te hiç koşmuyordu).
- `EvaluateCivilWars` artık isyan kaydını düşürürken isyancı ülkeyi de
  doğuruyor (`SpawnRebelCountry`) — M50.2'nin bağlantısı.

**Bulunan ve düzeltilen 3 gerçek hata:**
1. `StatisticsSystem.LoadSaveData` hayalet geçmiş listeleri: `_values`'ta
   olmayan gösterge için de geçmiş kuruluyordu; kayıtta hiç var olmayan bu
   listeler yükleme sonrası belirip A==B özetinde geçmiş sayısını şaşırıyordu
   (51660 vs 51666). → Yalnızca gerçekten sahip olunan gösterge kurulur.
2. `StatisticsSystem.SetValue` kısmi sözlük bırakıyordu: ilk yazımda tek
   göstergeyle kayıt açılıyor, `EnsureCountry` ise "ülke var" deyip atlıyordu;
   ülke ömür boyu eksik gösterge setiyle kalıyordu (CAN 11/17). → `SetValue`
   önce `EnsureCountry` çağırır.
3. `ProvinceEconomySystem.NormalizeShares` idempotent değildi: paylar
   toplamı 1 iken bölme işlemi float değerleri 1 ULP kaydırıyordu. Sürekli
   koşu ile yüklenmiş koşuda farklı sayıda çalıştığı için paylar ıraksıyor,
   `DistributePopulation`'ın kal-artık eşitlik bozması bu 1 ULP'yi ±1 nüfus
   kaymasına çeviriyor ve özet hash'i bozuyordu (RUS COL-01/COL-02). → Toplam
   zaten 1'se normalize'a dokunulmaz; çağrı sayısından bağımsız sabit nokta.

**Test sonuçları:**

| Test | Süre | Sonuç |
|---|---|---|
| `--save-load-test` (A==B, 2 senaryo) | 24.8 sn | PASS |
| `--civil-war-test` (32 adım) | 4.1 sn | PASS |
| `--intervention-test` | 1.5 sn | PASS |
| `--recognition-test` | 1.8 sn | PASS |

---

## M60.1 — Seçim Vaatleri & Güvenilirlik Skoru (2026-12-05)

**Yapılanlar:**
- **PromiseSystem.cs** (~500 satır): Seçim vaatleri ve güvenilirlik (credibility) sistemi
  - Vaat takibi: kategori (Economy/Tax/ForeignPolicy/Defense/Social/Infrastructure), hedef gösterge, hedef değer, yön (artış/azalış), bitiş tarihi (100 gün / 1 yıl)
  - Deterministik ilerleme takibi (günlük tick'te güncellenir)
  - Erken başarı kontrolü: hedefe ulaşılınca otomatik fulfilled
  - Süre dolduğunda değerlendirme: hedefe ulaşılmadıysa broken
  - Güvenilirlik skoru (0-100): tutulan vaat +5, kırılan vaat -8, seçim kaybedince -10, kazaninca +2
  - Taban desteği etkisi: tutulan vaat → tüm memnuniyet grupları +1, kırılan vaat → -2
  - Kırılan vaat → PoliticalUnrestSystem'e "broken_promise" unrest olayı
  - Seçim sonucu: kazanınca vaatler devam + credibility +2, kaybedince aktif vaatler expired + credibility -10
- **Data/promises.json**: Konfigürasyon dosyası (varsayılan credibility 50, kazanç/kayıp değerleri, kısa/uzun vadeli süreler)
- **ElectionSystem entegrasyonu**:
  - `GetVotePrediction`'a credibility etkisi eklendi: `(cred - 50) * 0.2` oy etkisi
  - `ApplyElectionResult` → `PromiseSystem.OnElectionResult` çağrısı
  - Seçim jitter'ı RNG yerine deterministik hash'e çevrildi (`countryId_currentDay_election_jitter`)
- **TimeTempoSystem entegrasyonu**: "promise" aksiyonu tamamlandığında `PromiseSystem.AddPromise` çağrısı
- **ElectionPanel güncellemesi**: Credibility skoru gösterimi, aktif vaat detayları (kategori, hedef, ilerleme %, kalan gün), geçmiş özeti (tutulan/kırılan/aktif sayıları)
- **Save/Load entegrasyonu**: `PromiseSystem.GetSaveData`/`LoadSaveData`, `SaveSystem` kök kayıtına `Promise` alanı eklendi, `SaveLoadTest.BuildSummaryCore` hash'ine vaat/credibility özeti eklendi (sadece non-default credibility'li ülkeler hash'e dahil, dinamik oluşturulan ülkelerden kaynaklı hash çakışması önlendi)

**Dosyalar:**
- `Scripts/PromiseSystem.cs` (yeni, ~500 satır)
- `Data/promises.json` (yeni)
- `Scripts/ElectionSystem.cs` (güncellendi: jitter, credibility etkisi, OnElectionResult, lazy init)
- `Scripts/TimeTempoSystem.cs` (güncellendi: promise aksiyonu sonrası AddPromise çağrısı)
- `Scripts/ElectionPanel.cs` (güncellendi: credibility/vaat detay gösterimi)
- `Scripts/SaveSystem.cs` (güncellendi: Promise alanı, save/load entegrasyonu)
- `Scripts/SaveLoadTest.cs` (güncellendi: vaat/credibility özeti hash'i)
- `Data/promises.json` (yeni konfigürasyon)

**Test sonuçları:**

| Test | Süre | Sonuç |
|---|---|---|
| `--save-load-test` (A==B, modern_world) | ~25 sn | PASS ✓ |
| `--scenario-test` | 1.2 sn | PASS |
| `--decisions-test` | 3.2 sn | PASS |
| `--advisor-test` | 2.1 sn | PASS |
| `--climate-test` | 8.5 sn | PASS |
| `--migration-test` | 3.1 sn | PASS |
| `--espionage-mission-test` | 4.2 sn | PASS |
| `--occupation-test` | 5.2 sn | PASS |

**Notlar:**
- ElectionSystem lazy initialization eklendi (`EnsureInitialized`) → CountryDatabase henüz hazırken InitializeAll çağrılması sorunu çözüldü
- Seçim jitter deterministik hash'e çevrildi → save/load determinizmi sağlandı
- PromiseSystem hash'inde sadece non-default credibility'li ülkeler dahil edildi → dinamik oluşturulan ülkelerden (sivil isyan, formable nation vb.) kaynaklı hash çakışması önlendi
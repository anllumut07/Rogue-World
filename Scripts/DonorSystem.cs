using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// M63.1: Kampanya Bağışçıları, Medya Patronları & Yolsuzluk İkilemi
/// - Kampanya finansmanı karşılığı ihale/vergi indirimi beklentisi
/// - Reddedilirse medya baskısı, kabul edilirse yolsuzluk skandalı riski
/// - Deterministik RNG, A==B save/load koruması
/// </summary>
public static class DonorSystem
{
    // ===== Veri Modelleri =====

    /// <summary>
    /// Bağışçı tipi tanımı (Data/donors.json'dan yüklenir)
    /// </summary>
    public class DonorTypeDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public int BaseContribution { get; set; }
        public int MaxContribution { get; set; }
        public List<string> ExpectationTypes { get; set; } = new();
        public string RiskProfile { get; set; }
    }

    /// <summary>
    /// Beklenti tipi tanımı
    /// </summary>
    public class ExpectationTypeDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int FulfillmentCostPP { get; set; }
        public Dictionary<string, double> FulfillmentEffect { get; set; } = new();
        public Dictionary<string, JsonElement> RejectionConsequenceRaw { get; set; } = new();

        [JsonIgnore]
        public Dictionary<string, object> RejectionConsequence
        {
            get
            {
                var result = new Dictionary<string, object>();
                foreach (var kvp in RejectionConsequenceRaw)
                {
                    result[kvp.Key] = ConvertJsonElement(kvp.Value);
                }
                return result;
            }
        }

        private static object ConvertJsonElement(JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.Number => element.GetDouble(),
                JsonValueKind.String => element.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => element.ToString()
            };
        }
    }

    /// <summary>
    /// Sistem konfigürasyonu
    /// </summary>
    public class DonorConfig
    {
        public int MaxActiveDonors { get; set; } = 5;
        public int DonorRefreshIntervalDays { get; set; } = 365;
        public double BaseScandalChancePerExpectation { get; set; } = 0.05;
        public double MediaPressureDecayPerDay { get; set; } = 0.5;
        public double DonorAngerDecayPerDay { get; set; } = 0.3;
        public int ScandalExposureThreshold { get; set; } = 3;
        public int MinContributionForExpectation { get; set; } = 20;
    }

    /// <summary>
    /// Aktif bir bağışçı
    /// </summary>
    public class ActiveDonor
    {
        public string Id { get; set; }
        public string DonorTypeId { get; set; }
        public string CountryId { get; set; } // Oyuncu ülke ID
        public int ContributionAmount { get; set; }
        public int StartDay { get; set; }
        public List<DonorExpectation> Expectations { get; set; } = new();
        public double MediaPressure { get; set; } = 0; // 0-100
        public double DonorAnger { get; set; } = 0; // 0-100
        public bool IsActive { get; set; } = true;
    }

    /// <summary>
    /// Bağışçı beklentisi
    /// </summary>
    public class DonorExpectation
    {
        public string Id { get; set; }
        public string ExpectationTypeId { get; set; }
        public int StartDay { get; set; }
        public ExpectationState State { get; set; } = ExpectationState.Pending;
        public int FulfilledDay { get; set; } = 0;
        public int RejectedDay { get; set; } = 0;
        public bool ScandalTriggered { get; set; } = false;
    }

    public enum ExpectationState
    {
        Pending,      // Bekliyor - henüz karar verilmedi
        Fulfilled,    // Yerine getirildi
        Rejected,     // Reddedildi
        Expired       // Süresi doldu (bağışçı çekildi)
    }

    /// <summary>
    /// Skandal olayı
    /// </summary>
    public class DonorScandal
    {
        public string Id { get; set; }
        public string DonorId { get; set; }
        public string ExpectationId { get; set; }
        public int Day { get; set; }
        public ScandalType Type { get; set; }
        public int Severity { get; set; } // 1-100
        public bool Exposed { get; set; } = false;
        public int ExposureDay { get; set; } = 0;
    }

    public enum ScandalType
    {
        Corruption,       // Yolsuzluk (ihale, rüşvet)
        InfluencePedaling, // Etki trafiği
        ForeignInterference, // Yabancı müdahalesi
        MediaManipulation,   // Medya manipülasyonu
        CampaignFinance      // Kampanya finansı ihlali
    }

    // ===== Konfigürasyon ve Veri =====

    private class DonorData
    {
        public List<DonorTypeDef> DonorTypes { get; set; } = new();
        public List<ExpectationTypeDef> ExpectationTypes { get; set; } = new();
        public DonorConfig Config { get; set; } = new();
    }

    private static DonorData _data;
    private static DonorConfig _config;
    private static readonly Dictionary<string, DonorTypeDef> _donorTypeDefs = new();
    private static readonly Dictionary<string, ExpectationTypeDef> _expectationTypeDefs = new();
    private static readonly List<ActiveDonor> _activeDonors = new();
    private static readonly List<DonorScandal> _scandals = new();
    private static readonly List<DonorScandal> _scandalHistory = new();
    private static bool _initialized;
    private static bool _dataLoaded;
    private static GameManager GM => GameManager.Instance;

    // ===== Public API =====

    public static IReadOnlyList<ActiveDonor> ActiveDonors => _activeDonors;
    public static IReadOnlyList<DonorScandal> ActiveScandals => _scandals.Where(s => !s.Exposed).ToList();
    public static IReadOnlyList<DonorScandal> ExposedScandals => _scandals.Where(s => s.Exposed).ToList();
    public static IReadOnlyList<DonorScandal> ScandalHistory => _scandalHistory;
    public static IReadOnlyDictionary<string, DonorTypeDef> DonorTypeDefs => _donorTypeDefs;
    public static IReadOnlyDictionary<string, ExpectationTypeDef> ExpectationTypeDefs => _expectationTypeDefs;
    public static bool IsInitialized => _initialized;

    /// <summary>
    /// Sistemi başlatır (veri yükler).
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;
        LoadData();
        _initialized = true;
        GD.Print($"DonorSystem: başlatıldı — Bağışçı tipi={_donorTypeDefs.Count}, Beklenti tipi={_expectationTypeDefs.Count}");
    }

    /// <summary>
    /// Yeni oyun için tam sıfırlama.
    /// </summary>
    public static void ResetForNewGame()
    {
        _activeDonors.Clear();
        _scandals.Clear();
        _scandalHistory.Clear();
        _initialized = false;
        _dataLoaded = false;
        GD.Print("DonorSystem: yeni oyun için sıfırlandı.");
    }

    /// <summary>
    /// Günlük tick: bağışçı bekentilerini işle, medya baskısı/öfke azalt, skandal kontrolü.
    /// </summary>
    public static void DailyTick()
    {
        if (!_initialized) return;

        int today = GM?.TotalDays ?? 0;
        string playerId = GM?.PlayerCountryId ?? "";
        if (string.IsNullOrEmpty(playerId)) return;

        // 1. Medya baskısı ve bağışçı öfkesi günlük azalma
        foreach (var donor in _activeDonors.Where(d => d.IsActive))
        {
            donor.MediaPressure = Math.Max(0, donor.MediaPressure - _config.MediaPressureDecayPerDay);
            donor.DonorAnger = Math.Max(0, donor.DonorAnger - _config.DonorAngerDecayPerDay);
        }

        // 2. Süresi dolan bağışçıları temizle (1 yıl)
        var expiredDonors = _activeDonors
            .Where(d => d.IsActive && today >= d.StartDay + _config.DonorRefreshIntervalDays)
            .ToList();

        foreach (var donor in expiredDonors)
        {
            donor.IsActive = false;
            // Bekleyen beklentiler expired olur
            foreach (var exp in donor.Expectations.Where(e => e.State == ExpectationState.Pending))
            {
                exp.State = ExpectationState.Expired;
            }
            GD.Print($"[DonorSystem] Bağışçı süresi doldu: {donor.Id} ({donor.DonorTypeId}) — Gün {today}");
        }

        // 3. Skandal maruziyet kontrolü
        CheckScandalExposure();

        // 4. Yeni bağışçı girişi (yıllık)
        if (today > 0 && today % _config.DonorRefreshIntervalDays == 0)
        {
            RefreshDonors(playerId, today);
        }
    }

    /// <summary>
    /// Kampanya başlangıcında bağışçıları oluşturur (TimeTempoSystem "campaign" aksiyonu sonrası çağrılır).
    /// </summary>
    public static void StartCampaign(string countryId, int totalDays)
    {
        if (!_initialized) Initialize();
        RefreshDonors(countryId, totalDays);
    }

    /// <summary>
    /// Bağışçı havuzunu yeniler (yıllık veya kampanya başlangıcında).
    /// </summary>
    private static void RefreshDonors(string countryId, int currentDay)
    {
        // Eski aktif bağışçıları deaktif et
        foreach (var donor in _activeDonors.Where(d => d.IsActive && d.CountryId == countryId))
        {
            donor.IsActive = false;
        }

        // Yeni bağışçı sayısı (2-5 arası)
        ulong seed = DeterministicRNG.HashString($"donor_refresh:{countryId}:{currentDay}");
        int donorCount = 2 + (int)(seed % 4); // 2-5

        var availableTypes = _donorTypeDefs.Values.ToList();
        var shuffled = availableTypes.OrderBy(x => DeterministicRNG.HashString($"donor_shuffle:{x.Id}:{currentDay}")).ToList();

        for (int i = 0; i < Math.Min(donorCount, shuffled.Count); i++)
        {
            var typeDef = shuffled[i];
            var donor = CreateDonor(countryId, typeDef, currentDay);
            if (donor != null)
            {
                _activeDonors.Add(donor);
            }
        }

        GD.Print($"[DonorSystem] Kampanya bağışçıları yenilendi: {countryId} — {_activeDonors.Count(d => d.IsActive && d.CountryId == countryId)} aktif bağışçı");
    }

    /// <summary>
    /// Yeni bir bağışçı oluşturur.
    /// </summary>
    private static ActiveDonor CreateDonor(string countryId, DonorTypeDef typeDef, int currentDay)
    {
        // Bağış miktarını belirle
        ulong seed = DeterministicRNG.HashString($"donor_contrib:{countryId}:{typeDef.Id}:{currentDay}");
        int contribution = typeDef.BaseContribution + (int)(seed % (ulong)(typeDef.MaxContribution - typeDef.BaseContribution + 1));

        var donor = new ActiveDonor
        {
            Id = $"DONOR-{countryId}-{typeDef.Id}-{currentDay}",
            DonorTypeId = typeDef.Id,
            CountryId = countryId,
            ContributionAmount = contribution,
            StartDay = currentDay
        };

        // Beklentileri oluştur (bağış miktarına göre 1-3 beklenti)
        if (contribution >= _config.MinContributionForExpectation)
        {
            int expectationCount = 1 + (int)((seed >> 16) % 3); // 1-3
            var availableExpectations = typeDef.ExpectationTypes
                .Select(id => _expectationTypeDefs.GetValueOrDefault(id))
                .Where(e => e != null)
                .OrderBy(e => DeterministicRNG.HashString($"donor_exp:{donor.Id}:{e.Id}"))
                .Take(expectationCount)
                .ToList();

            foreach (var expDef in availableExpectations)
            {
                var expectation = new DonorExpectation
                {
                    Id = $"EXP-{donor.Id}-{expDef.Id}",
                    ExpectationTypeId = expDef.Id,
                    StartDay = currentDay
                };
                donor.Expectations.Add(expectation);
            }
        }

        GD.Print($"[DonorSystem] Yeni bağışçı: {donor.Id} — Tip: {typeDef.Name}, Bağış: {contribution}PP, Beklenti: {donor.Expectations.Count}");
        return donor;
    }

    /// <summary>
    /// Bağışçı beklentisine yanıt verir (yerine getir / reddet).
    /// </summary>
    public static bool RespondToExpectation(string donorId, string expectationId, bool fulfill)
    {
        var donor = _activeDonors.FirstOrDefault(d => d.Id == donorId);
        if (donor == null || !donor.IsActive) return false;

        var expectation = donor.Expectations.FirstOrDefault(e => e.Id == expectationId);
        if (expectation == null || expectation.State != ExpectationState.Pending) return false;

        var expDef = _expectationTypeDefs.GetValueOrDefault(expectation.ExpectationTypeId);
        if (expDef == null) return false;

        int currentDay = GM?.TotalDays ?? 0;

        if (fulfill)
        {
            // Beklentiyi yerine getir
            expectation.State = ExpectationState.Fulfilled;
            expectation.FulfilledDay = currentDay;

            // PP maliyeti
            if (expDef.FulfillmentCostPP > 0 && GM?.PlayerCountryData != null)
            {
                GM.PlayerCountryData.PoliticalPower -= expDef.FulfillmentCostPP;
            }

            // Etkileri uygula
            foreach (var kvp in expDef.FulfillmentEffect)
            {
                if (GM?.PlayerCountryData != null)
                {
                    double current = StatisticsSystem.GetValue(GM.PlayerCountryId, kvp.Key);
                    StatisticsSystem.SetValue(GM.PlayerCountryId, kvp.Key, current + kvp.Value);
                }
            }

            // Bağışçı memnun - öfke azalır, medya baskısı azalır
            donor.DonorAnger = Math.Max(0, donor.DonorAnger - 10);
            donor.MediaPressure = Math.Max(0, donor.MediaPressure - 5);

            GD.Print($"[DonorSystem] Beklenti YERİNE GETİRİLDİ: {donorId} — {expDef.Name} (PP maliyeti: {expDef.FulfillmentCostPP})");
        }
        else
        {
            // Beklentiyi reddet
            expectation.State = ExpectationState.Rejected;
            expectation.RejectedDay = currentDay;

            // Sonuçları uygula
            foreach (var kvp in expDef.RejectionConsequence)
            {
                ApplyRejectionConsequence(kvp.Key, kvp.Value, donor);
            }

            GD.Print($"[DonorSystem] Beklenti REDDEDİLDİ: {donorId} — {expDef.Name}");
        }

        // Skandal riski kontrolü (her beklenti sonrası)
        CheckScandalRisk(donor, expectation, fulfill);

        return true;
    }

    private static void ApplyRejectionConsequence(string key, object value, ActiveDonor donor)
    {
        string playerId = GM?.PlayerCountryId ?? "";
        if (string.IsNullOrEmpty(playerId)) return;

        switch (key)
        {
            case "media_pressure":
                donor.MediaPressure = Math.Min(100, donor.MediaPressure + Convert.ToDouble(value));
                break;
            case "donor_anger":
                donor.DonorAnger = Math.Min(100, donor.DonorAnger + Convert.ToDouble(value));
                break;
            case "scandal_risk":
                // Skandal riski artır - CheckScandalRisk'te işlenecek
                break;
            case "diplomatic_incident_risk":
                // Diplomasik olay riski
                if (DeterministicRNG.HashString($"diplo_incident:{donor.Id}:{GM?.TotalDays ?? 0}") % 100 < Convert.ToDouble(value) * 100)
                {
                    DiplomacySystem.IncreaseTension(5f);
                    GD.Print($"[DonorSystem] Diplomasik olay riski gerçekleşdi: {donor.Id}");
                }
                break;
            case "strike_risk":
                // Grev riski - PoliticalUnrestSystem'e olay ekle
                PoliticalUnrestSystem.AddUnrestEvent(playerId, "strike", GM?.TotalDays ?? 0);
                break;
            case "protest_risk":
                PoliticalUnrestSystem.AddUnrestEvent(playerId, "protest", GM?.TotalDays ?? 0);
                break;
        }
    }

    /// <summary>
    /// Bağışçı beklentisi sonrası skandal riskini kontrol eder.
    /// </summary>
    private static void CheckScandalRisk(ActiveDonor donor, DonorExpectation expectation, bool fulfilled)
    {
        if (fulfilled) return; // Yerine getirildiğinde skandal riski yok (ama yolsuzluk yine olabilir)

        var expDef = _expectationTypeDefs.GetValueOrDefault(expectation.ExpectationTypeId);
        if (expDef == null) return;

        // Temel skandal şansı
        double scandalChance = _config.BaseScandalChancePerExpectation;

        // Bağışçı tipi risk profiline göre ayarla
        var donorTypeDef = _donorTypeDefs.GetValueOrDefault(donor.DonorTypeId);
        if (donorTypeDef != null)
        {
            scandalChance *= donorTypeDef.RiskProfile switch
            {
                "low" => 0.5,
                "moderate" => 1.0,
                "high" => 2.0,
                "very_high" => 3.0,
                _ => 1.0
            };
        }

        // Beklenti tipi özel riskleri
        if (expDef.RejectionConsequence.ContainsKey("scandal_risk"))
        {
            scandalChance += Convert.ToDouble(expDef.RejectionConsequence["scandal_risk"]);
        }

        // Medya baskısı skandal şansını artırır
        scandalChance += donor.MediaPressure / 100.0 * 0.1;

        // Deterministik RNG
        ulong seed = DeterministicRNG.HashString($"scandal:{donor.Id}:{expectation.Id}:{GM?.TotalDays ?? 0}");
        double rng = (seed % 10000) / 10000.0;

        if (rng < scandalChance)
        {
            TriggerScandal(donor, expectation, expDef);
        }
    }

    /// <summary>
    /// Skandali tetikler.
    /// </summary>
    private static void TriggerScandal(ActiveDonor donor, DonorExpectation expectation, ExpectationTypeDef expDef)
    {
        var scandal = new DonorScandal
        {
            Id = $"SCANDAL-{donor.Id}-{expectation.Id}-{GM?.TotalDays ?? 0}",
            DonorId = donor.Id,
            ExpectationId = expectation.Id,
            Day = GM?.TotalDays ?? 0,
            Type = DetermineScandalType(donor, expDef),
            Severity = DetermineScandalSeverity(donor, expDef)
        };

        _scandals.Add(scandal);
        expectation.ScandalTriggered = true;

        GD.Print($"[DonorSystem] SKANDAL TETİKLENDİ: {scandal.Id} — Tür: {scandal.Type}, Şiddet: {scandal.Severity}");
    }

    private static ScandalType DetermineScandalType(ActiveDonor donor, ExpectationTypeDef expDef)
    {
        var donorTypeDef = _donorTypeDefs.GetValueOrDefault(donor.DonorTypeId);
        string category = donorTypeDef?.Category ?? "Business";

        return category switch
        {
            "Business" => ScandalType.Corruption,
            "Media" => ScandalType.MediaManipulation,
            "Foreign" => ScandalType.ForeignInterference,
            "Military" => ScandalType.Corruption,
            "Labor" => ScandalType.InfluencePedaling,
            "Ideological" => ScandalType.InfluencePedaling,
            _ => ScandalType.Corruption
        };
    }

    private static int DetermineScandalSeverity(ActiveDonor donor, ExpectationTypeDef expDef)
    {
        // Şiddet: bağış miktarı + beklenti maliyeti + RNG
        int baseSeverity = Math.Min(100, donor.ContributionAmount / 2 + expDef.FulfillmentCostPP / 2);

        ulong seed = DeterministicRNG.HashString($"scandal_sev:{donor.Id}:{expDef.Id}:{GM?.TotalDays ?? 0}");
        int rngFactor = (int)(seed % 30) - 15; // -15 to +15

        return Math.Clamp(baseSeverity + rngFactor, 10, 100);
    }

    /// <summary>
    /// Skandal maruziyetini kontrol eder (medya açığa çıkarır).
    /// </summary>
    private static void CheckScandalExposure()
    {
        int currentDay = GM?.TotalDays ?? 0;
        string playerId = GM?.PlayerCountryId ?? "";
        if (string.IsNullOrEmpty(playerId)) return;

        var activeScandals = _scandals.Where(s => !s.Exposed).ToList();
        foreach (var scandal in activeScandals)
        {
            // Maruziyet şansı: gün başına %2 + şiddet/100 * %5 + medya baskısı/100 * %10
            double exposureChance = 0.02;
            exposureChance += scandal.Severity / 100.0 * 0.05;

            var donor = _activeDonors.FirstOrDefault(d => d.Id == scandal.DonorId);
            if (donor != null)
            {
                exposureChance += donor.MediaPressure / 100.0 * 0.1;
            }

            // İstihbarat kontrolü (counter-intel azaltır)
            // Basit model: istihbarat seviyesi yüksekse azalt
            exposureChance *= 0.8;

            ulong seed = DeterministicRNG.HashString($"exposure:{scandal.Id}:{currentDay}");
            double rng = (seed % 10000) / 10000.0;

            if (rng < exposureChance)
            {
                ExposeScandal(scandal);
            }
        }
    }

    /// <summary>
    /// Skandali açığa çıkarır.
    /// </summary>
    private static void ExposeScandal(DonorScandal scandal)
    {
        scandal.Exposed = true;
        scandal.ExposureDay = GM?.TotalDays ?? 0;

        string playerId = GM?.PlayerCountryId ?? "";
        if (string.IsNullOrEmpty(playerId)) return;

        // Skandal etkileri
        int severity = scandal.Severity;

        // 1. İstikrar ve memnuniyet düşüşü
        double stabilityVal = StatisticsSystem.GetValue(playerId, "stability");
        StatisticsSystem.SetValue(playerId, "stability", stabilityVal - severity * 0.1);

        double corruptionVal = StatisticsSystem.GetValue(playerId, "corruption");
        StatisticsSystem.SetValue(playerId, "corruption", corruptionVal + severity * 0.2);

        // 2. Halk memnuniyeti gruplarını etkile
        foreach (var group in PublicSatisfactionSystem.Groups)
        {
            double impact = -severity * 0.05;
            double currentSat = PublicSatisfactionSystem.GetSatisfaction(playerId, group.Id);
            PublicSatisfactionSystem.SetSatisfaction(playerId, group.Id, currentSat + impact);
        }

        // 3. Medya baskısı artışı
        var donor = _activeDonors.FirstOrDefault(d => d.Id == scandal.DonorId);
        if (donor != null)
        {
            donor.MediaPressure = Math.Min(100, donor.MediaPressure + 30);
            donor.DonorAnger = Math.Min(100, donor.DonorAnger + 20);
        }

        // 4. Uluslararası etki (yabancı müdahalesi skandalında)
        if (scandal.Type == ScandalType.ForeignInterference)
        {
            DiplomacySystem.IncreaseTension(10f);
        }

        // 5. Skandal geçmişe taşı
        _scandalHistory.Insert(0, scandal);
        if (_scandalHistory.Count > 100) _scandalHistory.RemoveAt(_scandalHistory.Count - 1);

        GD.Print($"[DonorSystem] SKANDAL AÇIĞA ÇIKARILDI: {scandal.Id} — Tür: {scandal.Type}, Şiddet: {severity}, Gün: {GM?.TotalDays}");
    }

    /// <summary>
    /// Belirli bir beklentiyi otomatik olarak değerlendirir (AI veya test için).
    /// </summary>
    public static bool AutoResolveExpectation(string donorId, string expectationId)
    {
        var donor = _activeDonors.FirstOrDefault(d => d.Id == donorId);
        if (donor == null) return false;

        var expectation = donor.Expectations.FirstOrDefault(e => e.Id == expectationId);
        if (expectation == null) return false;

        // AI karar mantığı: PP yeterliyse ve skandal riski düşükse yerine getir
        var expDef = _expectationTypeDefs.GetValueOrDefault(expectation.ExpectationTypeId);
        if (expDef == null) return false;

        var playerData = GM?.PlayerCountryData;
        if (playerData == null) return false;

        bool canAfford = playerData.PoliticalPower >= expDef.FulfillmentCostPP;
        bool highScandalRisk = donor.MediaPressure > 50 || donor.DonorAnger > 50;

        bool fulfill = canAfford && !highScandalRisk;

        // Deterministik RNG faktörü
        ulong seed = DeterministicRNG.HashString($"auto_resolve:{donorId}:{expectationId}:{GM?.TotalDays ?? 0}");
        double rng = (seed % 100) / 100.0;
        if (rng < 0.2) fulfill = !fulfill; // %20 şansla ters karar

        return RespondToExpectation(donorId, expectationId, fulfill);
    }

    // ===== Veri Yükleme =====

    private static void LoadData()
    {
        if (_dataLoaded) return;

        string path = "Data/donors.json";
        if (FileAccess.FileExists(path))
        {
            try
            {
                var json = FileAccess.GetFileAsString(path);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                _data = JsonSerializer.Deserialize<DonorData>(json, options) ?? new DonorData();
                GD.Print($"DonorSystem: veri yüklendi — {path}");
            }
            catch (Exception e)
            {
                GD.PrintErr($"DonorSystem: veri okunamadı: {e.Message}");
                _data = new DonorData();
            }
        }
        else
        {
            _data = new DonorData();
            GD.PrintErr($"DonorSystem: veri dosyası bulunamadı: {path}");
        }

        // Sözlükleri doldur
        _donorTypeDefs.Clear();
        if (_data.DonorTypes != null)
        {
            foreach (var d in _data.DonorTypes)
                _donorTypeDefs[d.Id] = d;
        }

        _expectationTypeDefs.Clear();
        if (_data.ExpectationTypes != null)
        {
            foreach (var e in _data.ExpectationTypes)
                _expectationTypeDefs[e.Id] = e;
        }

        _config = _data.Config ?? new DonorConfig();
        _dataLoaded = true;
    }

    // ===== Save/Load =====

    public static DonorSave GetSaveData()
    {
        return new DonorSave
        {
            ActiveDonors = _activeDonors.ToArray(),
            Scandals = _scandals.ToArray(),
            ScandalHistory = _scandalHistory.ToArray()
        };
    }

    public static void LoadSaveData(DonorSave data)
    {
        _activeDonors.Clear();
        _scandals.Clear();
        _scandalHistory.Clear();

        if (data?.ActiveDonors != null)
            _activeDonors.AddRange(data.ActiveDonors);

        if (data?.Scandals != null)
            _scandals.AddRange(data.Scandals);

        if (data?.ScandalHistory != null)
            _scandalHistory.AddRange(data.ScandalHistory);

        _initialized = true;
        GD.Print($"DonorSystem: state yüklendi — Aktif bağışçı={_activeDonors.Count}, Skandal={_scandals.Count}, Geçmiş={_scandalHistory.Count}");
    }
}

/// <summary>Save/Load DTO</summary>
public class DonorSave
{
    public DonorSystem.ActiveDonor[] ActiveDonors { get; set; }
    public DonorSystem.DonorScandal[] Scandals { get; set; }
    public DonorSystem.DonorScandal[] ScandalHistory { get; set; }
}
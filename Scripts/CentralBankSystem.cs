using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M61.4: Merkez Bankası ve IMF Sistemi
/// - Faiz oranı kontrolü, para arzı yönetimi
/// - Enflasyon hedefleme, rezerv yönetimi
/// - IMF kredi programları, koşulluluklar
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class CentralBankSystem
{
    // ===== Veri Modelleri =====

    public enum PolicyStance
    {
        Dovish,      // Geliştirici (düşük faiz)
        Neutral,     // Nötr
        Hawkish      // Sıkıcı (yüksek faiz)
    }

    public enum IMFProgramType
    {
        StandByArrangement,      // SBA - Kısa vadeli likidite
        ExtendedFundFacility,    // EFF - Yapısal reformlar
        RapidFinancingInstrument, // RFI - Acil finansman
        PrecautionaryCreditLine  // PCL - Önleyici kredi hattı
    }

    public class CentralBankState
    {
        public string CountryId = "";
        public double PolicyRate = 5.0;           // Politik faiz oranı (%)
        public double InflationTarget = 2.0;      // Enflasyon hedefi (%)
        public double MoneySupply = 1000.0;       // Para arzı (milyar $)
        public double ForeignReserves = 100.0;    // Döviz rezervleri (milyar $)
        public double ExchangeRate = 1.0;         // Döviz kuru (yerel/USD)
        public PolicyStance Stance = PolicyStance.Neutral;
        public bool Independent = true;           // Merkez bankası bağımsızlığı
        public int LastRateChangeDay = 0;
        public double RateChangeCooldownDays = 30; // Faiz değişikliği bekleme süresi

        // Geçmiş veriler
        public List<double> RateHistory = new();   // Faiz oranı geçmişi
        public List<double> InflationHistory = new(); // Enflasyon geçmişi
        public List<double> ReserveHistory = new();  // Rezerv geçmişi
    }

    public class IMFProgram
    {
        public string Id = "";
        public string CountryId = "";
        public IMFProgramType Type;
        public int DayStarted = 0;
        public int DurationDays = 365;
        public bool Active = true;
        public double TotalAmount = 0.0;           // Toplam kredi miktarı (milyar SDR)
        public double DisbursedAmount = 0.0;       // Tahsis edilen miktar
        public double InterestRate = 0.02;         // Kredi faizi (%2 varsayılan)
        public int NextReviewDay = 0;              // Sonraki gözden geçirme günü
        public int ReviewIntervalDays = 90;        // Gözden geçirme aralığı
        public string[] Conditions = Array.Empty<string>(); // Koşulluluklar
        public bool[] ConditionsMet = Array.Empty<bool>();  // Koşullar karşılanıyor mu
        public int CompletedReviews = 0;

        public string Key => $"{CountryId}-{Type}-{DayStarted}";
    }

    public class IMFReview
    {
        public string ProgramId = "";
        public int Day = 0;
        public bool Successful = false;
        public string[] MetConditions = Array.Empty<string>();
        public string[] UnmetConditions = Array.Empty<string>();
        public double Disbursement = 0.0;
    }

    // ===== Konfigürasyon =====

    private class CentralBankConfig
    {
        public double BasePolicyRate = 5.0;
        public double DefaultInflationTarget = 2.0;
        public double MaxPolicyRate = 25.0;
        public double MinPolicyRate = 0.0;
        public double RateChangeStep = 0.25;        // 25 baz puan
        public int RateChangeCooldown = 30;         // Gün
        public double InflationResponseCoefficient = 0.5; // Taylor kuralı katsayısı
        public double OutputGapCoefficient = 0.3;   // Çıktı açığı katsayısı
        public double ReserveRequirementRatio = 0.10; // Rezerv zorunluluğu
        public double MaxReserveRatio = 0.30;

        // IMF ayarları
        public double IMFQuotaMultiplier = 1.0;     // Kota çarpanı
        public double IMFInterestRate = 0.02;       // IMF faiz oranı
        public int IMFStandardDuration = 365;       // Standart program süresi
        public int IMFReviewInterval = 90;          // Gözden geçirme aralığı
        public double IMFConditionalityStrictness = 0.7; // Koşulluluk katılığı
    }

    private const string ConfigPath = "res://Data/central_bank.json";
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private static CentralBankConfig _config = new();
    private static readonly Dictionary<string, CentralBankState> _centralBanks = new();
    private static readonly Dictionary<string, IMFProgram> _imfPrograms = new();
    private static readonly List<IMFReview> _reviewHistory = new();
    private const int MaxReviewHistory = 200; // Bellek koruması: 200 kayıt
    private static bool _initialized = false;

    // ===== Public API =====

    public static IReadOnlyDictionary<string, CentralBankState> CentralBanks => _centralBanks;
    public static IReadOnlyDictionary<string, IMFProgram> IMFPrograms => _imfPrograms;
    public static IReadOnlyList<IMFReview> ReviewHistory => _reviewHistory;

    // M66.9: Collection size getters for soak test
    public static int GetReviewHistoryCount() => _reviewHistory?.Count ?? 0;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _centralBanks.Clear();
        _imfPrograms.Clear();
        _reviewHistory.Clear();

        // Her ülke için merkez bankası oluştur
        foreach (var country in CountryDatabase.All())
        {
            if (country == null || country.IsAnnexed) continue;

            var state = new CentralBankState
            {
                CountryId = country.Id,
                PolicyRate = _config.BasePolicyRate,
                InflationTarget = _config.DefaultInflationTarget,
                MoneySupply = country.EstimatedGDP * 0.15, // GSYİH'nin %15'i para arzı
                ForeignReserves = country.EstimatedGDP * 0.05, // GSYİH'nin %5'i rezerv
                ExchangeRate = 1.0,
                Stance = PolicyStance.Neutral,
                Independent = true,
                LastRateChangeDay = 0
            };

            // Gelişmiş ekonomilerde daha yüksek rezerv
            double gdpPerCapita = country.Population > 0 ? (country.EstimatedGDP / (double)country.Population) * 1e6 : 0;
            if (gdpPerCapita > 20000)
            {
                state.ForeignReserves *= 2.0;
                state.Independent = true;
            }
            else
            {
                state.Independent = false; // Gelişmekte olanlarda daha az bağımsızlık
            }

            _centralBanks[country.Id] = state;
        }

        _initialized = true;
        GD.Print($"[CentralBankSystem] {_centralBanks.Count} merkez bankası ve IMF sistemi başlatıldı.");
    }

    /// <summary>Yeni oyun için sıfırlar.</summary>
    public static void ResetForNewGame()
    {
        Initialize();
    }

    /// <summary>Konfigürasyonu JSON'dan yükler.</summary>
    private static void LoadConfig()
    {
        try
        {
            if (!Godot.FileAccess.FileExists(ConfigPath))
            {
                GD.PrintErr($"[CentralBankSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<CentralBankConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[CentralBankSystem] Config yüklendi: central_bank.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[CentralBankSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new CentralBankConfig();
    }

    // ===== Günlük Tick =====

    /// <summary>Günlük tick: faiz politikası, rezerv yönetimi, IMF programları.</summary>
    public static void DailyTick(long currentDay)
    {
        if (!_initialized) return;

        foreach (var bank in _centralBanks.Values)
        {
            if (CountryDatabase.GetExact(bank.CountryId) == null) continue;

            UpdateMonetaryPolicy(bank, currentDay);
            UpdateReserves(bank, currentDay);
            UpdateExchangeRate(bank, currentDay);
        }

        // IMF programlarını işle
        ProcessIMFPrograms(currentDay);

        // Her 90 günde bir özet log
        if (currentDay % 90 == 0)
        {
            LogSummary(currentDay);
        }
    }

    /// <summary>Para politikasını günceller (Taylor kuralı tabanlı).</summary>
    private static void UpdateMonetaryPolicy(CentralBankState bank, long currentDay)
    {
        var country = CountryDatabase.Get(bank.CountryId);
        if (country == null) return;

        // Mevcut enflasyonu al
        double currentInflation = StatisticsSystem.GetValue(bank.CountryId, "inflation");
        if (currentInflation < 0) currentInflation = 0; // Negatif enflasyon (deflasyon) koruması

        // Çıktı açığı: (GDP - Potansiyel GDP) / Potansiyel GDP
        // Basitleştirme: işsizlik oranından tahmin
        double unemployment = StatisticsSystem.GetValue(bank.CountryId, "unemployment");
        double naturalUnemployment = 5.0; // Doğal işsizlik oranı
        double outputGap = (naturalUnemployment - unemployment) / naturalUnemployment * 100; // % cinsinden

        // Taylor kuralı: i = r* + π + 0.5(π - π*) + 0.5(y - y*)
        // r* = doğal faiz oranı (~2%), π = enflasyon, π* = hedef, y-y* = çıktı açığı
        double naturalRate = 2.0;
        double inflationGap = currentInflation - bank.InflationTarget;

        double targetRate = naturalRate + currentInflation
                          + _config.InflationResponseCoefficient * inflationGap
                          + _config.OutputGapCoefficient * outputGap;

        // Sınırları uygula
        targetRate = Math.Clamp(targetRate, _config.MinPolicyRate, _config.MaxPolicyRate);

        // Politika duruşu belirle
        if (targetRate > bank.PolicyRate + 0.5)
            bank.Stance = PolicyStance.Hawkish;
        else if (targetRate < bank.PolicyRate - 0.5)
            bank.Stance = PolicyStance.Dovish;
        else
            bank.Stance = PolicyStance.Neutral;

        // Faiz değişikliği cooldown kontrolü
        if (currentDay - bank.LastRateChangeDay >= bank.RateChangeCooldownDays)
        {
            // Yumuşak geçiş (günlük max 0.05% değişiklik)
            double maxChange = _config.RateChangeStep / 30.0; // Aylık adım / 30
            double diff = targetRate - bank.PolicyRate;
            double change = Math.Clamp(diff, -maxChange, maxChange);

            if (Math.Abs(change) > 0.01)
            {
                bank.PolicyRate += change;
                bank.PolicyRate = Math.Clamp(bank.PolicyRate, _config.MinPolicyRate, _config.MaxPolicyRate);
                bank.LastRateChangeDay = (int)currentDay;

                GD.Print($"[CentralBankSystem] {bank.CountryId} faiz oranı: {bank.PolicyRate:F2}% (hedef: {targetRate:F2}%, duruş: {bank.Stance})");
            }
        }

        // Geçmişe kaydet
        bank.RateHistory.Add(bank.PolicyRate);
        if (bank.RateHistory.Count > 365) bank.RateHistory.RemoveAt(0);

        bank.InflationHistory.Add(currentInflation);
        if (bank.InflationHistory.Count > 365) bank.InflationHistory.RemoveAt(0);
    }

    /// <summary>Rezerv yönetimini günceller.</summary>
    private static void UpdateReserves(CentralBankState bank, long currentDay)
    {
        var country = CountryDatabase.Get(bank.CountryId);
        if (country == null) return;

        // Ticaret dengesinden rezerv değişimi (basitleştirilmiş ve sınırlı)
        double tradeBalance = CalculateTradeBalance(bank.CountryId); // Milyar $/yıl
        double capitalFlows = GetCapitalFlows(bank.CountryId); // Milyar $/yıl

        double dailyChange = (tradeBalance + capitalFlows) / 365.0; // Yıllık -> günlük

        // Günlük değişimi sınırla (maks %0.1 günlük)
        double maxDailyChange = Math.Max(0.0, bank.ForeignReserves * 0.001);
        double minChange = -maxDailyChange;
        double maxChange = maxDailyChange;
        if (minChange > maxChange) { minChange = -1.0; maxChange = 1.0; } // Güvenlik
        dailyChange = Math.Clamp(dailyChange, minChange, maxChange);

        bank.ForeignReserves = Math.Max(0.0, bank.ForeignReserves + dailyChange);

        // Merkez bankası müdahalesi (kuru desteklemek için)
        double gdp = country.EstimatedGDP / 1e9;
        if (bank.ExchangeRate > 1.1 && bank.ForeignReserves > 10.0)
        {
            // Kur yüksekse rezerv satarak kuru düşür
            double intervention = Math.Min(bank.ForeignReserves * 0.001, 1.0);
            bank.ForeignReserves -= intervention;
            bank.ExchangeRate *= 0.999; // Hafif değer kazandır
        }
        else if (bank.ExchangeRate < 0.9 && bank.ForeignReserves < gdp * 0.1)
        {
            // Kur düşükse rezerv alarak koru
            bank.ForeignReserves += 0.5;
        }

        // Rezervleri makul bir aralıkta tut
        double maxReserves = Math.Max(0.0, gdp * 2.0); // Maks GDP'nin 2 katı
        bank.ForeignReserves = Math.Clamp(bank.ForeignReserves, 0.0, maxReserves);

        bank.ReserveHistory.Add(bank.ForeignReserves);
        if (bank.ReserveHistory.Count > 365) bank.ReserveHistory.RemoveAt(0);
    }

    /// <summary>Ticaret dengesini hesaplar (basitleştirilmiş deterministik).</summary>
    private static double CalculateTradeBalance(string countryId)
    {
        // Deterministik hesaplama: GDP, fabrika sayısı ve ülke kimliğine dayalı
        var country = CountryDatabase.Get(countryId);
        if (country == null) return 0.0;

        double gdp = country.EstimatedGDP / 1e9; // Milyar $

        // Ülkeye özgü deterministik ticaret denges oranı (-5% ile +5%)
        ulong hash = DeterministicRNG.HashString($"trade_balance_{countryId}");
        double tradeBalanceRatio = ((hash % 1000) / 1000.0 - 0.5) * 0.1; // -5% ile +5%

        double netTrade = gdp * tradeBalanceRatio;

        return netTrade; // Milyar $/yıl
    }

    /// <summary>Döviz kurunu günceller.</summary>
    private static void UpdateExchangeRate(CentralBankState bank, long currentDay)
    {
        var country = CountryDatabase.Get(bank.CountryId);
        if (country == null) return;

        // Basit kur modeli: Faiz oranı farkı + enflasyon farkı + ticaret dengesi
        double usRate = 5.0; // ABD faiz oranı (referans)
        double usInflation = 2.0; // ABD enflasyonu

        double rateDiff = bank.PolicyRate - usRate;
        double inflDiff = StatisticsSystem.GetValue(bank.CountryId, "inflation") - usInflation;

        // PPP tabanlı uzun vadeli kur
        double pppRate = 1.0; // Basitleştirme

        // Kısa vadeli kur hareketi
        double targetRate = pppRate * (1.0 + rateDiff * 0.01 - inflDiff * 0.02);

        // Yumuşak geçiş
        bank.ExchangeRate += (targetRate - bank.ExchangeRate) * 0.01;
        bank.ExchangeRate = Math.Clamp(bank.ExchangeRate, 0.1, 10.0);
    }

    /// <summary>Sermaye akışlarını tahmin eder.</summary>
    private static double GetCapitalFlows(string countryId)
    {
        var bank = _centralBanks.GetValueOrDefault(countryId);
        if (bank == null) return 0.0;

        // Faiz oranı yüksekse yabancı yatırım çeker
        double ratePremium = bank.PolicyRate - 5.0; // ABD faizine göre prim
        double flows = ratePremium * 0.5; // Milyar $/yıl

        // Risk primi (gelişmekte olan ülkelerde daha yüksek)
        var country = CountryDatabase.Get(countryId);
        if (country != null)
        {
            double gdpPerCapita = country.Population / 1e6 > 0
                ? (country.EstimatedGDP / 1e9 * 1000.0) / country.Population / 1e6
                : 0;
            if (gdpPerCapita < 15000)
                flows -= 2.0; // Risk primi
        }

        return flows;
    }

    /// <summary>Cari hesap dengesini hesaplar (basitleştirilmiş).</summary>
    private static double CalculateCurrentAccountBalance(string countryId)
    {
        // Ticaret dengesi + sermaye akışları (GDP'ye oran)
        double tradeBalance = CalculateTradeBalance(countryId);
        double capitalFlows = GetCapitalFlows(countryId);
        var country = CountryDatabase.Get(countryId);
        double gdp = country != null ? (country.EstimatedGDP / 1e9) : 1.0;

        return ((tradeBalance + capitalFlows) / gdp) * 100.0; // GDP'ye oran %
    }

    // ===== IMF İşlemleri =====

    /// <summary>IMF kredi programı başlatır.</summary>
    public static bool RequestIMFProgram(string countryId, IMFProgramType type, long currentDay)
    {
        var country = CountryDatabase.Get(countryId);
        if (country == null || country.IsAnnexed) return false;

        // Zaten aktif program var mı?
        if (_imfPrograms.Values.Any(p => p.CountryId == countryId && p.Active))
            return false;

        // Ekonomik kriterler: rezerv düşük, cari açık yüksek, borç yüksek
        double reserves = _centralBanks.GetValueOrDefault(countryId)?.ForeignReserves ?? 0.0;
        double debtRatio = StatisticsSystem.GetValue(countryId, "public_debt"); // GDP'ye oran
        double currentAccount = CalculateCurrentAccountBalance(countryId); // GDP'ye oran

        double gdp = country.EstimatedGDP / 1e9;
        bool eligible = reserves < gdp * 0.03 || debtRatio > 80.0 || currentAccount < -5.0;
        if (!eligible)
        {
            GD.Print($"[CentralBankSystem] {countryId} IMF programı için uygun değil (rezerv: {reserves:F1}, borç: {debtRatio:F1}%, cari hesap: {currentAccount:F1}%)");
            return false;
        }

        // Program parametreleri
        double quota = gdp * 0.01; // IMF kotası ~ GSYİH'nin %1'i
        double access = quota * _config.IMFQuotaMultiplier;

        var program = new IMFProgram
        {
            Id = $"{countryId}-{type}-{currentDay}",
            CountryId = countryId,
            Type = type,
            DayStarted = (int)currentDay,
            DurationDays = GetProgramDuration(type),
            Active = true,
            TotalAmount = access,
            InterestRate = _config.IMFInterestRate,
            NextReviewDay = (int)currentDay + _config.IMFReviewInterval,
            ReviewIntervalDays = _config.IMFReviewInterval,
            Conditions = GenerateConditions(type, countryId),
            ConditionsMet = new bool[GetConditionCount(type)]
        };

        _imfPrograms[program.Key] = program;

        // İlk tahsisat (genelde %25-30)
        double firstDisbursement = access * 0.25;
        program.DisbursedAmount = firstDisbursement;

        // Rezervlere ekle
        if (_centralBanks.TryGetValue(countryId, out var bank))
        {
            bank.ForeignReserves += firstDisbursement;
        }

        // İlişki etkisi
        DiplomacySystem.ModifyRelation(countryId, "USA", -5); // IMF genellikle ABD etkisi
        DiplomacySystem.ModifyRelation("USA", countryId, -5);
        DiplomacySystem.IncreaseTension(1f);

        GD.Print($"[CentralBankSystem] IMF programı başladı: {countryId} ({type}), miktar: ${access:F1} mld, ilk tahsisat: ${firstDisbursement:F1} mld");
        return true;
    }

    private static int GetProgramDuration(IMFProgramType type)
    {
        return type switch
        {
            IMFProgramType.StandByArrangement => 365,      // 1 yıl
            IMFProgramType.ExtendedFundFacility => 1095,   // 3 yıl
            IMFProgramType.RapidFinancingInstrument => 180, // 6 ay
            IMFProgramType.PrecautionaryCreditLine => 730,  // 2 yıl
            _ => 365
        };
    }

    private static string[] GenerateConditions(IMFProgramType type, string countryId)
    {
        var conditions = new List<string>();

        switch (type)
        {
            case IMFProgramType.StandByArrangement:
                conditions.Add("Fiscal deficit reduction to <3% GDP");
                conditions.Add("Monetary policy tightening if inflation > target");
                conditions.Add("Exchange rate flexibility");
                break;
            case IMFProgramType.ExtendedFundFacility:
                conditions.Add("Structural reforms: labor market, tax administration");
                conditions.Add("State-owned enterprise restructuring");
                conditions.Add("Financial sector reform");
                conditions.Add("Fiscal consolidation path");
                break;
            case IMFProgramType.RapidFinancingInstrument:
                conditions.Add("Emergency fiscal measures");
                conditions.Add("Commitment to future reform program");
                break;
            case IMFProgramType.PrecautionaryCreditLine:
                conditions.Add("Maintain sound policies");
                conditions.Add("Regular monitoring");
                break;
        }

        return conditions.ToArray();
    }

    private static int GetConditionCount(IMFProgramType type)
    {
        return type switch
        {
            IMFProgramType.StandByArrangement => 3,
            IMFProgramType.ExtendedFundFacility => 4,
            IMFProgramType.RapidFinancingInstrument => 2,
            IMFProgramType.PrecautionaryCreditLine => 2,
            _ => 3
        };
    }

    /// <summary>IMF programlarını işler (gözden geçirmeler, tahsisatlar).</summary>
    private static void ProcessIMFPrograms(long currentDay)
    {
        for (int i = _imfPrograms.Count - 1; i >= 0; i--)
        {
            var program = _imfPrograms.Values.ElementAt(i);
            if (!program.Active) continue;

            // Program süresi doldu mu?
            if (currentDay - program.DayStarted >= program.DurationDays)
            {
                program.Active = false;
                GD.Print($"[CentralBankSystem] IMF programı tamamlandı: {program.Key} ({program.CompletedReviews} gözden geçirme)");
                continue;
            }

            // Gözden geçirme zamanı mı?
            if (currentDay >= program.NextReviewDay)
            {
                ConductIMFReview(program, currentDay);
            }
        }
    }

    /// <summary>IMF gözden geçirmesi yapar.</summary>
    private static void ConductIMFReview(IMFProgram program, long currentDay)
    {
        var country = CountryDatabase.Get(program.CountryId);
        if (country == null) return;

        // Koşulları kontrol et (deterministik: hash tabanlı)
        int metCount = 0;
        var metConditions = new List<string>();
        var unmetConditions = new List<string>();

        for (int j = 0; j < program.Conditions.Length; j++)
        {
            ulong hash = DeterministicRNG.HashString($"{program.Key}_review_{currentDay}_{j}");
            double prob = 0.6 + (program.CompletedReviews * 0.05); // Zamanla artan başarı
            bool met = (hash % 100) / 100.0 < prob;

            program.ConditionsMet[j] = met;

            if (met)
            {
                metCount++;
                metConditions.Add(program.Conditions[j]);
            }
            else
            {
                unmetConditions.Add(program.Conditions[j]);
            }
        }

        bool successful = metCount >= (int)Math.Ceiling(program.Conditions.Length * _config.IMFConditionalityStrictness);

        double disbursement = 0.0;
        if (successful)
        {
            // Kalan miktarın bir kısmını tahsis et
            double remaining = program.TotalAmount - program.DisbursedAmount;
            disbursement = remaining / (program.DurationDays / program.ReviewIntervalDays);
            program.DisbursedAmount += disbursement;

            // Rezervlere ekle
            if (_centralBanks.TryGetValue(program.CountryId, out var bank))
            {
                bank.ForeignReserves += disbursement;
            }

            program.CompletedReviews++;
            GD.Print($"[CentralBankSystem] IMF gözden geçirmesi BAŞARILI: {program.Key}, tahsisat: ${disbursement:F1} mld");
        }
        else
        {
            GD.Print($"[CentralBankSystem] IMF gözden geçirmesi BAŞARISIZ: {program.Key}, karşılanmayan: {string.Join(", ", unmetConditions)}");
        }

        // Sonraki gözden geçirme
        program.NextReviewDay = (int)currentDay + program.ReviewIntervalDays;

        // Geçmişe kaydet
        _reviewHistory.Add(new IMFReview
        {
            ProgramId = program.Id,
            Day = (int)currentDay,
            Successful = successful,
            MetConditions = metConditions.ToArray(),
            UnmetConditions = unmetConditions.ToArray(),
            Disbursement = disbursement
        });

        // Cap review history to prevent unbounded growth
        if (_reviewHistory.Count > MaxReviewHistory)
            _reviewHistory.RemoveRange(0, _reviewHistory.Count - MaxReviewHistory);
    }

    /// <summary>Özet loglar.</summary>
    private static void LogSummary(long currentDay)
    {
        int activePrograms = _imfPrograms.Values.Count(p => p.Active);
        double totalReserves = _centralBanks.Values.Sum(b => b.ForeignReserves);
        double avgRate = _centralBanks.Values.Average(b => b.PolicyRate);

        GD.Print($"[CentralBankSystem] Gün {currentDay}: Aktif IMF={activePrograms}, Toplam Rezerv=${totalReserves:F1} mld, Ort. Faiz={avgRate:F2}%");
    }

    // ===== Ekonomik Etki API'leri =====

    /// <summary>Ülke için politika faiz oranını alır.</summary>
    public static double GetPolicyRate(string countryId)
    {
        return _centralBanks.GetValueOrDefault(countryId)?.PolicyRate ?? 5.0;
    }

    /// <summary>Ülke için enflasyon hedefini alır.</summary>
    public static double GetInflationTarget(string countryId)
    {
        return _centralBanks.GetValueOrDefault(countryId)?.InflationTarget ?? 2.0;
    }

    /// <summary>Ülke için döviz rezervlerini alır.</summary>
    public static double GetForeignReserves(string countryId)
    {
        return _centralBanks.GetValueOrDefault(countryId)?.ForeignReserves ?? 0.0;
    }

    /// <summary>Ülke için döviz kurunu alır.</summary>
    public static double GetExchangeRate(string countryId)
    {
        return _centralBanks.GetValueOrDefault(countryId)?.ExchangeRate ?? 1.0;
    }

    /// <summary>Ülke için para arzını alır.</summary>
    public static double GetMoneySupply(string countryId)
    {
        return _centralBanks.GetValueOrDefault(countryId)?.MoneySupply ?? 0.0;
    }

    /// <summary>Ülke için politika duruşunu alır.</summary>
    public static PolicyStance GetPolicyStance(string countryId)
    {
        return _centralBanks.GetValueOrDefault(countryId)?.Stance ?? PolicyStance.Neutral;
    }

    /// <summary>Ülke aktif IMF programı var mı?</summary>
    public static bool HasActiveIMFProgram(string countryId)
    {
        return _imfPrograms.Values.Any(p => p.CountryId == countryId && p.Active);
    }

    /// <summary>Ülke için aktif IMF programını alır.</summary>
    public static IMFProgram GetActiveIMFProgram(string countryId)
    {
        return _imfPrograms.Values.FirstOrDefault(p => p.CountryId == countryId && p.Active);
    }

    // ===== Save / Load =====

    public class CentralBankSave
    {
        public CentralBankStateSave[] CentralBanks = Array.Empty<CentralBankStateSave>();
        public IMFProgramSave[] IMFPrograms = Array.Empty<IMFProgramSave>();
        public IMFReviewSave[] ReviewHistory = Array.Empty<IMFReviewSave>();
    }

    public class CentralBankStateSave
    {
        public string CountryId = "";
        public double PolicyRate = 5.0;
        public double InflationTarget = 2.0;
        public double MoneySupply = 1000.0;
        public double ForeignReserves = 100.0;
        public double ExchangeRate = 1.0;
        public int Stance = 0;
        public bool Independent = true;
        public int LastRateChangeDay = 0;
        public double[] RateHistory = Array.Empty<double>();
        public double[] InflationHistory = Array.Empty<double>();
        public double[] ReserveHistory = Array.Empty<double>();
    }

    public class IMFProgramSave
    {
        public string Id = "";
        public string CountryId = "";
        public int Type = 0;
        public int DayStarted = 0;
        public int DurationDays = 0;
        public bool Active = true;
        public double TotalAmount = 0.0;
        public double DisbursedAmount = 0.0;
        public double InterestRate = 0.02;
        public int NextReviewDay = 0;
        public int ReviewIntervalDays = 90;
        public string[] Conditions = Array.Empty<string>();
        public bool[] ConditionsMet = Array.Empty<bool>();
        public int CompletedReviews = 0;
    }

    public class IMFReviewSave
    {
        public string ProgramId = "";
        public int Day = 0;
        public bool Successful = false;
        public string[] MetConditions = Array.Empty<string>();
        public string[] UnmetConditions = Array.Empty<string>();
        public double Disbursement = 0.0;
    }

    public static CentralBankSave GetSaveData()
    {
        return new CentralBankSave
        {
            CentralBanks = _centralBanks.Values.Select(b => new CentralBankStateSave
            {
                CountryId = b.CountryId,
                PolicyRate = b.PolicyRate,
                InflationTarget = b.InflationTarget,
                MoneySupply = b.MoneySupply,
                ForeignReserves = b.ForeignReserves,
                ExchangeRate = b.ExchangeRate,
                Stance = (int)b.Stance,
                Independent = b.Independent,
                LastRateChangeDay = b.LastRateChangeDay,
                RateHistory = b.RateHistory.ToArray(),
                InflationHistory = b.InflationHistory.ToArray(),
                ReserveHistory = b.ReserveHistory.ToArray()
            }).ToArray(),
            IMFPrograms = _imfPrograms.Values.Select(p => new IMFProgramSave
            {
                Id = p.Id,
                CountryId = p.CountryId,
                Type = (int)p.Type,
                DayStarted = p.DayStarted,
                DurationDays = p.DurationDays,
                Active = p.Active,
                TotalAmount = p.TotalAmount,
                DisbursedAmount = p.DisbursedAmount,
                InterestRate = p.InterestRate,
                NextReviewDay = p.NextReviewDay,
                ReviewIntervalDays = p.ReviewIntervalDays,
                Conditions = p.Conditions,
                ConditionsMet = p.ConditionsMet,
                CompletedReviews = p.CompletedReviews
            }).ToArray(),
            ReviewHistory = _reviewHistory.Select(r => new IMFReviewSave
            {
                ProgramId = r.ProgramId,
                Day = r.Day,
                Successful = r.Successful,
                MetConditions = r.MetConditions,
                UnmetConditions = r.UnmetConditions,
                Disbursement = r.Disbursement
            }).ToArray()
        };
    }

    public static void LoadSaveData(CentralBankSave save)
    {
        if (save == null) return;

        const double MinRate = 0.0;
        const double MaxRate = 50.0;
        const double MinReserves = 0.0;
        const double MaxReserves = 1e12; // 1 trillion billion = very high cap

        _centralBanks.Clear();
        if (save.CentralBanks != null)
        {
            foreach (var b in save.CentralBanks)
            {
                if (CountryDatabase.Get(b.CountryId) == null) continue;

                double rate = Math.Clamp(b.PolicyRate, MinRate, MaxRate);
                double reserves = Math.Clamp(b.ForeignReserves, MinReserves, MaxReserves);
                double target = Math.Clamp(b.InflationTarget, 0.0, 20.0);
                double exchRate = Math.Clamp(b.ExchangeRate, 0.01, 100.0);

                if (!_centralBanks.ContainsKey(b.CountryId))
                {
                    _centralBanks[b.CountryId] = new CentralBankState
                    {
                        CountryId = b.CountryId,
                        PolicyRate = rate,
                        InflationTarget = target,
                        MoneySupply = Math.Max(0, b.MoneySupply),
                        ForeignReserves = reserves,
                        ExchangeRate = exchRate,
                        Stance = Enum.IsDefined(typeof(PolicyStance), b.Stance) ? (PolicyStance)b.Stance : PolicyStance.Neutral,
                        Independent = b.Independent,
                        LastRateChangeDay = Math.Max(0, b.LastRateChangeDay),
                        RateHistory = (b.RateHistory ?? Array.Empty<double>()).ToList(),
                        InflationHistory = (b.InflationHistory ?? Array.Empty<double>()).ToList(),
                        ReserveHistory = (b.ReserveHistory ?? Array.Empty<double>()).ToList()
                    };
                }
            }
        }

        _imfPrograms.Clear();
        if (save.IMFPrograms != null)
        {
            foreach (var p in save.IMFPrograms)
            {
                if (CountryDatabase.Get(p.CountryId) == null) continue;

                if (!_imfPrograms.ContainsKey(p.Id))
                {
                    _imfPrograms[p.Id] = new IMFProgram
                    {
                        Id = p.Id,
                        CountryId = p.CountryId,
                        Type = Enum.IsDefined(typeof(IMFProgramType), p.Type) ? (IMFProgramType)p.Type : IMFProgramType.StandByArrangement,
                        DayStarted = Math.Max(0, p.DayStarted),
                        DurationDays = Math.Max(1, p.DurationDays),
                        Active = p.Active,
                        TotalAmount = Math.Max(0, p.TotalAmount),
                        DisbursedAmount = Math.Max(0, p.DisbursedAmount),
                        InterestRate = Math.Clamp(p.InterestRate, 0.0, 0.5),
                        NextReviewDay = Math.Max(0, p.NextReviewDay),
                        ReviewIntervalDays = Math.Max(30, p.ReviewIntervalDays),
                        Conditions = p.Conditions ?? Array.Empty<string>(),
                        ConditionsMet = p.ConditionsMet ?? Array.Empty<bool>(),
                        CompletedReviews = Math.Max(0, p.CompletedReviews)
                    };
                }
            }
        }

        _reviewHistory.Clear();
        if (save.ReviewHistory != null)
        {
            foreach (var r in save.ReviewHistory)
            {
                _reviewHistory.Add(new IMFReview
                {
                    ProgramId = r.ProgramId ?? "",
                    Day = Math.Max(0, r.Day),
                    Successful = r.Successful,
                    MetConditions = r.MetConditions ?? Array.Empty<string>(),
                    UnmetConditions = r.UnmetConditions ?? Array.Empty<string>(),
                    Disbursement = Math.Max(0, r.Disbursement)
                });
            }
            // Cap loaded review history
            if (_reviewHistory.Count > MaxReviewHistory)
                _reviewHistory.RemoveRange(0, _reviewHistory.Count - MaxReviewHistory);
        }

        GD.Print($"[CentralBankSystem] State yüklendi — Merkez Bankası: {_centralBanks.Count}, IMF Programı: {_imfPrograms.Count}");
    }

    public static bool IsInitialized => _initialized;
}
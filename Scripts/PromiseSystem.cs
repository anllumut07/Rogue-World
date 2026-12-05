using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using FileAccess = Godot.FileAccess;

/// <summary>
/// M60.1: Seçim Vaatleri ve Güvenilirlik Sistemi.
/// - Seçim kampanyasında verilen somut vaatler (ekonomi/vergi/dış politika) takip edilir.
/// - Her vaat: hedef gösterge, hedef değer, bitiş tarihi (100 gün / 1 yıl).
/// - Vaat tutulduysa: Credibility (güvenilirlik) ve taban desteği artar.
/// - Vaat tutulmazsa: muhalefet/medya tepkisi, Credibility düşer.
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class PromiseSystem
{
    // ===== Vaat Tanımı =====
    public class Promise
    {
        public string Id = "";                    // benzersiz ID (ülke + gün + sıra)
        public string CountryId = "";             // hangi ülke
        public string Category = "";              // Economy / Tax / ForeignPolicy / Defense / Social / Infrastructure
        public string Description = "";           // vaat metni (UI için)
        public string TargetIndicator = "";       // hedeflenen istatistik (örn. "unemployment", "gdp_growth", "military_spending")
        public double TargetValue = 0.0;          // hedef değer (örn. -2.0 = %2 düşüş, +10 = %10 artış)
        public PromiseDirection Direction = PromiseDirection.Decrease; // artış mı azalış mı
        public long CreatedDay = 0;               // vaat verildiği gün (TotalDays)
        public long DeadlineDay = 0;              // kontrol tarihi (CreatedDay + 100 gün veya 365 gün)
        public PromiseStatus Status = PromiseStatus.Active; // Active / Fulfilled / Broken / Expired
        public double Progress = 0.0;             // 0-1 arası ilerleme (günlük tick'te güncellenir)
        public string SourceActionId = "";        // hangi kampanya aksiyonundan geldi (rally/press/promise/alliance/tv_speech)
    }

    public enum PromiseDirection
    {
        Increase,  // hedef değer artmalı (örn. GDP büyümesi)
        Decrease   // hedef değer azalmalı (örn. işsizlik düşmesi)
    }

    public enum PromiseStatus
    {
        Active,     // devam ediyor
        Fulfilled,  // hedefe ulaşıldı
        Broken,     // süre doldu, hedefe ulaşılmadı
        Expired     // ülke değişti / seçim kaybedildi vb.
    }

    // ===== Güvenilirlik Skoru =====
    public class CredibilityData
    {
        public string CountryId = "";
        public double CredibilityScore = 50.0;    // 0-100 arası, başlangıç 50
        public int PromisesMade = 0;              // toplam verilen vaat
        public int PromisesKept = 0;              // tutulan vaat
        public int PromisesBroken = 0;            // kırılan vaat
        public double LastUpdateDay = 0;          // son güncelleme günü
    }

    // ===== Konfigürasyon (JSON'dan yüklenecek) =====
    private class PromiseConfig
    {
        public double DefaultCredibility = 50.0;
        public double CredibilityGainPerKept = 5.0;      // tutulan vaat başına kazanç
        public double CredibilityLossPerBroken = -8.0;   // kırılan vaat başına kayıp
        public double BaseSupportGainPerKept = 1.0;      // tutulan vaat → taban desteği (memnuniyet)
        public double BaseSupportLossPerBroken = -2.0;   // kırılan vaat → taban desteği kaybı
        public int ShortTermDays = 100;                   // kısa vadeli vaat süresi
        public int LongTermDays = 365;                    // uzun vadeli vaat süresi
        public double MinCredibility = 0.0;
        public double MaxCredibility = 100.0;
    }

    // ===== JSON Seçenekleri =====
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private const string ConfigPath = "res://Data/promises.json";

    // ===== Runtime State =====
    private static PromiseConfig _config = new();
    private static readonly Dictionary<string, List<Promise>> _promises = new(); // countryId -> promises
    private static readonly Dictionary<string, CredibilityData> _credibility = new(); // countryId -> credibility

    // ===== Public API =====
    public static IReadOnlyDictionary<string, List<Promise>> AllPromises => _promises;
    public static IReadOnlyDictionary<string, CredibilityData> AllCredibility => _credibility;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _promises.Clear();
        _credibility.Clear();
        foreach (var c in CountryDatabase.All())
        {
            _promises[c.Id] = new List<Promise>();
            _credibility[c.Id] = new CredibilityData
            {
                CountryId = c.Id,
                CredibilityScore = _config.DefaultCredibility,
                PromisesMade = 0,
                PromisesKept = 0,
                PromisesBroken = 0,
                LastUpdateDay = 0
            };
        }
        GD.Print($"[PromiseSystem] {_promises.Count} ülke vaat/credibility sistemi başlatıldı.");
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
            if (!FileAccess.FileExists(ConfigPath))
            {
                GD.PrintErr($"[PromiseSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<PromiseConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[PromiseSystem] Config yüklendi: promises.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[PromiseSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new PromiseConfig();
    }

    /// <summary>Yeni bir vaat ekler (kampanya aksiyonu tamamlandığında çağrılır).</summary>
    /// <param name="countryId">Ülke ID</param>
    /// <param name="actionId">Kampanya aksiyon ID (rally/press/promise/alliance/tv_speech)</param>
    /// <param name="actionName">Aksiyon adı</param>
    /// <param name="currentDay">Mevcut gün (TotalDays)</param>
    /// <returns>Oluşturulan vaat (null = vaat eklenmedi)</returns>
    public static Promise AddPromise(string countryId, string actionId, string actionName, long currentDay)
    {
        if (string.IsNullOrEmpty(countryId) || !_promises.ContainsKey(countryId)) return null;

        // Aksiyon tipine göre vaat kategorisi ve hedef belirle
        var (category, indicator, direction, targetValue, durationDays, description) = GeneratePromiseFromAction(actionId, actionName, countryId, currentDay);

        if (string.IsNullOrEmpty(category)) return null; // bu aksiyon vaat üretmiyor

        var promise = new Promise
        {
            Id = $"{countryId}_promise_{currentDay}_{_promises[countryId].Count}",
            CountryId = countryId,
            Category = category,
            Description = description,
            TargetIndicator = indicator,
            TargetValue = targetValue,
            Direction = direction,
            CreatedDay = currentDay,
            DeadlineDay = currentDay + durationDays,
            Status = PromiseStatus.Active,
            Progress = 0.0,
            SourceActionId = actionId
        };

        _promises[countryId].Add(promise);

        // Credibility: vaat sayısını artır
        if (_credibility.TryGetValue(countryId, out var cred))
        {
            cred.PromisesMade++;
            cred.LastUpdateDay = currentDay;
        }

        GD.Print($"[PromiseSystem] {countryId}: yeni vaat eklendi — {description} (kategori: {category}, hedef: {indicator} {direction} {targetValue:F1}, süre: {durationDays} gün)");
        return promise;
    }

    /// <summary>Deterministik hash ile rastgele seçim üretir (DeterministicRNG örneği oluşturmaz).</summary>
    private static int DeterministicPick(string countryId, long day, int maxExclusive)
    {
        // FNV-1a hash ile deterministik seçim
        ulong hash = DeterministicRNG.HashString($"{countryId}_{day}");
        return (int)(hash % (ulong)maxExclusive);
    }

    /// <summary>Aksiyon tipinden vaat detayları üretir (deterministik).</summary>
    private static (string category, string indicator, PromiseDirection direction, double targetValue, int durationDays, string description)
        GeneratePromiseFromAction(string actionId, string actionName, string countryId, long currentDay)
    {
        var data = CountryDatabase.Get(countryId);
        if (data == null) return (null, null, PromiseDirection.Increase, 0, 0, null);

        // Mevcut gösterge değerleri
        double currentUnemployment = StatisticsSystem.GetValue(countryId, "unemployment");
        double currentGdpGrowth = StatisticsSystem.GetValue(countryId, "gdp_growth");
        double currentInflation = StatisticsSystem.GetValue(countryId, "inflation");
        double currentCorruption = StatisticsSystem.GetValue(countryId, "corruption");
        double currentDebt = StatisticsSystem.GetValue(countryId, "public_debt");
        double currentDeficit = StatisticsSystem.GetValue(countryId, "budget_deficit");
        double currentMilSpending = StatisticsSystem.GetValue(countryId, "military_spending");

        switch (actionId)
        {
            case "promise": // Genel Vaat aksiyonu — rastgele bir kategori seç
            {
                int pick = DeterministicPick(countryId, currentDay, 6);
                return pick switch
                {
                    0 => ("Economy", "unemployment", PromiseDirection.Decrease,
                        Math.Max(0.5, currentUnemployment * 0.15), _config.ShortTermDays,
                        $"İşsizliği %{Math.Max(0.5, currentUnemployment * 0.15):F1} puan azaltacağız"),
                    1 => ("Economy", "gdp_growth", PromiseDirection.Increase,
                        Math.Max(0.5, 2.0 - currentGdpGrowth * 0.1), _config.LongTermDays,
                        $"GSYİH büyümesini %{Math.Max(0.5, 2.0 - currentGdpGrowth * 0.1):F1} puan artıracağız"),
                    2 => ("Economy", "inflation", PromiseDirection.Decrease,
                        Math.Max(0.5, currentInflation * 0.2), _config.ShortTermDays,
                        $"Enflasyonu %{Math.Max(0.5, currentInflation * 0.2):F1} puan düşüreceğiz"),
                    3 => ("Economy", "public_debt", PromiseDirection.Decrease,
                        Math.Max(1.0, currentDebt * 0.05), _config.LongTermDays,
                        $"Kamu borcunu %{Math.Max(1.0, currentDebt * 0.05):F1} puan azaltacağız"),
                    4 => ("Tax", "budget_deficit", PromiseDirection.Decrease,
                        Math.Max(0.5, Math.Abs(currentDeficit) * 0.2), _config.ShortTermDays,
                        $"Bütçe açığını %{Math.Max(0.5, Math.Abs(currentDeficit) * 0.2):F1} puan daraltacağız"),
                    _ => ("Social", "corruption", PromiseDirection.Decrease,
                        Math.Max(0.5, currentCorruption * 0.1), _config.LongTermDays,
                        $"Yolsuzluğu %{Math.Max(0.5, currentCorruption * 0.1):F1} puan azaltacağız")
                };
            }

            case "rally": // Miting — ekonomi odaklı
                return ("Economy", "unemployment", PromiseDirection.Decrease,
                    Math.Max(0.5, currentUnemployment * 0.1), _config.ShortTermDays,
                    $"Mitingimizde vaat ediyoruz: işsizliği %{Math.Max(0.5, currentUnemployment * 0.1):F1} puan düşüreceğiz");

            case "press": // Basın Konuşması — şeffaflık/koruma
                return ("Social", "corruption", PromiseDirection.Decrease,
                    Math.Max(0.5, currentCorruption * 0.15), _config.ShortTermDays,
                    $"Basınla paylaştığımız vizyon: yolsuzluğu %{Math.Max(0.5, currentCorruption * 0.15):F1} puan azaltacağız");

            case "tv_speech": // TV Konuşması — büyük vaatler
            {
                int pick = DeterministicPick(countryId, currentDay + 1, 3);
                return pick switch
                {
                    0 => ("Economy", "gdp_growth", PromiseDirection.Increase,
                        Math.Max(1.0, 3.0 - currentGdpGrowth * 0.15), _config.LongTermDays,
                        $"TV'den halka sesleniyorum: ekonomiyi %{Math.Max(1.0, 3.0 - currentGdpGrowth * 0.15):F1} puan büyüteceğiz"),
                    1 => ("Defense", "military_spending", PromiseDirection.Increase,
                        Math.Max(0.5, 5.0 - currentMilSpending * 0.1), _config.LongTermDays,
                        $"Savunma harcamalarımızı %{Math.Max(0.5, 5.0 - currentMilSpending * 0.1):F1} puan artıracağız"),
                    _ => ("Infrastructure", "infrastructure_investment", PromiseDirection.Increase,
                        10.0, _config.LongTermDays,
                        "Alt yapı yatırımlarını %10 artıracağız")
                };
            }

            case "alliance": // İttifak — dış politika
                return ("ForeignPolicy", "diplomatic_relations", PromiseDirection.Increase,
                    10.0, _config.LongTermDays,
                    "Müttefiklerimizle ilişkileri derinleştireceğiz, bölgesel işbirliğini artıracağız");

            case "advertisement": // Reklam — genel
                return ("Economy", "consumer_confidence", PromiseDirection.Increase,
                    5.0, _config.ShortTermDays,
                    "Tüketici güvenini artıracak politikalar uygulayacağız");

            default:
                return (null, null, PromiseDirection.Increase, 0, 0, null);
        }
    }

    /// <summary>Günlük tick: vaat ilerlemesini kontrol eder, süresi dolanları değerlendirir.</summary>
    public static void DailyTick(GameManager gm)
    {
        if (!GameManager.IsAvailable || GameManager.Instance.PlayerCountryData == null) return;

        long currentDay = gm.TotalDays;
        string playerCountry = gm.PlayerCountryId;
        if (string.IsNullOrEmpty(playerCountry)) return;

        if (!_promises.TryGetValue(playerCountry, out var promises)) return;

        foreach (var promise in promises)
        {
            if (promise.Status != PromiseStatus.Active) continue;

            // İlerleme güncelle (günlük)
            double elapsed = currentDay - promise.CreatedDay;
            double total = promise.DeadlineDay - promise.CreatedDay;
            promise.Progress = Math.Clamp(elapsed / total, 0.0, 1.0);

            // Süre doldu mu?
            if (currentDay >= promise.DeadlineDay)
            {
                EvaluatePromise(promise, currentDay);
            }
            else
            {
                // Ara kontrol: hedefe ulaşıldı mı? (erken başarı)
                CheckEarlyFulfillment(promise, currentDay);
            }
        }
    }

    /// <summary>Erken başarı kontrolü: hedefe ulaşılmış mı?</summary>
    private static void CheckEarlyFulfillment(Promise promise, long currentDay)
    {
        double currentValue = StatisticsSystem.GetValue(promise.CountryId, promise.TargetIndicator);
        if (double.IsNaN(currentValue)) return;

        bool reached = promise.Direction == PromiseDirection.Increase
            ? currentValue >= promise.TargetValue
            : currentValue <= promise.TargetValue;

        if (reached)
        {
            promise.Status = PromiseStatus.Fulfilled;
            ApplyPromiseResult(promise, true, currentDay);
        }
    }

    /// <summary>Vaat değerlendirmesi (süre dolduğunda).</summary>
    private static void EvaluatePromise(Promise promise, long currentDay)
    {
        double currentValue = StatisticsSystem.GetValue(promise.CountryId, promise.TargetIndicator);
        if (double.IsNaN(currentValue))
        {
            promise.Status = PromiseStatus.Expired;
            GD.Print($"[PromiseSystem] {promise.CountryId}: vaat '{promise.Description}' — gösterge verisi yok, EXPIRED");
            return;
        }

        bool reached = promise.Direction == PromiseDirection.Increase
            ? currentValue >= promise.TargetValue
            : currentValue <= promise.TargetValue;

        promise.Status = reached ? PromiseStatus.Fulfilled : PromiseStatus.Broken;
        ApplyPromiseResult(promise, reached, currentDay);
    }

    /// <summary>Vaat sonucunu uygula (Credibility, memnuniyet, log).</summary>
    private static void ApplyPromiseResult(Promise promise, bool fulfilled, long currentDay)
    {
        if (!_credibility.TryGetValue(promise.CountryId, out var cred)) return;

        if (fulfilled)
        {
            cred.PromisesKept++;
            cred.CredibilityScore = Math.Min(_config.MaxCredibility, cred.CredibilityScore + _config.CredibilityGainPerKept);
            // Taban desteği (memnuniyet) artışı — tüm gruplara
            foreach (var group in PublicSatisfactionSystem.Groups)
            {
                double cur = PublicSatisfactionSystem.GetSatisfaction(promise.CountryId, group.Id);
                PublicSatisfactionSystem.SetSatisfaction(promise.CountryId, group.Id,
                    Math.Clamp(cur + _config.BaseSupportGainPerKept, 0, 100));
            }
            GD.Print($"[PromiseSystem] {promise.CountryId}: VAAT TUTULDU — '{promise.Description}' (Credibility: {cred.CredibilityScore:F1}, Kept: {cred.PromisesKept})");
        }
        else
        {
            cred.PromisesBroken++;
            cred.CredibilityScore = Math.Max(_config.MinCredibility, cred.CredibilityScore + _config.CredibilityLossPerBroken);
            // Taban desteği kaybı
            foreach (var group in PublicSatisfactionSystem.Groups)
            {
                double cur = PublicSatisfactionSystem.GetSatisfaction(promise.CountryId, group.Id);
                PublicSatisfactionSystem.SetSatisfaction(promise.CountryId, group.Id,
                    Math.Clamp(cur + _config.BaseSupportLossPerBroken, 0, 100));
            }
            // Muhalefet/medya tepkisi: PoliticalUnrestSystem'e bildir
            PoliticalUnrestSystem.AddUnrestEvent(promise.CountryId, "broken_promise", currentDay);
            GD.Print($"[PromiseSystem] {promise.CountryId}: VAAT KIRILDI — '{promise.Description}' (Credibility: {cred.CredibilityScore:F1}, Broken: {cred.PromisesBroken})");
        }

        cred.LastUpdateDay = currentDay;
    }

    /// <summary>Seçim sonucu: oyuncu kazandıysa aktif vaatler devam eder, kaybettiyse hepsi Expired olur.</summary>
    public static void OnElectionResult(string countryId, bool won, long currentDay)
    {
        if (!_promises.TryGetValue(countryId, out var promises)) return;

        if (!won)
        {
            // Seçim kaybedildi: tüm aktif vaatler Expired
            foreach (var p in promises)
            {
                if (p.Status == PromiseStatus.Active)
                {
                    p.Status = PromiseStatus.Expired;
                }
            }
            // Credibility cezası (iktidar değişimi)
            if (_credibility.TryGetValue(countryId, out var cred))
            {
                cred.CredibilityScore = Math.Max(_config.MinCredibility, cred.CredibilityScore - 10.0);
                cred.LastUpdateDay = currentDay;
            }
            GD.Print($"[PromiseSystem] {countryId}: seçim kaybedildi — aktif vaatler iptal, Credibility -10");
        }
        else
        {
            // Seçim kazanıldı: vaatler devam eder, küçük Credibility bonusu
            if (_credibility.TryGetValue(countryId, out var cred))
            {
                cred.CredibilityScore = Math.Min(_config.MaxCredibility, cred.CredibilityScore + 2.0);
                cred.LastUpdateDay = currentDay;
            }
            GD.Print($"[PromiseSystem] {countryId}: seçim kazanıldı — vaatler devam ediyor, Credibility +2");
        }
    }

    /// <summary>Ülke için güvenilirlik skorunu döner (0-100).</summary>
    public static double GetCredibility(string countryId)
    {
        return _credibility.TryGetValue(countryId, out var cred) ? cred.CredibilityScore : 50.0;
    }

    /// <summary>Ülke için aktif vaatleri döner.</summary>
    public static List<Promise> GetActivePromises(string countryId)
    {
        if (!_promises.TryGetValue(countryId, out var list)) return new List<Promise>();
        return list.Where(p => p.Status == PromiseStatus.Active).ToList();
    }

    /// <summary>Ülke için tüm vaat geçmişini döner.</summary>
    public static List<Promise> GetAllPromises(string countryId)
    {
        if (!_promises.TryGetValue(countryId, out var list)) return new List<Promise>();
        return list.OrderByDescending(p => p.CreatedDay).ToList();
    }

    /// <summary>Credibility'ye dayalı oy tahmini etkisi (ElectionSystem.GetVotePrediction içinde kullanılır).</summary>
    public static double GetCredibilityVoteEffect(string countryId)
    {
        double cred = GetCredibility(countryId);
        // 50 = nötr, 100 = +5 oy, 0 = -10 oy
        return (cred - 50.0) * 0.2;
    }

    // ===== Save/Load =====

    public class PromiseSave
    {
        public PromiseData[] Promises = Array.Empty<PromiseData>();
        public CredibilityData[] Credibility = Array.Empty<CredibilityData>();
    }

    public class PromiseData
    {
        public string Id = "";
        public string CountryId = "";
        public string Category = "";
        public string Description = "";
        public string TargetIndicator = "";
        public double TargetValue = 0.0;
        public int Direction = 0; // PromiseDirection enum
        public long CreatedDay = 0;
        public long DeadlineDay = 0;
        public int Status = 0; // PromiseStatus enum
        public double Progress = 0.0;
        public string SourceActionId = "";
    }

    public static PromiseSave GetSaveData()
    {
        var save = new PromiseSave
        {
            Promises = _promises.SelectMany(kv => kv.Value.Select(p => new PromiseData
            {
                Id = p.Id,
                CountryId = p.CountryId,
                Category = p.Category,
                Description = p.Description,
                TargetIndicator = p.TargetIndicator,
                TargetValue = p.TargetValue,
                Direction = (int)p.Direction,
                CreatedDay = p.CreatedDay,
                DeadlineDay = p.DeadlineDay,
                Status = (int)p.Status,
                Progress = p.Progress,
                SourceActionId = p.SourceActionId
            })).ToArray(),
            Credibility = _credibility.Values.Select(c => new CredibilityData
            {
                CountryId = c.CountryId,
                CredibilityScore = c.CredibilityScore,
                PromisesMade = c.PromisesMade,
                PromisesKept = c.PromisesKept,
                PromisesBroken = c.PromisesBroken,
                LastUpdateDay = c.LastUpdateDay
            }).ToArray()
        };
        return save;
    }

    public static void LoadSaveData(PromiseSave data)
    {
        if (data == null) return;

        _promises.Clear();
        _credibility.Clear();

        if (data.Promises != null)
        {
            foreach (var pd in data.Promises)
            {
                if (string.IsNullOrEmpty(pd.CountryId)) continue;
                if (!_promises.ContainsKey(pd.CountryId))
                    _promises[pd.CountryId] = new List<Promise>();

                _promises[pd.CountryId].Add(new Promise
                {
                    Id = pd.Id,
                    CountryId = pd.CountryId,
                    Category = pd.Category,
                    Description = pd.Description,
                    TargetIndicator = pd.TargetIndicator,
                    TargetValue = pd.TargetValue,
                    Direction = (PromiseDirection)pd.Direction,
                    CreatedDay = pd.CreatedDay,
                    DeadlineDay = pd.DeadlineDay,
                    Status = (PromiseStatus)pd.Status,
                    Progress = pd.Progress,
                    SourceActionId = pd.SourceActionId
                });
            }
        }

        if (data.Credibility != null)
        {
            foreach (var cd in data.Credibility)
            {
                if (string.IsNullOrEmpty(cd.CountryId)) continue;
                _credibility[cd.CountryId] = cd;
            }
        }

        // Eksik ülkeler için varsayılan credibility oluştur
        foreach (var c in CountryDatabase.All())
        {
            if (!_promises.ContainsKey(c.Id)) _promises[c.Id] = new List<Promise>();
            if (!_credibility.ContainsKey(c.Id))
            {
                _credibility[c.Id] = new CredibilityData
                {
                    CountryId = c.Id,
                    CredibilityScore = _config.DefaultCredibility,
                    PromisesMade = 0,
                    PromisesKept = 0,
                    PromisesBroken = 0,
                    LastUpdateDay = 0
                };
            }
        }

        GD.Print($"[PromiseSystem] LoadSaveData: {_promises.Values.Sum(l => l.Count)} vaat, {_credibility.Count} credibility yüklendi.");
    }
}
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M61.3: Ticaret Koridorları ve SeaZone Entegrasyonu
/// - Ülkeler arası ticaret koridorları (kara/deniz/hava)
/// - Deniz güzergâhları SeaZoneSystem hakimiyetiyle güvenlik hesaplar
/// - Koridor baskını (korsanlık, ambargo, blokaj) etkisi
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class TradeRouteSystem
{
    // ===== Veri Modelleri =====

    public enum RouteType
    {
        Land,       // Kara koridoru (komşu ülke sınırı)
        Sea,        // Deniz koridoru (SeaZone bağlantısı)
        Air         // Hava koridoru (uzak mesafe, maliyetli)
    }

    public enum RouteStatus
    {
        Open,           // Açık ve güvenli
        Threatened,     // Riskli (düşük hakimiyet/ambargo)
        Blocked,        // Tam engellenmiş (savaş/ambargo)
        Disrupted       // Kısmen bozulmuş (korsanlık/krize)
    }

    public class TradeCorridor
    {
        public string Id = "";
        public string Name = "";
        public RouteType Type;
        public string OriginCountryId = "";      // Başlangıç ülke
        public string DestinationCountryId = ""; // Varış ülke
        public string[] SeaZoneIds = Array.Empty<string>(); // Geçtiği deniz bölgeleri (deniz koridorları için)
        public string[] TransitCountryIds = Array.Empty<string>(); // Geçiş ülkeleri (kara koridorları için)

        // Koridor durumu
        public RouteStatus Status = RouteStatus.Open;
        public double SecurityLevel = 1.0;       // 0.0-1.0 (1.0 = tam güvenli)
        public double BaseEfficiency = 1.0;      // Temel verimlilik çarpanı
        public double CurrentEfficiency = 1.0;   // Güncel verimlilik (baskın/ambargo etkisiyle)

        // Ekonomik etki
        public double DailyVolumeCapacity = 100.0; // Günlük maksimum hacim
        public double CurrentVolume = 0.0;         // Güncel ticaret hacmi
        public double TransitFeeIncome = 0.0;      // Geçiş ücreti geliri (günlük)

        // Risk faktörleri
        public double PiracyRisk = 0.0;            // 0.0-1.0 (korsanlık riski)
        public double EmbargoRisk = 0.0;           // 0.0-1.0 (ambargo riski)
        public int DaysUnderThreat = 0;            // Kaç gündür tehdit altındaysa
        public string LastThreatReason = "";

        public string Key => $"{OriginCountryId}-{DestinationCountryId}-{Type}";
    }

    public class CorridorIncident
    {
        public string Id = "";
        public string CorridorId = "";
        public string Reason = ""; // "piracy", "embargo", "blockade", "crisis", "war"
        public int DayStarted = 0;
        public int DurationDays = 0;
        public double Severity = 1.0; // 0.0-1.0 etki şiddeti
        public double EfficiencyLoss = 0.0; // Verimlilik kaybı çarpanı
        public string[] AffectedCountries = Array.Empty<string>();
        public bool Resolved = false;

        public string Key => $"{CorridorId}-{Reason}-{DayStarted}";
    }

    // ===== Konfigürasyon =====

    private class TradeRouteConfig
    {
        public double BaseLandEfficiency = 1.0;
        public double BaseSeaEfficiency = 0.85; // Deniz rotası biraz daha verimsiz
        public double BaseAirEfficiency = 0.5;  // Hava rotası en verimsiz ama hızlı

        public double PiracyBaseRisk = 0.05;
        public double PiracySupremacyThreshold = 65.0; // Bu hakimiyetin ALTINDA korsanlık artar
        public double PiracyMaxRisk = 0.4;

        public double EmbargoBlockMultiplier = 1.0; // Ambargo varken tam blokaj
        public double DisruptionRecoveryPerDay = 0.1; // Günlük toparlanma hızı

        public double TransitFeeRate = 0.02; // %2 geçiş ücreti
        public double MinSecurityForFullEfficiency = 0.7;

        public int MaxIncidentDurationDays = 365;
    }

    private const string ConfigPath = "res://Data/trade_routes.json";
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private static TradeRouteConfig _config = new();
    private static readonly Dictionary<string, TradeCorridor> _corridors = new();
    private static readonly Dictionary<string, CorridorIncident> _activeIncidents = new();
    private static bool _initialized = false;

    // ===== Public API =====

    public static IReadOnlyDictionary<string, TradeCorridor> Corridors => _corridors;
    // Soak test debug
    public static int GetRouteCount() => _corridors.Count;
    public static IReadOnlyDictionary<string, CorridorIncident> ActiveIncidents => _activeIncidents;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _corridors.Clear();
        _activeIncidents.Clear();

        // Ülke çiftleri arasında otomatik koridor oluştur
        GenerateCorridors();

        _initialized = true;
        GD.Print($"[TradeRouteSystem] {_corridors.Count} ticaret koridoru oluşturuldu.");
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
                GD.PrintErr($"[TradeRouteSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<TradeRouteConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[TradeRouteSystem] Config yüklendi: trade_routes.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[TradeRouteSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new TradeRouteConfig();
    }

    /// <summary>Tüm ülke çiftleri için koridorları otomatik oluşturur.</summary>
    private static void GenerateCorridors()
    {
        var allCountries = CountryDatabase.All().Where(c => c != null && !c.IsAnnexed).ToList();

        foreach (var origin in allCountries)
        {
            foreach (var dest in allCountries)
            {
                if (origin.Id == dest.Id) continue;

                // 1. Kara koridoru (komşuysa)
                if (AreNeighbors(origin.Id, dest.Id))
                {
                    CreateCorridor(origin.Id, dest.Id, RouteType.Land, Array.Empty<string>(), Array.Empty<string>());
                }

                // 2. Deniz koridoru (aynı deniz bölgesine komşuysa)
                var sharedZones = GetSharedSeaZones(origin.Id, dest.Id);
                if (sharedZones.Length > 0)
                {
                    CreateCorridor(origin.Id, dest.Id, RouteType.Sea, sharedZones, Array.Empty<string>());
                }

                // 3. Hava koridoru (her zaman mümkün, maliyetli)
                CreateCorridor(origin.Id, dest.Id, RouteType.Air, Array.Empty<string>(), Array.Empty<string>());
            }
        }
    }

    /// <summary>İki ülkenin komşu olup olmadığını kontrol eder.</summary>
    private static bool AreNeighbors(string countryA, string countryB)
    {
        var neighbors = NeighborSystem.GetNeighbors(countryA);
        return neighbors.Contains(countryB);
    }

    /// <summary>İki ülkenin paylaştığı deniz bölgelerini bulur.</summary>
    private static string[] GetSharedSeaZones(string countryA, string countryB)
    {
        var zonesA = SeaZoneSystem.All
            .Where(z => z.AdjacentCountryIds.Contains(countryA, StringComparer.OrdinalIgnoreCase))
            .Select(z => z.Id)
            .ToHashSet();

        var zonesB = SeaZoneSystem.All
            .Where(z => z.AdjacentCountryIds.Contains(countryB, StringComparer.OrdinalIgnoreCase))
            .Select(z => z.Id)
            .ToHashSet();

        zonesA.IntersectWith(zonesB);
        return zonesA.ToArray();
    }

    /// <summary>Yeni bir koridor oluşturur.</summary>
    private static void CreateCorridor(string origin, string dest, RouteType type, string[] seaZones, string[] transitCountries)
    {
        string first = string.Compare(origin, dest, StringComparison.Ordinal) < 0 ? origin : dest;
        string second = string.Compare(origin, dest, StringComparison.Ordinal) < 0 ? dest : origin;
        string id = $"{first}-{second}-{type}";

        if (_corridors.ContainsKey(id)) return;

        double baseEff = type switch
        {
            RouteType.Land => _config.BaseLandEfficiency,
            RouteType.Sea => _config.BaseSeaEfficiency,
            RouteType.Air => _config.BaseAirEfficiency,
            _ => 1.0
        };

        var corridor = new TradeCorridor
        {
            Id = id,
            Name = $"{CountryDatabase.Get(origin)?.Name ?? origin} ↔ {CountryDatabase.Get(dest)?.Name ?? dest} ({type})",
            Type = type,
            OriginCountryId = origin,
            DestinationCountryId = dest,
            SeaZoneIds = seaZones,
            TransitCountryIds = transitCountries,
            BaseEfficiency = baseEff,
            CurrentEfficiency = baseEff,
            SecurityLevel = 1.0,
            Status = RouteStatus.Open
        };

        _corridors[id] = corridor;
    }

    // ===== Günlük Tick =====

    /// <summary>Günlük tick: koridor güvenliğini güncelle, baskınları işle, verimliliği hesapla.</summary>
    public static void DailyTick(long currentDay)
    {
        if (!_initialized) return;

        foreach (var corridor in _corridors.Values)
        {
            UpdateCorridorSecurity(corridor, currentDay);
            UpdateCorridorEfficiency(corridor);
            ProcessIncidents(corridor, currentDay);
        }

        // Süresi dolan olayları temizle
        for (int i = _activeIncidents.Count - 1; i >= 0; i--)
        {
            var incident = _activeIncidents.Values.ElementAt(i);
            if (incident.Resolved || currentDay - incident.DayStarted >= incident.DurationDays)
            {
                ResolveIncident(incident);
                _activeIncidents.Remove(incident.Key);
            }
        }

        // Her 30 günde bir özet log
        if (currentDay % 30 == 0)
        {
            LogCorridorSummary(currentDay);
        }
    }

    /// <summary>Koridor güvenliğini günceller (SeaZone hakimiyeti, ambargo, savaş).</summary>
    private static void UpdateCorridorSecurity(TradeCorridor corridor, long currentDay)
    {
        double security = 1.0;
        double piracyRisk = 0.0;
        double embargoRisk = 0.0;
        string threatReason = "";

        // 1. Deniz koridorları için SeaZone hakimiyeti
        if (corridor.Type == RouteType.Sea && corridor.SeaZoneIds.Length > 0)
        {
            double totalSupremacy = 0.0;
            int zoneCount = 0;

            foreach (var zoneId in corridor.SeaZoneIds)
            {
                // Her iki ülke için de hakimiyeti kontrol et
                float supA = SeaZoneSystem.Supremacy(zoneId, corridor.OriginCountryId);
                float supB = SeaZoneSystem.Supremacy(zoneId, corridor.DestinationCountryId);
                float avgSup = (supA + supB) / 2.0f;

                totalSupremacy += avgSup;
                zoneCount++;
            }

            if (zoneCount > 0)
            {
                double avgSupremacy = totalSupremacy / zoneCount;
                security = avgSupremacy / 100.0; // 0-1 aralığına normalize

                // Korsanlık riski: hakimiyet düşükse artar
                if (avgSupremacy < _config.PiracySupremacyThreshold)
                {
                    double deficit = (_config.PiracySupremacyThreshold - avgSupremacy) / _config.PiracySupremacyThreshold;
                    piracyRisk = _config.PiracyBaseRisk + deficit * _config.PiracyMaxRisk;
                    threatReason = "düşük_deniz_hakimiyeti";
                }
            }
        }

        // 2. Kara koridorları için geçiş ülke ilişkileri
        if (corridor.Type == RouteType.Land && corridor.TransitCountryIds.Length > 0)
        {
            double minRelation = 100.0;
            foreach (var transitId in corridor.TransitCountryIds)
            {
                int rel1 = DiplomacySystem.GetRelation(corridor.OriginCountryId, transitId);
                int rel2 = DiplomacySystem.GetRelation(corridor.DestinationCountryId, transitId);
                minRelation = Math.Min(minRelation, Math.Min(rel1, rel2));
            }
            security *= Math.Clamp(minRelation / 100.0, 0.1, 1.0);
            if (minRelation < 0) threatReason = "düşük_geçiş_ilişkisi";
        }

        // 3. Aktif ambargolar (BilateralTradeSystem entegrasyonu)
        // UN onayı gerekmeyen ambargolar (RequiresUNApproval=false) da aktif sayılır
        var embargoAB = BilateralTradeSystem.GetActiveEmbargoesFor(corridor.OriginCountryId)
            .FirstOrDefault(e => e.TargetId == corridor.DestinationCountryId && e.Active && (e.UNApproved || !e.RequiresUNApproval));
        var embargoBA = BilateralTradeSystem.GetActiveEmbargoesFor(corridor.DestinationCountryId)
            .FirstOrDefault(e => e.TargetId == corridor.OriginCountryId && e.Active && (e.UNApproved || !e.RequiresUNApproval));

        if (embargoAB != null || embargoBA != null)
        {
            embargoRisk = 1.0;
            security = 0.0;
            threatReason = "ambargo";
        }

        // 4. Savaş kontrolü
        bool atWar = WarSystem.ActiveWars.Any(w => !w.IsEnded &&
            ((w.AttackerId == corridor.OriginCountryId && w.DefenderId == corridor.DestinationCountryId) ||
             (w.AttackerId == corridor.DestinationCountryId && w.DefenderId == corridor.OriginCountryId)));

        if (atWar)
        {
            security = 0.0;
            threatReason = "savaş";
        }

        // Durum güncelle
        corridor.SecurityLevel = Math.Clamp(security, 0.0, 1.0);
        corridor.PiracyRisk = Math.Clamp(piracyRisk, 0.0, 1.0);
        corridor.EmbargoRisk = Math.Clamp(embargoRisk, 0.0, 1.0);

        // Status belirle
        if (security <= 0.0)
            corridor.Status = RouteStatus.Blocked;
        else if (security < _config.MinSecurityForFullEfficiency || piracyRisk > 0.1 || embargoRisk > 0.1)
            corridor.Status = RouteStatus.Threatened;
        else
            corridor.Status = RouteStatus.Open;

        // Tehdit altındaki gün sayacı
        if (corridor.Status != RouteStatus.Open)
        {
            corridor.DaysUnderThreat++;
            if (!string.IsNullOrEmpty(threatReason))
                corridor.LastThreatReason = threatReason;
        }
        else
        {
            corridor.DaysUnderThreat = 0;
            corridor.LastThreatReason = "";
        }
    }

    /// <summary>Koridor verimliliğini hesaplar.</summary>
    private static void UpdateCorridorEfficiency(TradeCorridor corridor)
    {
        double targetEfficiency = corridor.BaseEfficiency * corridor.SecurityLevel;

        // Korsanlık/ambargo cezası
        targetEfficiency *= (1.0 - corridor.PiracyRisk * 0.5);
        targetEfficiency *= (1.0 - corridor.EmbargoRisk);

        // Mevcut verimliliğe yumuşak geçiş (günlük %10 toparlanma/azalma)
        double diff = targetEfficiency - corridor.CurrentEfficiency;
        corridor.CurrentEfficiency += diff * _config.DisruptionRecoveryPerDay;
        corridor.CurrentEfficiency = Math.Clamp(corridor.CurrentEfficiency, 0.0, corridor.BaseEfficiency);
    }

    /// <summary>Aktif olayları işler.</summary>
    private static void ProcessIncidents(TradeCorridor corridor, long currentDay)
    {
        foreach (var incident in _activeIncidents.Values.Where(i => i.CorridorId == corridor.Id && !i.Resolved))
        {
            // Olay verimlilik kaybı uygula
            corridor.CurrentEfficiency *= (1.0 - incident.EfficiencyLoss);
            corridor.CurrentEfficiency = Math.Max(0.0, corridor.CurrentEfficiency);
            // Sadece zaten bloke değilse Disrupted yap (ambargo/savaş bloke öncelikli)
            if (corridor.Status != RouteStatus.Blocked)
                corridor.Status = RouteStatus.Disrupted;
        }
    }

    /// <summary>Yeni bir olay başlatır (korsanlık, blokaj, kriz vb.).</summary>
    public static bool TriggerIncident(string corridorId, string reason, double severity, int durationDays, long currentDay)
    {
        if (!_corridors.TryGetValue(corridorId, out var corridor)) return false;

        // Aynı nedenle aktif olay var mı?
        if (_activeIncidents.Values.Any(i => i.CorridorId == corridorId && i.Reason == reason && !i.Resolved))
            return false;

        double efficiencyLoss = severity * 0.5; // Maks %50 verimlilik kaybı

        var incident = new CorridorIncident
        {
            Id = $"{corridorId}_{reason}_{currentDay}",
            CorridorId = corridorId,
            Reason = reason,
            DayStarted = (int)currentDay,
            DurationDays = durationDays,
            Severity = Math.Clamp(severity, 0.0, 1.0),
            EfficiencyLoss = efficiencyLoss,
            AffectedCountries = new[] { corridor.OriginCountryId, corridor.DestinationCountryId },
            Resolved = false
        };

        _activeIncidents[incident.Key] = incident;

        // Geçiş ülke ilişkilerini etkile
        DiplomacySystem.ModifyRelation(corridor.OriginCountryId, corridor.DestinationCountryId, -5);
        DiplomacySystem.ModifyRelation(corridor.DestinationCountryId, corridor.OriginCountryId, -5);
        DiplomacySystem.IncreaseTension(1f);

        GD.Print($"[TradeRouteSystem] Olay başladı: {corridor.Name} — {reason} (şiddet: {severity:F2}, süre: {durationDays} gün)");
        return true;
    }

    /// <summary>Olayı çözer.</summary>
    private static void ResolveIncident(CorridorIncident incident)
    {
        if (_corridors.TryGetValue(incident.CorridorId, out var corridor))
        {
            // İlişki kısmi geri dönüş
            DiplomacySystem.ModifyRelation(corridor.OriginCountryId, corridor.DestinationCountryId, 2);
            DiplomacySystem.ModifyRelation(corridor.DestinationCountryId, corridor.OriginCountryId, 2);
        }

        incident.Resolved = true;
        GD.Print($"[TradeRouteSystem] Olay çözüldü: {incident.Key}");
    }

    /// <summary>Koridor özetini loglar.</summary>
    private static void LogCorridorSummary(long currentDay)
    {
        int open = _corridors.Values.Count(c => c.Status == RouteStatus.Open);
        int threatened = _corridors.Values.Count(c => c.Status == RouteStatus.Threatened);
        int blocked = _corridors.Values.Count(c => c.Status == RouteStatus.Blocked);
        int disrupted = _corridors.Values.Count(c => c.Status == RouteStatus.Disrupted);
        int activeIncidents = _activeIncidents.Values.Count(i => !i.Resolved);

        GD.Print($"[TradeRouteSystem] Gün {currentDay}: Koridorlar={_corridors.Count} (Açık={open}, Riskli={threatened}, Bloke={blocked}, Bozulmuş={disrupted}) | Aktif Olay={activeIncidents}");
    }

    // ===== Ekonomik Etki Hesaplamaları =====

    /// <summary>Bir ülke çifti için toplam ticaret verimliliğini alır.</summary>
    public static double GetTradeEfficiency(string countryA, string countryB)
    {
        double totalEff = 0.0;
        int count = 0;

        foreach (var corridor in _corridors.Values)
        {
            bool matches = (corridor.OriginCountryId == countryA && corridor.DestinationCountryId == countryB) ||
                          (corridor.OriginCountryId == countryB && corridor.DestinationCountryId == countryA);

            if (matches && corridor.Status != RouteStatus.Blocked)
            {
                totalEff += corridor.CurrentEfficiency;
                count++;
            }
        }

        return count > 0 ? totalEff / count : 0.0;
    }

    /// <summary>Bir ülke için geçiş geliri hesaplar (günlük).</summary>
    public static double GetTransitFeeIncome(string countryId)
    {
        double income = 0.0;

        foreach (var corridor in _corridors.Values)
        {
            // Ülke geçiş ülkesiyse veya hedef/kaynaksa
            bool isTransit = corridor.TransitCountryIds.Contains(countryId);
            bool isEndpoint = corridor.OriginCountryId == countryId || corridor.DestinationCountryId == countryId;

            if (isTransit || isEndpoint)
            {
                double volume = corridor.CurrentVolume;
                double fee = volume * _config.TransitFeeRate * corridor.CurrentEfficiency;
                income += fee;
            }
        }

        return income;
    }

    /// <summary>Koridor hacmini günceller (EconomySystem/BilateralTradeSystem tarafından çağrılır).</summary>
    public static void UpdateCorridorVolume(string countryA, string countryB, double volume)
    {
        string first = string.Compare(countryA, countryB, StringComparison.Ordinal) < 0 ? countryA : countryB;
        string second = string.Compare(countryA, countryB, StringComparison.Ordinal) < 0 ? countryB : countryA;

        foreach (var corridor in _corridors.Values)
        {
            bool matches = (corridor.OriginCountryId == first && corridor.DestinationCountryId == second) ||
                          (corridor.OriginCountryId == second && corridor.DestinationCountryId == first);

            if (matches)
            {
                corridor.CurrentVolume = Math.Max(0.0, volume);
            }
        }
    }

    // ===== Save / Load =====

    public class TradeRouteSave
    {
        public TradeCorridorSave[] Corridors = Array.Empty<TradeCorridorSave>();
        public CorridorIncidentSave[] ActiveIncidents = Array.Empty<CorridorIncidentSave>();
    }

    public class TradeCorridorSave
    {
        public string Id = "";
        public int Type = 0;
        public string OriginCountryId = "";
        public string DestinationCountryId = "";
        public string[] SeaZoneIds = Array.Empty<string>();
        public string[] TransitCountryIds = Array.Empty<string>();
        public int Status = 0;
        public double SecurityLevel = 1.0;
        public double BaseEfficiency = 1.0;
        public double CurrentEfficiency = 1.0;
        public double DailyVolumeCapacity = 100.0;
        public double CurrentVolume = 0.0;
        public double TransitFeeIncome = 0.0;
        public double PiracyRisk = 0.0;
        public double EmbargoRisk = 0.0;
        public int DaysUnderThreat = 0;
        public string LastThreatReason = "";
    }

    public class CorridorIncidentSave
    {
        public string Id = "";
        public string CorridorId = "";
        public string Reason = "";
        public int DayStarted = 0;
        public int DurationDays = 0;
        public double Severity = 1.0;
        public double EfficiencyLoss = 0.0;
        public string[] AffectedCountries = Array.Empty<string>();
        public bool Resolved = false;
    }

    public static TradeRouteSave GetSaveData()
    {
        return new TradeRouteSave
        {
            Corridors = _corridors.Values.Select(c => new TradeCorridorSave
            {
                Id = c.Id,
                Type = (int)c.Type,
                OriginCountryId = c.OriginCountryId,
                DestinationCountryId = c.DestinationCountryId,
                SeaZoneIds = c.SeaZoneIds,
                TransitCountryIds = c.TransitCountryIds,
                Status = (int)c.Status,
                SecurityLevel = c.SecurityLevel,
                BaseEfficiency = c.BaseEfficiency,
                CurrentEfficiency = c.CurrentEfficiency,
                DailyVolumeCapacity = c.DailyVolumeCapacity,
                CurrentVolume = c.CurrentVolume,
                TransitFeeIncome = c.TransitFeeIncome,
                PiracyRisk = c.PiracyRisk,
                EmbargoRisk = c.EmbargoRisk,
                DaysUnderThreat = c.DaysUnderThreat,
                LastThreatReason = c.LastThreatReason
            }).ToArray(),
            ActiveIncidents = _activeIncidents.Values.Select(i => new CorridorIncidentSave
            {
                Id = i.Id,
                CorridorId = i.CorridorId,
                Reason = i.Reason,
                DayStarted = i.DayStarted,
                DurationDays = i.DurationDays,
                Severity = i.Severity,
                EfficiencyLoss = i.EfficiencyLoss,
                AffectedCountries = i.AffectedCountries,
                Resolved = i.Resolved
            }).ToArray()
        };
    }

    public static void LoadSaveData(TradeRouteSave save)
    {
        if (save == null) return;

        const double MinEfficiency = 0.0;
        const double MaxEfficiency = 2.0;
        const double MinSecurity = 0.0;
        const double MaxSecurity = 1.0;
        const int MaxIncidentDays = 3650;

        _corridors.Clear();
        if (save.Corridors != null)
        {
            foreach (var c in save.Corridors)
            {
                // Validate
                if (CountryDatabase.Get(c.OriginCountryId) == null || CountryDatabase.Get(c.DestinationCountryId) == null)
                {
                    GD.PrintErr($"[TradeRouteSystem] LoadSaveData: Geçersiz ülke ID - Koridor atlanıyor: {c.Id}");
                    continue;
                }
                if (!Enum.IsDefined(typeof(RouteType), c.Type))
                {
                    GD.PrintErr($"[TradeRouteSystem] LoadSaveData: Geçersiz koridor tipi - Atlanıyor: {c.Id}");
                    continue;
                }
                if (!Enum.IsDefined(typeof(RouteStatus), c.Status))
                {
                    GD.PrintErr($"[TradeRouteSystem] LoadSaveData: Geçersiz koridor durumu - Atlanıyor: {c.Id}");
                    continue;
                }

                double sec = Math.Clamp(c.SecurityLevel, MinSecurity, MaxSecurity);
                double baseEff = Math.Clamp(c.BaseEfficiency, MinEfficiency, MaxEfficiency);
                double currEff = Math.Clamp(c.CurrentEfficiency, MinEfficiency, MaxEfficiency);
                double piracy = Math.Clamp(c.PiracyRisk, 0.0, 1.0);
                double embargo = Math.Clamp(c.EmbargoRisk, 0.0, 1.0);
                int daysThreat = Math.Max(0, c.DaysUnderThreat);

                if (_corridors.ContainsKey(c.Id))
                {
                    GD.PrintErr($"[TradeRouteSystem] LoadSaveData: Duplicate koridor ID - Atlanıyor: {c.Id}");
                    continue;
                }

                _corridors[c.Id] = new TradeCorridor
                {
                    Id = c.Id,
                    Name = $"{CountryDatabase.Get(c.OriginCountryId)?.Name ?? c.OriginCountryId} ↔ {CountryDatabase.Get(c.DestinationCountryId)?.Name ?? c.DestinationCountryId} ({(RouteType)c.Type})",
                    Type = (RouteType)c.Type,
                    OriginCountryId = c.OriginCountryId,
                    DestinationCountryId = c.DestinationCountryId,
                    SeaZoneIds = c.SeaZoneIds ?? Array.Empty<string>(),
                    TransitCountryIds = c.TransitCountryIds ?? Array.Empty<string>(),
                    Status = (RouteStatus)c.Status,
                    SecurityLevel = sec,
                    BaseEfficiency = baseEff,
                    CurrentEfficiency = currEff,
                    DailyVolumeCapacity = Math.Max(0, c.DailyVolumeCapacity),
                    CurrentVolume = Math.Max(0, c.CurrentVolume),
                    TransitFeeIncome = Math.Max(0, c.TransitFeeIncome),
                    PiracyRisk = piracy,
                    EmbargoRisk = embargo,
                    DaysUnderThreat = daysThreat,
                    LastThreatReason = c.LastThreatReason ?? ""
                };
            }
        }

        _activeIncidents.Clear();
        if (save.ActiveIncidents != null)
        {
            foreach (var i in save.ActiveIncidents)
            {
                // Validate
                if (!_corridors.ContainsKey(i.CorridorId))
                {
                    GD.PrintErr($"[TradeRouteSystem] LoadSaveData: Bilinmeyen koridor - Olay atlanıyor: {i.Id}");
                    continue;
                }
                if (i.DurationDays < 0) i.DurationDays = 0;
                if (i.DurationDays > MaxIncidentDays) i.DurationDays = MaxIncidentDays;
                double sev = Math.Clamp(i.Severity, 0.0, 1.0);
                double loss = Math.Clamp(i.EfficiencyLoss, 0.0, 1.0);

                if (_activeIncidents.ContainsKey(i.Id))
                {
                    GD.PrintErr($"[TradeRouteSystem] LoadSaveData: Duplicate olay ID - Atlanıyor: {i.Id}");
                    continue;
                }

                _activeIncidents[i.Id] = new CorridorIncident
                {
                    Id = i.Id,
                    CorridorId = i.CorridorId,
                    Reason = i.Reason ?? "",
                    DayStarted = Math.Max(0, i.DayStarted),
                    DurationDays = i.DurationDays,
                    Severity = sev,
                    EfficiencyLoss = loss,
                    AffectedCountries = i.AffectedCountries ?? Array.Empty<string>(),
                    Resolved = i.Resolved
                };
            }
        }

        GD.Print($"[TradeRouteSystem] State yüklendi — Koridor: {_corridors.Count}, Aktif Olay: {_activeIncidents.Count}");
    }

    // ===== Getters (UI için) =====

    public static List<TradeCorridor> GetCorridorsFor(string countryId) =>
        _corridors.Values.Where(c => c.OriginCountryId == countryId || c.DestinationCountryId == countryId).ToList();

    public static List<TradeCorridor> GetCorridorsByType(RouteType type) =>
        _corridors.Values.Where(c => c.Type == type).ToList();

    public static bool IsInitialized => _initialized;
}
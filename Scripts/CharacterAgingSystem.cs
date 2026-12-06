using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M63.2: Karakter Yaşlanması, Sağlık & Enerji
/// - Yıllar ilerledikçe liderin yaşlanması, sağlık krizleri ve aksiyon/karizma değişimleri
/// - Deterministik RNG, A==B save/load koruması
/// - Oyuncu karakteri + AI liderler için (AI liderler LeaderSystem'de)
/// </summary>
public static class CharacterAgingSystem
{
    // ===== Veri Modelleri =====

    /// <summary>
    /// Sağlık durumu (her yıl güncellenir)
    /// </summary>
    public class HealthState
    {
        public int Health { get; set; } = 100;          // 0-100
        public int Energy { get; set; } = 100;          // 0-100
        public int Stress { get; set; } = 0;            // 0-100 (stres seviyesi)
        public int Age { get; set; } = 35;              // Yaş
        public int YearsInOffice { get; set; } = 0;     // İktidarda geçen yıl sayısı
        public List<HealthEvent> History { get; set; } = new(); // Sağlık olayları geçmişi
        public int LastHealthCheckDay { get; set; } = 0;
        public bool HasChronicCondition { get; set; } = false;
        public string ChronicConditionId { get; set; } = "";
        public int ChronicConditionSeverity { get; set; } = 0;
    }

    /// <summary>
    /// Sağlık olayı (hastalık, kaza, stres vb.)
    /// </summary>
    public class HealthEvent
    {
        public string Id { get; set; }
        public int Day { get; set; }
        public int Age { get; set; }
        public HealthEventType Type { get; set; }
        public string Description { get; set; }
        public int HealthImpact { get; set; }      // Sağlık değişimi (-/+)
        public int EnergyImpact { get; set; }      // Enerji değişimi (-/+)
        public int StressImpact { get; set; }      // Stres değişimi (-/+)
        public int DurationDays { get; set; }      // Etki süresi
        public bool IsResolved { get; set; } = false;
        public int ResolvedDay { get; set; } = 0;
    }

    public enum HealthEventType
    {
        MinorIllness,       // Hafif hastalık (grip, soğuk)
        MajorIllness,       // Ciddi hastalık
        ChronicOnset,       // Kronik hastalık başlangıcı
        ChronicFlareup,     // Kronik hastalık alevlenmesi
        Injury,             // Kaza / yaralanma
        StressBurnout,      // Tükenmişlik
        MentalHealth,       // Ruh sağlığı
        Recovery,           // İyileşme
        Checkup             // Rutin kontrol
    }

    /// <summary>
    /// Kronik hastalık tanımı (Data/health_conditions.json'dan yüklenir)
    /// </summary>
    public class ChronicConditionDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int MinAge { get; set; } = 50;
        public double BaseChancePerYear { get; set; } = 0.02;
        public int HealthPenalty { get; set; } = 10;
        public int EnergyPenalty { get; set; } = 15;
        public int StressPenalty { get; set; } = 10;
        public int CharismaPenalty { get; set; } = 5;
        public int AdministrationPenalty { get; set; } = 5;
        public bool CanRecover { get; set; } = false;
        public double RecoveryChancePerYear { get; set; } = 0.05;
    }

    /// <summary>
    /// Sistem konfigürasyonu
    /// </summary>
    public class AgingConfig
    {
        public int NaturalAgingStartAge { get; set; } = 55;      // Doğal yaşlanma etkileri başlangıç yaşı
        public int HealthDeclinePerYearAfter60 { get; set; } = 2;  // 60 yaş sonrası yıllık sağlık düşüşü
        public int EnergyDeclinePerYearAfter65 { get; set; } = 3;  // 65 yaş sonrası yıllık enerji düşüşü
        public int StressGainPerYearInOffice { get; set; } = 5;    // İktidarda yıl başına stres artışı
        public int MaxStress { get; set; } = 100;
        public int StressDecayPerYearOutOfOffice { get; set; } = 15; // İktidardan sonra yıllık stres azalması
        public int HealthEventBaseChance { get; set; } = 5;        // Temel sağlık olayı şansı (%)
        public int HealthEventAgeMultiplier { get; set; } = 1;     // Yaş çarpanı
        public int CriticalHealthThreshold { get; set; } = 30;     // Kritik sağlık eşiği
        public int RetirementAge { get; set; } = 75;               // Otomatik emeklilik yaşı
        public int MandatoryRetirementAge { get; set; } = 80;      // Zorunlu emeklilik yaşı
    }

    // ===== State =====

    private class AgingData
    {
        public List<ChronicConditionDef> ChronicConditions { get; set; } = new();
        public AgingConfig Config { get; set; } = new();
    }

    private static AgingData _data;
    private static AgingConfig _config;
    private static readonly Dictionary<string, ChronicConditionDef> _chronicDefs = new();
    private static readonly Dictionary<string, HealthState> _healthStates = new(); // countryId -> HealthState
    private static bool _initialized;
    private static bool _dataLoaded;
    private static GameManager GM => GameManager.Instance;

    // ===== Public API =====

    public static IReadOnlyDictionary<string, HealthState> HealthStates => _healthStates;
    public static IReadOnlyDictionary<string, ChronicConditionDef> ChronicDefs => _chronicDefs;
    public static bool IsInitialized => _initialized;

    /// <summary>
    /// Ülke lideri için sağlık durumu alır (yoksa oluşturur).
    /// </summary>
    public static HealthState GetHealthState(string countryId)
    {
        if (!_healthStates.TryGetValue(countryId, out var hs))
        {
            hs = new HealthState();
            _healthStates[countryId] = hs;
        }
        return hs;
    }

    /// <summary>
    /// Oyuncu karakteri için sağlık durumu.
    /// </summary>
    public static HealthState GetPlayerHealthState()
    {
        string playerId = GM?.PlayerCountryId ?? "";
        if (string.IsNullOrEmpty(playerId)) return null;
        return GetHealthState(playerId);
    }

    /// <summary>
    /// Sistem başlatma (veri yükleme).
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;
        LoadData();
        _initialized = true;
        GD.Print($"CharacterAgingSystem: başlatıldı — Kronik hastalık={_chronicDefs.Count}");
    }

    /// <summary>
    /// Yeni oyun için tam sıfırlama.
    /// </summary>
    public static void ResetForNewGame()
    {
        _healthStates.Clear();
        _initialized = false;
        _dataLoaded = false;
        GD.Print("CharacterAgingSystem: yeni oyun için sıfırlandı.");
    }

    /// <summary>
    /// Günlük tick: Yaşlanma, sağlık, enerji, stres, olay işleme.
    /// Her yılın 1. günü (Ocak 1) yaşlanma tetiklenir.
    /// </summary>
    public static void DailyTick()
    {
        if (!_initialized) return;

        int today = GM?.TotalDays ?? 0;
        if (today <= 0) return;

        // Tüm ülkeler için (AI + oyuncu)
        foreach (var countryData in CountryDatabase.All())
        {
            if (countryData == null || countryData.IsAnnexed) continue;

            var hs = GetHealthState(countryData.Id);
            if (hs == null) continue;

            // Lider yaşı: Oyuncu karakteri Character.Age'den, AI liderler LeaderSystem'den
            int leaderAge = GetLeaderAge(countryData.Id);
            if (leaderAge > 0 && hs.Age != leaderAge)
            {
                hs.Age = leaderAge;
            }

            // Yıllık yaşlanma kontrolü (her yıl 1 Ocak'ta)
            if (GM?.CurrentDate.Month == 1 && GM?.CurrentDate.Day == 1)
            {
                ProcessAnnualAging(countryData.Id, hs, today);
            }

            // Günlük enerji/stres toparlanması (yavaş)
            ProcessDailyRecovery(hs);

            // Aktif sağlık olaylarını işle
            ProcessActiveHealthEvents(hs, today);
        }
    }

    /// <summary>
    /// Yıllık yaşlanma işlemi (her yıl 1 Ocak'ta).
    /// </summary>
    private static void ProcessAnnualAging(string countryId, HealthState hs, int currentDay)
    {
        // Yaş artır (Character.Age zaten GameManager'da artırılıyor, ama AI liderler için burada)
        // Oyuncu için GameManager.DailyTick'te PlayerCharacter.Age++ yapılıyor.
        // AI liderler için LeaderSystem'de yaşlanma yok, bu yüzden burada simüle ediyoruz.
        if (!IsPlayerCountry(countryId))
        {
            hs.Age += 1;
        }

        // İktidarda geçen yıl sayısı
        if (IsCountryInPower(countryId))
        {
            hs.YearsInOffice += 1;
            hs.Stress = Math.Min(_config.MaxStress, hs.Stress + _config.StressGainPerYearInOffice);
        }
        else
        {
            // İktidar dışındaysa stres azalır
            hs.Stress = Math.Max(0, hs.Stress - _config.StressDecayPerYearOutOfOffice);
        }

        // Doğal yaşlanma etkileri
        if (hs.Age >= _config.NaturalAgingStartAge)
        {
            // Sağlık düşüşü (60 yaş sonrası hızlanır)
            if (hs.Age >= 60)
            {
                int healthLoss = _config.HealthDeclinePerYearAfter60;
                if (hs.Age >= 70) healthLoss *= 2; // 70 sonrası 2 kat
                if (hs.Age >= 80) healthLoss *= 2; // 80 sonrası 4 kat
                hs.Health = Math.Max(0, hs.Health - healthLoss);
            }

            // Enerji düşüşü (65 yaş sonrası hızlanır)
            if (hs.Age >= 65)
            {
                int energyLoss = _config.EnergyDeclinePerYearAfter65;
                if (hs.Age >= 75) energyLoss *= 2;
                hs.Energy = Math.Max(0, hs.Energy - energyLoss);
            }
        }

        // Kronik hastalık kontrolü
        CheckChronicConditions(countryId, hs, currentDay);

        // Rastgele sağlık olayı kontrolü
        CheckRandomHealthEvent(countryId, hs, currentDay);

        // Emeklilik / zorunlu ayrılma kontrolü
        CheckRetirement(countryId, hs);

        // Lider niteliklerini sağlık/enerji/stres durumuna göre ayarla
        ApplyHealthEffectsToTraits(countryId, hs);

        // Log
        GD.Print($"[CharacterAging] {countryId} yaş={hs.Age}, sağlık={hs.Health}, enerji={hs.Energy}, stres={hs.Stress}, iktidar_yılı={hs.YearsInOffice}, kronik={hs.HasChronicCondition}");

        hs.LastHealthCheckDay = currentDay;
    }

    /// <summary>
    /// Günlük toparlanma (enerji/stres yavaşça dolar).
    /// </summary>
    private static void ProcessDailyRecovery(HealthState hs)
    {
        // Enerji çok yavaş dolar (günde 0.1)
        if (hs.Energy < 100)
        {
            hs.Energy = Math.Min(100, hs.Energy + 1); // Gerçekte 0.1/gün, int için günde 1 puan (yıl 365 puan = tam dolum)
        }

        // Stres çok yavaş azalır (günde 0.05)
        if (hs.Stress > 0 && !IsCountryInPower(GetCountryIdFromHealthState(hs)))
        {
            hs.Stress = Math.Max(0, hs.Stress - 1); // ~18 puan/yıl
        }
    }

    /// <summary>
    /// Aktif sağlık olaylarını işler (süre dolduğunda çözülür).
    /// </summary>
    private static void ProcessActiveHealthEvents(HealthState hs, int currentDay)
    {
        foreach (var evt in hs.History.Where(e => !e.IsResolved).ToList())
        {
            if (currentDay >= evt.Day + evt.DurationDays)
            {
                evt.IsResolved = true;
                evt.ResolvedDay = currentDay;

                // Olay bittiğinde etkileri geri al (negatif etkiler için)
                if (evt.HealthImpact < 0) hs.Health = Math.Min(100, hs.Health - evt.HealthImpact);
                if (evt.EnergyImpact < 0) hs.Energy = Math.Min(100, hs.Energy - evt.EnergyImpact);
                if (evt.StressImpact < 0) hs.Stress = Math.Max(0, hs.Stress - evt.StressImpact);

                GD.Print($"[CharacterAging] {GetCountryIdFromHealthState(hs)} sağlık olayı çözüldü: {evt.Type} (gün {evt.DurationDays})");
            }
        }
    }

    /// <summary>
    /// Kronik hastalık başlangıcı / alevlenmesi kontrolü.
    /// </summary>
    private static void CheckChronicConditions(string countryId, HealthState hs, int currentDay)
    {
        if (hs.HasChronicCondition)
        {
            var def = _chronicDefs.GetValueOrDefault(hs.ChronicConditionId);
            if (def != null && def.CanRecover)
            {
                // İyileşme şansı
                ulong seed = DeterministicRNG.HashString($"chronic_recovery:{countryId}:{currentDay}");
                double rng = (seed % 10000) / 10000.0;
                if (rng < def.RecoveryChancePerYear)
                {
                    hs.HasChronicCondition = false;
                    hs.ChronicConditionId = "";
                    hs.ChronicConditionSeverity = 0;

                    // Etkileri geri al
                    hs.Health = Math.Min(100, hs.Health + def.HealthPenalty);
                    hs.Energy = Math.Min(100, hs.Energy + def.EnergyPenalty);
                    hs.Stress = Math.Max(0, hs.Stress - def.StressPenalty);

                    AddHealthEvent(countryId, hs, new HealthEvent
                    {
                        Id = $"HEALTH-{countryId}-recovery-{currentDay}",
                        Day = currentDay,
                        Age = hs.Age,
                        Type = HealthEventType.Recovery,
                        Description = $"Kronik hastalık iyileşti: {def.Name}",
                        HealthImpact = def.HealthPenalty,
                        EnergyImpact = def.EnergyPenalty,
                        StressImpact = -def.StressPenalty,
                        DurationDays = 0
                    });

                    GD.Print($"[CharacterAging] {countryId} kronik hastalık iyileşti: {def.Name}");
                    return;
                }
            }

            // Alevlenme şansı (yıl başına %10)
            ulong flareSeed = DeterministicRNG.HashString($"chronic_flareup:{countryId}:{currentDay}");
            double flareRng = (flareSeed % 100) / 100.0;
            if (flareRng < 0.10)
            {
                hs.ChronicConditionSeverity = Math.Min(100, hs.ChronicConditionSeverity + 10);

                AddHealthEvent(countryId, hs, new HealthEvent
                {
                    Id = $"HEALTH-{countryId}-flareup-{currentDay}",
                    Day = currentDay,
                    Age = hs.Age,
                    Type = HealthEventType.ChronicFlareup,
                    Description = $"Kronik hastalık alevlendi: {def?.Name ?? hs.ChronicConditionId}",
                    HealthImpact = -5,
                    EnergyImpact = -10,
                    StressImpact = 10,
                    DurationDays = 30
                });

                hs.Health = Math.Max(0, hs.Health - 5);
                hs.Energy = Math.Max(0, hs.Energy - 10);
                hs.Stress = Math.Min(_config.MaxStress, hs.Stress + 10);
            }
        }
        else
        {
            // Yeni kronik hastalık riski (yaş ve stres bazlı)
            foreach (var def in _chronicDefs.Values.Where(d => hs.Age >= d.MinAge))
            {
                double chance = def.BaseChancePerYear;
                // Yaş çarpanı
                chance *= 1.0 + (hs.Age - def.MinAge) * 0.05;
                // Stres çarpanı
                chance *= 1.0 + hs.Stress / 100.0 * 0.5;

                ulong seed = DeterministicRNG.HashString($"chronic_onset:{countryId}:{def.Id}:{currentDay}");
                double rng = (seed % 10000) / 10000.0;
                if (rng < chance)
                {
                    hs.HasChronicCondition = true;
                    hs.ChronicConditionId = def.Id;
                    hs.ChronicConditionSeverity = 20;

                    // Etkileri uygula
                    hs.Health = Math.Max(0, hs.Health - def.HealthPenalty);
                    hs.Energy = Math.Max(0, hs.Energy - def.EnergyPenalty);
                    hs.Stress = Math.Min(_config.MaxStress, hs.Stress + def.StressPenalty);

                    AddHealthEvent(countryId, hs, new HealthEvent
                    {
                        Id = $"HEALTH-{countryId}-chronic_onset-{currentDay}",
                        Day = currentDay,
                        Age = hs.Age,
                        Type = HealthEventType.ChronicOnset,
                        Description = $"Kronik hastalık teşhisi: {def.Name}",
                        HealthImpact = -def.HealthPenalty,
                        EnergyImpact = -def.EnergyPenalty,
                        StressImpact = def.StressPenalty,
                        DurationDays = 3650 // Süresiz (10 yıl)
                    });

                    GD.Print($"[CharacterAging] {countryId} yeni kronik hastalık: {def.Name} (yaş={hs.Age})");
                    break; // Yılda en fazla 1 kronik hastalık
                }
            }
        }
    }

    /// <summary>
    /// Rastgele sağlık olayı kontrolü (grip, kaza, tükenmişlik vb.).
    /// </summary>
    private static void CheckRandomHealthEvent(string countryId, HealthState hs, int currentDay)
    {
        // Temel şans + yaş çarpanı + stres çarpanı
        double chance = _config.HealthEventBaseChance / 100.0;
        chance *= 1.0 + (hs.Age - 40) * _config.HealthEventAgeMultiplier / 100.0;
        chance *= 1.0 + hs.Stress / 100.0 * 0.5;

        // Savaşta ise şans artar
        if (WarSystem.IsAtWarWith(countryId))
        {
            chance *= 1.5;
        }

        ulong seed = DeterministicRNG.HashString($"health_event:{countryId}:{currentDay}");
        double rng = (seed % 10000) / 10000.0;
        if (rng >= chance) return;

        // Olay türünü seç
        var eventType = SelectHealthEventType(hs);
        var evt = GenerateHealthEvent(countryId, hs, eventType, currentDay);
        if (evt != null)
        {
            AddHealthEvent(countryId, hs, evt);
            ApplyHealthEventEffects(hs, evt);
        }
    }

    /// <summary>
    /// Sağlık olayı türünü seçer (sağlık/enerji/stres durumuna göre).
    /// </summary>
    private static HealthEventType SelectHealthEventType(HealthState hs)
    {
        ulong seed = DeterministicRNG.HashString($"health_event_type:{GetCountryIdFromHealthState(hs)}:{hs.Age}:{hs.Health}:{hs.Energy}:{hs.Stress}");
        int roll = (int)(seed % 100);

        // Kritik sağlıkta ciddi hastalık ihtimali artar
        if (hs.Health <= _config.CriticalHealthThreshold)
        {
            if (roll < 50) return HealthEventType.MajorIllness;
            if (roll < 80) return HealthEventType.ChronicFlareup;
            return HealthEventType.Injury;
        }

        // Yüksek streste tükenmişlik
        if (hs.Stress >= 70)
        {
            if (roll < 40) return HealthEventType.StressBurnout;
            if (roll < 70) return HealthEventType.MentalHealth;
        }

        // Düşük enerjide hastalık
        if (hs.Energy <= 30)
        {
            if (roll < 50) return HealthEventType.MinorIllness;
            if (roll < 80) return HealthEventType.MajorIllness;
        }

        // Yaşlılıkta kaza riski
        if (hs.Age >= 70)
        {
            if (roll < 20) return HealthEventType.Injury;
        }

        // Varsayılan dağılım
        if (roll < 40) return HealthEventType.MinorIllness;
        if (roll < 70) return HealthEventType.MajorIllness;
        if (roll < 85) return HealthEventType.Injury;
        if (roll < 95) return HealthEventType.Checkup;
        return HealthEventType.StressBurnout;
    }

    /// <summary>
    /// Sağlık olayı oluşturur.
    /// </summary>
    private static HealthEvent GenerateHealthEvent(string countryId, HealthState hs, HealthEventType type, int currentDay)
    {
        ulong seed = DeterministicRNG.HashString($"health_event_gen:{countryId}:{type}:{currentDay}");
        int severity = (int)(seed % 20) + 5; // 5-24 arası şiddet

        return type switch
        {
            HealthEventType.MinorIllness => new HealthEvent
            {
                Id = $"HEALTH-{countryId}-minor_illness-{currentDay}",
                Day = currentDay,
                Age = hs.Age,
                Type = type,
                Description = "Hafif hastalık (grip/soğuk)",
                HealthImpact = -severity / 2,
                EnergyImpact = -severity,
                StressImpact = severity / 3,
                DurationDays = 7 + (int)(seed % 14)
            },
            HealthEventType.MajorIllness => new HealthEvent
            {
                Id = $"HEALTH-{countryId}-major_illness-{currentDay}",
                Day = currentDay,
                Age = hs.Age,
                Type = type,
                Description = "Ciddi hastalık",
                HealthImpact = -severity,
                EnergyImpact = -severity * 2,
                StressImpact = severity,
                DurationDays = 30 + (int)(seed % 60)
            },
            HealthEventType.Injury => new HealthEvent
            {
                Id = $"HEALTH-{countryId}-injury-{currentDay}",
                Day = currentDay,
                Age = hs.Age,
                Type = type,
                Description = "Kaza / yaralanma",
                HealthImpact = -severity,
                EnergyImpact = -severity,
                StressImpact = severity / 2,
                DurationDays = 14 + (int)(seed % 30)
            },
            HealthEventType.StressBurnout => new HealthEvent
            {
                Id = $"HEALTH-{countryId}-burnout-{currentDay}",
                Day = currentDay,
                Age = hs.Age,
                Type = type,
                Description = "İş tükenmişliği (burnout)",
                HealthImpact = -severity / 3,
                EnergyImpact = -severity * 2,
                StressImpact = severity * 2,
                DurationDays = 60 + (int)(seed % 60)
            },
            HealthEventType.MentalHealth => new HealthEvent
            {
                Id = $"HEALTH-{countryId}-mental-{currentDay}",
                Day = currentDay,
                Age = hs.Age,
                Type = type,
                Description = "Ruh sağlığı sorunu",
                HealthImpact = -severity / 2,
                EnergyImpact = -severity,
                StressImpact = severity * 3,
                DurationDays = 90 + (int)(seed % 90)
            },
            HealthEventType.Checkup => new HealthEvent
            {
                Id = $"HEALTH-{countryId}-checkup-{currentDay}",
                Day = currentDay,
                Age = hs.Age,
                Type = type,
                Description = "Rutin sağlık kontrolü",
                HealthImpact = 2,
                EnergyImpact = 5,
                StressImpact = -5,
                DurationDays = 1
            },
            _ => null
        };
    }

    /// <summary>
    /// Sağlık olayını geçmişe ekler.
    /// </summary>
    private static void AddHealthEvent(string countryId, HealthState hs, HealthEvent evt)
    {
        hs.History.Insert(0, evt);
        if (hs.History.Count > 50) hs.History.RemoveAt(hs.History.Count - 1);

        GD.Print($"[CharacterAging] {countryId} sağlık olayı: {evt.Type} - {evt.Description} (sağlık:{evt.HealthImpact:+#;-#;0}, enerji:{evt.EnergyImpact:+#;-#;0}, stres:{evt.StressImpact:+#;-#;0}, süre:{evt.DurationDays}gün)");
    }

    /// <summary>
    /// Sağlık olayının etkilerini uygular.
    /// </summary>
    private static void ApplyHealthEventEffects(HealthState hs, HealthEvent evt)
    {
        hs.Health = Math.Clamp(hs.Health + evt.HealthImpact, 0, 100);
        hs.Energy = Math.Clamp(hs.Energy + evt.EnergyImpact, 0, 100);
        hs.Stress = Math.Clamp(hs.Stress + evt.StressImpact, 0, _config.MaxStress);
    }

    /// <summary>
    /// Emeklilik / zorunlu ayrılma kontrolü.
    /// </summary>
    private static void CheckRetirement(string countryId, HealthState hs)
    {
        // Sadece oyuncu karakteri için (AI liderler için LeaderSystem ayrı yönetir)
        if (!IsPlayerCountry(countryId)) return;

        if (hs.Age >= _config.MandatoryRetirementAge)
        {
            // Zorunlu emeklilik - oyun kaybı veya halef devri (M63.3'te)
            GD.Print($"[CharacterAging] {countryId} ZORUNLU EMEKLİLİK YAŞINA ULAŞTI: {hs.Age} ≥ {_config.MandatoryRetirementAge}");
            // M63.3 SuccessionSystem bunu yakalayacak
        }
        else if (hs.Age >= _config.RetirementAge && hs.Health <= _config.CriticalHealthThreshold)
        {
            // Sağlık kritikse erken emeklilik önerisi
            GD.Print($"[CharacterAging] {countryId} EMEKLİLİK ÖNERİSİ: yaş={hs.Age}, sağlık={hs.Health}");
        }
    }

    /// <summary>
    /// Sağlık/enerji/stres durumuna göre lider niteliklerini etkiler.
    /// </summary>
    private static void ApplyHealthEffectsToTraits(string countryId, HealthState hs)
    {
        var leader = LeaderSystem.GetLeader(countryId);
        if (leader == null) return;

        // Oyuncu karakteri için Character niteliklerini etkile
        if (IsPlayerCountry(countryId) && GM?.PlayerCharacter != null)
        {
            var c = GM.PlayerCharacter;

            // Sağlık etkisi: Charisma ve Military
            if (hs.Health <= 50)
            {
                int penalty = (50 - hs.Health) / 10; // 5 puan başına -1
                c.Charisma = Math.Max(1, c.Charisma - penalty);
                c.Military = Math.Max(1, c.Military - penalty);
            }

            // Enerji etkisi: Administration ve Economy
            if (hs.Energy <= 50)
            {
                int penalty = (50 - hs.Energy) / 10;
                c.Administration = Math.Max(1, c.Administration - penalty);
                c.Economy = Math.Max(1, c.Economy - penalty);
            }

            // Stres etkisi: Intelligence ve Diplomacy
            if (hs.Stress >= 70)
            {
                int penalty = (hs.Stress - 70) / 10;
                c.Intelligence = Math.Max(1, c.Intelligence - penalty);
                c.Diplomacy = Math.Max(1, c.Diplomacy - penalty);
            }
        }

        // AI liderler için (LeaderSystem üzerinden)
        // LeaderSystem'deki nitelikler de etkilenebilir
        // Not: LeaderSystem nitelikleri salt okunur, bu yüzden sadece logluyoruz
        // Gerçek etki M63.3 SuccessionSystem ile halef devrinde olacak
    }

    /// <summary>
    /// Lider yaşı alır (oyuncu = Character.Age, AI = LeaderSystem).
    /// </summary>
    private static int GetLeaderAge(string countryId)
    {
        if (IsPlayerCountry(countryId) && GM?.PlayerCharacter != null)
        {
            return GM.PlayerCharacter.Age;
        }

        var leader = LeaderSystem.GetLeader(countryId);
        return leader?.Age ?? 0;
    }

    /// <summary>
    /// Ülkenin iktidarda olup olmadığını kontrol eder.
    /// </summary>
    private static bool IsCountryInPower(string countryId)
    {
        // Oyuncu ülkesi her zaman iktidarda sayılır
        if (IsPlayerCountry(countryId)) return true;

        // AI için: ülkenin bir lideri varsa iktidardadır
        return LeaderSystem.GetLeader(countryId) != null;
    }

    /// <summary>
    /// Oyuncu ülkesi mi?
    /// </summary>
    private static bool IsPlayerCountry(string countryId)
    {
        return GM != null && GM.HasPlayer && GM.PlayerCountryId == countryId;
    }

    /// <summary>
    /// HealthState'ten countryId bulur (ters lookup).
    /// </summary>
    private static string GetCountryIdFromHealthState(HealthState hs)
    {
        foreach (var kvp in _healthStates)
        {
            if (kvp.Value == hs) return kvp.Key;
        }
        return "";
    }

    // ===== Veri Yükleme =====

    private static void LoadData()
    {
        if (_dataLoaded) return;

        string path = "Data/health_conditions.json";
        if (FileAccess.FileExists(path))
        {
            try
            {
                var json = FileAccess.GetFileAsString(path);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                _data = System.Text.Json.JsonSerializer.Deserialize<AgingData>(json, options) ?? new AgingData();
                GD.Print($"CharacterAgingSystem: veri yüklendi — {path}");
            }
            catch (Exception e)
            {
                GD.PrintErr($"CharacterAgingSystem: veri okunamadı: {e.Message}");
                _data = new AgingData();
            }
        }
        else
        {
            _data = new AgingData();
            GD.PrintErr($"CharacterAgingSystem: veri dosyası bulunamadı: {path}");
        }

        _chronicDefs.Clear();
        if (_data.ChronicConditions != null)
        {
            foreach (var c in _data.ChronicConditions)
                _chronicDefs[c.Id] = c;
        }

        _config = _data.Config ?? new AgingConfig();
        _dataLoaded = true;
    }

    // ===== Save/Load =====

    public static SaveSystem.AgingSave GetSaveData()
    {
        var save = new SaveSystem.AgingSave
        {
            HealthStates = _healthStates.Select(kvp => new SaveSystem.HealthStateEntry
            {
                CountryId = kvp.Key,
                State = kvp.Value
            }).ToArray()
        };
        return save;
    }

    public static void LoadSaveData(SaveSystem.AgingSave data)
    {
        _healthStates.Clear();

        if (data?.HealthStates != null)
        {
            foreach (var entry in data.HealthStates)
            {
                if (entry?.State != null)
                    _healthStates[entry.CountryId] = entry.State;
            }
        }

        _initialized = true;
        GD.Print($"CharacterAgingSystem: state yüklendi — Sağlık durumu={_healthStates.Count} ülke");
    }
}
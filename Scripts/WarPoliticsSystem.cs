using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M64: Savaşın İç Politikaya Etkisi & Arabuluculuk
/// - M64.1: Savaş Yorgunluğu & Seçim Baskısı
/// - M64.2: Arabuluculuk & Vekâlet Desteği
/// - Deterministik RNG, A==B save/load koruması
/// </summary>
public static class WarPoliticsSystem
{
    // ===== Veri Modelleri =====

    /// <summary>
    /// Savaş yorgunluğu durumu (ülke başına)
    /// </summary>
    public class WarWearinessState
    {
        public string CountryId { get; set; }
        public int WarWeariness { get; set; } = 0;           // 0-100
        public int CasualtiesTotal { get; set; } = 0;        // Toplam kayıp
        public int CasualtiesThisYear { get; set; } = 0;     // Bu yılki kayıp
        public int DaysAtWar { get; set; } = 0;              // Savaş günü sayısı
        public int LastCasualtyDay { get; set; } = 0;        // Son kayıp günü
        public int PeaceDesire { get; set; } = 0;            // Barış isteği (0-100)
        public int StabilityPenalty { get; set; } = 0;       // İstikrar cezası
        public int WarSupportPenalty { get; set; } = 0;      // Savaş desteği cezası
        public bool WarWearinessEventTriggered { get; set; } = false; // Yorgunluk olayı tetiklendi mi
    }

    /// <summary>
    /// Arabuluculuk süreci
    /// </summary>
    public class MediationProcess
    {
        public string Id { get; set; }
        public string MediatorId { get; set; }           // Arabulucu ülke
        public string AttackerId { get; set; }           // Saldırgan
        public string DefenderId { get; set; }           // Savunmacı
        public int StartDay { get; set; }
        public MediationStatus Status { get; set; } = MediationStatus.InProgress;
        public int Progress { get; set; } = 0;           // 0-100
        public int SuccessChance { get; set; } = 50;     // Başarı şansı
        public MediationOutcome Outcome { get; set; } = MediationOutcome.None;
        public List<MediationEvent> Events { get; set; } = new();
    }

    public enum MediationStatus
    {
        InProgress,      // Devam ediyor
        Success,         // Başarılı - barış imzalandı
        Failed,          // Başarısız - savaş devam ediyor
        Cancelled        // İptal edildi
    }

    public enum MediationOutcome
    {
        None,
        Ceasefire,           // Ateşkes
        PeaceTreaty,         // Barış antlaşması
        StatusQuo,           // Mevcut durum korundu
        TerritorialExchange  // Toprak değişimi
    }

    /// <summary>
    /// Arabuluculuk olayı
    /// </summary>
    public class MediationEvent
    {
        public string Id { get; set; }
        public int Day { get; set; }
        public MediationEventType Type { get; set; }
        public string Description { get; set; }
        public int ProgressChange { get; set; } = 0;
    }

    public enum MediationEventType
    {
        MeetingStarted,      // Görüşmeler başladı
        ProposalMade,        // Teklif yapıldı
        ConcessionGranted,   // Taviz verildi
        Walkout,             // Masadan kalkma
        Breakthrough,        // İlerleme
        Stalled,             // Durdu
        SecretDeal           // Gizli anlaşma
    }

    /// <summary>
    /// Vekâlet desteği (proxy support)
    /// </summary>
    public class ProxySupport
    {
        public string Id { get; set; }
        public string SupporterId { get; set; }      // Destek veren ülke
        public string RecipientId { get; set; }      // Destek alan ülke
        public string ConflictId { get; set; }       // İlgili savaş
        public ProxySupportType Type { get; set; }
        public int Amount { get; set; }              // Miktar (PP, para, ekipman)
        public int StartDay { get; set; }
        public int EndDay { get; set; } = 0;
        public bool IsActive { get; set; } = true;
        public bool Exposed { get; set; } = false;   // Açığa çıktı mı
        public int ExposureDay { get; set; } = 0;
    }

    public enum ProxySupportType
    {
        MilitaryEquipment,   // Silah/ekipman
        FinancialAid,        // Mali yardım
        IntelligenceSharing, // İstihbarat paylaşımı
        VolunteerForces,     // Gönüllü birlikler
        TrainingAdvisors,    // Eğitim/danışmanlar
        DiplomaticCover      // Diplomatik örtü
    }

    /// <summary>
    /// Sistem konfigürasyonu
    /// </summary>
    public class WarPoliticsConfig
    {
        public int WearinessPerCasualty { get; set; } = 1;           // Kayıp başına yorgunluk
        public int WearinessPerDayAtWar { get; set; } = 1;           // Savaş günü başına yorgunluk
        public int WearinessDecayPerDayAtPeace { get; set; } = 2;    // Barışta günlük azalma
        public int HighWearinessThreshold { get; set; } = 50;        // Yüksek yorgunluk eşiği
        public int CriticalWearinessThreshold { get; set; } = 80;    // Kritik yorgunluk eşiği
        public int StabilityPenaltyPer10Weariness { get; set; } = 2; // Her 10 yorgunlukta istikrar cezası
        public int WarSupportPenaltyPer10Weariness { get; set; } = 3; // Her 10 yorgunlukta savaş desteği cezası
        public int ElectionPenaltyPer10Weariness { get; set; } = 5;  // Her 10 yorgunlukta seçim cezası
        public int MediationBaseSuccessChance { get; set; } = 30;    // Temel arabuluculuk başarı şansı
        public int MediationProgressPerMeeting { get; set; } = 10;   // Toplantı başına ilerleme
        public int ProxySupportExposureRisk { get; set; } = 5;       // Vekâlet desteği açığa çıkma riski (%/gün)
        public int ProxySupportExposureTensionIncrease { get; set; } = 10; // Açığa çıkınca gerilim artışı
    }

    // ===== State =====

    private class WarPoliticsData
    {
        public WarPoliticsConfig Config { get; set; } = new();
    }

    private static WarPoliticsData _data;
    private static WarPoliticsConfig _config;
    private static readonly Dictionary<string, WarWearinessState> _wearinessStates = new();
    private static readonly List<MediationProcess> _activeMediations = new();
    private static readonly List<MediationProcess> _completedMediations = new();
    private static readonly List<ProxySupport> _activeProxySupports = new();
    private static bool _initialized;
    private static bool _dataLoaded;
    private static GameManager GM => GameManager.Instance;

    // ===== Public API =====

    public static IReadOnlyDictionary<string, WarWearinessState> WearinessStates => _wearinessStates;
    public static IReadOnlyList<MediationProcess> ActiveMediations => _activeMediations;
    public static IReadOnlyList<MediationProcess> CompletedMediations => _completedMediations;
    public static IReadOnlyList<ProxySupport> ActiveProxySupports => _activeProxySupports.Where(p => p.IsActive).ToList();
    public static bool IsInitialized => _initialized;

    // M66.9: Collection size getters for soak test
    public static int GetCompletedMediationCount() => _completedMediations?.Count ?? 0;

    /// <summary>
    /// Ülke için savaş yorgunluğu durumunu alır (yoksa oluşturur).
    /// </summary>
    public static WarWearinessState GetWearinessState(string countryId)
    {
        if (!_wearinessStates.TryGetValue(countryId, out var ws))
        {
            ws = new WarWearinessState { CountryId = countryId };
            _wearinessStates[countryId] = ws;
        }
        return ws;
    }

    /// <summary>
    /// Sistemi başlatır (veri yükleme).
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;
        LoadData();
        _initialized = true;
        GD.Print($"WarPoliticsSystem: başlatıldı");
    }

    /// <summary>
    /// Yeni oyun için tam sıfırlama.
    /// </summary>
    public static void ResetForNewGame()
    {
        _wearinessStates.Clear();
        _activeMediations.Clear();
        _completedMediations.Clear();
        _activeProxySupports.Clear();
        _initialized = false;
        _dataLoaded = false;
        GD.Print("WarPoliticsSystem: yeni oyun için sıfırlandı.");
    }

    /// <summary>
    /// Günlük tick: Savaş yorgunluğu, arabuluculuk, vekâlet desteği işleme.
    /// </summary>
    public static void DailyTick()
    {
        if (!_initialized) return;

        int today = GM?.TotalDays ?? 0;
        if (today <= 0) return;

        // 1. Savaş yorgunluğu işleme
        ProcessWarWeariness(today);

        // 2. Arabuluculuk süreçlerini işle
        ProcessMediations(today);

        // 3. Vekâlet desteklerini işle
        ProcessProxySupports(today);
    }

    // ===== Savaş Yorgunluğu =====

    /// <summary>
    /// Savaş kayıplarını bildirir (WarSystem'den çağrılır).
    /// </summary>
    public static void ReportCasualties(string countryId, int casualties, int currentDay)
    {
        var ws = GetWearinessState(countryId);
        ws.CasualtiesTotal += casualties;
        ws.CasualtiesThisYear += casualties;
        ws.LastCasualtyDay = currentDay;

        // Yorgunluk artışı
        int wearinessIncrease = casualties * _config.WearinessPerCasualty;
        ws.WarWeariness = Math.Min(100, ws.WarWeariness + wearinessIncrease);

        GD.Print($"[WarPolitics] {countryId} kayıp: {casualties}, yorgunluk: {ws.WarWeariness}");
    }

    /// <summary>
    /// Savaş günü sayacını artırır (savaşta olan ülkeler için).
    /// </summary>
    public static void IncrementWarDays(string countryId)
    {
        var ws = GetWearinessState(countryId);
        ws.DaysAtWar += 1;

        // Günlük yorgunluk artışı
        ws.WarWeariness = Math.Min(100, ws.WarWeariness + _config.WearinessPerDayAtWar);
    }

    /// <summary>
    /// Savaş yorgunluğunu işler (azalma, cezalar, olaylar).
    /// </summary>
    private static void ProcessWarWeariness(int currentDay)
    {
        foreach (var ws in _wearinessStates.Values.ToList())
        {
            var countryData = CountryDatabase.Get(ws.CountryId);
            if (countryData == null || countryData.IsAnnexed) continue;

            bool atWar = WarSystem.IsAtWarWith(ws.CountryId);

            if (atWar)
            {
                // Savaşta: günlük yorgunluk artışı (IncrementWarDays zaten çağırdı)
                // Yıl başı yıllık kayıp sıfırlama
                if (GM?.CurrentDate.Month == 1 && GM?.CurrentDate.Day == 1)
                {
                    ws.CasualtiesThisYear = 0;
                }
            }
            else
            {
                // Barışta: yorgunluk azalır
                if (ws.WarWeariness > 0)
                {
                    ws.WarWeariness = Math.Max(0, ws.WarWeariness - _config.WearinessDecayPerDayAtPeace);
                }
                ws.DaysAtWar = 0;
            }

            // Ceza hesapla
            int wearinessLevel = ws.WarWeariness / 10;
            ws.StabilityPenalty = wearinessLevel * _config.StabilityPenaltyPer10Weariness;
            ws.WarSupportPenalty = wearinessLevel * _config.WarSupportPenaltyPer10Weariness;
            ws.PeaceDesire = Math.Min(100, ws.WarWeariness + wearinessLevel * 5);

            // İstikrar ve savaş desteğine ceza uygula
            ApplyWearinessPenalties(ws);

            // Yüksek yorgunluk olayı
            if (!ws.WarWearinessEventTriggered && ws.WarWeariness >= _config.HighWearinessThreshold)
            {
                TriggerWarWearinessEvent(ws, currentDay);
            }

            // Kritik yorgunluk - barış isteği zorunlu hale gelir
            if (ws.WarWeariness >= _config.CriticalWearinessThreshold)
            {
                // AI barış yapmaya zorlanır (WarSystem/AI entegrasyonu)
                GD.Print($"[WarPolitics] {ws.CountryId} KRİTİK YORGUNLUK: {ws.WarWeariness} - Barış zorunlu");
            }
        }
    }

    /// <summary>
    /// Yorgunluk cezalarını istikrar ve savaş desteğine uygular.
    /// </summary>
    private static void ApplyWearinessPenalties(WarWearinessState ws)
    {
        if (ws.StabilityPenalty > 0)
        {
            double currentStability = StatisticsSystem.GetValue(ws.CountryId, "stability");
            StatisticsSystem.SetValue(ws.CountryId, "stability", Math.Max(0, currentStability - ws.StabilityPenalty * 0.1));
        }

        if (ws.WarSupportPenalty > 0)
        {
            var countryData = CountryDatabase.Get(ws.CountryId);
            if (countryData != null)
            {
                countryData.WarSupportPercent = Math.Max(0, countryData.WarSupportPercent - ws.WarSupportPenalty * 0.5);
            }
        }

        // Seçim cezası (M23 ElectionSystem entegrasyonu)
        // Oy kayıpları ElectionSystem'de hesaplanır
    }

    /// <summary>
    /// Yüksek savaş yorgunluğu olayı tetikler.
    /// </summary>
    private static void TriggerWarWearinessEvent(WarWearinessState ws, int currentDay)
    {
        ws.WarWearinessEventTriggered = true;

        // Barış mitingi / protesto olayı
        PoliticalUnrestSystem.AddUnrestEvent(ws.CountryId, "protest", currentDay);
        PoliticalUnrestSystem.AddUnrestEvent(ws.CountryId, "protest", currentDay + 7);

        // Medya baskısı
        var countryData = CountryDatabase.Get(ws.CountryId);
        if (countryData != null)
        {
            double stability = StatisticsSystem.GetValue(ws.CountryId, "stability");
            StatisticsSystem.SetValue(ws.CountryId, "stability", Math.Max(0, stability - 5));
        }

        GD.Print($"[WarPolitics] {ws.CountryId} savaş yorgunluğu olayı: Yorgunluk={ws.WarWeariness}, Barış mitingleri başladı");
    }

    // ===== Arabuluculuk =====

    /// <summary>
    /// Arabuluculuk başlatır ( üçüncü taraf ülke tarafından).
    /// </summary>
    public static bool StartMediation(string mediatorId, string attackerId, string defenderId, int currentDay)
    {
        // Zaten arabuluculuk var mı kontrol et
        if (_activeMediations.Any(m => m.AttackerId == attackerId && m.DefenderId == defenderId && m.Status == MediationStatus.InProgress))
            return false;

        // Arabulucu uygun mu? (savaşta olmayan, neutrals)
        if (WarSystem.IsAtWarWith(mediatorId)) return false;
        if (DiplomacySystem.GetRelation(mediatorId, attackerId) < -50) return false;
        if (DiplomacySystem.GetRelation(mediatorId, defenderId) < -50) return false;

        var mediatorData = CountryDatabase.Get(mediatorId);
        var attackerData = CountryDatabase.Get(attackerId);
        var defenderData = CountryDatabase.Get(defenderId);
        if (mediatorData == null || attackerData == null || defenderData == null) return false;

        // Başarı şansı hesapla
        int successChance = _config.MediationBaseSuccessChance;
        successChance += LeaderSystem.GetLeader(mediatorId)?.Diplomacy ?? 50 / 5;           // Arabulucu diplomasisi
        successChance += (100 - (int)DiplomacySystem.WorldTension) / 10; // Dünya gerilimi düşükse +
        successChance -= Math.Abs(DiplomacySystem.GetRelation(mediatorId, attackerId)) / 10; // Taraflarla ilişki
        successChance -= Math.Abs(DiplomacySystem.GetRelation(mediatorId, defenderId)) / 10;
        successChance = Math.Clamp(successChance, 5, 90);

        var mediation = new MediationProcess
        {
            Id = $"MED-{mediatorId}-{attackerId}-{defenderId}-{currentDay}",
            MediatorId = mediatorId,
            AttackerId = attackerId,
            DefenderId = defenderId,
            StartDay = currentDay,
            Status = MediationStatus.InProgress,
            SuccessChance = successChance
        };

        _activeMediations.Add(mediation);

        // İlk toplantı
        AddMediationEvent(mediation, new MediationEvent
        {
            Id = $"MEDEVT-{mediation.Id}-start-{currentDay}",
            Day = currentDay,
            Type = MediationEventType.MeetingStarted,
            Description = $"{mediatorId} arabuluculuğunda {attackerId}-{defenderId} görüşmeleri başladı",
            ProgressChange = 5
        });
        mediation.Progress += 5;

        // Diplomasik prestij kazancı
        DiplomacySystem.ModifyRelation(mediatorId, attackerId, 2);
        DiplomacySystem.ModifyRelation(mediatorId, defenderId, 2);

        GD.Print($"[WarPolitics] Arabuluculuk başladı: {mediatorId} -> {attackerId}-{defenderId} (Başarı şansı: %{successChance})");
        return true;
    }

    /// <summary>
    /// Arabuluculuk süreçlerini işler.
    /// </summary>
    private static void ProcessMediations(int currentDay)
    {
        for (int i = _activeMediations.Count - 1; i >= 0; i--)
        {
            var mediation = _activeMediations[i];
            if (mediation.Status != MediationStatus.InProgress) continue;

            // Savaş bittiyse arabuluculuk otomatik başarılı
            if (!WarSystem.IsAtWarWith(mediation.AttackerId, mediation.DefenderId))
            {
                CompleteMediation(mediation, currentDay, MediationOutcome.Ceasefire, "Savaş sona erdi");
                continue;
            }

            // Aylık ilerleme (her 30 günde bir)
            if ((currentDay - mediation.StartDay) % 30 == 0 && currentDay > mediation.StartDay)
            {
                ProcessMediationMonth(mediation, currentDay);
            }

            // Başarısızlık kontrolü (6 ay = 180 gün geçerse ve ilerleme < 30)
            if (currentDay - mediation.StartDay >= 180 && mediation.Progress < 30)
            {
                CompleteMediation(mediation, currentDay, MediationOutcome.None, "İlerleme yok - arabuluculuk başarısız");
            }
        }
    }

    /// <summary>
    /// Arabuluculuk aylık işleme.
    /// </summary>
    private static void ProcessMediationMonth(MediationProcess mediation, int currentDay)
    {
        ulong seed = DeterministicRNG.HashString($"mediation:{mediation.Id}:{currentDay}");
        int roll = (int)(seed % 100);

        // İlerleme şansı
        int progressChance = mediation.SuccessChance;
        progressChance += mediation.Progress / 2; // İlerledikçe şans artar
        progressChance = Math.Clamp(progressChance, 10, 95);

        if (roll < progressChance)
        {
            // İlerleme
            int progressGain = _config.MediationProgressPerMeeting + (int)(seed % 10);
            mediation.Progress = Math.Min(100, mediation.Progress + progressGain);

            AddMediationEvent(mediation, new MediationEvent
            {
                Id = $"MEDEVT-{mediation.Id}-progress-{currentDay}",
                Day = currentDay,
                Type = MediationEventType.Breakthrough,
                Description = "Görüşmelerde ilerleme kaydedildi",
                ProgressChange = progressGain
            });

            // Taraflar arası ilişki hafif iyileşir
            DiplomacySystem.ModifyRelation(mediation.AttackerId, mediation.DefenderId, 1);

            // Tamamlandı mı?
            if (mediation.Progress >= 80)
            {
                // Başarılı - barış/ateşkes
                var outcome = (roll < 50) ? MediationOutcome.Ceasefire : MediationOutcome.PeaceTreaty;
                CompleteMediation(mediation, currentDay, outcome, "Görüşmeler başarılı - barış/ateşkes imzalandı");
            }
        }
        else
        {
            // Durma/geri adım
            AddMediationEvent(mediation, new MediationEvent
            {
                Id = $"MEDEVT-{mediation.Id}-stalled-{currentDay}",
                Day = currentDay,
                Type = MediationEventType.Stalled,
                Description = "Görüşmeler durdu, taraflar sıkıştı",
                ProgressChange = -5
            });
            mediation.Progress = Math.Max(0, mediation.Progress - 5);

            // Masadan kalkma riski
            if (roll < 10)
            {
                AddMediationEvent(mediation, new MediationEvent
                {
                    Id = $"MEDEVT-{mediation.Id}-walkout-{currentDay}",
                    Day = currentDay,
                    Type = MediationEventType.Walkout,
                    Description = "Bir taraf masadan kalktı!",
                    ProgressChange = -20
                });
                mediation.Progress = Math.Max(0, mediation.Progress - 20);
                GD.Print($"[WarPolitics] {mediation.Id} masadan kalkma!");
            }
        }
    }

    private static void AddMediationEvent(MediationProcess mediation, MediationEvent evt)
    {
        mediation.Events.Insert(0, evt);
        if (mediation.Events.Count > 20) mediation.Events.RemoveAt(mediation.Events.Count - 1);
    }

    /// <summary>
    /// Arabuluculuk tamamlar.
    /// </summary>
    private static void CompleteMediation(MediationProcess mediation, int currentDay, MediationOutcome outcome, string reason)
    {
        mediation.Status = outcome == MediationOutcome.None ? MediationStatus.Failed : MediationStatus.Success;
        mediation.Outcome = outcome;
        mediation.Events.Insert(0, new MediationEvent
        {
            Id = $"MEDEVT-{mediation.Id}-end-{currentDay}",
            Day = currentDay,
            Type = outcome == MediationOutcome.None ? MediationEventType.Stalled : MediationEventType.Breakthrough,
            Description = reason
        });

        _activeMediations.Remove(mediation);
        _completedMediations.Insert(0, mediation);
        if (_completedMediations.Count > 50) _completedMediations.RemoveAt(_completedMediations.Count - 1);

        // Başarılıysa prestij kazancı
        if (outcome != MediationOutcome.None)
        {
            var mediatorData = CountryDatabase.Get(mediation.MediatorId);
            if (mediatorData != null)
            {
                // Prestij efekti (StatisticsSystem'de prestige göstergesi varsa)
                GD.Print($"[WarPolitics] Arabuluculuk başarılı: {mediation.MediatorId} prestij kazandı");
            }
        }

        GD.Print($"[WarPolitics] Arabuluculuk tamamlandı: {mediation.Id} - Sonuç: {outcome} - {reason}");
    }

    /// <summary>
    /// Arabuluculuk başlatma (AI veya oyuncu tarafından çağrılır).
    /// </summary>
    public static void TryStartMediationForWar(string attackerId, string defenderId, int currentDay)
    {
        // Potansiyel arabulucuları bul (savaşta olmayan, büyük ülkeler)
        var candidates = CountryDatabase.All()
            .Where(c => c != null && !c.IsAnnexed && !WarSystem.IsAtWarWith(c.Id)
                && c.Id != attackerId && c.Id != defenderId
                && c.CivFactories + c.MilFactories > 10) // Büyük ülke
            .OrderByDescending(c => c.CivFactories + c.MilFactories)
            .Take(5)
            .ToList();

        foreach (var mediator in candidates)
        {
            // AI karar: %30 şansla arabuluculuk başlat
            ulong seed = DeterministicRNG.HashString($"mediation_ai:{mediator.Id}:{attackerId}:{defenderId}:{currentDay}");
            if ((seed % 100) < 30)
            {
                StartMediation(mediator.Id, attackerId, defenderId, currentDay);
                break; // Bir arabulucu yeterli
            }
        }
    }

    // ===== Vekâlet Desteği (Proxy Support) =====

    /// <summary>
    /// Vekâlet desteği başlatır (silah, para, istihbarat vb.).
    /// </summary>
    public static bool StartProxySupport(string supporterId, string recipientId, string conflictId, ProxySupportType type, int amount, int currentDay)
    {
        if (supporterId == recipientId) return false;
        if (WarSystem.IsAtWarWith(supporterId)) return false; // Savaşta olan destek veremez (veya riskli)

        var supporterData = CountryDatabase.Get(supporterId);
        var recipientData = CountryDatabase.Get(recipientId);
        if (supporterData == null || recipientData == null) return false;

        // Zaten aktif destek var mı?
        if (_activeProxySupports.Any(p => p.SupporterId == supporterId && p.RecipientId == recipientId && p.ConflictId == conflictId && p.IsActive))
            return false;

        var support = new ProxySupport
        {
            Id = $"PROXY-{supporterId}-{recipientId}-{conflictId}-{currentDay}",
            SupporterId = supporterId,
            RecipientId = recipientId,
            ConflictId = conflictId,
            Type = type,
            Amount = amount,
            StartDay = currentDay,
            IsActive = true
        };

        _activeProxySupports.Add(support);

        // Etkileri uygula
        ApplyProxySupportEffects(support, true);

        GD.Print($"[WarPolitics] Vekâlet desteği: {supporterId} -> {recipientId} ({type}, {amount})");
        return true;
    }

    /// <summary>
    /// Vekâlet desteğini sonlandırır.
    /// </summary>
    public static void EndProxySupport(string supportId, int currentDay)
    {
        var support = _activeProxySupports.FirstOrDefault(p => p.Id == supportId);
        if (support == null || !support.IsActive) return;

        support.IsActive = false;
        support.EndDay = currentDay;
        ApplyProxySupportEffects(support, false);

        GD.Print($"[WarPolitics] Vekâlet desteği sonlandı: {support.Id}");
    }

    /// <summary>
    /// Vekâlet desteği etkilerini uygular/geri alır.
    /// </summary>
    private static void ApplyProxySupportEffects(ProxySupport support, bool apply)
    {
        int multiplier = apply ? 1 : -1;

        switch (support.Type)
        {
            case ProxySupportType.MilitaryEquipment:
                // Alıcı ülkeye ekipman/stok etkisi
                // EquipmentSystem entegrasyonu
                break;
            case ProxySupportType.FinancialAid:
                // Para yardımı - PoliticalPower artışı
                var recipientData = CountryDatabase.Get(support.RecipientId);
                if (recipientData != null)
                {
                    recipientData.PoliticalPower += multiplier * support.Amount;
                }
                break;
            case ProxySupportType.IntelligenceSharing:
                // İstihbarat paylaşımı - casusluk bonusu
                break;
            case ProxySupportType.VolunteerForces:
                // Gönüllü birlikler - manpower/ekipman
                break;
            case ProxySupportType.TrainingAdvisors:
                // Eğitim - deneyim kazancı
                break;
            case ProxySupportType.DiplomaticCover:
                // Diplomatik örtü - ilişki koruması
                DiplomacySystem.ModifyRelation(support.SupporterId, support.RecipientId, multiplier * 5);
                break;
        }
    }

    /// <summary>
    /// Vekâlet desteklerini işler (açığa çıkma riski, süre bitimi).
    /// </summary>
    private static void ProcessProxySupports(int currentDay)
    {
        for (int i = _activeProxySupports.Count - 1; i >= 0; i--)
        {
            var support = _activeProxySupports[i];
            if (!support.IsActive) continue;

            // Süre doldu mu? (varsayılan 1 yıl = 365 gün)
            if (currentDay - support.StartDay >= 365)
            {
                EndProxySupport(support.Id, currentDay);
                continue;
            }

            // Açığa çıkma riski
            if (!support.Exposed)
            {
                ulong seed = DeterministicRNG.HashString($"proxy_exposure:{support.Id}:{currentDay}");
                int roll = (int)(seed % 100);
                if (roll < _config.ProxySupportExposureRisk)
                {
                    ExposeProxySupport(support, currentDay);
                }
            }
        }
    }

    /// <summary>
    /// Vekâlet desteği açığa çıkar.
    /// </summary>
    private static void ExposeProxySupport(ProxySupport support, int currentDay)
    {
        support.Exposed = true;
        support.ExposureDay = currentDay;

        // Diplomasik kriz
        DiplomacySystem.IncreaseTension(_config.ProxySupportExposureTensionIncrease);
        DiplomacySystem.ModifyRelation(support.SupporterId, support.RecipientId, -20);

        // Uluslararası yaptırım riski
        // Karşılıklı tehdit
        GD.Print($"[WarPolitics] VEKÂLET DESTEĞİ AÇIĞA ÇIKTI: {support.SupporterId} -> {support.RecipientId} ({support.Type}) - Gerilim +{_config.ProxySupportExposureTensionIncrease}");

        // Destekçiye ceza
        var supporterData = CountryDatabase.Get(support.SupporterId);
        if (supporterData != null)
        {
            double stability = StatisticsSystem.GetValue(support.SupporterId, "stability");
            StatisticsSystem.SetValue(support.SupporterId, "stability", Math.Max(0, stability - 10));
        }
    }

    // ===== Veri Yükleme =====

    private static void LoadData()
    {
        if (_dataLoaded) return;

        string path = "Data/war_politics.json";
        if (FileAccess.FileExists(path))
        {
            try
            {
                var json = FileAccess.GetFileAsString(path);
                var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                _data = System.Text.Json.JsonSerializer.Deserialize<WarPoliticsData>(json, options) ?? new WarPoliticsData();
                GD.Print($"WarPoliticsSystem: veri yüklendi — {path}");
            }
            catch (Exception e)
            {
                GD.PrintErr($"WarPoliticsSystem: veri okunamadı: {e.Message}");
                _data = new WarPoliticsData();
            }
        }
        else
        {
            _data = new WarPoliticsData();
            GD.PrintErr($"WarPoliticsSystem: veri dosyası bulunamadı: {path}");
        }

        _config = _data.Config ?? new WarPoliticsConfig();
        _dataLoaded = true;
    }

    // ===== Save/Load =====

    public static WarPoliticsSave GetSaveData()
    {
        return new WarPoliticsSave
        {
            WearinessStates = _wearinessStates.Values.ToArray(),
            ActiveMediations = _activeMediations.ToArray(),
            CompletedMediations = _completedMediations.ToArray(),
            ActiveProxySupports = _activeProxySupports.Where(p => p.IsActive).ToArray()
        };
    }

    public static void LoadSaveData(WarPoliticsSave data)
    {
        _wearinessStates.Clear();
        _activeMediations.Clear();
        _completedMediations.Clear();
        _activeProxySupports.Clear();

        if (data?.WearinessStates != null)
        {
            foreach (var ws in data.WearinessStates)
                _wearinessStates[ws.CountryId] = ws;
        }

        if (data?.ActiveMediations != null)
            _activeMediations.AddRange(data.ActiveMediations);

        if (data?.CompletedMediations != null)
            _completedMediations.AddRange(data.CompletedMediations);

        if (data?.ActiveProxySupports != null)
            _activeProxySupports.AddRange(data.ActiveProxySupports);

        _initialized = true;
        GD.Print($"WarPoliticsSystem: state yüklendi — Yorgunluk={_wearinessStates.Count}, Aktif Arabuluculuk={_activeMediations.Count}, Aktif Vekâlet={_activeProxySupports.Count}");
    }
}

/// <summary>Save/Load DTO</summary>
public class WarPoliticsSave
{
    public WarPoliticsSystem.WarWearinessState[] WearinessStates { get; set; }
    public WarPoliticsSystem.MediationProcess[] ActiveMediations { get; set; }
    public WarPoliticsSystem.MediationProcess[] CompletedMediations { get; set; }
    public WarPoliticsSystem.ProxySupport[] ActiveProxySupports { get; set; }
}
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Çok Maddeli "Al-Ver" Pazarlık Masası & Gizli Anlaşmalar (M62.1 + M62.2)
/// - Tek bir diplomasik masada birden fazla madde (ticaret, enerji, üs izni, tanınma, yaptırım kaldırma, borç silme) birleştirilir
/// - Lider kişilik profiline (Diplomacy, Charisma, Traits) göre kabul skoru hesaplanır
/// - Deterministik RNG ile sonuç üretilir, A==B save/load korunur
/// - Gizli anlaşmalar: istihbarat sızıntısı ile diplomatik kriz tetikler (M62.2)
/// </summary>
public static class NegotiationSystem
{
    // ===== Veri Modelleri =====

    /// <summary>
    /// Pazarlık masasında konuşulan tek bir madde.
    /// Her madde bir "verilen" (concession) ve bir "alınan" (demand) çiftidir.
    /// </summary>
    public class NegotiationItem
    {
        public enum ItemType
        {
            // Verilen maddeler (concessions - oyuncu/aktif tarafın verdiği)
            TradeAgreement,      // Serbest ticaret anlaşması
            EnergyDiscount,      // Enerji fiyat indirimi (%)
            BaseAccess,          // Askeri/deniz üs izni
            RecognitionGrant,    // Tanınma verme
            SanctionLift,        // Yaptırım kaldırma
            DebtRelief,          // Borç silme / yeniden yapılandırma
            TechTransfer,        // Teknoloji transferi
            InvestmentPromise,   // Yatırım vaadi
            TerritoryReturn,     // İşgal toprak iadesi
            PrisonerExchange,    // Esir değişimi

            // Alınan maddeler (demands - oyuncu/aktif tarafın istediği)
            TradeConcession,     // Ticaret riyakarlığı (kota/taarif indirimi)
            EnergySupply,        // Enerji tedariki garantisi
            MilitaryCooperation, // Askeri işbirliği / eğitim
            DiplomaticSupport,   // BM/örgütlerde diplomatık destek
            BorderSecurity,      // Sınır güvenliği taahhüdü
            IntelligenceSharing, // İstihbarat paylaşımı
            NonAggression,       // Saldırmazlık paktı
            CulturalExchange     // Kültürel değişim / vize kolaylaştırma
        }

        public ItemType Type { get; set; }
        public string Description { get; set; }           // İnsan okunabilir açıklama
        public int BaseValue { get; set; }                // Temel değer (-100..+100, negatif = verilen, pozitif = alınan)
        public string TargetCountryId { get; set; }       // Madde hedef ülkeyi etkiliyorsa (ör. tanınma)
        public Dictionary<string, object> Parameters { get; set; } = new(); // Ek parametreler (ör. % indirim, süre)
        public bool IsConcession => BaseValue < 0;        // Negatif = biz veriyoruz
        public bool IsDemand => BaseValue > 0;            // Pozitif = biz istiyoruz
    }

    /// <summary>
    /// Pazarlık masası oturumu.
    /// İki ülke arasında geçen, birden fazla turdan oluşan bir müzakere.
    /// </summary>
    public class NegotiationSession
    {
        public string Id { get; set; }                    // "INITIATOR-TARGET-Day"
        public string InitiatorId { get; set; }           // Müzakereyi başlatan
        public string TargetId { get; set; }              // Karşı taraf
        public int StartDay { get; set; }                 // Oyun günü
        public int CurrentRound { get; set; } = 0;        // Mevcut tur (0 = hazırlık, 1+ = aktif turlar)
        public int MaxRounds { get; set; } = 5;           // Maksimum tur sayısı (config'den)
        public List<NegotiationItem> ItemsOnTable { get; set; } = new(); // Masadaki maddeler
        public List<NegotiationItem> AgreedItems { get; set; } = new();  // Uzlaşıldı maddeler
        public List<NegotiationItem> RejectedItems { get; set; } = new(); // Reddedilen maddeler
        public NegotiationState State { get; set; } = NegotiationState.Preparing;
        public double AcceptanceScore { get; set; } = 0;  // Kabuli yet skor (0-100, her tur güncellenir)
        public string FailureReason { get; set; }         // Başarısızlık sebebi
        public bool IsPlayerInitiator { get; set; }       // Oyuncu başlattı mı?
    }

    public enum NegotiationState
    {
        Preparing,    // Maddeler toplanıyor, henüz başlamadı
        InProgress,   // Aktif turlar sürüyor
        Success,      // Tüm kritik maddeler uzlaşıldı, imzalanabilir
        Partial,      // Bazı maddeler uzlaşıldı, bazıları kaldı
        Failed,       // Müzakere çöktü
        Signed        // Resmi imza atıldı, etkiler uygulandı
    }

    /// <summary>
    /// M62.2: Gizli Anlaşma — iki ülke arasında yapılan, kamuoyuna açıklanmayan anlaşma.
    /// İstihbarat operasyonuyla basına sızabilir; sızıntı olursa diplomatik/iç kriz tetiklenir.
    /// </summary>
    public class SecretAgreement
    {
        public enum SecretType
        {
            SphereOfInfluence,   // Gizli etki alanı bölünmesi
            NonAggression,       // Gizli saldırmazlık paktı
            MilitaryAccess,      // Gizli askeri erişim / üs kullanımı
            EconomicBackroom,    // Gizli ekonomi anlaşması (kaynak/petrol)
            BorderAdjustment,    // Gizli sınır düzeltmesi
            ArmsDeal              // Gizli silah anlaşması
        }

        public string Id { get; set; }                    // "SECRET-INITIATOR-TARGET-Day"
        public string InitiatorId { get; set; }
        public string TargetId { get; set; }
        public SecretType Type { get; set; }
        public int StartDay { get; set; }                 // İmza günü
        public int DurationDays { get; set; }             // 0 = süresiz
        public bool Active { get; set; } = true;
        public bool IsLeaked { get; set; } = false;       // Sızıntı oldu mu?
        public int LeakDay { get; set; }                  // Sızıntı günü
        public string LeakSourceCountryId { get; set; }   // Sızdıran ülke (istihbarat operasyonu yapan)
        public string EffectDescription { get; set; }    // Açıklama

        public string Key => $"SECRET-{InitiatorId}-{TargetId}-{StartDay}";
    }

    /// <summary>
    /// Lider kişilik profiline göre pazarlık performansını etkileyen çarpanlar.
    /// </summary>
    public class LeaderNegotiationProfile
    {
        public int Diplomacy { get; set; }        // 1-100: diplomasyet yeteneği
        public int Charisma { get; set; }         // 1-100: karizma / ikna gücü
        public int Administration { get; set; }   // 1-100: idari beceri / detay odaklılık
        public int Intelligence { get; set; }     // 1-100: analitik düşünce
        public List<string> Traits { get; set; } = new(); // "Diplomat", "Hawk", "Pragmatist" vb.
        public string Ideology { get; set; }      // Demokrasi/Faşizm/Komünizm
        public string RegimeType { get; set; }    // democracy/authoritarian/monarchy vb.
    }

    // ===== Konfigürasyon =====

    private class NegotiationConfig
    {
        public int MaxRounds { get; set; } = 5;
        public int BaseAcceptanceThreshold { get; set; } = 50;     // Baz kabul eşiği
        public double DiplomacyWeight { get; set; } = 0.35;        // Diplomacy ağırlığı
        public double CharismaWeight { get; set; } = 0.25;         // Charisma ağırlığı
        public double AdministrationWeight { get; set; } = 0.20;   // Administration ağırlığı
        public double IntelligenceWeight { get; set; } = 0.10;     // Intelligence ağırlığı
        public double TraitWeight { get; set; } = 0.10;            // Trait ağırlığı
        public double RelationWeight { get; set; } = 0.20;         // İlişki ağırlığı (mevcut ilişki)
        public double IdeologyAlignmentWeight { get; set; } = 0.15; // İdeoloji uyumu
        public double PowerBalanceWeight { get; set; } = 0.10;     // Güç dengesi
        public double WorldTensionPenalty { get; set; } = 0.15;    // Dünya gerilimi cezası
        public int MaxItemsPerSession { get; set; } = 8;           // Oturum başına max madde
        public int MinItemsForSuccess { get; set; } = 3;           // Başarı için min uzlaşılan madde
        public double CriticalItemWeight { get; set; } = 1.5;      // Kritik madde (tanınma, üs) çarpanı
        public int RoundTimeLimitDays { get; set; } = 7;           // Tur başına max gün
        public double BaseSuccessChance { get; set; } = 0.6;       // Baz başarı şansı
        public double ConcessionValueMultiplier { get; set; } = 1.0; // Verilenlerin değeri çarpanı
        public double DemandValueMultiplier { get; set; } = 1.0;   // İstenenlerin değeri çarpanı
    }

    private static NegotiationConfig _config;
    private static readonly Dictionary<string, NegotiationSession> _activeSessions = new();
    private static readonly List<NegotiationSession> _history = new(); // Geçmiş müzakereler (son 200)
    private static readonly List<SecretAgreement> _secretAgreements = new(); // M62.2: gizli anlaşmalar
    private static bool _initialized;
    private static bool _configLoaded;
    private static GameManager GM => GameManager.Instance;

    // ===== Public API =====

    /// <summary>Tüm aktif müzakere oturumları.</summary>
    public static IReadOnlyDictionary<string, NegotiationSession> ActiveSessions => _activeSessions;

    /// <summary>Müzakere geçmişi (son 200).</summary>
    public static IReadOnlyList<NegotiationSession> History => _history;

    /// <summary>M62.2: Gizli anlaşmalar listesi.</summary>
    public static IReadOnlyList<SecretAgreement> SecretAgreements => _secretAgreements;

    /// <summary>Sistem hazır mı?</summary>
    public static bool IsInitialized => _initialized;

    // M66.9: Collection size getters for soak test
    public static int GetActiveCount() => _activeSessions?.Count ?? 0;

    /// <summary>
    /// Sistemi başlatır (config yükler).
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;
        LoadConfig();
        _initialized = true;
        GD.Print($"NegotiationSystem: başlatıldı — MaxRounds={_config.MaxRounds}, Eşik={_config.BaseAcceptanceThreshold}");
    }

    /// <summary>
    /// Yeni oyun için tam sıfırlama.
    /// </summary>
    public static void ResetForNewGame()
    {
        _activeSessions.Clear();
        _history.Clear();
        _initialized = false;
        _configLoaded = false;
        GD.Print("NegotiationSystem: yeni oyun için sıfırlandı.");
    }

    /// <summary>
    /// Günlük tick: aktif müzakereleri ilerlet ve gizli anlaşmaları temizle.
    /// </summary>
    public static void DailyTick()
    {
        if (!_initialized) return;

        int today = GM?.TotalDays ?? 0;

        // --- Müzakere oturumları ---
        var toRemove = new List<string>();
        foreach (var kv in _activeSessions)
        {
            var session = kv.Value;
            if (session.State == NegotiationState.InProgress)
            {
                // Tur süresi doldu mu?
                int daysSinceStart = today - session.StartDay;
                int expectedDay = session.StartDay + session.CurrentRound * _config.RoundTimeLimitDays;

                if (today >= expectedDay)
                {
                    // Turu tamamla / değerlendir
                    AdvanceRound(session);
                }
            }
            else if (session.State == NegotiationState.Success ||
                     session.State == NegotiationState.Partial ||
                     session.State == NegotiationState.Failed ||
                     session.State == NegotiationState.Signed)
            {
                // Biten müzakereleri geçmişe taşı (bazı süre sonra temizlenir)
                int daysSinceStart = today - session.StartDay;
                if (daysSinceStart > 30) // 30 gün sonra aktif listeden çıkar
                {
                    toRemove.Add(kv.Key);
                }
            }
        }

        foreach (var id in toRemove)
        {
            if (_activeSessions.TryGetValue(id, out var s))
            {
                _history.Insert(0, s);
                if (_history.Count > 200) _history.RemoveAt(_history.Count - 1);
                _activeSessions.Remove(id);
            }
        }

        // --- M62.2: Gizli anlaşma yaşam döngüsü yönetimi ---
        // 1. Süresi dolan anlaşmaları pasifleştir
        // 2. Sızdırılan eski anlaşmaları (1 yıl+) geçmişe taşı
        // 3. Maksimum 500 anlaşma sınırı (LRU eviction)
        const int MAX_SECRET_AGREEMENTS = 500;
        const int LEAKED_EXPIRY_DAYS = 365; // 1 yıl sonra temizle

        var expiredAgreements = _secretAgreements
            .Where(s => s.Active && s.DurationDays > 0 && today >= s.StartDay + s.DurationDays)
            .ToList();

        foreach (var a in expiredAgreements)
        {
            a.Active = false;
            GD.Print($"[Negotiation] Gizli anlaşma SÜRE DOLDU (pasif): {a.Id} ({a.Type}) — Gün {today}");
        }

        var leakedOldAgreements = _secretAgreements
            .Where(s => s.IsLeaked && today >= s.LeakDay + LEAKED_EXPIRY_DAYS)
            .ToList();

        foreach (var a in leakedOldAgreements)
        {
            _secretAgreements.Remove(a);
            GD.Print($"[Negotiation] Sızdırılan eski gizli anlaşma TEMİZLENDİ: {a.Id} ({a.Type}) — Sızıntı günü: {a.LeakDay}, Gün {today}");
        }

        // LRU eviction: en eski aktif olmayan/leaked anlaşmaları sil
        if (_secretAgreements.Count > MAX_SECRET_AGREEMENTS)
        {
            var toEvict = _secretAgreements
                .Where(s => !s.Active || s.IsLeaked)
                .OrderBy(s => s.StartDay)
                .Take(_secretAgreements.Count - MAX_SECRET_AGREEMENTS)
                .ToList();

            foreach (var a in toEvict)
            {
                _secretAgreements.Remove(a);
                GD.Print($"[Negotiation] Gizli anlaşma LRU EVICTION: {a.Id} ({a.Type})");
            }
        }
    }

    // ===== Müzakere Başlatma =====

    /// <summary>
    /// Yeni bir müzakere oturumu başlatır (oyuncu veya AI).
    /// İnitiatör ülke, hedef ülke ve masaya konulacak maddeleri belirler.
    /// </summary>
    public static NegotiationSession StartNegotiation(string initiatorId, string targetId, List<NegotiationItem> items, bool isPlayerInitiator = false)
    {
        if (!_initialized) Initialize();

        var initiator = CountryDatabase.Get(initiatorId);
        var target = CountryDatabase.Get(targetId);
        if (initiator == null || target == null || initiator.IsAnnexed || target.IsAnnexed || initiatorId == targetId)
        {
            GD.PrintErr($"[Negotiation] Geçersiz ülke çifti: {initiatorId} ↔ {targetId}");
            return null;
        }

        // Madde sayısı sınırı
        var validItems = items.Take(_config.MaxItemsPerSession).ToList();
        if (validItems.Count == 0)
        {
            GD.PrintErr($"[Negotiation] Masada madde yok: {initiatorId} ↔ {targetId}");
            return null;
        }

        string id = $"{initiatorId}-{targetId}-{GM?.TotalDays ?? 0}";
        if (_activeSessions.ContainsKey(id))
        {
            GD.Print($"[Negotiation] Zaten aktif müzakere var: {id}");
            return _activeSessions[id];
        }

        var session = new NegotiationSession
        {
            Id = id,
            InitiatorId = initiatorId,
            TargetId = targetId,
            StartDay = GM?.TotalDays ?? 0,
            CurrentRound = 0,
            MaxRounds = _config.MaxRounds,
            ItemsOnTable = validItems,
            State = NegotiationState.Preparing,
            IsPlayerInitiator = isPlayerInitiator
        };

        _activeSessions[id] = session;

        // İlk turu hemen başlat (hazırlık aşaması)
        session.State = NegotiationState.InProgress;
        session.CurrentRound = 1;
        EvaluateRound(session);

        GD.Print($"[Negotiation] Müzakere başlatıldı: {id} — {validItems.Count} madde, {session.MaxRounds} tur, Oyuncu={(isPlayerInitiator ? "Evet" : "Hayır")}");
        return session;
    }

    /// <summary>
    /// Oyuncu tarafı için müzakereye madde ekler/çıkarır (hazırlık aşamasında).
    /// </summary>
    public static bool AddItemToTable(string sessionId, NegotiationItem item)
    {
        if (!_activeSessions.TryGetValue(sessionId, out var session)) return false;
        if (session.State != NegotiationState.Preparing) return false;
        if (session.ItemsOnTable.Count >= _config.MaxItemsPerSession) return false;

        session.ItemsOnTable.Add(item);
        GD.Print($"[Negotiation] Madde eklendi: {sessionId} — {item.Type} ({item.BaseValue:+#;-#;0})");
        return true;
    }

    /// <summary>
    /// Oyuncu tarafı için masadan madde çıkarır (hazırlık aşamasında).
    /// </summary>
    public static bool RemoveItemFromTable(string sessionId, int itemIndex)
    {
        if (!_activeSessions.TryGetValue(sessionId, out var session)) return false;
        if (session.State != NegotiationState.Preparing) return false;
        if (itemIndex < 0 || itemIndex >= session.ItemsOnTable.Count) return false;

        var removed = session.ItemsOnTable[itemIndex];
        session.ItemsOnTable.RemoveAt(itemIndex);
        GD.Print($"[Negotiation] Madde çıkarıldı: {sessionId} — {removed.Type}");
        return true;
    }

    /// <summary>
    /// Müzakereyi imzalar (tarafçalar razıysa).
    /// Etkileri uygular ve session'ı Signed yapar.
    /// </summary>
    public static bool SignNegotiation(string sessionId)
    {
        if (!_activeSessions.TryGetValue(sessionId, out var session)) return false;
        if (session.State != NegotiationState.Success && session.State != NegotiationState.Partial) return false;

        // Etkileri uygula
        ApplyAgreedItems(session);
        session.State = NegotiationState.Signed;

        GD.Print($"[Negotiation] Müzakere imzalandı: {sessionId} — {session.AgreedItems.Count} madde uygulandı");
        return true;
    }

    /// <summary>
    /// Müzakereyi terk eder (çöker).
    /// </summary>
    public static void AbandonNegotiation(string sessionId, string reason = "Taraf çekildi")
    {
        if (!_activeSessions.TryGetValue(sessionId, out var session)) return;
        session.State = NegotiationState.Failed;
        session.FailureReason = reason;
        GD.Print($"[Negotiation] Müzakere terk edildi: {sessionId} — {reason}");
    }

    // ===== İç Mantık =====

    /// <summary>
    /// Turu ilerletir ve kabul skorunu yeniden hesaplar.
    /// </summary>
    private static void AdvanceRound(NegotiationSession session)
    {
        session.CurrentRound++;
        if (session.CurrentRound > session.MaxRounds)
        {
            // Maksimum tur doldu, final değerlendirme
            FinalizeNegotiation(session);
            return;
        }

        // Her turda biraz değişim (yeni teklifler, tavizler)
        EvaluateRound(session);
    }

    /// <summary>
    /// Mevcut tur için kabul skorunu hesaplar.
    /// </summary>
    private static void EvaluateRound(NegotiationSession session)
    {
        var initiator = CountryDatabase.Get(session.InitiatorId);
        var target = CountryDatabase.Get(session.TargetId);
        if (initiator == null || target == null) return;

        // Lider profilleri
        var initProfile = GetLeaderProfile(session.InitiatorId);
        var targetProfile = GetLeaderProfile(session.TargetId);

        // İlişki (hedefin başlatana bakışı)
        int relation = DiplomacySystem.GetRelation(session.TargetId, session.InitiatorId);
        double relationScore = Math.Clamp((relation + 100) / 200.0 * 100, 0, 100); // 0-100

        // İdeoloji uyumu
        double ideologyScore = string.Equals(initiator.Ideology, target.Ideology, StringComparison.OrdinalIgnoreCase) ? 100 : 30;

        // Güç dengesi (başlatana göre)
        double initStrength = initiator.StartingDivisions + initiator.CivFactories * 0.5 + initiator.MilFactories * 1.0;
        double targetStrength = target.StartingDivisions + target.CivFactories * 0.5 + target.MilFactories * 1.0;
        double powerRatio = targetStrength > 0 ? initStrength / targetStrength : 1.0;
        double powerScore = Math.Clamp(50 + (powerRatio - 1.0) * 20, 0, 100);

        // Dünya gerilimi cezası
        double tensionPenalty = DiplomacySystem.WorldTension * _config.WorldTensionPenalty;

        // Lider beceri skorları
        double initDiplomacy = initProfile.Diplomacy * _config.DiplomacyWeight;
        double initCharisma = initProfile.Charisma * _config.CharismaWeight;
        double initAdmin = initProfile.Administration * _config.AdministrationWeight;
        double initIntel = initProfile.Intelligence * _config.IntelligenceWeight;
        double initTraits = CalculateTraitBonus(initProfile.Traits, true) * _config.TraitWeight * 100;
        double initSkillScore = initDiplomacy + initCharisma + initAdmin + initIntel + initTraits;

        double targetDiplomacy = targetProfile.Diplomacy * _config.DiplomacyWeight;
        double targetCharisma = targetProfile.Charisma * _config.CharismaWeight;
        double targetAdmin = targetProfile.Administration * _config.AdministrationWeight;
        double targetIntel = targetProfile.Intelligence * _config.IntelligenceWeight;
        double targetTraits = CalculateTraitBonus(targetProfile.Traits, false) * _config.TraitWeight * 100;
        double targetSkillScore = targetDiplomacy + targetCharisma + targetAdmin + targetIntel + targetTraits;

        // Madde değerleri toplamı
        double itemScore = 0;
        foreach (var item in session.ItemsOnTable)
        {
            double weight = 1.0;
            if (IsCriticalItem(item.Type)) weight = _config.CriticalItemWeight;
            if (item.IsConcession) weight *= _config.ConcessionValueMultiplier;
            if (item.IsDemand) weight *= _config.DemandValueMultiplier;
            itemScore += item.BaseValue * weight;
        }
        // Normalize et (-100..+100 aralığına)
        itemScore = Math.Clamp(itemScore, -100, 100);
        itemScore = (itemScore + 100) / 2.0; // 0-100

        // Toplam kabul skoru
        double totalScore = _config.BaseAcceptanceThreshold;
        totalScore += relationScore * _config.RelationWeight;
        totalScore += ideologyScore * _config.IdeologyAlignmentWeight;
        totalScore += powerScore * _config.PowerBalanceWeight;
        totalScore += initSkillScore * 0.5; // Başlatanın becerisi yarım ağırlık
        totalScore += targetSkillScore * 0.5; // Hedefin becerisi yarım ağırlık
        totalScore += itemScore * 0.3; // Madde dengesi
        totalScore -= tensionPenalty;

        // Deterministik rastgelelik (gün + session ID hash)
        ulong seed = DeterministicRNG.HashString($"{session.Id}:round{session.CurrentRound}:{GM?.TotalDays ?? 0}");
        double rngFactor = (seed % 1000) / 1000.0 * 20 - 10; // -10..+10
        totalScore += rngFactor;

        session.AcceptanceScore = Math.Clamp(totalScore, 0, 100);

        GD.Print($"[Negotiation] Tur {session.CurrentRound}/{session.MaxRounds}: {session.Id} — Skor={session.AcceptanceScore:F1} (ilişki={relationScore:F0}, ideoloji={ideologyScore:F0}, güç={powerScore:F0}, madde={itemScore:F0}, rng={rngFactor:F1})");

        // Tur sonucu kontrolü
        if (session.AcceptanceScore >= 70)
        {
            // Yüksek skor: maddelerden bazılarını kabul et
            AcceptSomeItems(session);
        }
        else if (session.AcceptanceScore < 30)
        {
            // Düşük skor: müzakere çökme riski
            if (session.CurrentRound >= 2) // En az 2 tur denendi
            {
                FinalizeNegotiation(session);
            }
        }
    }

    /// <summary>
    /// Bazı maddeleri kabul et (uygun olanları).
    /// </summary>
    private static void AcceptSomeItems(NegotiationSession session)
    {
        var remaining = session.ItemsOnTable.Where(i => !session.AgreedItems.Contains(i) && !session.RejectedItems.Contains(i)).ToList();
        foreach (var item in remaining)
        {
            // Her madde için ayrı kabul kontrolü
            if (EvaluateSingleItem(session, item))
            {
                session.AgreedItems.Add(item);
                GD.Print($"[Negotiation] Madde kabul edildi: {session.Id} — {item.Type}");
            }
            else
            {
                session.RejectedItems.Add(item);
                GD.Print($"[Negotiation] Madde reddedildi: {session.Id} — {item.Type}");
            }
        }

        // Başarı kontrolü
        if (session.AgreedItems.Count >= _config.MinItemsForSuccess)
        {
            session.State = session.ItemsOnTable.Count == session.AgreedItems.Count
                ? NegotiationState.Success
                : NegotiationState.Partial;
        }
    }

    /// <summary>
    /// Tek bir maddeyi değerlendirir (kabul/red).
    /// </summary>
    private static bool EvaluateSingleItem(NegotiationSession session, NegotiationItem item)
    {
        var target = CountryDatabase.Get(session.TargetId);
        if (target == null) return false;

        double itemScore = 50; // Baz

        // Madde türüne göre özel mantık
        switch (item.Type)
        {
            case NegotiationItem.ItemType.RecognitionGrant:
                // Tanınma: hedef zaten tanınıyorsa veya tanınmak istemiyorsa red
                if (!RecognitionSystem.WasBorn(item.TargetCountryId)) return false;
                if (RecognitionSystem.IsRecognized(session.InitiatorId, item.TargetCountryId)) return false;
                // Hedefin tanınma isteği varsa artır
                itemScore += 20;
                break;

            case NegotiationItem.ItemType.BaseAccess:
                // Üs izni: komşuysa ve ilişki iyiyse kabul
                if (NeighborSystem.IsReady && NeighborSystem.AreNeighbors(session.InitiatorId, session.TargetId))
                    itemScore += 15;
                break;

            case NegotiationItem.ItemType.SanctionLift:
                // Yaptırım kaldırma: yaptırım varsa kabul olasılığı yüksek
                var sanctions = DiplomacySystem.GetActiveSanctionsFor(session.TargetId)
                    .Where(s => s.InitiatorId == session.InitiatorId).ToList();
                if (sanctions.Any()) itemScore += 25;
                break;

            case NegotiationItem.ItemType.DebtRelief:
                // Borç silme: hedefin IMF programı varsa
                if (CentralBankSystem.HasActiveIMFProgram(session.TargetId)) itemScore += 20;
                break;

            case NegotiationItem.ItemType.TradeAgreement:
            case NegotiationItem.ItemType.TradeConcession:
                // Ticaret: ekonomik çıkarı varsa
                if (target.CivFactories > 10) itemScore += 10;
                break;

            case NegotiationItem.ItemType.NonAggression:
                // Saldırmazlık: savaş riski varsa
                if (WarSystem.IsAtWarWith(session.InitiatorId, session.TargetId)) itemScore -= 30;
                else itemScore += 15;
                break;
        }

        // İlişki etkisi
        int relation = DiplomacySystem.GetRelation(session.TargetId, session.InitiatorId);
        itemScore += relation * 0.2; // -20..+20

        // Lider trait etkisi
        var targetProfile = GetLeaderProfile(session.TargetId);
        itemScore += CalculateTraitBonus(targetProfile.Traits, false) * 15;

        // Deterministik RNG
        ulong seed = DeterministicRNG.HashString($"{session.Id}:item:{item.Type}:{GM?.TotalDays ?? 0}");
        double rng = (seed % 1000) / 1000.0 * 20 - 10;
        itemScore += rng;

        return itemScore >= 50;
    }

    /// <summary>
    /// Müzakereyi sonlandırır (başarı/başarısızlık/kiismi).
    /// </summary>
    private static void FinalizeNegotiation(NegotiationSession session)
    {
        if (session.AgreedItems.Count >= _config.MinItemsForSuccess)
        {
            session.State = session.ItemsOnTable.Count == session.AgreedItems.Count
                ? NegotiationState.Success
                : NegotiationState.Partial;
        }
        else
        {
            session.State = NegotiationState.Failed;
            session.FailureReason = "Yetersiz uzlaşılan madde";
        }

        GD.Print($"[Negotiation] Müzakere sonlandırıldı: {session.Id} — Durum={session.State}, Uzlaşıldı={session.AgreedItems.Count}/{session.ItemsOnTable.Count}");
    }

    /// <summary>
    /// Uzlaşıldı maddelerin etkilerini uygular.
    /// </summary>
    private static void ApplyAgreedItems(NegotiationSession session)
    {
        foreach (var item in session.AgreedItems)
        {
            ApplyItemEffect(session, item);
        }
    }

    /// <summary>
    /// Tek bir maddeyi uygular.
    /// </summary>
    private static void ApplyItemEffect(NegotiationSession session, NegotiationItem item)
    {
        string init = session.InitiatorId;
        string target = session.TargetId;

        switch (item.Type)
        {
            case NegotiationItem.ItemType.TradeAgreement:
                DiplomacySystem.SignAgreement(init, target, DiplomacySystem.Agreement.Type.Trade, 3650); // 10 yıl
                break;

            case NegotiationItem.ItemType.EnergyDiscount:
                // Enerji indirimi: ticaret anlaşması + özel efekt
                DiplomacySystem.SignAgreement(init, target, DiplomacySystem.Agreement.Type.Energy, 1825);
                break;

            case NegotiationItem.ItemType.BaseAccess:
                DiplomacySystem.AddGuarantee(init, target); // Proxy olarak garanti
                DiplomacySystem.RequestMilitaryAccess(target); // Ters yön: hedef başlatana erişim verir
                break;

            case NegotiationItem.ItemType.RecognitionGrant:
                RecognitionSystem.RecognizePublic(init, item.TargetCountryId, GM?.TotalDays ?? 0, "pazarlık_masası");
                break;

            case NegotiationItem.ItemType.SanctionLift:
                var sanctions = DiplomacySystem.GetActiveSanctionsFor(target)
                    .Where(s => s.InitiatorId == init && s.Active).ToList();
                foreach (var s in sanctions) DiplomacySystem.LiftSanction(s.Id);
                break;

            case NegotiationItem.ItemType.DebtRelief:
                // Borç indirimi: Merkez Bankası rezervlerini artır (basit implementasyon)
                if (CentralBankSystem.CentralBanks.TryGetValue(target, out var targetBank))
                {
                    targetBank.ForeignReserves += targetBank.ForeignReserves * 0.1; // %10 rezerv artışı
                    targetBank.MoneySupply *= 0.9; // Para arzını %10 azalt (borç azaltma simülasyonu)
                    GD.Print($"[Negotiation] Borç indirimi: {target} para_arzı={targetBank.MoneySupply:F1}, rezerv={targetBank.ForeignReserves:F1}");
                }
                break;

            case NegotiationItem.ItemType.TechTransfer:
                // Teknoloji transferi: araştırma kredisi ver
                string techId = item.Parameters.GetValueOrDefault("TechId", "").ToString();
                if (!string.IsNullOrEmpty(techId))
                {
                    TechnologySystem.AddResearchCredit(target, techId, 50); // 50 gün kredi
                    GD.Print($"[Negotiation] Teknoloji transferi: {init} → {target} ({techId})");
                }
                break;

            case NegotiationItem.ItemType.InvestmentPromise:
                // Yatırım vaadı: ekonomik etki (basit log)
                GD.Print($"[Negotiation] Yatırım vaadı: {init} → {target} ({item.Parameters.GetValueOrDefault("Amount", 0)}B$)");
                break;

            case NegotiationItem.ItemType.TerritoryReturn:
                // İşgal toprak iadesi: basit log (OccupationSystem entegrasyonu ileride)
                GD.Print($"[Negotiation] Toprak iadesi: {target} → {init} (simüle edildi)");
                break;

            case NegotiationItem.ItemType.PrisonerExchange:
                // Esir değişimi: moral etki (basit)
                ArmyMoraleSystem.ApplyMoraleFactor(init, ArmyMoraleSystem.MoraleFactor.Victory, 5, 30);
                ArmyMoraleSystem.ApplyMoraleFactor(target, ArmyMoraleSystem.MoraleFactor.Victory, 5, 30);
                GD.Print($"[Negotiation] Esir değişimi: {init} ↔ {target} (moral +5)");
                break;

            case NegotiationItem.ItemType.TradeConcession:
                // Tarife indirimi: bilateral trade sistemine etki
                BilateralTradeSystem.SetTariff(target, init, BilateralTradeSystem.TariffCategory.RawMaterials, "all", 0.05, GM?.TotalDays ?? 0);
                GD.Print($"[Negotiation] Tarife indirimi: {target} → {init} (RawMaterials %5)");
                break;

            case NegotiationItem.ItemType.EnergySupply:
                // Enerji tedariki garantisi
                DiplomacySystem.SignAgreement(target, init, DiplomacySystem.Agreement.Type.Energy, 1825);
                break;

            case NegotiationItem.ItemType.MilitaryCooperation:
                DiplomacySystem.SignAgreement(init, target, DiplomacySystem.Agreement.Type.Defense, 3650);
                break;

            case NegotiationItem.ItemType.DiplomaticSupport:
                // BM/örgüt desteği: ilişkileri artır
                DiplomacySystem.ModifyRelation(target, init, +10);
                DiplomacySystem.ModifyRelation(init, target, +10);
                GD.Print($"[Negotiation] Diplomatık destek: {target} ↔ {init} (ilişki +10)");
                break;

            case NegotiationItem.ItemType.BorderSecurity:
                // Sınır güvenliği: mülteci akışını azalt (basit log)
                GD.Print($"[Negotiation] Sınır güvenliği: {target} → {init} (mülteci baskısı azaltıldı - simüle edildi)");
                break;

            case NegotiationItem.ItemType.IntelligenceSharing:
                // İstihbarat paylaşımı: casusluk bonusu (basit log)
                GD.Print($"[Negotiation] İstihbarat paylaşımı: {init} ↔ {target} (yatkınlık +10 - simüle edildi)");
                break;

            case NegotiationItem.ItemType.NonAggression:
                // Saldırmazlık paktı: ilişki artır + non-aggression pacts listesine ekle
                DiplomacySystem.ModifyRelation(init, target, +15);
                DiplomacySystem.ModifyRelation(target, init, +15);
                DiplomacySystem.IncreaseTension(-2f);
                DiplomacySystem.AddNonAggressionPactInternal(init, target);
                GD.Print($"[Negotiation] Saldırmazlık paktı: {init} ↔ {target} (ilişki +15, tension -2)");
                break;

            case NegotiationItem.ItemType.CulturalExchange:
                // Kültürel değişim: tanınma/ilişki bonusu
                DiplomacySystem.ModifyRelation(init, target, +5);
                DiplomacySystem.ModifyRelation(target, init, +5);
                break;
        }
    }

    // ===== Yardımcı Metodlar =====

    private static void LoadConfig()
    {
        if (_configLoaded) return;
        string path = "Data/negotiation.json";
        if (FileAccess.FileExists(path))
        {
            try
            {
                var json = FileAccess.GetFileAsString(path);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                _config = JsonSerializer.Deserialize<NegotiationConfig>(json, options) ?? new NegotiationConfig();
                GD.Print($"NegotiationSystem: config yüklendi — {path}");
            }
            catch (Exception e)
            {
                GD.PrintErr($"NegotiationSystem: config okunamadı: {e.Message}");
                _config = new NegotiationConfig();
            }
        }
        else
        {
            _config = new NegotiationConfig();
            // Varsayılan config yaz
            SaveConfig();
        }
        _configLoaded = true;
    }

    private static void SaveConfig()
    {
        string path = "Data/negotiation.json";
        try
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            var json = JsonSerializer.Serialize(_config, options);
            using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            file.StoreString(json);
        }
        catch (Exception e)
        {
            GD.PrintErr($"NegotiationSystem: config yazılamadı: {e.Message}");
        }
    }

    private static LeaderNegotiationProfile GetLeaderProfile(string countryId)
    {
        var leader = LeaderSystem.GetLeader(countryId);
        if (leader == null)
        {
            return new LeaderNegotiationProfile
            {
                Diplomacy = 50, Charisma = 50, Administration = 50, Intelligence = 50,
                Traits = new List<string>(), Ideology = "Neutral", RegimeType = "republic"
            };
        }

        return new LeaderNegotiationProfile
        {
            Diplomacy = leader.Diplomacy,
            Charisma = leader.Charisma,
            Administration = leader.Administration,
            Intelligence = leader.Intelligence,
            Traits = new List<string>(leader.Traits),
            Ideology = leader.Ideology,
            RegimeType = leader.RegimeType
        };
    }

    private static double CalculateTraitBonus(List<string> traits, bool isInitiator)
    {
        double bonus = 0;
        foreach (var trait in traits)
        {
            switch (trait)
            {
                case "Diplomat": bonus += isInitiator ? 0.15 : 0.10; break;
                case "Pragmatist": bonus += 0.10; break;
                case "Technocrat": bonus += isInitiator ? 0.05 : 0.10; break;
                case "Reformist": bonus += 0.08; break;
                case "Hawk": bonus += isInitiator ? -0.10 : 0.05; break; // Hawk başlatırsa sert, hedefse dirençli
                case "Hardliner": bonus += -0.15; break;
                case "Nationalist": bonus += isInitiator ? 0.05 : -0.05; break;
                case "Populist": bonus += isInitiator ? 0.10 : -0.10; break; // Populist başlatırsa esnek, hedefse istikrarsız
                case "Opportunist": bonus += 0.12; break;
                case "Strategist": bonus += 0.10; break;
                case "NuclearAuthority": bonus += 0.08; break;
            }
        }
        return Math.Clamp(bonus, -0.5, 0.5);
    }

    private static bool IsCriticalItem(NegotiationItem.ItemType type)
    {
        return type == NegotiationItem.ItemType.RecognitionGrant ||
               type == NegotiationItem.ItemType.BaseAccess ||
               type == NegotiationItem.ItemType.TerritoryReturn ||
               type == NegotiationItem.ItemType.SanctionLift;
    }

    // ===== AI Müzakere Değerlendirmesi =====

    /// <summary>
    /// AI bir müzakere teklifini değerlendirir (kabul/red).
    /// Oyuncu AI'ya müzakere teklif ettiğinde çağrılır.
    /// </summary>
    public static bool AIEvaluateNegotiation(string aiCountryId, string playerCountryId, List<NegotiationItem> items)
    {
        if (!_initialized) Initialize();

        var ai = CountryDatabase.Get(aiCountryId);
        var player = CountryDatabase.Get(playerCountryId);
        if (ai == null || player == null) return false;

        double score = 50;

        // İlişki
        int relation = DiplomacySystem.GetRelation(aiCountryId, playerCountryId);
        score += relation * 0.3;

        // İdeoloji
        if (string.Equals(ai.Ideology, player.Ideology, StringComparison.OrdinalIgnoreCase))
            score += 15;

        // Güç dengesi
        double aiStrength = ai.StartingDivisions + ai.CivFactories * 0.5;
        double playerStrength = player.StartingDivisions + player.CivFactories * 0.5;
        if (playerStrength > 0)
        {
            double ratio = aiStrength / playerStrength;
            score += Math.Clamp((ratio - 1.0) * 10, -15, 15);
        }

        // Madde değerleri
        foreach (var item in items)
        {
            double w = IsCriticalItem(item.Type) ? _config.CriticalItemWeight : 1.0;
            if (item.IsConcession) score += Math.Abs(item.BaseValue) * w * 0.5; // Bizim kazandığımız
            if (item.IsDemand) score -= Math.Abs(item.BaseValue) * w * 0.5;    // Bizden istediği
        }

        // Lider traitleri
        var aiProfile = GetLeaderProfile(aiCountryId);
        score += CalculateTraitBonus(aiProfile.Traits, false) * 20;

        // Dünya gerilimi
        score -= DiplomacySystem.WorldTension * 0.1;

        // Deterministik RNG
        ulong seed = DeterministicRNG.HashString($"ai_negotiate:{aiCountryId}:{playerCountryId}:{GM?.TotalDays ?? 0}");
        double rng = (seed % 1000) / 1000.0 * 15 - 7.5;
        score += rng;

        bool accept = score >= 50;

        GD.Print($"[Negotiation] AI değerlendirme: {aiCountryId} ← {playerCountryId} — Skor={score:F1} → {accept}");
        return accept;
    }

    // ===== Factory Metodlar: Yaygın madde tipleri için yardımcıları =====

    public static NegotiationItem CreateTradeAgreement(int value = -20) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.TradeAgreement,
        Description = "Serbest Ticaret Anlaşması",
        BaseValue = value
    };

    public static NegotiationItem CreateEnergyDiscount(double percent, int value = -15) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.EnergyDiscount,
        Description = $"Enerji Fiyat İndirimi %{percent:F0}",
        BaseValue = value,
        Parameters = new Dictionary<string, object> { { "Percent", percent } }
    };

    public static NegotiationItem CreateBaseAccess(int value = -25) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.BaseAccess,
        Description = "Askeri/Deniz Üs İzni",
        BaseValue = value
    };

    public static NegotiationItem CreateRecognitionGrant(string targetCountryId, int value = -30) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.RecognitionGrant,
        Description = $"Tanınma: {targetCountryId}",
        BaseValue = value,
        TargetCountryId = targetCountryId
    };

    public static NegotiationItem CreateSanctionLift(int value = -20) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.SanctionLift,
        Description = "Yaptırım Kaldırma",
        BaseValue = value
    };

    public static NegotiationItem CreateDebtRelief(double percent, int value = -25) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.DebtRelief,
        Description = $"Borç İndirimi %{percent:F0}",
        BaseValue = value,
        Parameters = new Dictionary<string, object> { { "Percent", percent } }
    };

    public static NegotiationItem CreateTechTransfer(string techId, int value = -20) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.TechTransfer,
        Description = $"Teknoloji Transferi: {techId}",
        BaseValue = value,
        Parameters = new Dictionary<string, object> { { "TechId", techId } }
    };

    public static NegotiationItem CreateInvestmentPromise(double amountBillion, int value = -15) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.InvestmentPromise,
        Description = $"Yatırım Vaadi: {amountBillion:F1}B$",
        BaseValue = value,
        Parameters = new Dictionary<string, object> { { "Amount", amountBillion } }
    };

    public static NegotiationItem CreateTerritoryReturn(int value = -35) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.TerritoryReturn,
        Description = "İşgal Toprak İadesi",
        BaseValue = value
    };

    public static NegotiationItem CreatePrisonerExchange(int value = -10) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.PrisonerExchange,
        Description = "Esir Değişimi",
        BaseValue = value
    };

    // Alınan maddeler (pozitif değer)

    public static NegotiationItem CreateTradeConcession(int value = 20) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.TradeConcession,
        Description = "Ticaret Riyakarlığı (Kota/Tarife İndirimi)",
        BaseValue = value
    };

    public static NegotiationItem CreateEnergySupply(int value = 15) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.EnergySupply,
        Description = "Enerji Tedariki Garantisi",
        BaseValue = value
    };

    public static NegotiationItem CreateMilitaryCooperation(int value = 20) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.MilitaryCooperation,
        Description = "Askeri İşbirliği / Eğitim",
        BaseValue = value
    };

    public static NegotiationItem CreateDiplomaticSupport(int value = 15) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.DiplomaticSupport,
        Description = "BM/Örgütlerde Diplomatık Destek",
        BaseValue = value
    };

    public static NegotiationItem CreateBorderSecurity(int value = 10) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.BorderSecurity,
        Description = "Sınır Güvenliği Taahhüdü",
        BaseValue = value
    };

    public static NegotiationItem CreateIntelligenceSharing(int value = 15) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.IntelligenceSharing,
        Description = "İstihbarat Paylaşımı",
        BaseValue = value
    };

    public static NegotiationItem CreateNonAggression(int value = 20) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.NonAggression,
        Description = "Saldırmazlık Paktı",
        BaseValue = value
    };

    public static NegotiationItem CreateCulturalExchange(int value = 10) => new NegotiationItem
    {
        Type = NegotiationItem.ItemType.CulturalExchange,
        Description = "Kültürel Değişim / Vize Kolaylaştırma",
        BaseValue = value
    };

    // M62.2: Gizli Anlaşma Factory Metodları
    public static SecretAgreement CreateSecretSphereOfInfluence(string initiatorId, string targetId, string region, int durationDays = 0) =>
        CreateSecretAgreement(initiatorId, targetId, SecretAgreement.SecretType.SphereOfInfluence, durationDays,
            $"Gizli etki alanı: {region} bölgesi {initiatorId}–{targetId} arasında paylaşıldı");

    public static SecretAgreement CreateSecretNonAggression(string initiatorId, string targetId, int durationDays = 3650) =>
        CreateSecretAgreement(initiatorId, targetId, SecretAgreement.SecretType.NonAggression, durationDays,
            "Gizli saldırmazlık paktı — resmî kanallar yerine gizli kanaldan");

    public static SecretAgreement CreateSecretMilitaryAccess(string initiatorId, string targetId, string baseLocation, int durationDays = 1825) =>
        CreateSecretAgreement(initiatorId, targetId, SecretAgreement.SecretType.MilitaryAccess, durationDays,
            $"Gizli askeri erişim: {baseLocation} üsü {targetId} tarafından {initiatorId}'ye açıldı");

    public static SecretAgreement CreateSecretEconomicBackroom(string initiatorId, string targetId, string resource, int durationDays = 1825) =>
        CreateSecretAgreement(initiatorId, targetId, SecretAgreement.SecretType.EconomicBackroom, durationDays,
            $"Gizli ekonomi anlaşması: {resource} ticareti {initiatorId}–{targetId} arası");

    public static SecretAgreement CreateSecretBorderAdjustment(string initiatorId, string targetId, string provinceIds, int durationDays = 0) =>
        CreateSecretAgreement(initiatorId, targetId, SecretAgreement.SecretType.BorderAdjustment, durationDays,
            $"Gizli sınır düzeltmesi: {provinceIds} illeri el değiştirdi");

    public static SecretAgreement CreateSecretArmsDeal(string initiatorId, string targetId, string equipmentType, int durationDays = 1825) =>
        CreateSecretAgreement(initiatorId, targetId, SecretAgreement.SecretType.ArmsDeal, durationDays,
            $"Gizli silah anlaşması: {equipmentType} {initiatorId} tarafından {targetId}'ye tedarik ediliyor");

    // ===== Save/Load =====

    public static NegotiationSave GetSaveData()
    {
        return new NegotiationSave
        {
            ActiveSessions = _activeSessions.Values.ToArray(),
            History = _history.ToArray(),
            SecretAgreements = _secretAgreements.ToArray()
        };
    }

    public static void LoadSaveData(NegotiationSave data)
    {
        _activeSessions.Clear();
        _history.Clear();
        _secretAgreements.Clear();

        if (data?.ActiveSessions != null)
        {
            foreach (var s in data.ActiveSessions)
            {
                if (!string.IsNullOrEmpty(s.Id))
                    _activeSessions[s.Id] = s;
            }
        }

        if (data?.History != null)
        {
            _history.AddRange(data.History);
            if (_history.Count > 200)
                _history.RemoveRange(0, _history.Count - 200);
        }

        if (data?.SecretAgreements != null)
        {
            _secretAgreements.AddRange(data.SecretAgreements);
        }

        _initialized = true;
        GD.Print($"NegotiationSystem: state yüklendi — Aktif={_activeSessions.Count}, Geçmiş={_history.Count}, GizliAnlaşma={_secretAgreements.Count}");
    }

    // ===== M62.2: Gizli Anlaşma Yönetimi =====

    /// <summary>
    /// İki ülke arasında gizli bir anlaşma oluşturur.
    /// </summary>
    public static SecretAgreement CreateSecretAgreement(string initiatorId, string targetId, SecretAgreement.SecretType type, int durationDays, string description)
    {
        if (!_initialized) Initialize();

        var initiator = CountryDatabase.Get(initiatorId);
        var target = CountryDatabase.Get(targetId);
        if (initiator == null || target == null || initiator.IsAnnexed || target.IsAnnexed || initiatorId == targetId)
        {
            GD.PrintErr($"[Negotiation] Gizli anlaşma için geçersiz ülke çifti: {initiatorId} ↔ {targetId}");
            return null;
        }

        string id = $"SECRET-{initiatorId}-{targetId}-{GM?.TotalDays ?? 0}";
        if (_secretAgreements.Any(s => s.Id == id))
        {
            GD.Print($"[Negotiation] Zaten benzer gizli anlaşma var: {id}");
            return _secretAgreements.First(s => s.Id == id);
        }

        var agreement = new SecretAgreement
        {
            Id = id,
            InitiatorId = initiatorId,
            TargetId = targetId,
            Type = type,
            StartDay = GM?.TotalDays ?? 0,
            DurationDays = durationDays,
            Active = true,
            EffectDescription = description
        };

        _secretAgreements.Add(agreement);
        GD.Print($"[Negotiation] Gizli anlaşma: {initiatorId} ↔ {targetId} ({type}, gün {GM?.TotalDays}, süre {(durationDays == 0 ? "süresiz" : durationDays + " gün")}) — {description}");
        return agreement;
    }

    /// <summary>
    /// M62.2: Gizli anlaşma sızıntısı kontrolü — istihbarat operasyonu sonucunda çağrılır.
    /// Casusun yatkınlığı, hedef ülkenin counter-intelligence seviyesi ve rastgelelikle belirlenir.
    /// </summary>
    public static bool CheckSecretAgreementLeak(string spyId, string targetCountryId)
    {
        if (!_initialized) return false;

        // Bu ülke ile ilgili aktif gizli anlaşmalar
        var relevantAgreements = _secretAgreements
            .Where(s => s.Active && !s.IsLeaked &&
                       (s.InitiatorId == targetCountryId || s.TargetId == targetCountryId))
            .ToList();

        if (relevantAgreements.Count == 0) return false;

        // Casus bilgilerini al (varlığı kontrol et)
        if (!EspionageSystem.IsSpyOnMission(spyId) && EspionageSystem.RentalPool.All(s => s.Id != spyId))
        {
            // Casus kiralık havuzunda da olabilir
            bool found = false;
            foreach (var s in EspionageSystem.RentalPool)
            {
                if (s.Id == spyId) { found = true; break; }
            }
            if (!found) return false;
        }

        int affinity = EspionageSystem.GetAffinityForSpy(spyId, targetCountryId);
        double counterIntel = EspionageSystem.GetCounterIntelLevel(targetCountryId);

        // Baz sızıntı şansı: düşük yatkınlıkta ve yüksek counter-intel'de artar
        double baseLeakChance = 0.05; // %5 baz
        baseLeakChance += (100 - affinity) / 100.0 * 0.20; // Yatkınlık etkisi
        baseLeakChance += counterIntel / 100.0 * 0.15;      // Counter-intel etkisi

        // Her gizli anlaşma için ayrı kontrol
        bool anyLeaked = false;
        foreach (var agreement in relevantAgreements)
        {
            // Deterministik RNG
            ulong seed = DeterministicRNG.HashString($"secret_leak:{agreement.Id}:{spyId}:{GM?.TotalDays ?? 0}");
            double rng = (seed % 10000) / 10000.0;

            if (rng < baseLeakChance)
            {
                agreement.IsLeaked = true;
                agreement.LeakDay = GM?.TotalDays ?? 0;

                // Sızdıran ülkeyi belirle: casusun OwnerCountryId'si
                string leakSourceCountryId = "UNKNOWN";
                var spy = EspionageSystem.Spies.FirstOrDefault(s => s.Id == spyId);
                if (spy != null && !string.IsNullOrEmpty(spy.OwnerCountryId))
                    leakSourceCountryId = spy.OwnerCountryId;
                else
                {
                    // Kiralık havuzda ara
                    var rentalSpy = EspionageSystem.RentalPool.FirstOrDefault(s => s.Id == spyId);
                    if (false) // rentalSpy does not have OwnerCountryId
                    {
                        // rentalSpy does not have OwnerCountryId
                    }
                }
                agreement.LeakSourceCountryId = leakSourceCountryId;

                anyLeaked = true;

                GD.Print($"[Negotiation] GİZLİ ANLAŞMA SIZDIRILDI: {agreement.Id} ({agreement.Type}) — Casus: {spyId}, Sızdıran: {leakSourceCountryId}, Hedef: {targetCountryId}, Gün: {GM?.TotalDays}");

                // Sızıntı etkilerini uygula
                HandleSecretAgreementLeak(agreement);
            }
        }

        return anyLeaked;
    }

    /// <summary>
    /// Gizli anlaşma sızıntısının etkilerini uygular.
    /// - İki taraflı ilişki çöküşü
    /// - Dünya gerilimi artışı
    /// - Yolsuzluk baskısı (PoliticalUnrestSystem.AddLeakPressure)
    /// - Uluslararası yaptırım (DiplomacySystem)
    /// </summary>
    private static void HandleSecretAgreementLeak(SecretAgreement agreement)
    {
        string a = agreement.InitiatorId;
        string b = agreement.TargetId;

        // 1. İlişki çöküşü (her iki taraf da birbirini suçlar)
        DiplomacySystem.ModifyRelation(a, b, -30);
        DiplomacySystem.ModifyRelation(b, a, -30);

        // 2. Dünya gerilimi artışı
        DiplomacySystem.IncreaseTension(5f);

        // 3. Yaptırım: her iki taraf diğerine yaptırım uygular (ticaret)
        DiplomacySystem.ImposeSanction(a, b, DiplomacySystem.Sanction.Type.Trade, 365);
        DiplomacySystem.ImposeSanction(b, a, DiplomacySystem.Sanction.Type.Trade, 365);

        // 4. İç kriz: yolsuzluk baskısı (PoliticalUnrestSystem)
        PoliticalUnrestSystem.AddLeakPressure(a, 30);
        PoliticalUnrestSystem.AddLeakPressure(b, 30);

        GD.Print($"[Negotiation] Sızıntı etkileri uygulandı: {a} ↔ {b} — İlişki -30, Tension +5, Yaptırım, İçKriz");
    }

    /// <summary>
    /// Belirli bir ülke çifti arasındaki gizli anlaşmaları getirir.
    /// </summary>
    public static List<SecretAgreement> GetSecretAgreementsBetween(string a, string b)
    {
        return _secretAgreements
            .Where(s => s.Active &&
                       ((s.InitiatorId == a && s.TargetId == b) || (s.InitiatorId == b && s.TargetId == a)))
            .ToList();
    }

    /// <summary>
    /// Bir ülkenin tüm aktif gizli anlaşmalarını getirir.
    /// </summary>
    public static List<SecretAgreement> GetSecretAgreementsFor(string countryId)
    {
        return _secretAgreements
            .Where(s => s.Active && (s.InitiatorId == countryId || s.TargetId == countryId))
            .ToList();
    }

    /// <summary>
    /// Sızdırılan gizli anlaşmaları getirir.
    /// </summary>
    public static List<SecretAgreement> GetLeakedAgreements()
    {
        return _secretAgreements.Where(s => s.IsLeaked).ToList();
    }

    /// <summary>
    /// M62.2 güvenlik: Bir ülke ilhak edildiğinde (annexed) o ülkeye ait
    /// tüm aktif gizli anlaşmaları iptal eder. OccupationSystem/ReleasableSystem
    /// ilhak/aneksiyon işleminden SONRA bunu çağırmalıdır.
    /// </summary>
    public static void CancelAgreementsForCountry(string countryId)
    {
        var agreements = _secretAgreements
            .Where(s => s.Active && (s.InitiatorId == countryId || s.TargetId == countryId))
            .ToList();

        foreach (var a in agreements)
        {
            a.Active = false;
            GD.Print($"[Negotiation] Gizli anlaşma İPTAL (ülke ilhak): {a.Id} ({a.Type}) — Ülke: {countryId}");
        }

        if (agreements.Count > 0)
            GD.Print($"[Negotiation] {countryId} için {agreements.Count} gizli anlaşma iptal edildi (ilhak/ilhak sonrası).");
    }

    /// <summary>
    /// Gizli anlaşmayı iptal eder (resmi iptal, sızıntı değil).
    /// </summary>
    public static bool CancelSecretAgreement(string agreementId)
    {
        var agreement = _secretAgreements.FirstOrDefault(s => s.Id == agreementId);
        if (agreement == null || !agreement.Active) return false;

        agreement.Active = false;
        GD.Print($"[Negotiation] Gizli anlaşma iptal edildi: {agreementId}");
        return true;
    }
}

/// <summary>Save/Load DTO</summary>
public class NegotiationSave
{
    public NegotiationSystem.NegotiationSession[] ActiveSessions { get; set; }
    public NegotiationSystem.NegotiationSession[] History { get; set; }
    public NegotiationSystem.SecretAgreement[] SecretAgreements { get; set; } // M62.2
}
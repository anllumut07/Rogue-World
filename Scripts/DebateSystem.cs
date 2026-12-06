using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

/// <summary>
/// M60.2: Canlı Münazara & Basın Baskısı Sistemi
/// - Seçim öncesi rakip liderlerle 3-4 turluk argüman/kart tabanlı münazara
/// - Karakter statları (Charisma, Diplomacy, Intelligence) + ülke verileri etkili
/// - Kararsız seçmen oranını etkiler, basın baskısı yaratır
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class DebateSystem
{
    // ===== Lokal Deterministik RNG (LeaderSystem ile aynı desen) =====
    private struct LocalRng
    {
        private ulong _state;
        public LocalRng(ulong seed) { _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
        public ulong NextUlong()
        {
            ulong x = _state;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            _state = x;
            return x * 0x2545F4914F6CDD1DUL;
        }
    }

    // ===== VERİ MODELLERİ =====

    public class DebateTopic
    {
        public string Id = "";
        public string Name = "";
        public string Description = "";
        public string Category = ""; // Economy / ForeignPolicy / Defense / Social / Environment
        public List<string> ArgumentIds = new(); // kullanılabilecek argüman ID'leri
    }

    public class DebateArgument
    {
        public string Id = "";
        public string Name = "";
        public string Description = "";
        public string TopicId = "";
        public int CostCharisma = 0;      // Charisma maliyeti
        public int CostDiplomacy = 0;     // Diplomacy maliyeti
        public int CostIntelligence = 0;  // Intelligence maliyeti
        public double BaseEffect = 0.0;   // temel etki (kararsız seçmen kaydırma)
        public Dictionary<string, double> StatModifiers = new(); // istatistiklere göre çarpanlar
        public string RequiredTrait = ""; // gerekli lider özelliği (opsiyonel)
    }

    public class DebateRound
    {
        public int RoundNumber = 1;
        public string TopicId = "";
        public string PlayerArgumentId = "";
        public string OpponentArgumentId = "";
        public double PlayerScore = 0.0;
        public double OpponentScore = 0.0;
        public double SwingEffect = 0.0; // kararsız seçmen kaydırma (-100...+100, negatif = rakip lehine)
        public string Narrative = "";    // tur özeti
    }

    public class DebateEvent
    {
        public string Id = "";
        public string CountryId = "";
        public string OpponentCountryId = "";
        public long Day = 0;
        public List<DebateRound> Rounds = new();
        public double TotalSwing = 0.0;  // toplam kararsız seçmen etkisi
        public DebateOutcome Outcome = DebateOutcome.Inconclusive;
        public bool IsCompleted = false;
    }

    public enum DebateOutcome
    {
        Inconclusive,
        PlayerWon,
        PlayerLost,
        Draw
    }

    public class DebateConfig
    {
        public int MaxRounds = 4;
        public int MinRounds = 3;
        public double BaseSwingPerRound = 5.0;      // tur başına temel kararsız seçmen etkisi
        public double MaxSwingPerRound = 15.0;      // tur başına maksimum etki
        public double CharismaWeight = 0.4;         // Charisma ağırlığı
        public double DiplomacyWeight = 0.3;        // Diplomacy ağırlığı
        public double IntelligenceWeight = 0.3;     // Intelligence ağırlığı
        public double CountryPowerFactor = 0.1;     // ülke gücü (GDP/askeri) faktörü
        public double UndecidedVoterBase = 15.0;    // temel kararsız seçmen oranı (%)
        public double PressPressureThreshold = 10.0; // basın baskısı eşiği (swing mutlak değer)
    }

    // ===== JSON SEÇENEKLERİ =====
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private const string TopicsPath = "res://Data/debate_topics.json";
    private const string ArgumentsPath = "res://Data/debate_arguments.json";
    private const string ConfigPath = "res://Data/debates.json";

    // ===== RUNTIME STATE =====
    private static DebateConfig _config = new();
    private static readonly Dictionary<string, DebateTopic> _topics = new();
    private static readonly Dictionary<string, DebateArgument> _arguments = new();
    private static readonly Dictionary<string, List<DebateEvent>> _debateHistory = new(); // countryId -> debates

    // Test modu (--politics-depth-test için)
    private static bool _testMode = false;
    private static DebateEvent _currentDebate = null;

    // ===== PUBLIC API =====

    public static IReadOnlyDictionary<string, DebateTopic> Topics => _topics;
    public static IReadOnlyDictionary<string, DebateArgument> Arguments => _arguments;
    public static IReadOnlyDictionary<string, List<DebateEvent>> History => _debateHistory;

    /// <summary>Basın baskısı eşiği (config'den).</summary>
    public static double PressPressureThreshold => _config.PressPressureThreshold;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        LoadTopics();
        LoadArguments();
        _debateHistory.Clear();
        foreach (var c in CountryDatabase.All())
            _debateHistory[c.Id] = new List<DebateEvent>();
        GD.Print($"[DebateSystem] {_topics.Count} konu, {_arguments.Count} argüman yüklendi.");
    }

    /// <summary>Yeni oyun için sıfırlar.</summary>
    public static void ResetForNewGame()
    {
        Initialize();
    }

    /// <summary>Test modunu etkinleştirir (--politics-depth-test).</summary>
    public static void EnableTestMode()
    {
        _testMode = true;
    }

    /// <summary>Mevcut münazara (test modunda kullanılır).</summary>
    public static DebateEvent CurrentDebate => _currentDebate;

    /// <summary>Münazara başlatır (seçim kampanyası sırasında agenda action veya olayla tetiklenir).</summary>
    /// <param name="countryId">Oyuncu ülkesi</param>
    /// <param name="currentDay">Mevcut gün (TotalDays)</param>
    /// <returns>Münazara eventi (null = münazara başlatılamadı)</returns>
    public static DebateEvent StartDebate(string countryId, long currentDay)
    {
        if (string.IsNullOrEmpty(countryId)) return null;

        // Rakip ülke seç (ideoloji farkı, komşuluk, güç dengesi)
        string opponentId = SelectOpponent(countryId, currentDay);
        if (string.IsNullOrEmpty(opponentId))
        {
            GD.Print($"[DebateSystem] {countryId}: uygun rakip bulunamadı, münazara iptal");
            return null;
        }

        var debate = new DebateEvent
        {
            Id = $"{countryId}_debate_{currentDay}",
            CountryId = countryId,
            OpponentCountryId = opponentId,
            Day = currentDay,
            Rounds = new List<DebateRound>(),
            IsCompleted = false
        };

        // Konuları seç (ülke durumuna göre)
        var selectedTopics = SelectTopics(countryId, opponentId, currentDay);
        if (selectedTopics.Count == 0)
        {
            GD.Print($"[DebateSystem] {countryId}: uygun konu bulunamadı");
            return null;
        }

        // Turları simüle et
        int roundCount = _config.MinRounds + DeterministicPick(countryId, currentDay, _config.MaxRounds - _config.MinRounds + 1);
        double totalSwing = 0.0;

        for (int r = 1; r <= roundCount; r++)
        {
            string topicId = selectedTopics[(r - 1) % selectedTopics.Count];
            var round = SimulateRound(debate, countryId, opponentId, topicId, r, currentDay);
            debate.Rounds.Add(round);
            totalSwing += round.SwingEffect;
        }

        debate.TotalSwing = Math.Clamp(totalSwing, -100.0, 100.0);
        debate.Outcome = DetermineOutcome(debate.TotalSwing);
        debate.IsCompleted = true;

        // Sonuçları uygula
        ApplyDebateResult(debate, currentDay);

        // Geçmişe ekle
        _debateHistory[countryId].Add(debate);

        // Basın baskısı oluştur (eğer eşik aşılmıssa)
        if (Math.Abs(debate.TotalSwing) >= _config.PressPressureThreshold)
        {
            GeneratePressPressure(debate, currentDay);
        }

        GD.Print($"[DebateSystem] {countryId} vs {opponentId}: münazara bitti (Tur: {roundCount}, Swing: {debate.TotalSwing:F1}, Sonuç: {debate.Outcome})");

        if (_testMode)
            _currentDebate = debate;

        return debate;
    }

    /// <summary>Ülke için münazara geçmişini döner.</summary>
    public static List<DebateEvent> GetHistory(string countryId)
    {
        return _debateHistory.TryGetValue(countryId, out var list) ? list : new List<DebateEvent>();
    }

    /// <summary>Son münazara sonucunun kararsız seçmen etkisini döner (ElectionSystem'de kullanılır).</summary>
    public static double GetLastDebateSwing(string countryId)
    {
        var history = GetHistory(countryId);
        if (history.Count == 0) return 0.0;
        var last = history[history.Count - 1];
        return last.IsCompleted ? last.TotalSwing : 0.0;
    }

    /// <summary>Son münazara basın baskısı oluşturdu mu?</summary>
    public static bool LastDebateGeneratedPressPressure(string countryId)
    {
        var history = GetHistory(countryId);
        if (history.Count == 0) return false;
        var last = history[history.Count - 1];
        return last.IsCompleted && Math.Abs(last.TotalSwing) >= _config.PressPressureThreshold;
    }

    // ===== YARDIMCI METOTLAR =====

    private static void LoadConfig()
    {
        try
        {
            if (!FileAccess.FileExists(ConfigPath))
            {
                GD.PrintErr($"[DebateSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<DebateConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[DebateSystem] Config yüklendi: debates.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[DebateSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new DebateConfig();
    }

    private static void LoadTopics()
    {
        try
        {
            if (!FileAccess.FileExists(TopicsPath))
            {
                GD.PrintErr($"[DebateSystem] Konu dosyası yok: {TopicsPath}");
                return;
            }
            string json = FileAccess.GetFileAsString(TopicsPath);
            var wrapper = JsonSerializer.Deserialize<DebateTopicsWrapper>(json, _jsonOpts);
            if (wrapper?.Topics != null)
            {
                foreach (var t in wrapper.Topics)
                    _topics[t.Id] = t;
            }
            GD.Print($"[DebateSystem] {_topics.Count} münazara konusu yüklendi.");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[DebateSystem] Konu parse hatası: {e.Message}");
        }
    }

    private static void LoadArguments()
    {
        try
        {
            if (!FileAccess.FileExists(ArgumentsPath))
            {
                GD.PrintErr($"[DebateSystem] Argüman dosyası yok: {ArgumentsPath}");
                return;
            }
            string json = FileAccess.GetFileAsString(ArgumentsPath);
            var wrapper = JsonSerializer.Deserialize<DebateArgumentsWrapper>(json, _jsonOpts);
            if (wrapper?.Arguments != null)
            {
                foreach (var a in wrapper.Arguments)
                    _arguments[a.Id] = a;
            }
            GD.Print($"[DebateSystem] {_arguments.Count} münazara argümanı yüklendi.");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[DebateSystem] Argüman parse hatası: {e.Message}");
        }
    }

    private class DebateTopicsWrapper { public List<DebateTopic> Topics = new(); }
    private class DebateArgumentsWrapper { public List<DebateArgument> Arguments = new(); }

    /// <summary>Rakip ülke seçimi (deterministik).</summary>
    private static string SelectOpponent(string countryId, long day)
    {
        var data = CountryDatabase.Get(countryId);
        if (data == null) return null;

        var candidates = new List<string>();

        // 1. Aynı ideoloji grubundaki, komşu, benzer güçte ülkeler
        foreach (var other in CountryDatabase.All())
        {
            if (other.Id == countryId || other.IsAnnexed) continue;

            // İdeoloji farkı
            var myLeader = LeaderSystem.GetLeader(countryId);
            var theirLeader = LeaderSystem.GetLeader(other.Id);
            if (myLeader == null || theirLeader == null) continue;

            bool sameIdeology = myLeader.Ideology == theirLeader.Ideology;
            bool neighbor = NeighborSystem.AreNeighbors(countryId, other.Id);
            double powerRatio = Math.Min(data.EstimatedGDP, other.EstimatedGDP) / Math.Max(1.0, Math.Max(data.EstimatedGDP, other.EstimatedGDP));

            if (sameIdeology || neighbor || powerRatio > 0.3)
                candidates.Add(other.Id);
        }

        if (candidates.Count == 0) return null;

        // Deterministik seçim
        int pick = DeterministicPick(countryId, day + 100, candidates.Count);
        return candidates[pick];
    }

    /// <summary>Münazara konularını seç (ülke durumuna göre).</summary>
    private static List<string> SelectTopics(string countryId, string opponentId, long day)
    {
        var selected = new List<string>();
        var myData = CountryDatabase.Get(countryId);
        var oppData = CountryDatabase.Get(opponentId);

        foreach (var topic in _topics.Values)
        {
            // Konu filtreleme: ülke durumuna uygun mu?
            bool relevant = topic.Category switch
            {
                "Economy" => true, // her zaman ilgili
                "ForeignPolicy" => DiplomacySystem.GetRelation(countryId, opponentId) != 0,
                "Defense" => myData != null && oppData != null && (myData.MilFactories > 0 || oppData.MilFactories > 0),
                "Social" => true,
                "Environment" => true, // iklim verisi yüklüyse konular da yüklüdür
                _ => false
            };

            if (relevant)
                selected.Add(topic.Id);
        }

        // Deterministik karıştırma (LocalRng kullan)
        var rng = new LocalRng(LocalRngSeed(countryId, day + 200));
        return selected.OrderBy(_ => rng.NextUlong()).ToList();
    }

    /// <summary>Tek bir turu simüle et.</summary>
    private static DebateRound SimulateRound(DebateEvent debate, string playerId, string opponentId, string topicId, int roundNum, long day)
    {
        var topic = _topics[topicId];
        var playerLeader = LeaderSystem.GetLeader(playerId);
        var opponentLeader = LeaderSystem.GetLeader(opponentId);

        // Oyuncu argümanı seç (en uygun olanı)
        string playerArgId = SelectBestArgument(playerId, topic, playerLeader, day + roundNum * 10);
        // Rakip argümanı seç (deterministik)
        string opponentArgId = SelectBestArgument(opponentId, topic, opponentLeader, day + roundNum * 10 + 5);

        var playerArg = _arguments.GetValueOrDefault(playerArgId);
        var opponentArg = _arguments.GetValueOrDefault(opponentArgId);

        // Skor hesapla
        double playerScore = CalculateArgumentScore(playerArg, playerLeader, playerId);
        double opponentScore = CalculateArgumentScore(opponentArg, opponentLeader, opponentId);

        // Ülke gücü faktörü
        var playerData = CountryDatabase.Get(playerId);
        var opponentData = CountryDatabase.Get(opponentId);
        if (playerData != null && opponentData != null)
        {
            double powerRatio = Math.Min(playerData.EstimatedGDP, opponentData.EstimatedGDP) / Math.Max(1.0, Math.Max(playerData.EstimatedGDP, opponentData.EstimatedGDP));
            playerScore *= (1.0 + _config.CountryPowerFactor * (1.0 - powerRatio));
            opponentScore *= (1.0 + _config.CountryPowerFactor * powerRatio);
        }

        // Swing etkisi
        double swing = (playerScore - opponentScore) * _config.BaseSwingPerRound;
        swing = Math.Clamp(swing, -_config.MaxSwingPerRound, _config.MaxSwingPerRound);

        // Anlatı oluştur
        string narrative = GenerateRoundNarrative(topic, playerArg, opponentArg, playerScore, opponentScore, swing > 0);

        return new DebateRound
        {
            RoundNumber = roundNum,
            TopicId = topicId,
            PlayerArgumentId = playerArgId,
            OpponentArgumentId = opponentArgId,
            PlayerScore = playerScore,
            OpponentScore = opponentScore,
            SwingEffect = swing,
            Narrative = narrative
        };
    }

    /// <summary>En iyi argümanı seç (lider statlarına göre).</summary>
    private static string SelectBestArgument(string countryId, DebateTopic topic, LeaderSystem.Leader leader, long seed)
    {
        var available = topic.ArgumentIds.Where(id => _arguments.ContainsKey(id)).ToList();
        if (available.Count == 0) return "";

        // Her argüman için etki skorunu hesapla, en iyiyi seç
        string bestArg = available[0];
        double bestScore = -1;

        foreach (var argId in available)
        {
            var arg = _arguments[argId];
            double score = CalculateArgumentScore(arg, leader, countryId);

            // Trait bonusu
            if (!string.IsNullOrEmpty(arg.RequiredTrait) && leader.Traits.Contains(arg.RequiredTrait))
                score *= 1.25;

            if (score > bestScore)
            {
                bestScore = score;
                bestArg = argId;
            }
        }

        return bestArg;
    }

    /// <summary>Argüman skorunu hesapla.</summary>
    private static double CalculateArgumentScore(DebateArgument arg, LeaderSystem.Leader leader, string countryId)
    {
        if (arg == null || leader == null) return 1.0;

        double score = arg.BaseEffect;
        score += leader.Charisma * _config.CharismaWeight * 0.1;
        score += leader.Diplomacy * _config.DiplomacyWeight * 0.1;
        score += leader.Intelligence * _config.IntelligenceWeight * 0.1;

        // İstatistik çarpanları
        foreach (var mod in arg.StatModifiers)
        {
            double statValue = StatisticsSystem.GetValue(countryId, mod.Key);
            if (!double.IsNaN(statValue))
                score += statValue * mod.Value;
        }

        return Math.Max(0.1, score);
    }

    /// <summary>Tur anlatısını oluştur.</summary>
    private static string GenerateRoundNarrative(DebateTopic topic, DebateArgument playerArg, DebateArgument opponentArg, double playerScore, double opponentScore, bool playerWon)
    {
        string winner = playerWon ? "Siz" : "Rakip";
        string topicName = topic.Name;
        return $"Tur: {topicName} — {winner} öne çıktı ({playerArg?.Name ?? "?"} vs {opponentArg?.Name ?? "?"}). Skor: {playerScore:F1} - {opponentScore:F1}";
    }

    /// <summary>Genel sonucu belirle.</summary>
    private static DebateOutcome DetermineOutcome(double totalSwing)
    {
        if (totalSwing > 10.0) return DebateOutcome.PlayerWon;
        if (totalSwing < -10.0) return DebateOutcome.PlayerLost;
        return DebateOutcome.Draw;
    }

    /// <summary>Münazara sonucunu uygula (kararsız seçmen etkisi, ElectionSystem'e yansır).</summary>
    private static void ApplyDebateResult(DebateEvent debate, long currentDay)
    {
        // Kararsız seçmen etkisi ElectionSystem.GetVotePrediction içinde işlenir (GetLastDebateSwing ile)
        // Burada basın olayını ve muhalefet tepkisini tetikle

        if (debate.Outcome == DebateOutcome.PlayerWon)
        {
            // Pozitif: kararlı seçmen pekiştirme, muhalefet zayıflama
            PoliticalUnrestSystem.AddUnrestEvent(debate.CountryId, "debate_won", currentDay);
        }
        else if (debate.Outcome == DebateOutcome.PlayerLost)
        {
            // Negatif: kararsız seçmen kaybı, muhalefet güçlenme
            PoliticalUnrestSystem.AddUnrestEvent(debate.CountryId, "debate_lost", currentDay);
        }
    }

    /// <summary>Basın baskısı olayı oluştur.</summary>
    private static void GeneratePressPressure(DebateEvent debate, long currentDay)
    {
        string pressureType = debate.TotalSwing > 0 ? "positive_press" : "negative_press";
        var pressEvent = new
        {
            Type = pressureType,
            CountryId = debate.CountryId,
            Day = currentDay,
            Swing = debate.TotalSwing,
            Description = debate.TotalSwing > 0
                ? $"Münazara zaferi sonrası medya destekliyor: +{debate.TotalSwing:F1} kararsız seçmen etkisi"
                : $"Münazara yenilgisi sonrası medya eleştiriyor: {debate.TotalSwing:F1} kararsız seçmen etkisi"
        };

        // TimeTempoSystem bildirim kuyruğuna ekle
        TimeTempoSystem.QueueImportantNotification(
            "debate_press",
            debate.TotalSwing > 0 ? "Medya Destekliyor" : "Medya Eleştiriyor",
            pressEvent.Description
        );

        GD.Print($"[DebateSystem] {debate.CountryId}: basın baskısı oluştu ({pressureType}, swing: {debate.TotalSwing:F1})");
    }

    // ===== DETERMINİSTİK YARDIMCILAR =====

    private static int DeterministicPick(string countryId, long day, int maxExclusive)
    {
        if (maxExclusive <= 0) return 0;
        ulong hash = DeterministicRNG.HashString($"{countryId}_{day}_debate");
        return (int)(hash % (ulong)maxExclusive);
    }

    private static ulong LocalRngSeed(string countryId, long day)
    {
        return DeterministicRNG.HashString($"{countryId}_{day}_debate_rng");
    }

    // ===== SAVE/LOAD =====

    public class DebateSave
    {
        public DebateEventData[] Events = Array.Empty<DebateEventData>();
    }

    public class DebateEventData
    {
        public string Id = "";
        public string CountryId = "";
        public string OpponentCountryId = "";
        public long Day = 0;
        public DebateRoundData[] Rounds = Array.Empty<DebateRoundData>();
        public double TotalSwing = 0.0;
        public int Outcome = 0;
        public bool IsCompleted = false;
    }

    public class DebateRoundData
    {
        public int RoundNumber = 1;
        public string TopicId = "";
        public string PlayerArgumentId = "";
        public string OpponentArgumentId = "";
        public double PlayerScore = 0.0;
        public double OpponentScore = 0.0;
        public double SwingEffect = 0.0;
        public string Narrative = "";
    }

    public static DebateSave GetSaveData()
    {
        return new DebateSave
        {
            Events = _debateHistory.SelectMany(kv => kv.Value.Select(e => new DebateEventData
            {
                Id = e.Id,
                CountryId = e.CountryId,
                OpponentCountryId = e.OpponentCountryId,
                Day = e.Day,
                Rounds = e.Rounds.Select(r => new DebateRoundData
                {
                    RoundNumber = r.RoundNumber,
                    TopicId = r.TopicId,
                    PlayerArgumentId = r.PlayerArgumentId,
                    OpponentArgumentId = r.OpponentArgumentId,
                    PlayerScore = r.PlayerScore,
                    OpponentScore = r.OpponentScore,
                    SwingEffect = r.SwingEffect,
                    Narrative = r.Narrative
                }).ToArray(),
                TotalSwing = e.TotalSwing,
                Outcome = (int)e.Outcome,
                IsCompleted = e.IsCompleted
            })).ToArray()
        };
    }

    public static void LoadSaveData(DebateSave data)
    {
        if (data == null) return;

        _debateHistory.Clear();
        if (data.Events != null)
        {
            foreach (var ed in data.Events)
            {
                if (string.IsNullOrEmpty(ed.CountryId)) continue;
                if (!_debateHistory.ContainsKey(ed.CountryId))
                    _debateHistory[ed.CountryId] = new List<DebateEvent>();

                _debateHistory[ed.CountryId].Add(new DebateEvent
                {
                    Id = ed.Id,
                    CountryId = ed.CountryId,
                    OpponentCountryId = ed.OpponentCountryId,
                    Day = ed.Day,
                    Rounds = ed.Rounds.Select(r => new DebateRound
                    {
                        RoundNumber = r.RoundNumber,
                        TopicId = r.TopicId,
                        PlayerArgumentId = r.PlayerArgumentId,
                        OpponentArgumentId = r.OpponentArgumentId,
                        PlayerScore = r.PlayerScore,
                        OpponentScore = r.OpponentScore,
                        SwingEffect = r.SwingEffect,
                        Narrative = r.Narrative
                    }).ToList(),
                    TotalSwing = ed.TotalSwing,
                    Outcome = (DebateOutcome)ed.Outcome,
                    IsCompleted = ed.IsCompleted
                });
            }
        }

        // Eksik ülkeler için boş liste
        foreach (var c in CountryDatabase.All())
        {
            if (!_debateHistory.ContainsKey(c.Id))
                _debateHistory[c.Id] = new List<DebateEvent>();
        }

        GD.Print($"[DebateSystem] LoadSaveData: {_debateHistory.Values.Sum(l => l.Count)} münazara yüklendi.");
    }
}
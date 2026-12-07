using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M50.1 — İç çatışma: çöküş puanı ve isyan patlak verme.
///
/// Oyun şu ana kadar ülkeleri sonsu dek ayakta tutuyordu. Bu sistem stabilite,
/// halk memnuniyeti, siyasi huzursuzluk, savaş desteği ve ekonomik bunalımı
/// tek bir "çöküş puanı"na toplar; puan eşiği aşınca ülkenin belirli illerinde
/// deterministik bir isyan patlak verir.
///
/// Bu adım YALNIZCA puanı ve isyanın doğduğu illeri üretir. İsyancının ayrı bir
/// ülke olarak doğması, merkez hükümetiyle savaşı ve dünyanın tanıma süreci
/// M50.2'dedir.
///
/// Determinizm: il seçiminde RNG YOK. Aday iller sabit bir FNV-1a hash'iyle
/// sıralanır, tohum il en küçük hashli adaydır ve yayılma komşuluk
/// (<see cref="ProvinceData.NeighborIds"/>) üzerinden aynı hash sırasıyla
/// BFS yapılır. Böylece seçim; koleksiyon sırasından, dosya okuma sırasından
/// ve kayıt/yüklemeden bağımsız olarak her zaman aynı sonucu verir.
/// </summary>
public static class CivilWarSystem
{
    private const string DataPath = "res://Data/civil_war.json";

    private sealed class CivilWarSettings
    {
        // Çöküş puanı ağırlıkları — toplamı 1 olmak zorunda değil, normalize edilir.
        public double StabilityWeight = 0.30;
        public double SatisfactionWeight = 0.25;
        public double UnrestWeight = 0.20;
        public double WarSupportWeight = 0.10;
        public double SlumpWeight = 0.15;

        public double OutbreakThreshold = 55.0;
        public int OutbreakCooldownDays = 180;
        public double MaxProvinceShare = 0.35;
        public int MinProvinces = 1;
        public int KeepHomeProvinces = 1;

        // Huzursuzluk sayaçlarını 0-100'e ölçekler (sayaçlar kümülatiftir).
        public double UnrestProtestScale = 6.0;
        public double UnrestStrikeScale = 12.0;
        public double UnrestVoteScale = 5.0;
        public double UnrestCoupScale = 45.0;
        public double UnrestRecencyDays = 60.0;

        // Ekonomik bunalım eşikleri (tam puana ulaşma noktaları).
        public double SlumpGrowthFloor = -0.5;
        public double SlumpUnemploymentFull = 12.0;
        public double SlumpDebtFull = 90.0;
        public double SlumpDeficitFull = -6.0;

        // Ekonomik bunalımın bileşen tavanları (toplamı 100).
        public double SlumpGrowthMax = 40.0;
        public double SlumpUnemploymentMax = 25.0;
        public double SlumpDebtMax = 20.0;
        public double SlumpDeficitMax = 15.0;

        // M50.2: İsyancı devletin adı — gerçek ülke/kişi adı kullanmaz,
        // hece tablosundan deterministik bir isim üretir.
        public string[] RebelNamePrefixes = new[]
        {
            "Mar", "Vel", "Dor", "Kal", "Ser", "Tan", "Vol", "Nor", "Bel", "Ric"
        };
        public string[] RebelNameSuffixes = new[]
        {
            "mark", "ania", "oria", "grad", "via", "stan", "mere", "dun", "holm", "ska"
        };
        public string[] RebelStateForms = new[]
        {
            "Free State of {0}",
            "Republic of {0}",
            "Liberated {0}",
            "{0} Commune"
        };

        // M50.2: Merkez hükümetin isyan sonrası stabilite/vergi kaybı.
        public double ParentStabilityHit = 8.0;
        public double ParentWarSupportHit = 10.0;
        public double RebelWarGoalPPFloor = 60.0;

        // M50.3: Yayılım / yatışma — çöküş puanı bu iki eşik arasında isyan
        // mevcut sınırlarında kalır; çöküş derinleştikçe büyür, hükümet
        // toparlandıkça küçülür. Günlük en çok MaxDailyProvinces il değişir.
        public double SpreadScoreThreshold = 70.0;
        public double CalmScoreThreshold = 35.0;
        public double MaxDailyProvinces = 1.0;

        // M50.3: Özerklikle çözüm — isyancı kültürün memnuniyeti yükselir.
        public double AutonomySatisfactionBoost = 15.0;

        // M50.3: Yabancı müdahalenin huzursuzluk kanalına etkisi (oran).
        public double InterventionCalmFactor = 0.5;
        public int InterventionUnrestEvents = 2;

        // M50.3: Askeri zafer — merkez hükümetin toparlanması.
        public double VictoryStabilityGain = 5.0;
        public double VictoryWarSupportGain = 5.0;
    }

    private sealed class CivilWarRoot
    {
        public int Version { get; set; } = 1;
        public CivilWarSettings Settings { get; set; } = new();
    }

    private static CivilWarSettings S = new();
    private static bool _loaded;

    /// <summary>Çöküş puanının bileşenleri — test ve UI için ayrı ayrı okunabilir.</summary>
    public class CollapseBreakdown
    {
        public string CountryId = "";
        public double Stability;      // 100 - stabilite
        public double Satisfaction;   // 100 - ortalama halk memnuniyeti
        public double Unrest;         // huzursuzluk olaylarının tazeliğe göre ağırlıklı toplamı
        public double WarSupport;     // savaştaysa 100 - savaş desteği, değilse 0
        public double Slump;          // büyüme + işsizlik + borç + açık

        public double Total;
        public double Threshold;
        public bool Reached;

        public double WeightSum => WStability + WSatisfaction + WUnrest + WWarSupport + WSlump;

        // Ağırlıklar ayar dosyasından gelir; özet satırında görünsün diye burada tutulur.
        public double WStability, WSatisfaction, WUnrest, WWarSupport, WSlump;
    }

    /// <summary>Patlak vermiş bir isyanın durumu.</summary>
    public class RebellionState
    {
        public string CountryId = "";        // merkez hükümet (isyancı değil)
        public long StartDay;                // patlak verdiği gün
        public string RebelCulture = "";     // isyancı illerin baskın kültürü
        public List<string> Provinces = new(); // deterministik seçilmiş il kimlikleri (sıralı)

        // M50.2: isyancı taraf ayrı bir devlet olarak doğdu mu?
        public string RebelCountryId = "";   // doğan ülkenin kimliği (henüz doğmadıysa boş)
        public string RebelCountryName = "";// doğan ülkenin adı
        public bool CountrySpawned = false;  // devir ve savaş ilanı yapıldı mı
        public long SpawnDay;                // doğduğu gün

        // M50.3: Yayılım / yatışma geçmişi — save/load özet hash'ine girer.
        public int JoinedCount;              // isyancıya katılan il sayısı
        public int LeftCount;                // ayrılan il sayısı
    }

    private static readonly List<RebellionState> _active =
        new();

    // Ülke → son patlak günü (bekleme süresi için). Kayda girer.
    private static readonly Dictionary<string, long> _lastOutbreakDay =
        new(StringComparer.OrdinalIgnoreCase);

    // İl kimliği → komşular (sıralı, tekil). Dunya haritası bir kez verilir.
    private static readonly Dictionary<string, string[]> _neighbors =
        new(StringComparer.Ordinal);

    private static bool _worldReady;

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            using var file = Godot.FileAccess.Open(DataPath, Godot.FileAccess.ModeFlags.Read);
            if (file == null)
            {
                GD.PrintErr("[CivilWar] civil_war.json açılamadı — varsayılan ayarlar kullanılıyor.");
                return;
            }
            var root = JsonSerializer.Deserialize<CivilWarRoot>(file.GetAsText(),
                new JsonSerializerOptions
                {
                    IncludeFields = true,
                    PropertyNameCaseInsensitive = true
                });
            if (root?.Settings != null)
            {
                S = root.Settings;
                GD.Print($"[CivilWar] Ayarlar yüklendi: eşik={S.OutbreakThreshold}, " +
                         $"ağırlık=({S.StabilityWeight}/{S.SatisfactionWeight}/{S.UnrestWeight}/" +
                         $"{S.WarSupportWeight}/{S.SlumpWeight}), maks_il_payı={S.MaxProvinceShare}");
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"[CivilWar] civil_war.json okunamadı ({e.Message}) — varsayılan ayarlar.");
        }
    }

    /// <summary>Aktif isyan sayısı (log/test).</summary>
    public static int ActiveCount => _active.Count;

    public static IReadOnlyList<RebellionState> Active => _active;

    public static RebellionState RebellionOf(string countryId) =>
        _active.FirstOrDefault(r =>
            string.Equals(r.CountryId, countryId, StringComparison.OrdinalIgnoreCase));

    public static bool IsRebelling(string countryId) =>
        _active.Any(r => string.Equals(r.CountryId, countryId, StringComparison.OrdinalIgnoreCase));

    public static long LastOutbreakDay(string countryId) =>
        _lastOutbreakDay.TryGetValue(countryId, out var d) ? d : long.MinValue;

    public static void ResetForNewGame()
    {
        _active.Clear();
        _lastOutbreakDay.Clear();
        GD.Print("[CivilWar] Yeni oyun için sıfırlandı.");
    }

    // ===== Çöküş puanı =====

    /// <summary>
    /// Ülkenin çöküş puanını bileşenlerine ayırarak hesaplar. Saf fonksiyondur:
    /// durumu değiştirmez, RNG kullanmaz, aynı girdiye her zaman aynı sonucu verir.
    /// </summary>
    public static CollapseBreakdown Score(string countryId, long currentDay)
    {
        EnsureLoaded();

        var b = new CollapseBreakdown
        {
            CountryId = countryId ?? "",
            Threshold = S.OutbreakThreshold,
            WStability = S.StabilityWeight,
            WSatisfaction = S.SatisfactionWeight,
            WUnrest = S.UnrestWeight,
            WWarSupport = S.WarSupportWeight,
            WSlump = S.SlumpWeight
        };

        var data = CountryDatabase.Get(countryId);
        if (data == null) return b;

        // 1) Stabilite
        b.Stability = Clamp01To100(100.0 - data.StabilityPercent);

        // 2) Halk memnuniyeti — tüm grupların ortalaması
        b.Satisfaction = Clamp01To100(100.0 - AverageSatisfaction(countryId));

        // 3) Siyasi huzursuzluk
        b.Unrest = UnrestPart(countryId, currentDay);

        // 4) Savaş desteği — yalnızca savaş varken baskı yapar
        b.WarSupport = WarSystem.IsAtWarWith(countryId)
            ? Clamp01To100(100.0 - data.WarSupportPercent)
            : 0.0;

        // 5) Ekonomik bunalım
        b.Slump = SlumpPart(countryId);

        double sum = b.WStability * b.Stability
                   + b.WSatisfaction * b.Satisfaction
                   + b.WUnrest * b.Unrest
                   + b.WWarSupport * b.WarSupport
                   + b.WSlump * b.Slump;
        b.Total = sum / b.WeightSum;
        b.Reached = b.Total >= S.OutbreakThreshold;
        return b;
    }

    public static double CollapseScore(string countryId, long currentDay) =>
        Score(countryId, currentDay).Total;

    private static double AverageSatisfaction(string countryId)
    {
        double total = 0;
        int n = 0;
        foreach (var g in PublicSatisfactionSystem.Groups)
        {
            if (g == null || string.IsNullOrEmpty(g.Id)) continue;
            total += PublicSatisfactionSystem.GetSatisfaction(countryId, g.Id);
            n++;
        }
        return n == 0 ? 50.0 : total / n;
    }

    /// <summary>
    /// Kümülatif huzursuzluk sayaçlarını tazeliğe göre ağırlıklandırır. Sayaçlar
    /// oyun boyunca biriktigi için ham değer yerine "son olaydan bu yana geçen
    /// gün" ile sönümlenir: uzun süre sakınan ülke kadim bir kırgınlık taşır,
    /// yeni olanlar ise anında etki eder.
    /// </summary>
    private static double UnrestPart(string countryId, long currentDay)
    {
        var st = PoliticalUnrestSystem.States.TryGetValue(countryId, out var s) ? s : null;
        if (st == null) return 0.0;

        double raw = st.ProtestCount * S.UnrestProtestScale
                   + st.StrikeCount * S.UnrestStrikeScale
                   + st.VoteOfConfidenceCount * S.UnrestVoteScale
                   + st.CoupAttemptCount * S.UnrestCoupScale;
        if (raw <= 0.0) return 0.0;

        long last = Math.Max(
            Math.Max(st.LastProtestDay, st.LastStrikeDay),
            Math.Max(st.LastVoteOfConfidenceDay, long.MinValue));
        double since = Math.Max(0, currentDay - last);
        double freshness = 1.0 - Math.Min(since / S.UnrestRecencyDays, 1.0);

        return Clamp01To100(raw * freshness);
    }

    private static double SlumpPart(string countryId)
    {
        double growth = StatisticsSystem.GetValue(countryId, "gdp_growth");
        double unemployment = StatisticsSystem.GetValue(countryId, "unemployment");
        double debt = StatisticsSystem.GetValue(countryId, "public_debt");
        // Açık için bütçe sisteminin ham dengesi değil, onun beslediği gösterge
        // okunur: ham bakiye her ülkede yapısal olarak doygun (vergi < harcama),
        // kanalı hiç ayırt edemez hale getiriyordu.
        double deficit = StatisticsSystem.GetValue(countryId, "budget_deficit");

        // Büyüme: 0 ve üzeri bunalım sayılmaz, tabana indikçe tavanına ulaşır.
        double growthPart = growth >= 0.0
            ? 0.0
            : Clamp01To100((-growth / -S.SlumpGrowthFloor) * S.SlumpGrowthMax);

        double unempPart = Clamp01To100(
            (unemployment / S.SlumpUnemploymentFull) * S.SlumpUnemploymentMax);

        double debtPart = Clamp01To100(
            (debt / S.SlumpDebtFull) * S.SlumpDebtMax);

        // Açık negatif gelir; tabanına indikçe tavanına ulaşır.
        double deficitPart = deficit >= 0.0
            ? 0.0
            : Clamp01To100((-deficit / -S.SlumpDeficitFull) * S.SlumpDeficitMax);

        return Clamp01To100(growthPart + unempPart + debtPart + deficitPart);
    }

    // ===== İl seçimi (deterministik, RNG yok) =====

    /// <summary>
    /// İsyanın doğacağı illeri seçer: en kalabalık azınlık kültürünün
    /// COĞRAFY olarak bitişik en büyük bölgesi. İmparatorluk dağılması bir
    /// bölgenin kopmasıdır; dağınık tekillikler değil. Azınlık yoksa aynı
    /// yordam baskın kültürün en büyük bitişik bölgesinden alınır. Hiç kültür
    /// kaydı yoksa tüm il havuzu aday olur.
    /// </summary>
    public static List<string> SelectRebelProvinces(string countryId)
    {
        EnsureLoaded();
        var result = new List<string>();
        if (string.IsNullOrEmpty(countryId)) return result;

        var owned = ProvinceOwnershipSystem.GetProvincesByOwner(countryId);
        if (owned == null || owned.Count == 0) return result;

        // Merkez hükümet hiçbir koşulda tamamen kaybolmasın: en az bir il kalır.
        int floor = Math.Min(S.KeepHomeProvinces, owned.Count);
        int shareCap = (int)Math.Round(owned.Count * S.MaxProvinceShare, MidpointRounding.AwayFromZero);
        int cap = Math.Max(Math.Min(S.MinProvinces, owned.Count - floor),
                           Math.Min(shareCap, owned.Count - floor));
        if (cap <= 0) return result;

        var pool = ResolveCandidatePool(countryId, owned, out string rebelCulture);
        _lastCulture = rebelCulture;
        _lastPoolSize = pool.Count;
        if (pool.Count == 0) return result;

        // Sıralı hash: kimliklerin derlenme sırasından bağımsız, kararlı sıra.
        var inPool = new HashSet<string>(pool, StringComparer.Ordinal);
        var components = ConnectedComponents(pool, inPool);

        // En büyük bölge; eşitlikte en düşük hashli tohumu olan kazanır.
        // Filtrele: en az bir komşusu olan (bağlı) bileşenleri tercih et.
        // Bu, prosedürel haritada izole il (komşusuz) seçilmesini engeller.
        var validComponents = components
            .Where(c => c.Any(p => NeighborsOf(p).Any()))
            .ToList();
        var componentsToUse = validComponents.Count > 0 ? validComponents : components;

        var best = componentsToUse
            .OrderByDescending(c => c.Count)
            .ThenBy(c => StableHash(countryId + "|" + c[0]))
            .First();

        int take = Math.Min(cap, best.Count);
        var ordered = best
            .OrderBy(id => StableHash(countryId + "|" + id))
            .ThenBy(id => id, StringComparer.Ordinal)
            .ToList();

        var seed = ordered[0];
        var queue = new Queue<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { seed };
        queue.Enqueue(seed);

        while (queue.Count > 0 && result.Count < take)
        {
            string cur = queue.Dequeue();
            result.Add(cur);

            var next = NeighborsOf(cur)
                .Where(nb => inPool.Contains(nb) && !seen.Contains(nb))
                .OrderBy(nb => StableHash(countryId + "|" + nb))
                .ThenBy(nb => nb, StringComparer.Ordinal);
            foreach (var nb in next)
            {
                if (seen.Contains(nb)) continue;
                seen.Add(nb);
                queue.Enqueue(nb);
            }
        }

        return result;
    }

    /// <summary>
    /// Aday havuzunun bağlı bileşenlerini döndürür. Bileşen içindeki sıra
    /// deterministiktir (hash); bileşenlerin kendi sırası çağıran tarafa bırakılır.
    /// </summary>
    private static List<List<string>> ConnectedComponents(List<string> pool, HashSet<string> inPool)
    {
        var components = new List<List<string>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var start in pool.OrderBy(id => StableHash(id), Comparer<ulong>.Create(static (a, b) => a.CompareTo(b))))
        {
            if (seen.Contains(start)) continue;
            var component = new List<string>();
            var queue = new Queue<string>();
            queue.Enqueue(start);
            seen.Add(start);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                component.Add(cur);
                foreach (var nb in NeighborsOf(cur))
                {
                    if (!inPool.Contains(nb) || seen.Contains(nb)) continue;
                    seen.Add(nb);
                    queue.Enqueue(nb);
                }
            }
            components.Add(component);
        }

        return components;
    }

    private static string _lastCulture = "";
    private static int _lastPoolSize;

    /// <summary>Son seçimde isyancıların kültürü (log/test).</summary>
    public static string LastRebelCulture => _lastCulture;

    /// <summary>Son seçimde aday havuzun büyüklüğü (log/test).</summary>
    public static int LastPoolSize => _lastPoolSize;

    private static List<string> ResolveCandidatePool(string countryId, List<string> owned, out string rebelCulture)
    {
        var byCulture = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var rec in ProvinceCultureSystem.ForCountry(countryId))
        {
            if (rec == null || string.IsNullOrEmpty(rec.ProvinceId)) continue;
            if (!byCulture.TryGetValue(rec.Culture ?? "", out var list))
            {
                list = new List<string>();
                byCulture[rec.Culture ?? ""] = list;
            }
            list.Add(rec.ProvinceId);
        }

        if (byCulture.Count == 0)
        {
            // Kültür katmanı yoksa bütün ülke aday; kültür etiketi boş kalır.
            rebelCulture = "";
            return owned.OrderBy(id => id, StringComparer.Ordinal).ToList();
        }

        var dominant = byCulture
            .OrderByDescending(kv => kv.Value.Count)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .First();

        var minority = byCulture
            .Where(kv => !string.Equals(kv.Key, dominant.Key, StringComparison.Ordinal))
            .OrderByDescending(kv => kv.Value.Count)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .FirstOrDefault();

        if (minority.Key == null)
        {
            // Tek kültürlü ülke: baskın kültürün kendisi isyan eder.
            rebelCulture = dominant.Key;
            return dominant.Value.OrderBy(id => id, StringComparer.Ordinal).ToList();
        }

        rebelCulture = minority.Key;
        return minority.Value.OrderBy(id => id, StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<string> NeighborsOf(string provinceId) =>
        _neighbors.TryGetValue(provinceId, out var nb) ? nb : Array.Empty<string>();

    /// <summary>Bir ilin komşu kimlikleri (grafik hazırsa).</summary>
    public static IReadOnlyList<string> NeighborIdsOf(string provinceId) =>
        _neighbors.TryGetValue(provinceId, out var nb) ? nb : Array.Empty<string>();

    /// <summary>
    /// İl komşuluk grafını bir kez kurar. Üretim (WorldMap.SetProvinces) ve
    /// headless testler illeri zaten hazırladığı için burada yalnızca graf
    /// kopyalanır — <c>ProceduralProvinceSource</c>'ün RNG'sine dokunulmaz.
    /// </summary>
    public static void SetWorld(IReadOnlyList<ProvinceData> provinces)
    {
        _neighbors.Clear();
        if (provinces == null)
        {
            _worldReady = false;
            return;
        }

        foreach (var p in provinces)
        {
            if (p == null || string.IsNullOrEmpty(p.Id)) continue;
            var ids = (p.NeighborIds ?? new List<string>())
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            _neighbors[p.Id] = ids;
        }

        _worldReady = true;
        GD.Print($"[CivilWar] Komşuluk grafi hazır: {_neighbors.Count} il");
    }

    public static bool IsReady => _worldReady;

    // ===== Günlük değerlendirme =====

    public class OutbreakResult
    {
        public string CountryId = "";
        public double Score;
        public bool Outbroke;
        public RebellionState Rebellion;
        public string Reason = "";
    }

    /// <summary>
    /// Bir ülkeyi değerlendirir: puan eşiği aştıysa, bekleme süresi dolduysa ve
    /// hâlihazırda isyanı yoksa yeni bir isyan kaydeder.
    /// </summary>
    public static OutbreakResult Evaluate(string countryId, long currentDay)
    {
        EnsureLoaded();
        var res = new OutbreakResult { CountryId = countryId ?? "" };

        if (string.IsNullOrEmpty(countryId)) { res.Reason = "gecersiz_ulke"; return res; }
        if (CountryDatabase.Get(countryId) == null) { res.Reason = "ulke_yok"; return res; }

        res.Score = CollapseScore(countryId, currentDay);

        if (IsRebelling(countryId)) { res.Reason = "zaten_isyanda"; return res; }
        if (res.Score < S.OutbreakThreshold) { res.Reason = "esik_alti"; return res; }

        long last = LastOutbreakDay(countryId);
        if (last != long.MinValue && currentDay - last < S.OutbreakCooldownDays)
        {
            res.Reason = "bekleme_suresi";
            return res;
        }

        var provinces = SelectRebelProvinces(countryId);
        if (provinces.Count == 0) { res.Reason = "il_secilemedi"; return res; }

        var rebellion = new RebellionState
        {
            CountryId = countryId,
            StartDay = currentDay,
            RebelCulture = _lastCulture,
            Provinces = provinces
        };
        _active.Add(rebellion);
        _lastOutbreakDay[countryId] = currentDay;

        res.Outbroke = true;
        res.Rebellion = rebellion;
        res.Reason = "isyan";

        GD.Print($"[CivilWar] İSYAN PATLAK VERDİ: {countryId} — çöküş puanı=" +
                 $"{res.Score:F1} (eşik={S.OutbreakThreshold}), gün={currentDay}, " +
                 $"kültür={rebellion.RebelCulture ?? "—"}, il={provinces.Count} " +
                 $"[{string.Join(",", provinces)}]");
        return res;
    }

    /// <summary>
    /// M50.2 — İsyancıyı ayrı bir devlet olarak doğurur.
    ///
    ///   • Kurgusal (gerçek ülke/kişi adı içermeyen) bir isim üretilir.
    ///   • İsyan illeri merkez hükümetten devredilir (sahiplik + kültür kaydı).
    ///   • Nüfus, fabrika ve kaynaklar il payı oranında merkezden ayrılır.
    ///   • AI yeni ülkeyi devralır, merkez hükümetine bağımsızlık savaşı açılır.
    ///   • M48 tanınma akışı başlar — dünya bu ülkeyi gün gün tanımaya başlar.
    /// </summary>
    public class SpawnResult
    {
        public bool Ok;
        public string CountryId = "";        // merkez hükümet
        public string RebelCountryId = "";
        public string RebelCountryName = "";
        public int ProvincesTransferred;
        public bool WarDeclared;
        public bool RecognizedFlowStarted;
        public string Reason = "";
    }

    public static SpawnResult SpawnRebelCountry(string countryId, long currentDay)
    {
        EnsureLoaded();
        var res = new SpawnResult { CountryId = countryId ?? "" };

        var rebellion = RebellionOf(countryId);
        if (rebellion == null) { res.Reason = "isyan_yok"; return res; }
        if (rebellion.CountrySpawned)
        {
            res.Reason = "ulke_zaten_dogdu";
            res.RebelCountryId = rebellion.RebelCountryId;
            res.RebelCountryName = rebellion.RebelCountryName;
            return res;
        }

        var parent = CountryDatabase.Get(countryId);
        if (parent == null) { res.Reason = "ebe_kaynak_yok"; return res; }

        var provinces = rebellion.Provinces
            .Where(p => string.Equals(ProvinceOwnershipSystem.GetProvinceOwner(p),
                                      countryId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (provinces.Count == 0) { res.Reason = "il_devredilemez"; return res; }

        // 1) Kurgusal kimlik ve ad — ebe kaynağa bağlı, bu yüzden her isyan tekil.
        string rebelId = "REB" + countryId.ToUpperInvariant();
        string rebelName = RebelStateName(countryId, rebellion.RebelCulture);
        var rebel = CountryDatabase.GetOrCreate(rebelId, rebelName);

        // 2) Nüfus ve idari taban — devredilen illerin toplamı
        var movedRecords = provinces
            .Select(p => ProvinceCultureSystem.Get(p))
            .Where(r => r != null)
            .ToList();
        long movedPopulation = movedRecords.Sum(r => r.Population);

        int ownedBefore = ProvinceOwnershipSystem.GetProvincesByOwner(countryId).Count;
        float share = ownedBefore > 0 ? (float)provinces.Count / ownedBefore : 0f;

        rebel.Ideology = parent.Ideology;
        rebel.Population = Math.Max(1, movedPopulation);
        rebel.ManpowerPool = (long)(rebel.Population / 100_000);
        rebel.StabilityPercent = 35.0;               // yeni doğan devrak: düşük stabilite
        rebel.WarSupportPercent = 80.0;              // isyanın kendisi: yüksek savaş desteği
        // Bağımsızlık savaşı bir isyanın var oluş nedenidir: beyannameye yetecek
        // siyasi güçle doğar. Yoksa GetOrCreate varsayılanı (30 PP) 50 PP'lik
        // ilan maliyetinin altında kalıp savaşı sessizce engelliyordu.
        rebel.PoliticalPower = Math.Max(rebel.PoliticalPower,
            Math.Floor(parent.PoliticalPower * (double)share) + S.RebelWarGoalPPFloor);
        rebel.IsAnnexed = false;
        rebel.OwnerId = "";

        int civ = (int)Math.Floor(parent.CivFactories * share);
        int mil = (int)Math.Floor(parent.MilFactories * share);
        int dock = (int)Math.Floor(parent.Dockyards * share);
        rebel.CivFactories = civ;
        rebel.MilFactories = mil;
        rebel.Dockyards = dock;

        parent.Population = Math.Max(1, parent.Population - movedPopulation);
        parent.CivFactories = Math.Max(0, parent.CivFactories - civ);
        parent.MilFactories = Math.Max(0, parent.MilFactories - mil);
        parent.Dockyards = Math.Max(0, parent.Dockyards - dock);

        // 3) İlleri devret (sahiplik zinciri + kültür indeksi)
        foreach (var pid in provinces)
            ProvinceOwnershipSystem.SetProvinceOwner(pid, rebelId);
        ProvinceCultureSystem.ReassignCountry(provinces, rebelId);

        // 4) Merkez hükümet bir bölge kaybettiği için zayıflar
        parent.StabilityPercent = Math.Clamp(parent.StabilityPercent - S.ParentStabilityHit, 0, 100);
        parent.WarSupportPercent = Math.Clamp(parent.WarSupportPercent - S.ParentWarSupportHit, 0, 100);

        // 5) AI devralma — CountryAI kendi state'ini CountryDatabase üzerinden kurar
        CountryAI.Reset();

        // 6) Bağımsızlık savaşı — otomatik, ücretsiz ve beklemesiz gerekçe
        // İç savaş ülke içi çatışkadır: ebe ile isyancı arasındaki eski ateşkes
        // (önceki isyanın sonu) yeni çatışmaya engel olmaz.
        CasusBelliSystem.ClearTruce(rebelId, countryId);
        bool justified = false;
        try
        {
            CasusBelliSystem.GrantImmediateJustification(rebelId, countryId, "independence_war");
            justified = true;
        }
        catch (Exception e)
        {
            GD.PrintErr($"[CivilWar] Gerekçe verilemedi ({e.Message}) — savaş ilansız kalabilir.");
        }
        res.WarDeclared = justified && WarSystem.DeclareWar(rebelId, countryId);
        if (!res.WarDeclared)
        {
            // Reddedilirse nedenini görünür kıl: isyancı devlet doğar ama
            // bağımsızlık savaşının hangi koşulda bloklandığı sessiz kalmamalı.
            var why = CasusBelliSystem.CheckWarPreconditions(rebelId, countryId);
            GD.PrintErr($"[CivilWar] İSYANCI DEVLET SAVAŞ AÇAMADI: {rebelId} → {countryId} — {why.Summary}");
        }

        // 7) M48: tanınma akışı — dünya bu ülkeyi henüz tanımıyor
        RecognitionSystem.OnCountryBorn(rebelId, countryId, currentDay, "civil_war");
        res.RecognizedFlowStarted = RecognitionSystem.WasBorn(rebelId);

        rebellion.RebelCountryId = rebelId;
        rebellion.RebelCountryName = rebel.Name;
        rebellion.CountrySpawned = true;
        rebellion.SpawnDay = currentDay;

        res.Ok = true;
        res.RebelCountryId = rebelId;
        res.RebelCountryName = rebel.Name;
        res.ProvincesTransferred = provinces.Count;

        GD.Print($"[CivilWar] İSYANCI DEVLET DOĞDU: {rebel.Name} ({rebelId}) — ebe={parent.Name} " +
                 $"({countryId}), il={provinces.Count}, pay=%{share * 100:F1}, " +
                 $"nüfus={movedPopulation}, fabrika c{civ}/m{mil}/t{dock}, " +
                 $"savaş={res.WarDeclared}, tanınma_akışı={res.RecognizedFlowStarted}, gün={currentDay}");
        return res;
    }

    /// <summary>
    /// Ebe kaynak ve kültürden deterministik, kurgusal bir devlet adı üretir.
    /// Hiçbir gerçek ülke ya da kişi adı kullanılmaz — hece tablosu isim
    /// mevcut şekilde büyük olasılıkla gerçek olmayan bir bileşim verir.
    /// </summary>
    public static string RebelStateName(string parentId, string culture)
    {
        EnsureLoaded();
        ulong h = StableHash((parentId ?? "") + "|" + (culture ?? "") + "|state");
        string form = S.RebelStateForms[(int)((h >> 32) % (ulong)S.RebelStateForms.Length)];
        return string.Format(form, RebelStateStem(parentId, culture, h));
    }

    /// <summary>
    /// Adın kurgusal kökünü (devlet biçim etiketi olmadan) üretir.
    /// Test, adın gerçekten bu kökü sardığını doğrulamak için kullanır.
    /// </summary>
    public static string RebelStateStem(string parentId, string culture)
    {
        EnsureLoaded();
        return RebelStateStem(parentId, culture,
            StableHash((parentId ?? "") + "|" + (culture ?? "") + "|state"));
    }

    private static string RebelStateStem(string parentId, string culture, ulong h)
    {
        string prefix = S.RebelNamePrefixes[(int)(h % (ulong)S.RebelNamePrefixes.Length)];
        string suffix = S.RebelNameSuffixes[(int)((h >> 16) % (ulong)S.RebelNameSuffixes.Length)];
        return Capitalize(prefix) + Capitalize(suffix);
    }

    private static string Capitalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        return char.ToUpperInvariant(s[0]) + s.Substring(1);
    }

    /// <summary>İsyancı illeri sisteme bildirir ve kaydı düşürür (M50.3 çözüm yolları).</summary>
    public static void Suppress(string countryId)
    {
        int removed = _active.RemoveAll(r =>
            string.Equals(r.CountryId, countryId, StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
            GD.Print($"[CivilWar] {countryId}: isyan bastırıldı kayıttan düşürüldü ({removed}).");
    }

    // ===== M50.3: Yayılım, yatışma ve çözüm yolları =====

    public enum RebelOutcome { MilitaryVictory, AutonomyGrant }

    public class SpreadResult
    {
        public string CountryId = "";
        public string Reason = "";
        public double Score;
        public double SpreadThreshold;
        public double CalmThreshold;
        public int ProvinceCount;         // işlem sonrası isyanın ili sayısı
        public int Joined;                // bu gün isyancıya katılan il
        public string JoinedProvince = ""; // katılan il (varsa)
        public int Left;                  // bu gün ayrılan il
        public string LeftProvince = "";  // ayrılan il (varsa)
        public bool Suppressed;           // isyan tükendi, kayıt düştü
    }

    /// <summary>
    /// İsyanın günlük akışı: çöküş puanı yayılım eşiğini aştıkça isyancı bölge
    /// komşu illere yayılır, puan yatışma eşiğinin altına indikçe küçülür.
    /// Seçim deterministiktir (hash), RNG yok. İller hem devretme hem de il bazlı
    /// kültür kaydıyla birlikte taşınır.
    /// </summary>
    public static SpreadResult AdvanceRebellion(string countryId, long currentDay)
    {
        EnsureLoaded();
        var res = new SpreadResult
        {
            CountryId = countryId ?? "",
            SpreadThreshold = S.SpreadScoreThreshold,
            CalmThreshold = S.CalmScoreThreshold
        };

        var rebellion = RebellionOf(countryId);
        if (rebellion == null) { res.Reason = "isyan_yok"; return res; }

        res.Score = CollapseScore(countryId, currentDay);
        res.ProvinceCount = rebellion.Provinces.Count;
        int move = Math.Max(1, (int)S.MaxDailyProvinces);

        if (res.Score >= S.SpreadScoreThreshold)
        {
            for (int i = 0; i < move; i++)
            {
                var join = PickJoinProvince(rebellion);
                if (join == null) break;
                TransferProvince(join, countryId, rebellion);
                rebellion.Provinces.Add(join);
                rebellion.JoinedCount++;
                res.Joined++;
                res.JoinedProvince = join;
            }

            if (res.Joined > 0)
                GD.Print($"[CivilWar] İSYAN YAYILDI: {countryId} +{res.Joined} il " +
                         $"[{res.JoinedProvince}] — puan={res.Score:F1} " +
                         $"(eşik={S.SpreadScoreThreshold:F1}), toplam={rebellion.Provinces.Count}");

            res.ProvinceCount = rebellion.Provinces.Count;
            return res;
        }

        if (res.Score <= S.CalmScoreThreshold)
        {
            for (int i = 0; i < move; i++)
            {
                var leave = PickLeaveProvince(rebellion);
                if (leave == null) break;
                TransferProvince(leave, countryId, rebellion, back: true);
                rebellion.Provinces.Remove(leave);
                rebellion.LeftCount++;
                res.Left++;
                res.LeftProvince = leave;
            }

            if (rebellion.Provinces.Count == 0)
            {
                // Bütün iller geri döndü — isyan tükendi.
                Suppress(countryId);
                res.Suppressed = true;
                res.ProvinceCount = 0;
                GD.Print($"[CivilWar] İSYAN TÜKENDİ: {countryId} — son il geri döndü " +
                         $"(puan={res.Score:F1}), kayıt düşürüldü.");
                return res;
            }

            if (res.Left > 0)
                GD.Print($"[CivilWar] İSYAN YATIŞTI: {countryId} -{res.Left} il " +
                         $"[{res.LeftProvince}] — puan={res.Score:F1} " +
                         $"(eşik={S.CalmScoreThreshold:F1}), toplam={rebellion.Provinces.Count}");
        }

        res.ProvinceCount = rebellion.Provinces.Count;
        return res;
    }

    /// <summary>
    /// İsyancı bölgeye katılacak komşu ili seçer: hâlâ merkez hükümette olan
    /// adaylar arasından isyancı kültürüyle uyumlu olanı önceleyip en düşük
    /// hashliyi seçer. Yoksa null.
    /// </summary>
    private static string PickJoinProvince(RebellionState rebellion)
    {
        var owned = ProvinceOwnershipSystem.GetProvincesByOwner(rebellion.CountryId);
        var ownedSet = new HashSet<string>(owned, StringComparer.Ordinal);
        var current = new HashSet<string>(rebellion.Provinces, StringComparer.Ordinal);

        var candidates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in rebellion.Provinces)
            foreach (var nb in NeighborsOf(p))
            {
                if (ownedSet.Contains(nb) && !current.Contains(nb)) candidates.Add(nb);
            }

        // Kültür eşleşen komşu önce gelir; o adaylar tükenince çöküş farklı
        // kültürlü komşu illere de sıçar — isyanın büyümesi, patlak verdiği
        // küçük bölgenin sınırına hapsolmasın.
        return candidates
            .OrderBy(p => MatchesRebelCulture(p, rebellion.RebelCulture) ? 0 : 1)
            .ThenBy(p => StableHash(rebellion.CountryId + "|join|" + p))
            .ThenBy(p => p, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>
    /// İsyandan ayrılacak ili seçer: bölgeden çıkarınca geri kalan parçanın
    /// bağlantısını bozmayacak (derece 1) ve en düşük hashli il. Böylece bölge
    /// kopuk parçalara dağılmaz; dairenin kenarından geri çekilir.
    /// </summary>
    private static string PickLeaveProvince(RebellionState rebellion)
    {
        var pool = new HashSet<string>(rebellion.Provinces, StringComparer.Ordinal);
        var edge = rebellion.Provinces
            .Where(p => NeighborsOf(p).Count(nb => pool.Contains(nb)) <= 1)
            .OrderBy(p => StableHash(rebellion.CountryId + "|leave|" + p))
            .ThenBy(p => p, StringComparer.Ordinal)
            .ToList();

        return edge.Count > 0 ? edge[0] : null;
    }

    private static bool MatchesRebelCulture(string provinceId, string rebelCulture)
    {
        if (string.IsNullOrEmpty(rebelCulture)) return true;
        var rec = ProvinceCultureSystem.Get(provinceId);
        return rec != null && string.Equals(rec.Culture ?? "", rebelCulture, StringComparison.Ordinal);
    }

    /// <summary>
    /// Bir ili isyancıya (back=false) ya da merkez hükümete (back=true) devreder.
    /// Sahiplik ve kültür kaydı birlikte taşınır.
    /// </summary>
    private static void TransferProvince(string provinceId, string parentId,
        RebellionState rebellion, bool back = false)
    {
        string target = back
            ? parentId
            : (rebellion.CountrySpawned && !string.IsNullOrEmpty(rebellion.RebelCountryId)
                ? rebellion.RebelCountryId
                : parentId);

        ProvinceOwnershipSystem.SetProvinceOwner(provinceId, target);
        ProvinceCultureSystem.ReassignCountry(new List<string> { provinceId }, target);
    }

    public class ResolveResult
    {
        public bool Ok;
        public string CountryId = "";
        public string Outcome = "";
        public string RebelCountryId = "";
        public int ProvincesReturned;     // merkez hükümete dönen il
        public bool WarEnded;
        public string Reason = "";
    }

    /// <summary>
    /// Hükümetin iç savaşı bitirme yolu.
    ///
    ///   • MilitaryVictory — isyancı yenildi: bütün isyan illeri (henüz isyancı
    ///     ülkede kalanlar) merkeze döner, isyancı devlet ilhak edilir, savaş
    ///     kapitülasyonla biter ve hükümet biraz toparlanır.
    ///   • AutonomyGrant — hükümet özerklik verir: isyancı ülke merkeze bağlı
    ///     özerk bir devlet olarak kalır (M45), savaş statüko barışıyla biter,
    ///     isyancı kültürün memnuniyeti yükselir.
    /// </summary>
    public static ResolveResult ResolveRebellion(string countryId, RebelOutcome outcome, long currentDay)
    {
        EnsureLoaded();
        var res = new ResolveResult { CountryId = countryId ?? "", Outcome = outcome.ToString() };

        var rebellion = RebellionOf(countryId);
        if (rebellion == null) { res.Reason = "isyan_yok"; return res; }

        var parent = CountryDatabase.Get(countryId);
        if (parent == null) { res.Reason = "ebe_kaynak_yok"; return res; }

        res.RebelCountryId = rebellion.RebelCountryId ?? "";
        var rebel = string.IsNullOrEmpty(res.RebelCountryId)
            ? null
            : CountryDatabase.Get(res.RebelCountryId);

        // Savaşı tek seferde bitir: isyan çözülürken kayıt düşmüş olsa bile
        // savaş açık kalırsa o iki ülke ebediyen savaşta görünür.
        var war = FindCivilWar(countryId, res.RebelCountryId);
        if (war != null)
        {
            EndCivilWar(war, parent, rebel);
            res.WarEnded = true;
        }

        switch (outcome)
        {
            case RebelOutcome.MilitaryVictory:
            {
                // 1) İlleri geri al — isyancı devletin elinde kalan BÜTÜN iller.
                // Kayıt listesi yalnızca bu isyanı taşır; isyancı devlet önceki
                // isyanlardan il devretmiş olabilir. İlahak hepsini geri alır.
                // Sahiplik değişnce sahip listesi canlı değişir — kopya üzerinde git.
                var returning = string.IsNullOrEmpty(res.RebelCountryId)
                    ? new List<string>()
                    : ProvinceOwnershipSystem.GetProvincesByOwner(res.RebelCountryId).ToList();
                foreach (var p in returning)
                {
                    ProvinceOwnershipSystem.SetProvinceOwner(p, countryId);
                    ProvinceCultureSystem.ReassignCountry(new List<string> { p }, countryId);
                }
                res.ProvincesReturned = returning.Count;

                // 2) İsyancı devlet ilhak edilir: yeniden savaş açamaz.
                if (rebel != null)
                {
                    // Fabrikayı geri ver (yenilginin tersi bir bütünleşme).
                    parent.CivFactories += rebel.CivFactories;
                    parent.MilFactories += rebel.MilFactories;
                    parent.Dockyards += rebel.Dockyards;
                    parent.Population += rebel.Population;
                    rebel.Population = 0;
                    rebel.CivFactories = 0;
                    rebel.MilFactories = 0;
                    rebel.Dockyards = 0;
                    rebel.IsAnnexed = true;
                    rebel.OwnerId = countryId;
                    rebel.StabilityPercent = Math.Clamp(rebel.StabilityPercent - 10.0, 0, 100);
                    rebel.WarSupportPercent = 0;

                    // M62.2: Yenilen isyancı devletin gizli anlaşmalarını iptal et
                    NegotiationSystem.CancelAgreementsForCountry(rebel.Id);
                }

                // 3) Merkez hükümet toparlanır.
                parent.StabilityPercent = Math.Clamp(parent.StabilityPercent + S.VictoryStabilityGain, 0, 100);
                parent.WarSupportPercent = Math.Clamp(parent.WarSupportPercent + S.VictoryWarSupportGain, 0, 100);
                CountryAI.Reset();
                break;
            }

            case RebelOutcome.AutonomyGrant:
            {
                if (string.IsNullOrEmpty(res.RebelCountryId) || rebel == null)
                {
                    res.Reason = "isyancı_devlet_yok";
                    return res;
                }

                // 1) Özerk bağımlı kaydı — iller devredilmeden önce snapshot alınır.
                ReleasableSystem.RecordSubject(res.RebelCountryId, countryId, false, 0, 0, 0);
                rebel.IsAnnexed = true;
                rebel.OwnerId = countryId;

                // M62.2: Yenilen isyancı devletin gizli anlaşmalarını iptal et
                NegotiationSystem.CancelAgreementsForCountry(rebel.Id);

                // 2) Özerklik ver (M45) — gerekçe boşsa sebebi yansın.
                string autonomyReason;
                bool granted = AutonomySystem.GrantAutonomy(res.RebelCountryId, countryId, currentDay, out autonomyReason);
                res.Reason = granted ? "ozerklik_verildi" : $"ozerklik_verilemedi:{autonomyReason}";
                res.ProvincesReturned = rebellion.Provinces.Count;

                // 3) Bölgenin huzuru: isyancı kültürün memnuniyeti merkezde yükselir.
                CultureSatisfactionBump(countryId, rebellion.RebelCulture);

                // 4) Kriz yatışsın — merkezdeki huzursuzluk kanalı sakinleşir.
                PoliticalUnrestSystem.CalmUnrest(countryId, 0.5);

                CountryAI.Reset();
                break;
            }
        }

        // 5) Kaydı düşür — çözülen isyan tekrar değerlendirilebilir.
        Suppress(countryId);
        res.Ok = true;

        GD.Print($"[CivilWar] İSYAN ÇÖZÜLDÜ ({outcome}): {countryId} — " +
                 $"isyancı={res.RebelCountryId}, dönen il={res.ProvincesReturned}, " +
                 $"savaş bitti={war != null}");
        return res;
    }

    public class InterventionResult
    {
        public bool Ok;
        public string CountryId = "";
        public string Side = "";          // "government" | "rebels"
        public string InterventionId = "";
        public int UnrestEvents;          // huzursuzluk kanalına eklenen olay
        public string Reason = "";
    }

    /// <summary>
    /// M52.3: AI için iç savaş müdahalesi olasılığı değerlendirmesi.
    /// Tanınma oranı, ideoloji, komşuluk, güç dengesi, dünya gerilimi dikkate alınır.
    /// Döner: (müdahale_edilmeli_mi, taraf, müdahale_id)
    /// </summary>
    public static (bool ShouldIntervene, string Side, string InterventionId) EvaluateAIIntervention(string countryId, long currentDay)
    {
        var rebellion = RebellionOf(countryId);
        if (rebellion == null) return (false, "", "");

        // İsyancı devlet yoksa müdahale edilemez
        if (string.IsNullOrEmpty(rebellion.RebelCountryId))
            return (false, "", "");

        var rebel = CountryDatabase.Get(rebellion.RebelCountryId);
        var government = CountryDatabase.Get(countryId);
        if (government == null || rebel == null || government.IsAnnexed || rebel.IsAnnexed)
            return (false, "", "");

        // Zaten müdahale yapılmış mı kontrol et (basit: son 90 gün içinde)
        var recentInterventions = InterventionSystem.InterventionHistory
            .Where(h => h.CountryId == (rebellion.RebelCountryId) || h.CountryId == countryId)
            .Where(h => currentDay - h.Day < 90)
            .ToList();
        if (recentInterventions.Count > 0) return (false, "", "");

        // Dünyadaki AI ülkeleri için müdahale olasılığı
        float bestScore = 0f;
        string bestIntervenor = "";
        string bestSide = "";
        string bestInterventionId = "";
        float bestRebelRecog = 0f, bestGovRecog = 0f;

        foreach (var potentialIntervenor in CountryDatabase.All())
        {
            if (potentialIntervenor == null || potentialIntervenor.IsAnnexed) continue;
            if (potentialIntervenor.Id == countryId || potentialIntervenor.Id == rebellion.RebelCountryId) continue;
            if (!CountryAI.IsAiCountry(potentialIntervenor.Id)) continue; // Sadece AI

            // M52.3: Tanınma oranı - tanınmamış isyancı ülkesine müdahale daha az olası
            float rebelRecognitionRatio = GetRecognitionRatio(rebellion.RebelCountryId);
            float govRecognitionRatio = GetRecognitionRatio(countryId);

            double score = 0.0;

            // 1. İdeoloji yakınlığı (isyancı taraf için)
            if (string.Equals(potentialIntervenor.Ideology, rebel.Ideology, StringComparison.OrdinalIgnoreCase))
                score += 0.3;

            // 2. İdeoloji yakınlığı (hükümet taraf için)
            if (string.Equals(potentialIntervenor.Ideology, government.Ideology, StringComparison.OrdinalIgnoreCase))
                score += 0.2;

            // 3. Komşuluk
            if (NeighborSystem.IsReady &&
                (NeighborSystem.AreNeighbors(potentialIntervenor.Id, countryId) ||
                 NeighborSystem.AreNeighbors(potentialIntervenor.Id, rebellion.RebelCountryId)))
                score += 0.2;

            // 4. Güç (müdahale edebilecek kadar güçlü mü)
            double intervenorStrength = potentialIntervenor.StartingDivisions + potentialIntervenor.CivFactories * 0.5;
            if (intervenorStrength > 10) score += 0.15;

            // 5. Dünya gerilimi - yüksek tension müdahaleyi teşvik eder
            score += DiplomacySystem.WorldTension / 100.0 * 0.15;

            // 6. Tanınma etkisi: tanınan tarafa müdahale +, tanınmamış tarafa müdahale -
            // Hükümet tanınmışsa destek olasılığı artar
            if (govRecognitionRatio >= 0.5f) score += govRecognitionRatio * 0.1;
            // İsyancı tanınmamışsa onlara müdahale cezası
            if (rebelRecognitionRatio < 0.3f) score -= 0.2;

            // 7. İlişki
            int relGov = DiplomacySystem.GetRelation(potentialIntervenor.Id, countryId);
            int relReb = DiplomacySystem.GetRelation(potentialIntervenor.Id, rebellion.RebelCountryId);
            score += Math.Max(relGov, relReb) / 100.0 * 0.1;

            if (score > bestScore)
            {
                bestScore = (float)score;
                bestIntervenor = potentialIntervenor.Id;
                bestRebelRecog = rebelRecognitionRatio;
                bestGovRecog = govRecognitionRatio;
                // Hangi taraf? İlişki ve ideolojiye göre karar ver
                bool preferRebels = string.Equals(potentialIntervenor.Ideology, rebel.Ideology, StringComparison.OrdinalIgnoreCase) && relReb > relGov;
                bestSide = preferRebels ? "rebels" : "government";
                bestInterventionId = preferRebels ? "international_aid" : "emergency_aid";
            }
        }

        // Eşik: 0.4 üzeri müdahale eder
        if (bestScore >= 0.4f && !string.IsNullOrEmpty(bestIntervenor))
        {
            GD.Print($"[CivilWar] AI MÜDAHALE KARARI: {bestIntervenor} → {countryId} ({bestSide}) skor={bestScore:F2} müdahale={bestInterventionId} (rebel_recog={bestRebelRecog:P0}, gov_recog={bestGovRecog:P0})");
            return (true, bestSide, bestInterventionId);
        }

        return (false, "", "");
    }

    /// <summary>M52.3: Yardımcı - tanınma oranı.</summary>
    private static float GetRecognitionRatio(string countryId)
    {
        if (!RecognitionSystem.WasBorn(countryId)) return 1f;
        int recognizerCount = RecognitionSystem.RecognizerCount(countryId);
        int establishedCount = RecognitionSystem.EstablishedCountForOrg(countryId);
        return establishedCount > 0 ? (float)recognizerCount / establishedCount : 0f;
    }

    /// <summary>
    /// M50.3: Yabancı bir gücün iç savaşın bir tarafına müdahalesi.
    ///
    /// Müdahale M23 `InterventionSystem` üzerinden uygulanır (PP, bakanlık
    /// kalitesi, gösterge ve memnuniyet etkileri) — yani dünya durumuna gerçek
    /// etkisi olur. Sivil savaş tarafı ise huzursuzluk kanalına düşer:
    /// hükümeti desteklemek isyanı yatıştırır, isyancıyı desteklemek
    /// çöküş puanını yükseltip yayılımı hızlandırır.
    /// </summary>
    public static InterventionResult ApplyForeignIntervention(string countryId, string side,
        string interventionId, long currentDay)
    {
        EnsureLoaded();
        var res = new InterventionResult
        {
            CountryId = countryId ?? "",
            Side = (side ?? "").ToLowerInvariant(),
            InterventionId = interventionId ?? ""
        };

        var rebellion = RebellionOf(countryId);
        if (rebellion == null) { res.Reason = "isyan_yok"; return res; }

        if (res.Side != "government" && res.Side != "rebels")
        {
            res.Reason = "gecersiz_taraf";
            return res;
        }

        var recipient = res.Side == "government"
            ? countryId
            : rebellion.RebelCountryId;
        if (res.Side == "rebels" && string.IsNullOrEmpty(recipient))
        {
            res.Reason = "isyancı_devlet_yok";
            return res;
        }

        var target = CountryDatabase.Get(recipient);
        if (target == null || target.IsAnnexed)
        {
            res.Reason = "hedef_gecersiz";
            return res;
        }

        if (!InterventionSystem.CanApply(recipient, interventionId))
        {
            res.Reason = "mudahale_uygun_degil";
            return res;
        }

        if (!InterventionSystem.ApplyIntervention(recipient, interventionId, (int)currentDay))
        {
            res.Reason = "mudahale_uygulanamadi";
            return res;
        }

        if (res.Side == "government")
        {
            PoliticalUnrestSystem.CalmUnrest(countryId, S.InterventionCalmFactor);
        }
        else
        {
            int events = Math.Max(1, S.InterventionUnrestEvents);
            for (int i = 0; i < events; i++)
                PoliticalUnrestSystem.AddUnrestEvent(countryId, "protest", currentDay);
            res.UnrestEvents = events;
        }

        res.Ok = true;
        GD.Print($"[CivilWar] YABANCI MÜDAHALE ({res.Side}): {countryId} — " +
                 $"müdahale={interventionId}, alıcı={recipient}");
        return res;
    }

    private static WarSystem.War FindCivilWar(string countryId, string rebelCountryId)
    {
        if (string.IsNullOrEmpty(rebelCountryId)) return null;
        return WarSystem.Wars.FirstOrDefault(w =>
            !w.IsEnded &&
            ((string.Equals(w.AttackerId, rebelCountryId, StringComparison.OrdinalIgnoreCase) &&
              string.Equals(w.DefenderId, countryId, StringComparison.OrdinalIgnoreCase)) ||
             (string.Equals(w.AttackerId, countryId, StringComparison.OrdinalIgnoreCase) &&
              string.Equals(w.DefenderId, rebelCountryId, StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>
    /// Savaşı hukuki olarak bitirir: kapitülasyon varsa kaydedilir, işgal
    /// kaydı düşer, ateşkes başlar. İç savaş bitiş yolları bunu paylaşır.
    /// </summary>
    private static void EndCivilWar(WarSystem.War war, CountryData parent, CountryData rebel)
    {
        war.IsEnded = true;
        war.EndReason = "Civil war resolved";

        OccupationSystem.EndWar(war);
        CasusBelliSystem.NotifyWarEnded(war.AttackerId, war.DefenderId);
        DiplomacySystem.ModifyRelation(war.AttackerId, war.DefenderId, +10);

        if (parent != null && rebel != null && !rebel.IsAnnexed)
            VictorySystem.RecordCapitulation(parent.Id, rebel.Id,
                rebel.CivFactories + rebel.MilFactories + rebel.Dockyards);

        if (GameManager.IsAvailable)
        {
            GameManager.Instance.EmitSignal(GameManager.SignalName.CountryOwnershipChanged);
            GameManager.Instance.EmitSignal(GameManager.SignalName.PlayerCountryDataChanged);
        }
    }

    /// <summary>
    /// Özerklikle çözümde bölgenin huzuru: bütün memnuniyet grupları yükselir.
    /// Memnuniyet grupları kültüre göre ayrılmaz (workers/urban/…); çöküş puanı
    /// bu grupların ortalamasını okuduğu için genel yükseliş doğrudan puanı düşürür.
    /// </summary>
    private static void CultureSatisfactionBump(string countryId, string culture)
    {
        if (string.IsNullOrEmpty(culture)) return;
        int bumped = 0;
        foreach (var group in PublicSatisfactionSystem.Groups)
        {
            if (group == null || string.IsNullOrEmpty(group.Id)) continue;
            double cur = PublicSatisfactionSystem.GetSatisfaction(countryId, group.Id);
            PublicSatisfactionSystem.SetSatisfaction(countryId, group.Id,
                Math.Clamp(cur + S.AutonomySatisfactionBoost, 0, 100));
            bumped++;
        }

        if (bumped > 0)
            GD.Print($"[CivilWar] {countryId}: özerklik sonrası {bumped} grubun " +
                     $"memnuniyeti %{S.AutonomySatisfactionBoost:N0} yükseldi (kültür={culture}).");
    }

    // ===== Save/Load =====

    public static SaveSystem.CivilWarSave GetSaveData()
    {
        EnsureLoaded();
        return new SaveSystem.CivilWarSave
        {
            Rebellions = _active.Select(r => new SaveSystem.CivilWarEntry
            {
                CountryId = r.CountryId,
                StartDay = r.StartDay,
                RebelCulture = r.RebelCulture,
                Provinces = r.Provinces.ToArray(),
                RebelCountryId = r.RebelCountryId,
                RebelCountryName = r.RebelCountryName,
                CountrySpawned = r.CountrySpawned,
                SpawnDay = r.SpawnDay,
                JoinedCount = r.JoinedCount,
                LeftCount = r.LeftCount
            }).ToArray(),
            LastOutbreak = _lastOutbreakDay
                .Select(kv => new SaveSystem.CivilWarOutbreakDay
                {
                    CountryId = kv.Key,
                    Day = kv.Value
                }).ToArray()
        };
    }

    public static void LoadSaveData(SaveSystem.CivilWarSave data)
    {
        _active.Clear();
        _lastOutbreakDay.Clear();
        if (data == null) return;

        if (data.Rebellions != null)
        {
            foreach (var e in data.Rebellions)
            {
                if (e == null || string.IsNullOrEmpty(e.CountryId)) continue;
                _active.Add(new RebellionState
                {
                    CountryId = e.CountryId,
                    StartDay = e.StartDay,
                    RebelCulture = e.RebelCulture ?? "",
                    Provinces = (e.Provinces ?? Array.Empty<string>()).ToList(),
                    RebelCountryId = e.RebelCountryId ?? "",
                    RebelCountryName = e.RebelCountryName ?? "",
                    CountrySpawned = e.CountrySpawned,
                    SpawnDay = e.SpawnDay,
                    JoinedCount = e.JoinedCount,
                    LeftCount = e.LeftCount
                });
            }
        }

        if (data.LastOutbreak != null)
        {
            foreach (var e in data.LastOutbreak)
            {
                if (e == null || string.IsNullOrEmpty(e.CountryId)) continue;
                _lastOutbreakDay[e.CountryId] = e.Day;
            }
        }

        GD.Print($"[CivilWar] state yüklendi — isyan={_active.Count}, " +
                 $"patlak geçmişi={_lastOutbreakDay.Count}");
    }

    // ===== Yardımcılar =====

    private static double Clamp01To100(double v) => v < 0 ? 0 : (v > 100 ? 100 : v);

    /// <summary>
    /// FNV-1a 64-bit. Aday sıralaması için kullanılır: dictionary iterasyon
    /// sırasına, platforma ve kayıt/yüklemeye bağlı değildir.
    /// </summary>
    private static ulong StableHash(string s)
    {
        const ulong Offset = 1469598103934665603UL;
        const ulong Prime = 1099511628211UL;
        ulong hash = Offset;
        if (string.IsNullOrEmpty(s)) return hash;
        foreach (char c in s)
        {
            hash ^= (byte)(c & 0xFF);
            hash *= Prime;
            hash ^= (byte)((c >> 8) & 0xFF);
            hash *= Prime;
        }
        return hash;
    }
}

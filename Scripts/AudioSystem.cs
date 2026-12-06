using Godot;
using System;

// M13.1 / S6.5.3: Ses sistemi — menü müziği, oyun müziği, UI tık, savaş/barış/olay sesleri.
// Gerçek ses dosyası (Assets/audio/ altında .ogg) varsa oynatılır, yoksa AudioStreamGenerator ile
// prosedürel sinüs tonu üretilir. Volume SettingsSystem.MasterVolume üzerinden kontrol edilir.
// Godot 4 notları:
//  - AudioStreamPlayer'da "Looping" özelliği yok; döngü akış kaynağında tanımlanır.
//  - GetStreamPlayback() yalnızca player oynatılırken (Play sonrası) geçerlidir.
//  - ClearBuffer() oynatım sırasında hata verir; her oynatma için yeni (boş) generator kullanılır.
public static class AudioSystem
{
    private static AudioStreamPlayer _musicPlayer;
    private static AudioStreamPlayer _sfxPlayer;
    private static AudioStreamPlayer _ambientPlayer;
    private static bool _initialized;

    // Ses dosyası yolları (Assets/audio/ altında)
    private const string MusicPath = "res://Assets/audio/music/";
    private const string SfxPath = "res://Assets/audio/sfx/";
    private const string AmbientPath = "res://Assets/audio/ambient/";

    public static void Initialize(Node parent)
    {
        if (_initialized) return;

        _musicPlayer = new AudioStreamPlayer { Name = "AudioMusic", Bus = "Music" };
        _sfxPlayer = new AudioStreamPlayer { Name = "AudioSfx", Bus = "SFX" };
        _ambientPlayer = new AudioStreamPlayer { Name = "AudioAmbient", Bus = "Ambient" };
        parent.AddChild(_musicPlayer);
        parent.AddChild(_sfxPlayer);
        parent.AddChild(_ambientPlayer);

        // Bus'ları oluştur (varsa zaten var)
        EnsureBuses();

        SetVolume(SettingsSystem.MasterVolume);
        _initialized = true;
        GD.Print("AudioSystem: başlatıldı — gerçek ses dosyaları (Assets/audio/) + prosedürel fallback");
    }

    private static void EnsureBuses()
    {
        // Master bus zaten var (index 0)
        // Bus'ları güvenli bir şekilde oluştur/yeniden adlandır
        try
        {
            // Music bus (index 1)
            if (AudioServer.GetBusCount() <= 1)
            {
                AudioServer.AddBus(1);
            }
            if (!AudioServer.GetBusName(1).Equals("Music"))
            {
                AudioServer.SetBusName(1, "Music");
            }

            // SFX bus (index 2)
            if (AudioServer.GetBusCount() <= 2)
            {
                AudioServer.AddBus(2);
            }
            if (!AudioServer.GetBusName(2).Equals("SFX"))
            {
                AudioServer.SetBusName(2, "SFX");
            }

            // Ambient bus (index 3)
            if (AudioServer.GetBusCount() <= 3)
            {
                AudioServer.AddBus(3);
            }
            if (!AudioServer.GetBusName(3).Equals("Ambient"))
            {
                AudioServer.SetBusName(3, "Ambient");
            }

            // Bus'ları Master'a bağla (send to master)
            // Not: Godot 4'te bus'lar varsayılan olarak master'a gönderir
        }
        catch (Exception e)
        {
            GD.PrintErr($"[AudioSystem] Bus kurulum hatası: {e.Message}");
        }
    }

    // --- Müzik ---
    public static void PlayMenuMusic()
    {
        if (!_initialized || _musicPlayer == null) return;
        if (!TryPlayStream(_musicPlayer, MusicPath + "menu_main.ogg", true))
        {
            PlayToneBuffer(_musicPlayer, 220f, 0.06f, 10f); // derin ambient, 10 sn
            GD.Print("[Audio] Menü müziği çalıyor (prosedürel)");
        }
        else
        {
            GD.Print("[Audio] Menü müziği çalıyor (menu_main.ogg)");
        }
    }

    public static void PlayGameMusic(string track = "game_peace.ogg")
    {
        if (!_initialized || _musicPlayer == null) return;
        if (!TryPlayStream(_musicPlayer, MusicPath + track, true))
        {
            PlayToneBuffer(_musicPlayer, 330f, 0.05f, 10f); // hafifçe daha yüksek, 10 sn
            GD.Print("[Audio] Oyun müziği çalıyor (prosedürel)");
        }
        else
        {
            GD.Print($"[Audio] Oyun müziği çalıyor ({track})");
        }
    }

    public static void PlayWarMusic()
    {
        PlayGameMusic("game_war.ogg");
    }

    public static void PlayTensionMusic()
    {
        PlayGameMusic("game_tension.ogg");
    }

    public static void PlayCrisisMusic()
    {
        PlayGameMusic("game_crisis.ogg");
    }

    public static void PlayVictoryMusic()
    {
        if (!_initialized || _musicPlayer == null) return;
        TryPlayStream(_musicPlayer, MusicPath + "victory.ogg", false);
    }

    public static void PlayDefeatMusic()
    {
        if (!_initialized || _musicPlayer == null) return;
        TryPlayStream(_musicPlayer, MusicPath + "defeat.ogg", false);
    }

    public static void StopMusic()
    {
        if (!_initialized || _musicPlayer == null) return;
        _musicPlayer.Stop();
        GD.Print("[Audio] Müzik durduruldu");
    }

    // --- SFX ---
    public static void PlayUIClick()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_click.ogg", false))
            PlayToneBuffer(_sfxPlayer, 880f, 0.12f, 0.15f);
    }

    public static void PlayUIHover()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_hover.ogg", false))
            PlayToneBuffer(_sfxPlayer, 800f, 0.08f, 0.1f);
    }

    public static void PlayUIOpenPanel()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_open_panel.ogg", false))
            PlayToneBuffer(_sfxPlayer, 660f, 0.10f, 0.2f);
    }

    public static void PlayUIClosePanel()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_close_panel.ogg", false))
            PlayToneBuffer(_sfxPlayer, 550f, 0.10f, 0.15f);
    }

    public static void PlayUITabSwitch()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_tab_switch.ogg", false))
            PlayToneBuffer(_sfxPlayer, 440f, 0.08f, 0.15f);
    }

    public static void PlayUIError()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_error.ogg", false))
            PlayToneBuffer(_sfxPlayer, 220f, 0.15f, 0.3f);
    }

    public static void PlayUISuccess()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "ui_success.ogg", false))
            PlayToneBuffer(_sfxPlayer, 880f, 0.10f, 0.2f);
    }

    public static void PlayNotification()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "notification.ogg", false))
            PlayToneBuffer(_sfxPlayer, 440f, 0.08f, 0.3f);
    }

    public static void PlayWarSound()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "war_declare.ogg", false))
            PlayToneBuffer(_sfxPlayer, 220f, 0.15f, 0.5f);
    }

    public static void PlayPeaceSound()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "peace_sign.ogg", false))
            PlayToneBuffer(_sfxPlayer, 660f, 0.10f, 0.3f);
    }

    public static void PlayElectionWin()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "election_win.ogg", false))
            PlayToneBuffer(_sfxPlayer, 660f, 0.20f, 1.0f);
    }

    public static void PlayElectionLose()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "election_lose.ogg", false))
            PlayToneBuffer(_sfxPlayer, 220f, 0.20f, 1.0f);
    }

    public static void PlayDisasterSound()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "disaster_strike.ogg", false))
            PlayToneBuffer(_sfxPlayer, 150f, 0.30f, 2.0f);
    }

    public static void PlayNuclearLaunch()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "nuclear_launch.ogg", false))
            PlayToneBuffer(_sfxPlayer, 100f, 0.40f, 3.0f);
    }

    public static void PlayRocketLaunch()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "rocket_launch.ogg", false))
            PlayToneBuffer(_sfxPlayer, 200f, 0.25f, 2.5f);
    }

    public static void PlayConstructionComplete()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "construction_complete.ogg", false))
            PlayToneBuffer(_sfxPlayer, 550f, 0.15f, 0.4f);
    }

    public static void PlayResearchComplete()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "research_complete.ogg", false))
            PlayToneBuffer(_sfxPlayer, 770f, 0.15f, 0.8f);
    }

    public static void PlayFocusComplete()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "focus_complete.ogg", false))
            PlayToneBuffer(_sfxPlayer, 660f, 0.15f, 0.8f);
    }

    public static void PlayLevelUp()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "level_up.ogg", false))
            PlayToneBuffer(_sfxPlayer, 880f, 0.20f, 0.8f);
    }

    public static void PlayMoneyGain()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "money_gain.ogg", false))
            PlayToneBuffer(_sfxPlayer, 660f, 0.10f, 0.2f);
    }

    public static void PlayMoneyLoss()
    {
        if (!_initialized || _sfxPlayer == null) return;
        if (!TryPlayStream(_sfxPlayer, SfxPath + "money_loss.ogg", false))
            PlayToneBuffer(_sfxPlayer, 330f, 0.10f, 0.2f);
    }

    // --- Ambient ---
    public static void PlayMapAmbient()
    {
        if (!_initialized || _ambientPlayer == null) return;
        if (!TryPlayStream(_ambientPlayer, AmbientPath + "map_ambient.ogg", true))
        {
            // Prosedürel ambient: çok düşük sesle sürekli gürültü
            var gen = new AudioStreamGenerator();
            _ambientPlayer.Stream = gen;
            _ambientPlayer.Play();
            var playback = (AudioStreamGeneratorPlayback)_ambientPlayer.GetStreamPlayback();
            int sampleRate = 44100;
            int frames = sampleRate * 30; // 30 sn loop
            var pcm = new Vector2[frames];
            var rng = new Random();
            for (int i = 0; i < frames; i++)
            {
                float s = (float)(rng.NextDouble() - 0.5) * 0.02f; // çok düşük gürültü
                pcm[i] = new Vector2(s, s);
            }
            playback.PushBuffer(pcm);
        }
    }

    public static void StopAmbient()
    {
        if (!_initialized || _ambientPlayer == null) return;
        _ambientPlayer.Stop();
    }

    // --- Volume ---
    public static void SetVolume(float v01)
    {
        if (!_initialized) return;
        float db = v01 <= 0.001f ? -80f : Mathf.LinearToDb(v01);
        AudioServer.SetBusVolumeDb(0, db); // Master
        GD.Print($"[Audio] Ses seviyesi: {v01:P0}");
    }

    public static void SetMusicVolume(float v01)
    {
        if (!_initialized) return;
        float db = v01 <= 0.001f ? -80f : Mathf.LinearToDb(v01);
        AudioServer.SetBusVolumeDb(1, db); // Music bus
    }

    public static void SetSfxVolume(float v01)
    {
        if (!_initialized) return;
        float db = v01 <= 0.001f ? -80f : Mathf.LinearToDb(v01);
        AudioServer.SetBusVolumeDb(2, db); // SFX bus
    }

    public static void SetAmbientVolume(float v01)
    {
        if (!_initialized) return;
        float db = v01 <= 0.001f ? -80f : Mathf.LinearToDb(v01);
        AudioServer.SetBusVolumeDb(3, db); // Ambient bus
    }

    // --- Core Helpers ---
    private static bool TryPlayStream(AudioStreamPlayer player, string path, bool loop)
    {
        if (!Godot.FileAccess.FileExists(path))
            return false;

        player.Stop();
        var stream = ResourceLoader.Load<AudioStreamOggVorbis>(path);
        if (stream == null)
            return false;

        stream.Loop = loop;
        player.Stream = stream;
        player.Play();
        return true;
    }

    // Tek seferlik sinüs tonu oynatır: yeni (boş) generator ile, buffer'ı doldurup çalar.
    private static void PlayToneBuffer(AudioStreamPlayer player, float freqHz, float vol, float durationSec)
    {
        player.Stop();
        var gen = new AudioStreamGenerator();
        player.Stream = gen;
        player.Play(); // GetStreamPlayback() yalnızca oynatılan player'da geçerlidir
        var playback = (AudioStreamGeneratorPlayback)player.GetStreamPlayback();
        int sampleRate = 44100;
        int frames = (int)(sampleRate * durationSec);
        var pcm = new Vector2[frames];
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)sampleRate;
            float env = 1f - i / (float)frames; // fade-out
            float s = Mathf.Sin(t * freqHz * 2f * Mathf.Pi) * vol * env;
            pcm[i] = new Vector2(s, s);
        }
        playback.PushBuffer(pcm);
    }

    public static void ResetForNewGame()
    {
        if (!_initialized) return;
        StopMusic();
        if (_ambientPlayer != null) _ambientPlayer.Stop();
        GD.Print("[Audio] Yeni oyun için sıfırlandı");
    }
}

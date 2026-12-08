using Godot;

// Bridge to expose AudioSystem methods to GDScript
// Created via PanelBridge.CreateAudioSystemBridge()
[GlobalClass]
public partial class AudioSystemBridge : Node
{
    public void PlayMenuMusic()
    {
        AudioSystem.PlayMenuMusic();
    }

    public void PlayGameMusic()
    {
        AudioSystem.PlayGameMusic();
    }

    public void StopMusic()
    {
        AudioSystem.StopMusic();
    }

    public void PlayUIClick()
    {
        AudioSystem.PlayUIClick();
    }

    public void PlayUIHover()
    {
        AudioSystem.PlayUIHover();
    }

    public void PlayUIOpenPanel()
    {
        AudioSystem.PlayUIOpenPanel();
    }

    public void PlayUIClosePanel()
    {
        AudioSystem.PlayUIClosePanel();
    }

    public void SetMasterVolume(float v01)
    {
        AudioSystem.SetVolume(v01);
    }

    public void SetMusicVolume(float v01)
    {
        AudioSystem.SetMusicVolume(v01);
    }

    public void SetSfxVolume(float v01)
    {
        AudioSystem.SetSfxVolume(v01);
    }
}
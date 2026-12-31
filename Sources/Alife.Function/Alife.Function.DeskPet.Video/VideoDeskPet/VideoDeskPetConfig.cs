namespace Alife.Function.DeskPet;

public sealed class VideoDeskPetConfig
{
    public string PackFolder { get; set; } = "";
    public int Height { get; set; } = 192;
    public bool WalkWhenIdle { get; set; } = true;
    public int SoundVolume { get; set; } = 50;
    public bool MuteWhenScreenOff { get; set; } = true;
    public bool EnableRecycleDrop { get; set; } = true;
    public bool AnimateFunctions { get; set; } = true;
    public bool NotifyAiOnInteraction { get; set; } = true;
}

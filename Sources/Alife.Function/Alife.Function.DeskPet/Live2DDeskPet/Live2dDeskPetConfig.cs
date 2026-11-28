namespace Alife.Function.DeskPet;

public record Live2DDeskPetConfig
{
    public string ModelName { get; set; } = "Mao";

    /// <summary>说话口型开关，默认打开。</summary>
    public bool MouthEnabled { get; set; } = true;

    /// <summary>画布分辨率相对窗口尺寸的倍数。</summary>
#if ANDROID
    public double RenderResolution { get; set; } = 0.8;
#else
    public double RenderResolution { get; set; } = 1.5;
#endif

    /// <summary>渲染与 Live2D 更新的帧率上限。</summary>
#if ANDROID
    public int MaxFrameRate { get; set; } = 24;
#else
    public int MaxFrameRate { get; set; } = 60;
#endif
}

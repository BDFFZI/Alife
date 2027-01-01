namespace Alife.Function.GameCompanion;

/// <summary>
/// 命名的颜色枚举项：名称 + 十六进制颜色值 + 允许误差。
/// 用于像素颜色采集时，把采集到的像素匹配到"最接近的枚举名"。
/// </summary>
public class NamedColor
{
    /// <summary>枚举名，如 "红色"、"敌方蓝色"。</summary>
    public string Name { get; set; } = "";

    /// <summary>十六进制颜色值，如 "#FF0000"。</summary>
    public string Hex
    {
        get => hex;
        set
        {
            hex = value;
            Rgb = ParseRgb(value);
        }
    }

    /// <summary>允许误差（RGB 欧氏距离上限，0~255）。默认 30。</summary>
    public int Tolerance { get; set; } = 30;

    internal (byte R, byte G, byte B) Rgb { get; private set; } = ParseRgb(DefaultHex);

    const string DefaultHex = "#FF0000";
    string hex = DefaultHex;

    static (byte R, byte G, byte B) ParseRgb(string valueText)
    {
        string hex = valueText?.TrimStart('#') ?? "";
        if (hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int value))
        {
            return ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        }
        return (255, 255, 255);
    }
}

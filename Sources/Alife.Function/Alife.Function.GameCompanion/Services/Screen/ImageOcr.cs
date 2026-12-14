using System.Threading;
using System.Threading.Tasks;
using Alife.Function.Vision;
using SkiaSharp;

namespace Alife.Function.GameCompanion;

static class ImageOcr
{
    public static async Task<string?> RecognizeAsync(IOcrModel model, SKBitmap image, CancellationToken cancellationToken)
    {
        using SKImage bitmapImage = SKImage.FromBitmap(image);
        using SKData data = bitmapImage.Encode(SKEncodedImageFormat.Png, 100);
        return await model.RecognizeAsync(data.ToArray(), cancellationToken);
    }
}

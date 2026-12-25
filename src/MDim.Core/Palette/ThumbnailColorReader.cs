using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MDim.Core.Palette;

/// <summary>
/// Decodes encoded cover-art image bytes (PNG/JPEG/etc.) into a tiny 28x28 RGBA sample
/// using built-in Windows Imaging Component (BitmapDecoder) with zero extra dependencies.
/// </summary>
public static class ThumbnailColorReader
{
    private const uint SampleSize = 28;

    public static async Task<(RgbColor C0, RgbColor C1, RgbColor C2)> ExtractTripletAsync(
        byte[]? imageBytes,
        CancellationToken cancellationToken = default)
    {
        if (imageBytes is null || imageBytes.Length == 0)
            return PalettePresets.DefaultTriplet;

        try
        {
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(imageBytes);
                await writer.StoreAsync().AsTask(cancellationToken).ConfigureAwait(false);
                await writer.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);
            }

            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken).ConfigureAwait(false);
            var transform = new BitmapTransform
            {
                ScaledWidth = SampleSize,
                ScaledHeight = SampleSize,
                InterpolationMode = BitmapInterpolationMode.Fant
            };

            var pixelData = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Rgba8,
                BitmapAlphaMode.Straight,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            byte[] rgba = pixelData.DetachPixelData();
            var palette = ColorPaletteExtractor.ExtractFromRgba(rgba, k: 4);
            return ColorPaletteExtractor.ToTriplet(palette);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return PalettePresets.DefaultTriplet;
        }
    }
}

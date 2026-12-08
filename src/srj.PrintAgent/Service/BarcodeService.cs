
using System.Runtime.InteropServices;
using SkiaSharp;
using srj.Application.Interface.Services;
using ZXing;
using ZXing.Common;

namespace srj.PrintAgent.Service;

public class BarcodeService : IBarcodeService
{
    private readonly IFileStorageService _fileStorage;

    public BarcodeService(IFileStorageService fileStorage)
    {
        _fileStorage = fileStorage;
    }

    public async Task<string> GenerateBarcodeAsync(
        string sku,
        decimal weightInGrams)
    {
        if (string.IsNullOrWhiteSpace(sku))
            throw new ArgumentException(
                "SKU cannot be empty.",
                nameof(sku)
            );

        if (weightInGrams <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(weightInGrams),
                "Weight must be greater than zero."
            );

        // =========================================
        // 1. GENERATE DATA MATRIX
        // =========================================

        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.DATA_MATRIX,
            Options = new ZXing.Datamatrix.DatamatrixEncodingOptions
            {
                Width = 120,
                Height = 80,
                Margin = 1,
                PureBarcode = true,
                SymbolShape = ZXing.Datamatrix.Encoder.SymbolShapeHint.FORCE_RECTANGLE
            }
        };

        var pixelData = writer.Write(sku);

        using var originalMatrix = new SKBitmap(
            new SKImageInfo(
                pixelData.Width,
                pixelData.Height,
                SKColorType.Bgra8888,
                SKAlphaType.Premul
            )
        );

        Marshal.Copy(
            pixelData.Pixels,
            0,
            originalMatrix.GetPixels(),
            pixelData.Pixels.Length
        );

        using var matrixBitmap = CropToContent(
            originalMatrix,
            threshold: 245,
            padding: 2
        );

        // =========================================
        // 2. LABEL DIMENSIONS
        // 100mm x 20mm @ approximately 203 DPI
        // =========================================

        const int width = 800;
        const int height = 160;

        // =========================================
        // 3. BARCODE POSITION AND SIZE
        // =========================================

        const float rightSectionStart = 330f;

        const float barcodeWidth = 200f;
        const float barcodeHeight = 70f;

        const float barcodeY = 8f;

        var rightSectionCenter =
            (rightSectionStart + width) / 2f;

        // Move barcode and SKU left together.
        const float barcodeGapAdjustment = 200f;

        var barcodeCenter =
            rightSectionCenter - barcodeGapAdjustment;

        var barcodeX =
            barcodeCenter - barcodeWidth / 2f;

        // =========================================
        // 4. FONTS
        // =========================================

        using var brandTypeface = SKTypeface.FromFamilyName(
            "Georgia",
            SKFontStyle.BoldItalic
        );

        using var weightTypeface = SKTypeface.FromFamilyName(
            "Arial",
            SKFontStyle.Bold
        );

        using var skuTypeface = SKTypeface.FromFamilyName(
            "Arial",
            SKFontStyle.Bold
        );

        using var brandFont = new SKFont(brandTypeface, 21);
        using var weightFont = new SKFont(weightTypeface, 20);
        using var skuFont = new SKFont(skuTypeface, 18);

        // Measure SKU width so it can be centred
        // at the same shifted position as the barcode.
        var skuWidth = skuFont.MeasureText(sku);

        var skuX =
            barcodeCenter - (skuWidth / 2f);

        // =========================================
        // 5. PAINT
        // =========================================

        using var textPaint = new SKPaint
        {
            Color = SKColors.Black,
            IsAntialias = true
        };

        // =========================================
        // 6. CREATE LABEL CANVAS
        // =========================================

        using var surface = SKSurface.Create(
            new SKImageInfo(
                width,
                height,
                SKColorType.Rgba8888,
                SKAlphaType.Premul
            )
        );

        var canvas = surface.Canvas;

        canvas.Clear(SKColors.White);

        // =========================================
        // 7. LEFT SECTION - BRAND
        // =========================================

        canvas.DrawText(
            "Shree Rama Jewels",
            25f,
            38f,
            SKTextAlign.Left,
            brandFont,
            textPaint
        );

        // =========================================
        // 8. LEFT SECTION - WEIGHT
        // =========================================

        canvas.DrawText(
            $"Weight: {weightInGrams:F3} gm",
            25f,
            78f,
            SKTextAlign.Left,
            weightFont,
            textPaint
        );

        // =========================================
        // 9. RIGHT SECTION - DATA MATRIX
        // =========================================

        using var matrixImage = SKImage.FromBitmap(matrixBitmap);

        canvas.DrawImage(
            matrixImage,
            SKRect.Create(
                barcodeX,
                barcodeY,
                barcodeWidth,
                barcodeHeight
            ),
            new SKSamplingOptions(
                SKFilterMode.Nearest,
                SKMipmapMode.None
            ),
            textPaint
        );

        // =========================================
        // 10. RIGHT SECTION - SKU
        // =========================================

        canvas.DrawText(
            sku,
            barcodeCenter,
            96f,
            SKTextAlign.Center,
            skuFont,
            textPaint
        );

        // =========================================
        // 11. ENCODE LABEL AS PNG
        // =========================================

        using var snapshot = surface.Snapshot();

        using var encodedImage = snapshot.Encode(
            SKEncodedImageFormat.Png,
            100
        );

        if (encodedImage == null)
            throw new InvalidOperationException(
                "Could not encode barcode label as PNG."
            );

        var imageBytes = encodedImage.ToArray();

        // =========================================
        // 12. UPLOAD TO AZURE BLOB STORAGE
        // =========================================

        var blobPath = $"barcodes/images/{sku}.png";

        await _fileStorage.UploadAsync(
            imageBytes,
            blobPath,
            "image/png"
        );

        return blobPath;
    }

    // =============================================
    // CROP DATA MATRIX TO ACTUAL CONTENT
    // =============================================

    private static SKBitmap CropToContent(
        SKBitmap source,
        byte threshold = 245,
        int padding = 2)
    {
        var minX = source.Width;
        var minY = source.Height;
        var maxX = -1;
        var maxY = -1;

        for (var y = 0; y < source.Height; y++)
        {
            for (var x = 0; x < source.Width; x++)
            {
                var pixel = source.GetPixel(x, y);

                var isContent =
                    pixel.Alpha > 0 &&
                    (
                        pixel.Red < threshold ||
                        pixel.Green < threshold ||
                        pixel.Blue < threshold
                    );

                if (!isContent)
                    continue;

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        if (maxX < minX || maxY < minY)
            throw new InvalidOperationException(
                "Cannot crop image because no content was found."
            );

        minX = Math.Max(0, minX - padding);
        minY = Math.Max(0, minY - padding);
        maxX = Math.Min(source.Width - 1, maxX + padding);
        maxY = Math.Min(source.Height - 1, maxY + padding);

        var cropWidth = maxX - minX + 1;
        var cropHeight = maxY - minY + 1;

        var croppedBitmap = new SKBitmap(
            new SKImageInfo(
                cropWidth,
                cropHeight,
                SKColorType.Rgba8888,
                SKAlphaType.Premul
            )
        );

        for (var y = 0; y < cropHeight; y++)
        {
            for (var x = 0; x < cropWidth; x++)
            {
                croppedBitmap.SetPixel(
                    x,
                    y,
                    source.GetPixel(minX + x, minY + y)
                );
            }
        }

        return croppedBitmap;
    }
}

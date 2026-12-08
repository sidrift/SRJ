using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;
using srj.PrintAgent.Interface;

namespace srj.PrintAgent.Service;

public class RawPrinterService : IRawPrinterService
{
    private readonly IConfiguration _configuration;

    public RawPrinterService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public void PrintImage(byte[] pngBytes)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException(
                "Raw printing through winspool.drv is supported only on Windows."
            );

        if (pngBytes == null || pngBytes.Length == 0)
            throw new ArgumentException(
                "Barcode image is empty.",
                nameof(pngBytes)
            );

        var printerName =
            _configuration["Printer:PrinterName"]
            ?? "ZDesigner GC420t";

        // =========================================
        // 1. PHYSICAL LABEL DIMENSIONS
        // 100mm x 20mm @ 203 DPI
        // =========================================

        var widthMm = _configuration.GetValue<int>(
            "Printer:WidthMm",
            100
        );

        var heightMm = _configuration.GetValue<int>(
            "Printer:HeightMm",
            20
        );

        if (widthMm <= 0 || heightMm <= 0)
            throw new InvalidOperationException(
                "Printer dimensions must be positive."
            );

        const int dotsPerMm = 8;

        var widthDots = widthMm * dotsPerMm;
        var heightDots = heightMm * dotsPerMm;

        // =========================================
        // 2. DECODE LABEL IMAGE
        // =========================================

        using var sourceBitmap = SKBitmap.Decode(pngBytes);

        if (sourceBitmap == null)
            throw new InvalidOperationException(
                "Could not decode barcode PNG."
            );

        // =========================================
        // 3. CREATE FULL LABEL BITMAP
        // =========================================

        using var labelBitmap = new SKBitmap(
            new SKImageInfo(
                widthDots,
                heightDots,
                SKColorType.Rgba8888,
                SKAlphaType.Premul
            )
        );

        using (var canvas = new SKCanvas(labelBitmap))
        {
            canvas.Clear(SKColors.White);

            // =====================================
            // PRINT MARGINS
            // =====================================

            const float horizontalMargin = 16f;
            const float verticalMargin = 3f;

            var availableWidth =
                widthDots - (horizontalMargin * 2);

            var availableHeight =
                heightDots - (verticalMargin * 2);

            // =====================================
            // FIT IMAGE WITHOUT DISTORTION
            // =====================================

            var scale = Math.Min(
                availableWidth / sourceBitmap.Width,
                availableHeight / sourceBitmap.Height
            );

            var destinationWidth =
                sourceBitmap.Width * scale;

            var destinationHeight =
                sourceBitmap.Height * scale;

            var destinationX =
                (widthDots - destinationWidth) / 2f;

            var destinationY =
                (heightDots - destinationHeight) / 2f;

            var destination = SKRect.Create(
                destinationX,
                destinationY,
                destinationWidth,
                destinationHeight
            );

            using var sourceImage = SKImage.FromBitmap(
                sourceBitmap
            );

            canvas.DrawImage(
                sourceImage,
                destination,
                new SKSamplingOptions(
                    SKFilterMode.Nearest,
                    SKMipmapMode.None
                )
            );

            canvas.Flush();
        }

        // =========================================
        // 4. CONVERT IMAGE TO MONOCHROME
        // =========================================

        var bytesPerRow = (widthDots + 7) / 8;
        var totalBytes = bytesPerRow * heightDots;

        var hex = new StringBuilder(totalBytes * 2);

        var threshold = _configuration.GetValue<int>(
            "Printer:ImageThreshold",
            128
        );

        if (threshold < 0 || threshold > 255)
            throw new InvalidOperationException(
                "Image threshold must be between 0 and 255."
            );

        for (var y = 0; y < heightDots; y++)
        {
            for (var byteIndex = 0; byteIndex < bytesPerRow; byteIndex++)
            {
                byte value = 0;

                for (var bit = 0; bit < 8; bit++)
                {
                    var x = byteIndex * 8 + bit;

                    if (x >= widthDots)
                        continue;

                    var pixel = labelBitmap.GetPixel(x, y);

                    var grayscale =
                        (pixel.Red * 299 +
                         pixel.Green * 587 +
                         pixel.Blue * 114) / 1000;

                    if (grayscale < threshold)
                        value |= (byte)(0x80 >> bit);
                }

                hex.Append(value.ToString("X2"));
            }
        }

        // =========================================
        // 5. PRINTER SETTINGS
        // =========================================

        var darkness = _configuration.GetValue<int>(
            "Printer:Darkness",
            15
        );

        var speed = _configuration.GetValue<int>(
            "Printer:PrintSpeed",
            3
        );

        var labelTopOffset = _configuration.GetValue<int>(
            "Printer:LabelTopOffsetDots",
            0
        );

        // =========================================
        // 6. GENERATE ZPL
        // =========================================

        var zpl = $"""
        ^XA
        ^PW{widthDots}
        ^LL{heightDots}
        ^LH0,0
        ^LT{labelTopOffset}
        ^PR{speed}
        ~SD{darkness}
        ^FO0,0
        ^GFA,{totalBytes},{totalBytes},{bytesPerRow},{hex}
        ^FS
        ^XZ
        """;

        // =========================================
        // 7. SEND TO ZEBRA GC420T
        // =========================================

        SendRaw(printerName, zpl);
    }

    // =============================================
    // RAW PRINTER COMMUNICATION
    // =============================================

    private static void SendRaw(
        string printerName,
        string data)
    {
        if (!OpenPrinter(
                printerName,
                out var printerHandle,
                IntPtr.Zero))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                $"Could not open printer: {printerName}"
            );
        }

        try
        {
            var document = new DOC_INFO_1
            {
                pDocName = "SRJ Jewellery Tag",
                pDataType = "RAW",
                pOutputFile = null
            };

            var jobId = StartDocPrinter(
                printerHandle,
                1,
                ref document
            );

            if (jobId == 0)
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "Could not start printer document."
                );

            try
            {
                if (!StartPagePrinter(printerHandle))
                    throw new Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "Could not start printer page."
                    );

                try
                {
                    var bytes = Encoding.ASCII.GetBytes(data);

                    if (!WritePrinter(
                            printerHandle,
                            bytes,
                            bytes.Length,
                            out var bytesWritten))
                    {
                        throw new Win32Exception(
                            Marshal.GetLastWin32Error(),
                            "Could not send data to printer."
                        );
                    }

                    if (bytesWritten != bytes.Length)
                        throw new InvalidOperationException(
                            "Only part of the print data was sent."
                        );
                }
                finally
                {
                    EndPagePrinter(printerHandle);
                }
            }
            finally
            {
                EndDocPrinter(printerHandle);
            }
        }
        finally
        {
            ClosePrinter(printerHandle);
        }
    }

    // =============================================
    // WINDOWS PRINTER INTEROP
    // =============================================

    [StructLayout(
        LayoutKind.Sequential,
        CharSet = CharSet.Unicode
    )]
    private struct DOC_INFO_1
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pDocName;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pOutputFile;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string pDataType;
    }

    [DllImport(
        "winspool.drv",
        SetLastError = true,
        CharSet = CharSet.Unicode
    )]
    private static extern bool OpenPrinter(
        string printerName,
        out IntPtr printerHandle,
        IntPtr defaults
    );

    [DllImport(
        "winspool.drv",
        SetLastError = true
    )]
    private static extern bool ClosePrinter(
        IntPtr printerHandle
    );

    [DllImport(
        "winspool.drv",
        SetLastError = true,
        CharSet = CharSet.Unicode
    )]
    private static extern int StartDocPrinter(
        IntPtr printerHandle,
        int level,
        ref DOC_INFO_1 documentInfo
    );

    [DllImport(
        "winspool.drv",
        SetLastError = true
    )]
    private static extern bool EndDocPrinter(
        IntPtr printerHandle
    );

    [DllImport(
        "winspool.drv",
        SetLastError = true
    )]
    private static extern bool StartPagePrinter(
        IntPtr printerHandle
    );

    [DllImport(
        "winspool.drv",
        SetLastError = true
    )]
    private static extern bool EndPagePrinter(
        IntPtr printerHandle
    );

    [DllImport(
        "winspool.drv",
        SetLastError = true
    )]
    private static extern bool WritePrinter(
        IntPtr printerHandle,
        byte[] data,
        int count,
        out int written
    );

    // =============================================
    // ASYNC PRINTING
    // =============================================

    public Task PrintAsync(
        byte[] imageBytes,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException(
                "Raw printing through winspool.drv is supported only on Windows."
            );

        cancellationToken.ThrowIfCancellationRequested();

        return Task.Run(
            () => PrintImage(imageBytes),
            cancellationToken
        );
    }
}
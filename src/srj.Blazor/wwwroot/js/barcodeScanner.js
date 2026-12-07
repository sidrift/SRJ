let codeReader;
let scriptLoadingPromise;
let cameraStream = null;
let scannerControls = null;
let isBarcodeDetected = false;

function loadZXing() {
    if (window.ZXing) return Promise.resolve();

    if (!scriptLoadingPromise) {
        scriptLoadingPromise = new Promise((resolve, reject) => {
            const script = document.createElement("script");

            script.src = "lib/zxing/umd/index.min.js";
            script.onload = () => resolve();
            script.onerror = () =>
                reject(new Error("Failed to load barcode scanner library."));

            document.head.appendChild(script);
        });
    }

    return scriptLoadingPromise;
}

window.startBarcodeScanner = async function (dotnetRef) {
    try {
        await window.stopBarcodeScanner();

        await loadZXing();

        if (!codeReader) {
            const hints = new Map();

            hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
                ZXing.BarcodeFormat.DATA_MATRIX
            ]);

            hints.set(ZXing.DecodeHintType.TRY_HARDER, true);

            codeReader = new ZXing.BrowserMultiFormatReader(hints);
        }

        const video = document.getElementById("barcode-video");

        if (!video) {
            throw new Error("Video element not ready.");
        }

        isBarcodeDetected = false;

        // iPhone-compatible video configuration
        video.autoplay = true;
        video.playsInline = true;
        video.muted = true;

        video.setAttribute("autoplay", "");
        video.setAttribute("playsinline", "");
        video.setAttribute("muted", "");

        // Request camera directly instead of enumerating devices
        console.log("Requesting camera...");

        cameraStream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: {
                facingMode: {ideal: "environment"},
                width: {ideal: 1280},
                height: {ideal: 720}
            }
        });

        video.srcObject = cameraStream;

        await video.play();

        console.log("Camera started:", video.videoWidth, video.videoHeight);

        // Verify ZXing supports video-element decoding
        if (typeof codeReader.decodeFromVideoElement !== "function") {
            throw new Error(
                "ZXing decodeFromVideoElement is unavailable. Check the ZXing library version."
            );
        }

        // Decode from the already-running camera stream
        scannerControls = await codeReader.decodeFromVideoElement(
            video,
            (result, err) => {
                if (result && !isBarcodeDetected) {
                    isBarcodeDetected = true;

                    console.log("DECODED:", result.text, result.format);

                    window.stopBarcodeScanner();

                    dotnetRef.invokeMethodAsync(
                        "BarcodeDetected",
                        result.text
                    );
                }

                // Ignore normal per-frame detection failures
                if (
                    err &&
                    !/not.*able to detect|no multiformat|notfoundexception/i.test(
                        `${err.name ?? ""} ${err.message ?? ""}`
                    )
                ) {
                    console.error("Scan error:", err);
                }
            }
        );

        console.log("ZXing scanner started.");

    } catch (e) {
        console.error("Barcode scanner error:", e);

        await window.stopBarcodeScanner();

        await dotnetRef.invokeMethodAsync(
            "OnScannerError",
            e.message ?? String(e)
        );
    }
};

window.stopBarcodeScanner = async function () {

    // Stop ZXing decoding
    if (scannerControls) {
        scannerControls.stop();
        scannerControls = null;
    }

    // Stop all camera tracks
    if (cameraStream) {
        cameraStream.getTracks().forEach(track => {
            track.stop();
        });

        cameraStream = null;
    }

    // Clear video element
    const video = document.getElementById("barcode-video");

    if (video) {
        video.pause();
        video.srcObject = null;
    }

    console.log("Scanner and camera stopped.");
};
let codeReader;
let scriptLoadingPromise;
let cameraStream = null;
let scannerControls = null;
let isBarcodeDetected = false;

function loadZXing() {
    if (window.ZXing) {
        return Promise.resolve();
    }

    if (!scriptLoadingPromise) {
        scriptLoadingPromise = new Promise((resolve, reject) => {
            const script = document.createElement("script");

            script.src = "lib/zxing/umd/index.min.js";

            script.onload = () => resolve();

            script.onerror = () => {
                scriptLoadingPromise = null;
                reject(new Error("Failed to load barcode scanner library."));
            };

            document.head.appendChild(script);
        });
    }

    return scriptLoadingPromise;
}


// Attach directly to the browser's click event.
window.attachBarcodeScannerButton = function (button, dotnetRef) {

    if (!button || button.dataset.scannerAttached === "true") {
        return;
    }

    button.dataset.scannerAttached = "true";

    button.addEventListener("click", function () {
        window.startBarcodeScanner(dotnetRef);
    });
};


// Start camera directly from the actual click.
window.startBarcodeScanner = async function (dotnetRef) {

    const video = document.getElementById("barcode-video");
    const container = document.getElementById("scanner-container");

    try {

        if (!video || !container) {
            throw new Error("Scanner video element not found.");
        }

        if (!navigator.mediaDevices ||
            !navigator.mediaDevices.getUserMedia) {

            throw new Error(
                "Camera API unavailable. Check HTTPS and browser permissions."
            );
        }

        // Stop any previous scanner session.
        window.stopBarcodeScanner();

        // Show the scanner.
        container.style.display = "flex";

        video.autoplay = true;
        video.playsInline = true;
        video.muted = true;

        video.setAttribute("autoplay", "");
        video.setAttribute("playsinline", "");
        video.setAttribute("muted", "");

        isBarcodeDetected = false;

        console.log("Requesting iPhone camera...");

        // IMPORTANT:
        // Request camera BEFORE the first await.
        const cameraPromise =
            navigator.mediaDevices.getUserMedia({
                audio: false,
                video: {
                    facingMode: {
                        ideal: "environment"
                    }
                }
            });

        // Wait for camera permission and stream.
        cameraStream = await cameraPromise;

        console.log("Camera permission granted.");

        video.srcObject = cameraStream;

        await video.play();

        console.log(
            "Camera started:",
            video.videoWidth,
            video.videoHeight
        );

        // Only load ZXing after the camera is running.
        await loadZXing();

        if (!codeReader) {

            const hints = new Map();

            hints.set(
                ZXing.DecodeHintType.POSSIBLE_FORMATS,
                [
                    ZXing.BarcodeFormat.DATA_MATRIX
                ]
            );

            hints.set(
                ZXing.DecodeHintType.TRY_HARDER,
                true
            );

            codeReader = new ZXing.BrowserMultiFormatReader(hints);
        }

        if (typeof codeReader.decodeFromVideoElement !== "function") {
            throw new Error(
                "ZXing decodeFromVideoElement is unavailable in this library version."
            );
        }

        scannerControls = await codeReader.decodeFromVideoElement(
            video,
            (result, err) => {

                if (result && !isBarcodeDetected) {

                    isBarcodeDetected = true;

                    console.log(
                        "Barcode detected:",
                        result.text,
                        result.format
                    );

                    window.stopBarcodeScanner();

                    dotnetRef.invokeMethodAsync(
                        "BarcodeDetected",
                        result.text
                    );
                }

                // Normal frame-by-frame detection failures are ignored.
                if (
                    err &&
                    !/not.*able to detect|no multiformat|notfoundexception/i.test(
                        `${err.name ?? ""} ${err.message ?? ""}`
                    )
                ) {
                    console.error("Scanner error:", err);
                }
            }
        );

        console.log("ZXing scanner started.");

    } catch (error) {

        console.error("Barcode scanner error:", error);

        window.stopBarcodeScanner();

        await dotnetRef.invokeMethodAsync(
            "OnScannerError",
            `${error.name ?? "Error"}: ${error.message ?? String(error)}`
        );
    }
};


// Stop camera and scanner.
window.stopBarcodeScanner = function () {

    if (scannerControls) {
        scannerControls.stop();
        scannerControls = null;
    }

    if (cameraStream) {

        cameraStream.getTracks().forEach(track => {
            track.stop();
        });

        cameraStream = null;
    }

    const video = document.getElementById("barcode-video");

    if (video) {
        video.pause();
        video.srcObject = null;
    }

    const container = document.getElementById("scanner-container");

    if (container) {
        container.style.display = "none";
    }

    isBarcodeDetected = false;

    console.log("Scanner and camera stopped.");
};
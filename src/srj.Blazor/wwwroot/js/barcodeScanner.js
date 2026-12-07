let codeReader;
let scriptLoadingPromise;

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


let testCameraStream = null;

window.testCamera = async function () {
    try {
        const video = document.getElementById("barcode-video");

        testCameraStream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: {
                facingMode: {ideal: "environment"}
            }
        });

        video.srcObject = testCameraStream;
        video.muted = true;
        video.playsInline = true;
        video.autoplay = true;

        await video.play();

        console.log("Camera test successful");
        console.log("Dimensions:", video.videoWidth, video.videoHeight);

    } catch (error) {
        console.error("Camera test failed:", error);
    }
};

window.startBarcodeScanner = async function (dotnetRef) {
    try {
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

        // iPhone Safari video settings
        video.setAttribute("autoplay", "");
        video.setAttribute("playsinline", "");
        video.setAttribute("muted", "");

        video.autoplay = true;
        video.playsInline = true;
        video.muted = true;

        video.onloadedmetadata = () => {
            console.log(
                "Video metadata loaded:",
                video.videoWidth,
                video.videoHeight
            );

            video.play().catch(error => {
                console.error("Video playback error:", error);
            });
        };

        const devices = await codeReader.listVideoInputDevices();

        if (devices.length === 0) {
            throw new Error("No camera found.");
        }

        const camera =
            devices.find(x => x.label.toLowerCase().includes("back"))
            ?? devices[0];

        console.log("Selected camera:", camera.label);

        await codeReader.decodeFromVideoDevice(
            camera.deviceId,
            video,
            (result, err) => {
                if (result) {
                    console.log("DECODED:", result.text, result.format);

                    codeReader.reset();

                    dotnetRef.invokeMethodAsync(
                        "BarcodeDetected",
                        result.text
                    );
                }

                // Suppress expected per-frame detection errors
                if (err && !/not.*able to detect|no multiformat/i.test(err.message ?? "")) {
                    console.error("Scan error:", err);
                }
            }
        );

        console.log("Video stream:", video.srcObject);

    } catch (e) {
        console.error("Barcode scanner error:", e);

        await dotnetRef.invokeMethodAsync(
            "OnScannerError",
            e.message ?? String(e)
        );
    }
};

window.stopBarcodeScanner = function () {

    // Stop ZXing if active
    codeReader?.reset();

    // Stop direct camera test stream
    if (testCameraStream) {
        testCameraStream.getTracks().forEach(track => {
            track.stop();
        });

        testCameraStream = null;
    }

    // Stop any stream attached to the video
    const video = document.getElementById("barcode-video");

    if (video?.srcObject) {
        video.srcObject.getTracks().forEach(track => {
            track.stop();
        });

        video.srcObject = null;
    }

    console.log("Camera stopped");
};
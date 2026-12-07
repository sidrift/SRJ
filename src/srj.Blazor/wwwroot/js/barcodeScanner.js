let codeReader = null;
let scriptLoadingPromise = null;
let cameraStream = null;
let scannerControls = null;
let isBarcodeDetected = false;
let drawHandle = null;

function startCanvasPreview(video) {
    const canvas = document.getElementById("barcode-canvas");
    if (!canvas) return;
    const ctx = canvas.getContext("2d");

    const draw = () => {
        if (video.videoWidth > 0) {
            if (canvas.width !== video.videoWidth) {
                canvas.width = video.videoWidth;
                canvas.height = video.videoHeight;
            }
            ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
        }
        drawHandle = requestAnimationFrame(draw);
    };
    draw();
}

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

// Attach directly to the browser's click event (keeps the user gesture for iOS).
window.attachBarcodeScannerButton = function (button, dotnetRef) {
    if (!button || button.dataset.scannerAttached === "true") {
        return;
    }

    button.dataset.scannerAttached = "true";

    button.addEventListener("click", function () {
        window.startBarcodeScanner(dotnetRef);
    });
};

window.startBarcodeScanner = async function (dotnetRef) {
    const video = document.getElementById("barcode-video");
    const container = document.getElementById("scanner-container");

    try {
        if (!video || !container) {
            throw new Error("Scanner video element not found.");
        }

        if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
            throw new Error("Camera API unavailable. Check HTTPS and browser permissions.");
        }

        // Stop any previous session.
        window.stopBarcodeScanner();

        // Show overlay, then let the browser lay it out before attaching the stream.
        container.classList.add("active");
        await new Promise(requestAnimationFrame);

        // iOS Safari needs these set before the stream is attached.
        video.muted = true;
        video.autoplay = true;
        video.playsInline = true;
        video.setAttribute("muted", "");
        video.setAttribute("autoplay", "");
        video.setAttribute("playsinline", "true");
        video.setAttribute("webkit-playsinline", "true");

        isBarcodeDetected = false;

        cameraStream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: {
                facingMode: {ideal: "environment"}
            }
        });

        await loadZXing();

        if (!codeReader) {
            const hints = new Map();

            hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
                ZXing.BarcodeFormat.DATA_MATRIX
            ]);
            hints.set(ZXing.DecodeHintType.TRY_HARDER, true);

            codeReader = new ZXing.BrowserMultiFormatReader(hints);
        }

        const onResult = (result, err) => {
            if (result && !isBarcodeDetected) {
                isBarcodeDetected = true;

                console.log("Barcode detected:", result.text, result.format);

                window.stopBarcodeScanner();

                dotnetRef.invokeMethodAsync("BarcodeDetected", result.text);
                return;
            }

            // Normal per-frame "nothing found" errors are ignored.
            if (
                err &&
                !/not.*able to detect|no multiformat|notfoundexception/i.test(
                    `${err.name ?? ""} ${err.message ?? ""}`
                )
            ) {
                console.error("Scanner error:", err);
            }
        };

        // ZXing attaches the stream to the <video>, plays it and decodes frames.
        if (typeof codeReader.decodeFromStream === "function") {
            scannerControls = await codeReader.decodeFromStream(
                cameraStream,
                video,
                onResult
            );
        } else if (typeof codeReader.decodeFromVideoElement === "function") {
            video.srcObject = cameraStream;
            await video.play();
            scannerControls = await codeReader.decodeFromVideoElement(video, onResult);
        } else {
            throw new Error("ZXing decode methods are unavailable in this library version.");
        }

        // Diagnostics (check in Safari Web Inspector if still blank).
        console.log(
            "Video size:",
            video.videoWidth,
            video.videoHeight,
            video.getBoundingClientRect()
        );

        if (video.srcObject !== cameraStream) {
            video.srcObject = cameraStream;
        }

        await video.play().catch(e => console.warn("play() failed:", e));

        startCanvasPreview(video);

        setTimeout(() => {
            console.log("paused:", video.paused,
                "readyState:", video.readyState,
                "currentTime:", video.currentTime,
                "hasStream:", !!video.srcObject,
                "tracks:", video.srcObject?.getVideoTracks().map(t => t.readyState + "/" + t.muted));
        }, 1000);

    } catch (error) {
        console.error("Barcode scanner error:", error);

        window.stopBarcodeScanner();

        await dotnetRef.invokeMethodAsync(
            "OnScannerError",
            `${error.name ?? "Error"}: ${error.message ?? String(error)}`
        );
    }
};

window.stopBarcodeScanner = function () {
    if (scannerControls) {
        try {
            scannerControls.stop();
        } catch { /* already stopped */
        }
        scannerControls = null;
    }

    if (cameraStream) {
        cameraStream.getTracks().forEach(track => track.stop());
        cameraStream = null;
    }

    const video = document.getElementById("barcode-video");
    if (video) {
        video.pause();
        video.srcObject = null;
    }

    const container = document.getElementById("scanner-container");
    if (container) {
        container.classList.remove("active");
    }

    if (drawHandle) {
        cancelAnimationFrame(drawHandle);
        drawHandle = null;
    }
    isBarcodeDetected = false;
};
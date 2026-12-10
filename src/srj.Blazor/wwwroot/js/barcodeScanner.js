let scriptLoadingPromise = null;
let cameraStream = null;
let scanTimer = null;
let drawHandle = null;
let scanActive = false;
let scanSession = 0;
let torchEnabled = false;
let torchSupported = false;

// Cached engine state
let zxingReader = null;
let nativeDetector = null;
let nativeChecked = false;
const roiCanvas = document.createElement("canvas");
const roiCtx = roiCanvas.getContext("2d", { willReadFrequently: true });

const SCAN_INTERVAL_MS = 50;   // pause between ZXing attempts
const ROI_RATIO = 0.6;         // centre crop (fraction of the shorter side)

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

function startCanvasPreview(video) {
    const canvas = document.getElementById("barcode-canvas");
    if (!canvas) return;
    const ctx = canvas.getContext("2d");
    let last = 0;

    const draw = (now) => {
        if (!scanActive) { drawHandle = null; return; }

        if (now - last >= 33 && video.videoWidth > 0) {
            last = now;
            if (canvas.width !== video.videoWidth) {
                canvas.width = video.videoWidth;
                canvas.height = video.videoHeight;
            }
            ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
        }
        drawHandle = requestAnimationFrame(draw);
    };
    drawHandle = requestAnimationFrame(draw);
}

// Native BarcodeDetector (Chrome/Android) is much faster than ZXing-JS.
async function getNativeDetector() {
    if (nativeChecked) return nativeDetector;
    nativeChecked = true;

    try {
        if ("BarcodeDetector" in window) {
            const formats = await BarcodeDetector.getSupportedFormats();
            if (formats.includes("data_matrix")) {
                nativeDetector = new BarcodeDetector({ formats: ["data_matrix"] });
            }
        }
    } catch {
        nativeDetector = null;
    }

    return nativeDetector;
}

function getZXingReader() {
    if (!zxingReader) {
        const hints = new Map();
        hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [ZXing.BarcodeFormat.DATA_MATRIX]);
        hints.set(ZXing.DecodeHintType.TRY_HARDER, true);

        zxingReader = new ZXing.MultiFormatReader();
        zxingReader.setHints(hints);
    }
    return zxingReader;
}

function onFound(text, session, dotnetRef) {
    if (!scanActive || session !== scanSession) return;

    scanActive = false;
    console.log("Barcode detected:", text);
    window.stopBarcodeScanner();
    dotnetRef.invokeMethodAsync("BarcodeDetected", text);
}

function isCurrent(session) {
    return scanActive && session === scanSession;
}

// ---- Engine 1: native BarcodeDetector -------------------------------------
function startNativeLoop(video, detector, session, dotnetRef) {
    const tick = async () => {
        if (!isCurrent(session)) return;

        try {
            if (video.readyState >= 2) {
                const codes = await detector.detect(video);
                if (codes.length) {
                    onFound(codes[0].rawValue, session, dotnetRef);
                    return;
                }
            }
        } catch { /* ignore frame errors */ }

        if (isCurrent(session)) {
            scanTimer = setTimeout(tick, SCAN_INTERVAL_MS);
        }
    };
    tick();
}

// ---- Engine 2: ZXing on a cropped centre region ---------------------------
function startZXingLoop(video, session, dotnetRef) {
    const reader = getZXingReader();

    const tick = () => {
        if (!isCurrent(session)) return;

        if (video.readyState >= 2 && video.videoWidth > 0) {
            const side = Math.floor(Math.min(video.videoWidth, video.videoHeight) * ROI_RATIO);
            const sx = Math.floor((video.videoWidth - side) / 2);
            const sy = Math.floor((video.videoHeight - side) / 2);

            if (roiCanvas.width !== side) {
                roiCanvas.width = side;
                roiCanvas.height = side;
            }
            roiCtx.drawImage(video, sx, sy, side, side, 0, 0, side, side);

            try {
                const source = new ZXing.HTMLCanvasElementLuminanceSource(roiCanvas);
                const bitmap = new ZXing.BinaryBitmap(new ZXing.HybridBinarizer(source));
                const result = reader.decode(bitmap);
                onFound(result.getText(), session, dotnetRef);
                return;
            } catch (err) {
                // NotFoundException / ChecksumException / FormatException = no code in this frame
                if (err && err.name && !/NotFound|Checksum|Format/i.test(err.name)) {
                    console.error("Scanner error:", err);
                }
            }
        }

        if (isCurrent(session)) {
            scanTimer = setTimeout(tick, SCAN_INTERVAL_MS);
        }
    };
    tick();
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

        // Stop any previous session, then start a new one.
        window.stopBarcodeScanner();
        const session = ++scanSession;
        scanActive = true;

        container.classList.add("active");
        // Let the container become visible before attaching the stream (iOS won't render a hidden video).
        await new Promise(requestAnimationFrame);
        await new Promise(requestAnimationFrame);

        // Start loading the decoder + checking native support in parallel with the camera.
        const zxingReady = loadZXing();
        const detectorReady = getNativeDetector();
        zxingReady.catch(() => { }); // surfaced below if actually needed

        video.muted = true;
        video.autoplay = true;
        video.playsInline = true;
        video.setAttribute("muted", "");
        video.setAttribute("autoplay", "");
        video.setAttribute("playsinline", "true");
        video.setAttribute("webkit-playsinline", "true");

        const stream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: {
                facingMode: { ideal: "environment" },
                width: { ideal: 1280 },
                height: { ideal: 720 },
                frameRate: { ideal: 30, max: 30 }
            }
        });

        // User closed the scanner while permission/stream was pending.
        if (!isCurrent(session)) {
            stream.getTracks().forEach(t => t.stop());
            return;
        }

        cameraStream = stream;

        // Show the preview immediately.
        video.srcObject = stream;
        video.playsInline = true;
        await video.play().catch(e => console.warn("play() failed:", e));
        if (video.paused) {
            // iOS sometimes needs a second attempt once metadata is ready.
            if (video.readyState < 1) {
                await new Promise(r => video.addEventListener("loadedmetadata", r, { once: true }));
            }
            await video.play().catch(e => console.warn("play() retry failed:", e));
        }

        // iOS: the <video> itself may not render, so mirror frames to the canvas (as before).
        startCanvasPreview(video);

        // Apply focus/zoom right away, before any other awaited work.
        await configureCamera(stream);

        if (!isCurrent(session)) return;

        const detector = await detectorReady;
        if (!isCurrent(session)) return;

        if (detector) {
            startNativeLoop(video, detector, session, dotnetRef);
            return;
        }

        await zxingReady;
        if (!isCurrent(session)) return;

        startZXingLoop(video, session, dotnetRef);
    } catch (error) {
        console.error("Barcode scanner error:", error);

        window.stopBarcodeScanner();

        await dotnetRef.invokeMethodAsync(
            "OnScannerError",
            `${error.name ?? "Error"}: ${error.message ?? String(error)}`
        );
    }
};

async function configureCamera(stream) {
    const track = stream.getVideoTracks()[0];

    if (!track) return;

    try {
        const capabilities = track.getCapabilities();
        const constraints = {};

        // Continuous autofocus
        if (capabilities.focusMode?.includes("continuous")) {
            constraints.focusMode = "continuous";
        }

        // Continuous exposure
        if (capabilities.exposureMode?.includes("continuous")) {
            constraints.exposureMode = "continuous";
        }

        // Continuous white balance
        if (capabilities.whiteBalanceMode?.includes("continuous")) {
            constraints.whiteBalanceMode = "continuous";
        }

        // Moderate zoom: lets users hold the phone at a comfortable focus distance.
        if (capabilities.zoom) {
            const minZoom = capabilities.zoom.min ?? 1;
            const maxZoom = capabilities.zoom.max ?? 1;
            const targetZoom = Math.min(1.5, maxZoom);

            if (targetZoom >= minZoom) {
                constraints.zoom = targetZoom;
            }
        }

        torchSupported = !!capabilities.torch;
        torchEnabled = false;

        updateTorchButton();

        if (Object.keys(constraints).length > 0) {
            await track.applyConstraints({
                advanced: [constraints]
            });
        }

        console.log("Camera configured:", track.getSettings());

    } catch (error) {
        torchSupported = false;
        torchEnabled = false;

        updateTorchButton();

        console.warn("Could not configure camera:", error);
    }
}

window.toggleScannerTorch = async function () {
    if (!cameraStream || !torchSupported) return;

    const button = document.getElementById("torch-toggle");
    const track = cameraStream.getVideoTracks()[0];

    if (!track || button?.disabled) return;

    if (button) button.disabled = true;

    try {
        const newState = !torchEnabled;

        await track.applyConstraints({
            advanced: [{ torch: newState }]
        });

        torchEnabled = newState;
        updateTorchButton();

    } catch (error) {
        console.error("Unable to toggle torch:", error);
    } finally {
        if (button) button.disabled = !torchSupported;
    }
};

function updateTorchButton() {
    const button = document.getElementById("torch-toggle");

    if (!button) return;

    button.disabled = !torchSupported;
    button.classList.toggle("active", torchEnabled);

    button.innerHTML = torchEnabled
        ? '<i class="bi bi-lightning-charge-fill"></i><span>Torch On</span>'
        : '<i class="bi bi-lightning-charge"></i><span>Torch Off</span>';
}

window.stopBarcodeScanner = function () {
    scanActive = false;

    if (scanTimer) {
        clearTimeout(scanTimer);
        scanTimer = null;
    }

    if (drawHandle) {
        cancelAnimationFrame(drawHandle);
        drawHandle = null;
    }

    if (cameraStream) {
        cameraStream.getTracks().forEach(track => track.stop());
        cameraStream = null;
    }

    torchEnabled = false;
    torchSupported = false;
    updateTorchButton();

    const video = document.getElementById("barcode-video");
    if (video) {
        video.pause();
        video.srcObject = null;
    }

    const container = document.getElementById("scanner-container");
    if (container) {
        container.classList.remove("active");
    }
    attachTorchToggleButton();
};

function attachTorchToggleButton() {
    const button = document.getElementById("torch-toggle");

    if (!button || button.dataset.torchAttached === "true") {
        return;
    }

    button.dataset.torchAttached = "true";

    button.addEventListener("click", function () {
        window.toggleScannerTorch();
    });
}

// Warm up: cache the ZXing script and check native support before the first scan.
loadZXing().catch(() => { });
getNativeDetector();
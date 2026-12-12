// ======================================================================
// Data Matrix scanner - optimised for speed and reliability
//  - Android/Chrome: native BarcodeDetector (hardware accelerated)
//  - iOS/others:     own ZXing loop on a centre crop (more pixels per
//                    module), alternating normal / inverted / full frame
//  - Pre-warms the decoder, tap-to-refocus, vibration on success
// ======================================================================

// ---- Tunables ---------------------------------------------------------
const ZOOM_LEVEL = 1.5;          // 1 = none. Raise only if tags are scanned from far away
const VIDEO_WIDTH = 1920;        // requested camera resolution (more pixels = better small-code reads)
const VIDEO_HEIGHT = 1080;
const CROP_RATIO = 0.7;          // centre area decoded by ZXing (match the viewfinder box)
const MAX_DECODE_PX = 800;       // max canvas size handed to ZXing
const DECODE_INTERVAL_MS = 40;   // min gap between ZXing attempts
const USE_TRY_HARDER = true;     // fine now that we decode a small crop
const ZXING_SCAN_DELAY_MS = 30;  // only used by the decodeFromStream fallback

// ---- State ------------------------------------------------------------
let codeReader = null;
let coreDecoder = null;
let scriptLoadingPromise = null;
let nativeSupportPromise = null;
let nativeDetector = null;
let cameraStream = null;
let scannerControls = null;
let loopHandle = null;
let scanActive = false;
let scanSession = 0;
let torchEnabled = false;
let torchSupported = false;
let focusSingleShot = false;
let camState = {};
let previewHandle = null;

// ---- Loading / capability checks ---------------------------------------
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

function nativeSupported() {
    if (!nativeSupportPromise) {
        nativeSupportPromise = (async () => {
            try {
                if (!("BarcodeDetector" in window)) return false;
                const formats = await BarcodeDetector.getSupportedFormats();
                return formats.includes("data_matrix");
            } catch {
                return false;
            }
        })();
    }
    return nativeSupportPromise;
}

// ---- Native BarcodeDetector loop (fast path) ---------------------------
function startNativeLoop(video, session, onFound) {
    if (!nativeDetector) {
        nativeDetector = new BarcodeDetector({formats: ["data_matrix"]});
    }

    const tick = async () => {
        if (!scanActive || session !== scanSession) {
            loopHandle = null;
            return;
        }

        if (video.readyState >= 2) {
            try {
                const codes = await nativeDetector.detect(video);
                if (codes.length && codes[0].rawValue) {
                    loopHandle = null;
                    onFound(codes[0].rawValue, "DATA_MATRIX (native)");
                    return;
                }
            } catch { /* ignore per-frame errors */
            }
        }

        loopHandle = requestAnimationFrame(tick);
    };

    tick();
}

// ---- ZXing core decoder + own loop (iOS / fallback) --------------------
function createCoreDecoder() {
    if (coreDecoder) return coreDecoder;

    const Z = window.ZXing;
    if (!Z || !Z.MultiFormatReader || !Z.HTMLCanvasElementLuminanceSource ||
        !Z.HybridBinarizer || !Z.BinaryBitmap) {
        return null;
    }

    const hints = new Map();
    hints.set(Z.DecodeHintType.POSSIBLE_FORMATS, [Z.BarcodeFormat.DATA_MATRIX]);
    if (USE_TRY_HARDER) {
        hints.set(Z.DecodeHintType.TRY_HARDER, true);
    }

    const reader = new Z.MultiFormatReader();
    reader.setHints(hints);

    coreDecoder = (canvas, invert) => {
        try {
            let source = new Z.HTMLCanvasElementLuminanceSource(canvas);
            if (invert) source = source.invert();
            const bitmap = new Z.BinaryBitmap(new Z.HybridBinarizer(source));
            return reader.decodeWithState(bitmap).getText();
        } catch {
            return null; // NotFoundException etc.
        }
    };

    return coreDecoder;
}

function drawRegion(video, canvas, ctx, full) {
    const vw = video.videoWidth;
    const vh = video.videoHeight;
    let sx = 0, sy = 0, sw = vw, sh = vh;

    if (!full) {
        const side = Math.floor(Math.min(vw, vh) * CROP_RATIO);
        sx = (vw - side) >> 1;
        sy = (vh - side) >> 1;
        sw = sh = side;
    }

    const scale = Math.min(1, MAX_DECODE_PX / Math.max(sw, sh));
    const w = Math.max(1, Math.round(sw * scale));
    const h = Math.max(1, Math.round(sh * scale));

    if (canvas.width !== w) canvas.width = w;
    if (canvas.height !== h) canvas.height = h;

    ctx.drawImage(video, sx, sy, sw, sh, 0, 0, w, h);
}

function startZXingLoop(video, session, onFound) {
    const decode = createCoreDecoder();
    if (!decode) return false;

    const canvas = document.createElement("canvas");
    const ctx = canvas.getContext("2d", {willReadFrequently: true});
    const modes = ["crop", "crop", "invert", "full"];
    let attempt = 0;
    let last = 0;

    const tick = (now) => {
        if (!scanActive || session !== scanSession) {
            loopHandle = null;
            return;
        }

        if (now - last >= DECODE_INTERVAL_MS && video.readyState >= 2 && video.videoWidth > 0) {
            last = now;
            const mode = modes[attempt++ % modes.length];

            drawRegion(video, canvas, ctx, mode === "full");
            const text = decode(canvas, mode === "invert");

            if (text) {
                loopHandle = null;
                onFound(text, "DATA_MATRIX (zxing)");
                return;
            }
        }

        loopHandle = requestAnimationFrame(tick);
    };

    loopHandle = requestAnimationFrame(tick);
    return true;
}

// ---- UI helpers --------------------------------------------------------
// The <video> is always shown directly (no per-frame canvas copy for preview).
function showVideoDirectly(show) {
    const video = document.getElementById("barcode-video");
    const canvas = document.getElementById("barcode-canvas");

    if (show) {
        if (video) {
            video.style.display = "block";
            video.style.visibility = "visible";
            video.style.opacity = "1";
        }
        if (canvas) canvas.style.display = "none";
    } else {
        if (video) {
            video.style.display = "";
            video.style.visibility = "";
            video.style.opacity = "";
        }
        if (canvas) canvas.style.display = "";
    }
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

    // Pre-warm so the first scan doesn't wait for script load / feature checks.
    nativeSupported().then(native => {
        if (!native) loadZXing().then(createCoreDecoder).catch(() => { });
    });
};

// ---- Camera control ----------------------------------------------------
async function applyCam(patch) {
    const track = cameraStream?.getVideoTracks()[0];
    if (!track) return;

    Object.assign(camState, patch);

    // applyConstraints replaces the previous advanced set, so always send the full state
    // (otherwise e.g. refocusing could switch the torch off).
    await track.applyConstraints({advanced: [{...camState}]});
}

async function configureCamera(stream) {
    const track = stream.getVideoTracks()[0];

    if (!track) return;

    camState = {};

    try {
        const capabilities = track.getCapabilities();

        // Continuous autofocus / exposure.
        if (capabilities.focusMode?.includes("continuous")) {
            camState.focusMode = "continuous";
        }
        focusSingleShot = !!capabilities.focusMode?.includes("single-shot");

        if (capabilities.exposureMode?.includes("continuous")) {
            camState.exposureMode = "continuous";
        }

        // Zoom (clamped to the device's range).
        if (capabilities.zoom) {
            const minZoom = capabilities.zoom.min ?? 1;
            const maxZoom = capabilities.zoom.max ?? 1;

            camState.zoom = Math.min(Math.max(ZOOM_LEVEL, minZoom), maxZoom);
        }

        torchSupported = !!capabilities.torch;
        torchEnabled = false;

        updateTorchButton();

        if (Object.keys(camState).length > 0) {
            await track.applyConstraints({advanced: [{...camState}]});
        }

        console.log("Camera configured:", track.getSettings());

    } catch (error) {
        torchSupported = false;
        torchEnabled = false;
        updateTorchButton();

        console.warn("Could not configure camera:", error);
    }
}

// Tap the camera box to force a refocus.
async function refocus() {
    if (!cameraStream || !focusSingleShot) return;

    const stream = cameraStream;

    try {
        await applyCam({focusMode: "single-shot"});

        setTimeout(() => {
            if (cameraStream === stream) {
                applyCam({focusMode: "continuous"}).catch(() => { });
            }
        }, 900);
    } catch { /* not supported on this device */
    }
}

function attachContainerTap(container) {
    if (container.dataset.tapAttached === "true") return;
    container.dataset.tapAttached = "true";

    container.addEventListener("click", function (e) {
        if (e.target.closest("button")) return;
        refocus();
    });
}

function startCanvasPreview(video, session) {
    const canvas = document.getElementById("barcode-canvas");
    if (!canvas) return;
    const ctx = canvas.getContext("2d");
    let n = 0;

    const draw = () => {
        if (!scanActive || session !== scanSession) {
            previewHandle = null;
            return;
        }

        if ((n++ & 1) === 0 && video.videoWidth > 0) {
            const scale = Math.min(1, 640 / video.videoWidth);
            const w = Math.round(video.videoWidth * scale);
            const h = Math.round(video.videoHeight * scale);
            if (canvas.width !== w) {
                canvas.width = w;
                canvas.height = h;
            }
            ctx.drawImage(video, 0, 0, w, h);
        }

        previewHandle = requestAnimationFrame(draw);
    };

    draw();
}

// ---- Start / stop ------------------------------------------------------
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
        attachContainerTap(container);
        await new Promise(requestAnimationFrame);

        video.muted = true;
        video.autoplay = true;
        video.playsInline = true;
        video.setAttribute("muted", "");
        video.setAttribute("autoplay", "");
        video.setAttribute("playsinline", "true");
        video.setAttribute("webkit-playsinline", "true");

        // Run capability check + library load in parallel with the camera permission prompt.
        const nativePromise = nativeSupported();
        const zxingPromise = nativePromise.then(native => native ? null : loadZXing()).catch(() => null);

        const stream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: {
                facingMode: {ideal: "environment"},
                width: {ideal: VIDEO_WIDTH},
                height: {ideal: VIDEO_HEIGHT}
            }
        });

        // User closed the scanner while permission/stream was pending.
        if (!scanActive || session !== scanSession) {
            stream.getTracks().forEach(t => t.stop());
            return;
        }

        cameraStream = stream;

        await configureCamera(cameraStream);

        if (!scanActive || session !== scanSession) {
            return;
        }

        // Shared "found" handler for every path.
        const onFound = (text, format) => {
            if (!scanActive || session !== scanSession) return;

            // Close the gate first so nothing else can fire.
            scanActive = false;

            console.log("Barcode detected:", text, format ?? "");

            try {
                navigator.vibrate?.(60);
            } catch { /* not supported */
            }

            window.stopBarcodeScanner();

            dotnetRef.invokeMethodAsync("BarcodeDetected", text);
        };

        const useNative = await nativePromise;

        // Native path shows the <video>; iOS/ZXing path shows the canvas preview.
        showVideoDirectly(useNative);
        video.srcObject = cameraStream;
        await video.play().catch(e => console.warn("play() failed:", e));

        if (!scanActive || session !== scanSession) return;

        // ---- Path 1: native BarcodeDetector ----
        if (useNative) {
            startNativeLoop(video, session, onFound);
            return;
        }

        // ---- Path 2: own ZXing loop on a centre crop ----
        await zxingPromise;
        await loadZXing();

        if (!scanActive || session !== scanSession) return;

        startCanvasPreview(video, session);

        if (startZXingLoop(video, session, onFound)) {
            return;
        }

        // ---- Path 3: fallback to decodeFromStream (if core classes aren't exposed) ----
        if (!codeReader) {
            const hints = new Map();
            hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
                ZXing.BarcodeFormat.DATA_MATRIX
            ]);
            if (USE_TRY_HARDER) {
                hints.set(ZXing.DecodeHintType.TRY_HARDER, true);
            }

            // Old 0.0.x builds take a number instead: new ZXing.BrowserMultiFormatReader(hints, ZXING_SCAN_DELAY_MS)
            codeReader = new ZXing.BrowserMultiFormatReader(hints, {
                delayBetweenScanAttempts: ZXING_SCAN_DELAY_MS,
                delayBetweenScanSuccess: 500
            });
        }

        const onResult = (result, err, controls) => {
            if (!scanActive || session !== scanSession) {
                try {
                    controls?.stop();
                } catch { /* already stopped */
                }
                return;
            }

            if (result) {
                try {
                    controls?.stop();
                } catch { /* already stopped */
                }

                onFound(result.text, result.format);
                return;
            }

            if (
                err &&
                !/not.*able to detect|no multiformat|notfoundexception/i.test(
                    `${err.name ?? ""} ${err.message ?? ""}`
                )
            ) {
                console.error("Scanner error:", err);
            }
        };

        const controls = await codeReader.decodeFromStream(cameraStream, video, onResult);

        if (!scanActive || session !== scanSession) {
            try {
                controls?.stop();
            } catch { /* already stopped */
            }
            return;
        }

        scannerControls = controls;
    } catch (error) {
        console.error("Barcode scanner error:", error);

        window.stopBarcodeScanner();

        await dotnetRef.invokeMethodAsync(
            "OnScannerError",
            `${error.name ?? "Error"}: ${error.message ?? String(error)}`
        );
    }
};

window.toggleScannerTorch = async function () {
    if (!cameraStream || !torchSupported) return;

    const button = document.getElementById("torch-toggle");

    if (button?.disabled) return;

    if (button) button.disabled = true;

    try {
        const newState = !torchEnabled;

        await applyCam({torch: newState});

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

    if (loopHandle) {
        cancelAnimationFrame(loopHandle);
        loopHandle = null;
    }

    if (previewHandle) {
        cancelAnimationFrame(previewHandle);
        previewHandle = null;
    }

    if (scannerControls) {
        try {
            scannerControls.stop();
        } catch { }
        scannerControls = null;
    }

    if (cameraStream) {
        cameraStream.getTracks().forEach(track => track.stop());
        cameraStream = null;
    }

    camState = {};
    focusSingleShot = false;
    torchEnabled = false;
    torchSupported = false;
    updateTorchButton();

    const video = document.getElementById("barcode-video");
    if (video) {
        video.pause();
        video.srcObject = null;
    }

    showVideoDirectly(false);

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
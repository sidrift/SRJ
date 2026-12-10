let codeReader = null;
let scriptLoadingPromise = null;
let cameraStream = null;
let scannerControls = null;
let drawHandle = null;
let scanActive = false;   
let scanSession = 0; 
let torchEnabled = false;
let torchSupported = false;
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

    const draw = () => {
        if (!scanActive) {
            drawHandle = null;
            return;
        }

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
        await new Promise(requestAnimationFrame);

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
                width: { ideal: 1920 },
                height: { ideal: 1080 },
                frameRate: { ideal: 30, max: 30 }
            }
        });

        // User closed the scanner while permission/stream was pending.
        if (!scanActive || session !== scanSession) {
            stream.getTracks().forEach(t => t.stop());
            return;
        }

        cameraStream = stream;

        // Configure zoom and autofocus.
        await configureCamera(cameraStream);

        await loadZXing();

        if (!scanActive || session !== scanSession) {
            return;
        }

        if (!codeReader) {
            const hints = new Map();
            hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [
                ZXing.BarcodeFormat.DATA_MATRIX
            ]);
            hints.set(ZXing.DecodeHintType.TRY_HARDER, true);

            codeReader = new ZXing.BrowserMultiFormatReader(hints);
        }

        const onResult = (result, err, controls) => {
            // Ignore anything from a stopped or older session.
            if (!scanActive || session !== scanSession) {
                try {
                    controls?.stop();
                } catch { /* already stopped */
                }
                return;
            }

            if (result) {
                // Close the gate first so no further callback can get through.
                scanActive = false;

                console.log("Barcode detected:", result.text, result.format);

                // Stop the decode loop using the controls ZXing gives us.
                try {
                    controls?.stop();
                } catch { /* already stopped */
                }

                window.stopBarcodeScanner();

                dotnetRef.invokeMethodAsync("BarcodeDetected", result.text);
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

        // A barcode was found (or the scanner closed) before this await returned.
        if (!scanActive || session !== scanSession) {
            try {
                controls?.stop();
            } catch { /* already stopped */
            }
            return;
        }

        scannerControls = controls;

        await video.play().catch(e => console.warn("play() failed:", e));

       // startCanvasPreview(video);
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

        if (capabilities.zoom) {
            const minZoom = capabilities.zoom.min ?? 1;
            const maxZoom = capabilities.zoom.max ?? 1;

            const targetZoom = Math.min(2, maxZoom);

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

    // if (drawHandle) {
    //     cancelAnimationFrame(drawHandle);
    //     drawHandle = null;
    // }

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
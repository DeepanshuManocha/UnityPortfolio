const page = document.querySelector("#unity-page");
const container = document.querySelector("#unity-container");
const canvas = document.querySelector("#unity-canvas");
const loadingEl = document.querySelector("#loading");
const loadingFill = document.querySelector("#loadingFill");
const loadingTip = document.querySelector("#loadingTip");
const fullscreenBtn = document.querySelector("#fullscreen-btn");

let myGameInstance = null;

const buildUrl = "Build";
const config = {
  dataUrl: buildUrl + "/{{{ DATA_FILENAME }}}",
  frameworkUrl: buildUrl + "/{{{ FRAMEWORK_FILENAME }}}",
  codeUrl: buildUrl + "/{{{ CODE_FILENAME }}}",
  streamingAssetsUrl: "StreamingAssets",
  companyName: "{{{ COMPANY_NAME }}}",
  productName: "{{{ PRODUCT_NAME }}}",
  productVersion: "{{{ PRODUCT_VERSION }}}",
  matchWebGLToCanvasSize: true,
};

// Keep the Unity render surface at the authored aspect ratio. The fullscreen
// element is the surrounding black page, so Safari never stretches the canvas.
function resizeCanvasDisplay() {
  const w = container.clientWidth;
  const h = container.clientHeight;
  if (!w || !h) return;
  const scale = Math.min(w / 16, h / 9);
  canvas.style.width = `${16 * scale}px`;
  canvas.style.height = `${9 * scale}px`;
}

function isFullscreen() {
  return (document.fullscreenElement || document.webkitFullscreenElement) === page;
}

function updateFullscreen() {
  const active = isFullscreen();
  fullscreenBtn.setAttribute("aria-label", active ? "Exit fullscreen" : "Enter fullscreen");
  fullscreenBtn.textContent = active ? "×" : "⛶";
  resizeCanvasDisplay();
  requestAnimationFrame(resizeCanvasDisplay);
}

// Unity reports ~0-0.9 while downloading and the rest while starting up.
function setProgress(progress) {
  loadingFill.style.width = `${Math.round(progress * 100)}%`;
  if (progress >= 0.9) {
    loadingTip.textContent = "Setting up the room…";
  }
}

function revealExperience() {
  requestAnimationFrame(() => {
    canvas.classList.add("loaded");
  });

  setTimeout(() => {
    loadingEl.classList.add("done");
  }, 250);

  setTimeout(() => {
    fullscreenBtn.classList.add("show");
  }, 900);
}

fullscreenBtn.addEventListener("click", async () => {
  if (!myGameInstance) return;
  try {
    if (isFullscreen()) {
      const exit = document.exitFullscreen || document.webkitExitFullscreen;
      await exit.call(document);
    } else {
      const enter = page.requestFullscreen || page.webkitRequestFullscreen;
      if (enter) await enter.call(page);
      else myGameInstance.SetFullscreen(1); // Preserve Unity's fallback on older phones.
    }
  } catch (error) {
    console.warn("Fullscreen unavailable", error);
  }
  updateFullscreen();
});

resizeCanvasDisplay();
window.addEventListener("resize", resizeCanvasDisplay);
document.addEventListener("fullscreenchange", updateFullscreen);
document.addEventListener("webkitfullscreenchange", updateFullscreen);
if (window.ResizeObserver) new ResizeObserver(resizeCanvasDisplay).observe(container);

createUnityInstance(canvas, config, setProgress)
  .then((instance) => {
    myGameInstance = instance;
    resizeCanvasDisplay();
    setProgress(1);

    setTimeout(revealExperience, 250);
  })
  .catch((message) => {
    console.error("Unity failed to load:", message);
    loadingTip.textContent = "Something went wrong loading the room — please refresh.";
    loadingTip.classList.add("error");
  });

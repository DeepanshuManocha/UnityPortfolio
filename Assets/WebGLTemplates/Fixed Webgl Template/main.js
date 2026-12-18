const page = document.querySelector("#unity-page");
const container = document.querySelector("#unity-container");
const canvas = document.querySelector("#unity-canvas");
const loadingEl = document.querySelector("#loading");
const loadingFill = document.querySelector("#loadingFill");
const loadingTip = document.querySelector("#loadingTip");
const fullscreenBtn = document.querySelector("#fullscreen-btn");
const roomNav = document.querySelector("#room-nav");
const previousBtn = document.querySelector("#room-previous");
const nextBtn = document.querySelector("#room-next");
const roomPosition = document.querySelector("#room-position");

// iPadOS can report a desktop pointer when a trackpad is connected.
if (navigator.maxTouchPoints > 0 || window.matchMedia("(any-pointer: coarse)").matches) {
  page.dataset.touch = "";
}

let myGameInstance = null;
let navigationTarget = null;

const buildUrl = "Build";
const config = {
  dataUrl: buildUrl + "/{{{ DATA_FILENAME }}}",
  frameworkUrl: buildUrl + "/{{{ FRAMEWORK_FILENAME }}}",
  codeUrl: buildUrl + "/{{{ CODE_FILENAME }}}",
  streamingAssetsUrl: "StreamingAssets",
  autoSyncPersistentDataPath: true,
  companyName: "{{{ COMPANY_NAME }}}",
  productName: "{{{ PRODUCT_NAME }}}",
  productVersion: "{{{ PRODUCT_VERSION }}}",
  matchWebGLToCanvasSize: true,
};

// Keep the Unity render surface at the authored aspect ratio. The fullscreen
// element is the surrounding page, so Safari never stretches the canvas.
function resizeCanvasDisplay() {
  const w = container.clientWidth;
  const h = container.clientHeight;
  if (!w || !h) return;
  const scale = Math.min(w / 16, h / 9);
  canvas.style.width = `${16 * scale}px`;
  canvas.style.height = `${9 * scale}px`;

  // Only use the margins left over after centering the full scene. Keep the
  // 48px side targets or the 44px bottom row clear of the fullscreen button.
  const sideGap = (w - 16 * scale) / 2;
  const bottomGap = (h - 9 * scale) / 2;
  const split = sideGap >= 52 && h >= 160;
  const row = bottomGap >= 50 && (w >= 390 || (w >= 280 && bottomGap >= 110));
  roomNav.hidden = !navigationTarget || !(split || row);
  if (roomNav.hidden) {
    delete page.dataset.navigation;
    return;
  }
  page.dataset.navigation = split ? "split" : "row";
  roomNav.style.top = split ? "50%" : `${h - bottomGap + Math.min(36, bottomGap / 2)}px`;
  roomNav.style.width = split ? `${w - sideGap + 48}px` : "";
}

// Unity sends state on lock, unlock and modal changes, including navigation
// initiated inside the canvas. Keep its size stable while a project is open.
window.updatePortfolioNavigation = (target, index, count, canGoBack, locked, hidden, hasSwiped) => {
  // Unity sends this callback on touch devices even when the buttons are hidden.
  page.dataset.touch = "";
  const activeTarget = !hidden && count > 1 ? target : null;
  const changed = navigationTarget !== activeTarget;
  navigationTarget = activeTarget;
  roomNav.dataset.swiped = String(hasSwiped);
  previousBtn.disabled = locked || !canGoBack;
  nextBtn.disabled = locked;
  const home = index === count - 1;
  nextBtn.querySelector("span").textContent = home ? "Home" : "Next";
  nextBtn.setAttribute("aria-label", home ? "Back to the room" : "Next view");
  const position = `${index + 1} / ${count}`;
  if (roomPosition.textContent !== position) roomPosition.textContent = position;
  if (changed) resizeCanvasDisplay();
};

function navigateRoom(direction) {
  if (!myGameInstance || roomNav.hidden || !navigationTarget) return;
  myGameInstance.SendMessage(navigationTarget, "NavigateRoom", direction);
}

previousBtn.addEventListener("click", () => navigateRoom(-1));
nextBtn.addEventListener("click", () => navigateRoom(1));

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
  if (progress >= 0.9 && loadingTip.textContent !== "Setting up the room…") {
    loadingTip.textContent = "Setting up the room…";
  }
}

// The first clean frame can arrive on either side of createUnityInstance resolving.
let roomReady = false;
let revealScheduled = false;
let revealFallback;
window.portfolioRoomReady = () => {
  roomReady = true;
  if (myGameInstance) revealExperience();
};

function revealExperience() {
  if (revealScheduled) return;
  revealScheduled = true;
  clearTimeout(revealFallback);
  requestAnimationFrame(() => {
    canvas.classList.add("loaded");
    loadingEl.classList.add("done");
    fullscreenBtn.disabled = false;
    const link = document.querySelector(".portfolio-link");
    link.querySelector("span").textContent = "Text portfolio";
    link.setAttribute("aria-label", "Text portfolio");
    link.title = "Text portfolio";
    fullscreenBtn.classList.add("show");
  });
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

    if (roomReady) revealExperience();
    // Scenes without the room component must still open.
    else revealFallback = setTimeout(revealExperience, 5000);
  })
  .catch((message) => {
    console.error("Unity failed to load:", message);
    loadingTip.textContent = "Something went wrong loading the room — please refresh.";
    loadingTip.classList.add("error");
  });

mergeInto(LibraryManager.library, {
    PortfolioSetTextLinkHidden: function (hidden) {
        var link = document.querySelector('.portfolio-link');
        if (link) link.style.display = hidden ? 'none' : '';
    },

    PortfolioRoomReady: function () {
        if (window.portfolioRoomReady) window.portfolioRoomReady();
    },

    // Unity can process pointer-down a frame later. Keep one physical gesture and
    // match it to the control Unity hit, even if a fast tap has already ended.
    $PortfolioLinks: {
        press: null,
        installed: false,
        cancel: function () { PortfolioLinks.press = null; },
        open: function (link) {
            if (link.mode === 2) {
                var anchor = document.createElement('a');
                anchor.href = link.url;
                anchor.download = link.fileName;
                document.body.appendChild(anchor);
                anchor.click();
                anchor.remove();
            } else if (link.mode === 1) {
                window.location.href = link.url;
            } else {
                window.open(link.url, '_blank', 'noopener');
            }
        },
        inside: function (p, x, y) {
            var link = p.link;
            return !link || (x >= link.left && x <= link.right && y >= link.top && y <= link.bottom);
        },
        finish: function (p) {
            if (!p.link || !p.released) return;
            PortfolioLinks.cancel();
            if (PortfolioLinks.inside(p, p.x, p.y) && performance.now() - p.time < 400)
                PortfolioLinks.open(p.link);
        }
    },

    PortfolioInstallLinks__deps: ['$PortfolioLinks'],
    PortfolioInstallLinks: function () {
        if (PortfolioLinks.installed) return;
        PortfolioLinks.installed = true;
        var canvas = Module['canvas'];
        var cancel = PortfolioLinks.cancel;
        var track = function (e) {
            var p = PortfolioLinks.press;
            if (!p || p.released || e.pointerId !== p.id) return;
            var dx = e.clientX - p.startX, dy = e.clientY - p.startY;
            if (dx * dx + dy * dy > p.limit2 ||
                !PortfolioLinks.inside(p, e.clientX, e.clientY)) {
                cancel();
                return;
            }
            p.x = e.clientX;
            p.y = e.clientY;
            if (e.type !== 'pointerup') return;
            if (e.button !== 0 || document.elementFromPoint(p.x, p.y) !== canvas) {
                cancel();
                return;
            }
            p.released = true;
            p.time = performance.now();
            PortfolioLinks.finish(p);
        };
        window.addEventListener('pointerdown', function (e) {
            cancel();
            if (e.target !== canvas || e.button !== 0 || !e.isPrimary) return;
            PortfolioLinks.press = {
                id: e.pointerId, startX: e.clientX, startY: e.clientY,
                x: e.clientX, y: e.clientY, limit2: e.pointerType === 'touch' ? 100 : 36
            };
        }, true);
        window.addEventListener('pointermove', track, true);
        window.addEventListener('pointerup', track, true);
        window.addEventListener('pointercancel', cancel, true);
        window.addEventListener('blur', cancel);
        window.addEventListener('pagehide', cancel);
        window.addEventListener('resize', cancel);
        document.addEventListener('visibilitychange', cancel);
        canvas.addEventListener('pointerleave', function () {
            if (PortfolioLinks.press && !PortfolioLinks.press.released) cancel();
        });
    },

    PortfolioArmLink__deps: ['$PortfolioLinks'],
    PortfolioArmLink: function (url, name, mode, px, py, left, bottom, right, top) {
        var p = PortfolioLinks.press;
        if (!p || p.link) return;
        var rect = Module['canvas'].getBoundingClientRect();
        // Screen positions from Unity are normalized and start at the bottom left.
        if (Math.abs(rect.left + px * rect.width - p.startX) > 5 ||
            Math.abs(rect.bottom - py * rect.height - p.startY) > 5) return;
        p.link = {
            url: UTF8ToString(url), fileName: UTF8ToString(name), mode: mode,
            left: rect.left + left * rect.width, right: rect.left + right * rect.width,
            top: rect.bottom - top * rect.height, bottom: rect.bottom - bottom * rect.height
        };
        if (!PortfolioLinks.inside(p, p.startX, p.startY) || !PortfolioLinks.inside(p, p.x, p.y)) {
            PortfolioLinks.cancel();
            return;
        }
        PortfolioLinks.finish(p);
    },

    PortfolioCancelLink__deps: ['$PortfolioLinks'],
    PortfolioCancelLink: function () { PortfolioLinks.cancel(); },

    PortfolioSubmitLink__deps: ['$PortfolioLinks'],
    PortfolioSubmitLink: function (url, name, mode) {
        PortfolioLinks.cancel();
        PortfolioLinks.open({url: UTF8ToString(url), fileName: UTF8ToString(name), mode: mode});
    }
});

// Two-way navigation between Unity and the touch controls in the WebGL page.
mergeInto(LibraryManager.library, {
  // Use the browser's native hand cursor over interactive project cards.
  PortfolioProjectCursor: function (active) {
    var canvas = Module['canvas'];
    if (!canvas) return;
    if (active) canvas.style.cursor = 'pointer';
    else if (canvas.style.cursor === 'pointer') canvas.style.cursor = '';
  },
  // Persist only for the current tab. Unity also tracks the session if storage is blocked.
  PortfolioProjectHintDismissed: function () {
    try {
      return window.sessionStorage.getItem('portfolio.projectOpened') === '1' ? 1 : 0;
    } catch (e) { return 0; }
  },
  PortfolioDismissProjectHint: function () {
    try {
      window.sessionStorage.setItem('portfolio.projectOpened', '1');
    } catch (e) { /* Storage may be disabled in a privacy-restricted embed. */ }
  },
  PortfolioSetPhoneAppearance: function (softFade, portraitTop, portraitBottom, landscape) {
    var page = document.getElementById('unity-page');
    if (!page) return;
    page.classList.toggle('soft-fade', softFade === 1);
    page.style.setProperty('--portrait-top-darkness', String(portraitTop));
    page.style.setProperty('--portrait-bottom-darkness', String(portraitBottom));
    page.style.setProperty('--landscape-darkness', String(landscape));
  },
  PortfolioRoomHasTouch: function () {
    var coarse = window.matchMedia("(pointer: coarse)").matches;
    var mouse = window.matchMedia("(pointer: fine) and (hover: hover)").matches;
    return coarse || (navigator.maxTouchPoints > 0 && !mouse) ? 1 : 0;
  },
  PortfolioRoomState: function (receiver, index, count, canGoBack, locked, hidden, hasSwiped) {
    var update = window["updatePortfolioNavigation"];
    if (update) update(UTF8ToString(receiver), index, count, !!canGoBack, !!locked, !!hidden, !!hasSwiped);
  }
});

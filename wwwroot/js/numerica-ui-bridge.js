(function () {
    "use strict";

    const ui = window.numericaUi = window.numericaUi || {};

    ui.toggleBodyScrollLock = function (locked) {
        document.body.classList.toggle("numerica-scroll-locked", !!locked);
        document.body.style.overflow = locked ? "hidden" : "";
    };

    ui.resetBodyScrollLock = function () {
        ui.toggleBodyScrollLock(false);
    };

    ui.downloadExcelFile = async function (fileName, stream) {
        const blob = new Blob([await stream.arrayBuffer()], {
            type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
        });
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
        link.click();
        URL.revokeObjectURL(url);
    };

    ui.downloadTextFile = function (fileName, content, mimeType) {
        const blob = new Blob([content || ""], { type: mimeType || "text/plain;charset=utf-8" });
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName || "archivo.txt";
        document.body.appendChild(link);
        link.click();
        link.remove();
        setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
    };

    ui.openAsistenteFacturacion = function () {
        window.dispatchEvent(new CustomEvent("numerica:open-assistant"));
    };

    function visibleTarget(selector) {
        if (!selector) return null;
        let matches;
        try {
            matches = Array.from(document.querySelectorAll(selector));
        } catch (_) {
            return null;
        }

        const target = matches.find(function (element) {
            const rect = element.getBoundingClientRect();
            const style = window.getComputedStyle(element);
            return rect.width > 0 && rect.height > 0 &&
                style.display !== "none" && style.visibility !== "hidden" && !element.closest('[hidden], [aria-hidden="true"]');
        }) || null;
        if (target?.tagName === "LABEL" && target.hasAttribute("data-vet-tutorial-field")) {
            const group = target.parentElement;
            if (group && [...group.classList].some(c => /^col(?:-|$)/.test(c)) &&
                group.getBoundingClientRect().height < 350) return group;
        }
        return target;
    }

    function metrics(element, padding, shape) {
        if (!element) return null;
        const rect = element.getBoundingClientRect();
        const pad = Number.isFinite(padding) ? padding : 16;
        const left = Math.max(8, rect.left - pad);
        const top = Math.max(8, rect.top - pad);
        const right = Math.min(window.innerWidth - 8, rect.right + pad);
        const bottom = Math.min(window.innerHeight - 8, rect.bottom + pad);
        return {
            top: top,
            left: left,
            width: Math.max(0, right - left),
            height: Math.max(0, bottom - top),
            viewportWidth: window.innerWidth,
            viewportHeight: window.innerHeight,
            shape: shape || "rounded"
        };
    }

    ui.getTutorialTargetMetrics = function (selector, padding, shape) {
        return metrics(visibleTarget(selector), padding, shape);
    };

    ui.measureTutorialTarget = async function (selector, padding, shape) {
        const target = visibleTarget(selector);
        if (!target) return null;
        target.scrollIntoView({ behavior: "auto", block: target.getBoundingClientRect().height > window.innerHeight * 0.7 ? "start" : "center", inline: "nearest" });
        await new Promise(function (resolve) { requestAnimationFrame(resolve); });
        await new Promise(function (resolve) { requestAnimationFrame(resolve); });
        return metrics(visibleTarget(selector) || target, padding, shape);
    };

    ui.waitForTutorialTarget = async function (selector, timeoutMs) {
        const timeout = Number.isFinite(timeoutMs) && timeoutMs > 0 ? timeoutMs : 3000;
        const started = Date.now();
        while (Date.now() - started < timeout) {
            if (visibleTarget(selector)) return true;
            await new Promise(function (resolve) { setTimeout(resolve, 80); });
        }
        return !!visibleTarget(selector);
    };

    ui.scrollTutorialTargetIntoView = function (selector) {
        const target = visibleTarget(selector);
        if (!target) return false;
        target.scrollIntoView({ behavior: "auto", block: target.getBoundingClientRect().height > window.innerHeight * 0.7 ? "start" : "center", inline: "nearest" });
        return true;
    };

    ui.closeTutorialAccountMenu = function () {
        const menu = document.querySelector(".header-account");
        if (menu) menu.open = false;
    };

    ui.focusTutorial = function () {
        const close = document.querySelector(".tutorial-overlay .tutorial-close");
        if (close) close.focus({ preventScroll: true });
    };

    ui.focusTutorialAccount = function () {
        document.querySelector(".header-account summary")?.focus({ preventScroll: true });
    };

    // Only explicitly annotated, non-submit buttons may be invoked by a veterinary tour.
    let tourForm = null;
    let tourFormQueue = Promise.resolve();
    const formSelector = (attribute, key) => "[data-vet-tutorial-" + attribute + "='" + key + "']";
    const isOnScreen = element => !!element && element.isConnected &&
        !element.closest("[hidden]") && element.getClientRects().length > 0 &&
        getComputedStyle(element).visibility !== "hidden";
    const waitFor = async (test, timeout = 4000) => {
        const until = Date.now() + timeout;
        do {
            const result = test();
            if (result) return result;
            await new Promise(resolve => setTimeout(resolve, 65));
        } while (Date.now() < until);
        return test();
    };
    function clickTourButton(button) {
        if (!(button instanceof HTMLButtonElement) || button.type !== "button" ||
            button.disabled || button.getAttribute("aria-disabled") === "true") return false;
        const root = button.closest(".page");
        const wasInert = root?.inert;
        if (wasInert) root.inert = false;
        try { button.click(); }
        finally { if (wasInert) root.inert = true; }
        return true;
    }
    async function closeTourForm(close) {
        const previous = tourForm;
        tourForm = null;
        if (!close || !previous?.owned || previous.path !== location.pathname ||
            !isOnScreen(previous.panel)) return;
        const button = previous.panel.querySelector(formSelector("close", previous.key));
        if (clickTourButton(button)) await waitFor(() => !isOnScreen(previous.panel), 2500);
    }
    // A view control is opt-in and must be a safe non-submit button. Hidden
    // controls are used when the normal tab handler would autosave.
    async function prepareTourViews(viewKeys, path) {
        for (const key of (viewKeys || "").split("/").filter(Boolean)) {
            if (!/^[a-z0-9-]+$/.test(key) || location.pathname !== path) return false;
            const selector = ".workspace-content " + formSelector("view", key);
            const button = await waitFor(() => [...document.querySelectorAll(selector)]
                .find(b => isOnScreen(b) || b.hasAttribute("data-vet-tutorial-preview")) || null, 2000);
            if (!button) return false;
            const active = b => b?.getAttribute("aria-pressed") === "true" ||
                b?.getAttribute("aria-selected") === "true" || b?.classList.contains("active") ||
                b?.classList.contains("selected") || b?.classList.contains("is-active") || b?.getAttribute("aria-current") === "step";
            if (!active(button)) {
                if (!clickTourButton(button)) return false;
                if (!await waitFor(() => [...document.querySelectorAll(selector)].some(active), 3500)) return false;
            }
        }
        return true;
    }
    ui.prepareVeterinaryTutorialForm = function (key, viewKeys) {
        const path = location.pathname;
        tourFormQueue = tourFormQueue.catch(() => {}).then(async () => {
            if (path !== location.pathname) return;
            const modalViews = viewKeys?.startsWith("modal/") ? viewKeys.slice(6) : null;
            if (tourForm?.key === key && isOnScreen(tourForm.panel)) {
                if (modalViews) await prepareTourViews(modalViews, path);
                return;
            }
            await closeTourForm(true);
            if (!await prepareTourViews(modalViews ? null : viewKeys, path)) return;
            if (!key || !/^[a-z0-9-]+$/.test(key) || path !== location.pathname) return;
            const selector = formSelector("panel", key);
            const existing = visibleTarget(selector);
            if (isOnScreen(existing)) {
                tourForm = { key, panel: existing, owned: false, path };
                if (modalViews) await prepareTourViews(modalViews, path);
                return;
            }
            // Never replace a form or dialog the user opened on their own.
            const other = [...document.querySelectorAll(".workspace-content [data-vet-tutorial-panel], .workspace-content [role='dialog']")]
                .some(isOnScreen);
            if (other) return;
            const button = await waitFor(() => {
                const b = document.querySelector(".workspace-content " + formSelector("open", key));
                return b && !b.disabled && (isOnScreen(b) || b.hasAttribute("data-vet-tutorial-preview")) ? b : null;
            }, 2000);
            if (!button || path !== location.pathname) return;
            if (!clickTourButton(button)) return;
            const panel = await waitFor(() => {
                if (path !== location.pathname) return null;
                const candidate = visibleTarget(selector);
                return isOnScreen(candidate) ? candidate : null;
            });
            if (panel) {
                tourForm = { key, panel, owned: true, path };
                if (modalViews) await prepareTourViews(modalViews, path);
            }
        });
        return tourFormQueue;
    };
    ui.finishVeterinaryTutorialForms = function (close) {
        tourFormQueue = tourFormQueue.catch(() => {}).then(() => closeTourForm(close));
        return tourFormQueue;
    };

    document.addEventListener("keydown", function (event) {
        const tutorial = document.querySelector(".tutorial-overlay");
        if (!tutorial) return;
        if (event.key === "Escape") {
            event.preventDefault();
            tutorial.querySelector(".tutorial-close")?.click();
        }
    });
})();

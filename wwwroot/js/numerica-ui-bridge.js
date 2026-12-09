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

        return matches.find(function (element) {
            const rect = element.getBoundingClientRect();
            const style = window.getComputedStyle(element);
            return rect.width > 0 && rect.height > 0 &&
                style.display !== "none" && style.visibility !== "hidden";
        }) || null;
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
        target.scrollIntoView({ behavior: "auto", block: "center", inline: "nearest" });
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
        target.scrollIntoView({ behavior: "auto", block: "center", inline: "nearest" });
        return true;
    };
})();

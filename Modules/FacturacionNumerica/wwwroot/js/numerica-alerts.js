(function () {
    "use strict";

    const ui = window.numericaUi = window.numericaUi || {};

    const unexpectedError = "No se pudo completar la operación. Inténtalo de nuevo.";
    const internalReference = /\s*(?:\(\s*)?(?:(?:c[oó]digo\s+)?HTTP\s+[1-5]\d{2}\b|(?:c[oó]digo\s+)?0x[\da-f]{4,}\b|(?:c[oó]digo\s+(?:interno|t[eé]cnico|de error|criptogr[aá]fico)|(?:request|trace|correlation|clientconnection)\s*id)\s*[:=#]?\s*(?:[\w-]*\d[\w.-]*|[a-z][a-z0-9]*(?:[-_][a-z0-9]+)+)|(?:idEmpresa|idSucursal)\s*[:=#]\s*\d+)(?:\s*\))?/gi;
    const technicalDetails = /\b(?:Invalid (?:column|object) name|Cannot (?:insert|read propert\w*)|Could not find stored procedure|Violation of (?:PRIMARY|UNIQUE|FOREIGN)|String or binary data would be truncated|Object reference not set|Sequence contains|Response status code does not indicate success|SQL\s*Server|SqlException|JSException|NullReferenceException|InvalidOperationException|Supplied value is not a typed array or blob|Error al establecer una conexi[oó]n con SQL|(?:dbo|sys)\.[\w]+|vt_[\w]+|stack\s*trace|HResult|ERR_[\w]+)\b|\b\w+Exception:|\n\s*at\s+[\w.]+\(|(?:^|\s)[a-z]:\\[^\r\n]+|(?:^|\n)\s*\{\s*"(?:error|errors|status|title|traceId|detail)"\s*:/i;

    function publicText(message) {
        if (typeof message !== "string" || !message.trim()) return message;

        let text = message.replace(internalReference, "").trim();
        const details = technicalDetails.exec(text);
        if (details) {
            const prefix = text.slice(0, details.index).split(/[:\n]/, 1)[0].trim();
            return /^(?:no se (?:pudo|pudieron|puede|pueden)|no (?:fue|es) posible|error al|aviso al|ocurri[oó] un error)\s+\S+/i.test(prefix)
                ? prefix.replace(/[.\s(—-]+$/, "") + "."
                : unexpectedError;
        }

        if (text === message.trim()) return message;
        text = text.replace(/[:\-—\s.;]+$/, "");
        return /\p{L}/u.test(text) ? text + (/[?!]$/.test(text) ? "" : ".") : unexpectedError;
    }

    function cleanHtml(options, htmlKey, textKey) {
        if (typeof options[htmlKey] !== "string") return;
        const template = document.createElement("template");
        template.innerHTML = options[htmlKey];
        const text = template.content.textContent;
        const cleaned = publicText(text);
        if (cleaned !== text) {
            options[textKey] = cleaned;
            delete options[htmlKey];
        }
    }

    const hasSweetAlert = typeof window.Swal?.fire === "function";
    if (!hasSweetAlert) {
        window.Swal = {
            fire: async function (options, positionalText, positionalIcon) {
                const settings = typeof options === "object" && options !== null
                    ? options
                    : { title: options, text: positionalText, icon: positionalIcon };
                const message = [settings.titleText || settings.title, settings.text || settings.html]
                    .filter(Boolean)
                    .join("\n\n");
                if (settings.input || settings.showDenyButton || settings.preConfirm) {
                    window.alert("No se pudo cargar el cuadro de diálogo. Vuelve a cargar la página e inténtalo de nuevo.");
                    return { isConfirmed: false, isDismissed: true };
                }
                if (settings.showCancelButton) {
                    return { isConfirmed: window.confirm(message || "Confirmar") };
                }
                window.alert(message || "Mensaje");
                return { isConfirmed: true };
            },
            showLoading: function () { },
            close: function () { }
        };
    }

    ui.mergeClassNames = function () {
        return Array.from(arguments)
            .flatMap(function (value) { return (value || "").toString().split(" "); })
            .map(function (value) { return value.trim(); })
            .filter(Boolean)
            .filter(function (value, index, list) { return list.indexOf(value) === index; })
            .join(" ");
    };

    ui.getSwalThemeOptions = function (options) {
        const settings = options && typeof options === "object" ? { ...options } : {};
        settings.text = publicText(settings.text);
        settings.titleText = publicText(settings.titleText);
        cleanHtml(settings, "title", "titleText");
        cleanHtml(settings, "html", "text");
        const topDialog = Array.from(document.querySelectorAll("dialog:modal")).at(-1);
        if (topDialog && !settings.target) {
            settings.target = topDialog;
            settings.keydownListenerCapture = true;
        }
        const icon = (settings.icon || "").toString().toLowerCase();
        const confirmLabel = (settings.confirmButtonText || "").toString().toLowerCase();
        const isDanger = icon === "warning" || icon === "error" ||
            confirmLabel.includes("eliminar") || confirmLabel.includes("anular");
        const classes = settings.customClass || {};
        settings.confirmButtonText ??= settings.showCancelButton ? "Confirmar" : "Entendido";
        settings.cancelButtonText ??= "Cancelar";

        settings.buttonsStyling = false;
        settings.customClass = {
            ...classes,
            popup: ui.mergeClassNames("numerica-swal-popup", classes.popup),
            title: ui.mergeClassNames("numerica-swal-title", classes.title),
            htmlContainer: ui.mergeClassNames("numerica-swal-body", settings.text && !settings.html ? "numerica-swal-text" : "", classes.htmlContainer),
            actions: ui.mergeClassNames("numerica-swal-actions", classes.actions),
            confirmButton: ui.mergeClassNames(
                "numerica-swal-confirm",
                isDanger ? "numerica-swal-confirm-danger" : "numerica-swal-confirm-primary",
                classes.confirmButton),
            cancelButton: ui.mergeClassNames("numerica-swal-cancel", classes.cancelButton),
            denyButton: ui.mergeClassNames("numerica-swal-cancel", classes.denyButton),
            closeButton: ui.mergeClassNames("numerica-swal-close", classes.closeButton)
        };
        return settings;
    };

    let activeDialog;
    let pendingFeedback = Promise.resolve();

    ui.patchSweetAlert = function () {
        if (!window.Swal || typeof window.Swal.fire !== "function" || ui.__swalPatched) return;
        const originalFire = window.Swal.fire.bind(window.Swal);
        window.Swal.fire = function (...args) {
            const options = args[0] && typeof args[0] === "object"
                ? args[0]
                : { title: args[0], html: args[1], icon: args[2] };
            const dialog = originalFire(ui.getSwalThemeOptions(options));
            activeDialog = Promise.resolve(dialog);
            const current = activeDialog;
            const clear = () => { if (activeDialog === current) activeDialog = null; };
            current.then(clear, clear);
            return dialog;
        };
        ui.__swalPatched = true;
    };

    ui.showAlert = async function (options) {
        const settings = typeof options === "string" ? { text: options } : (options || {});
        const icon = settings.icon || "info";
        const title = settings.title || (
            icon === "success" ? "Proceso completado" :
                icon === "error" ? "Revisa la información" :
                    icon === "warning" ? "Atención" : "Información");

        ui.patchSweetAlert();
        return await window.Swal.fire({
            title: title,
            text: settings.html ? undefined : (settings.text || ""),
            html: settings.html || undefined,
            icon: icon,
            confirmButtonText: settings.confirmButtonText || "Entendido",
            keydownListenerCapture: true,
            allowOutsideClick: settings.allowOutsideClick !== false,
            allowEscapeKey: settings.allowEscapeKey !== false
        });
    };

    ui.patchSweetAlert();

    ui.confirm = async function (text, options = {}) {
        const result = await window.Swal.fire({
            title: options.title || "Confirmar acción",
            text,
            icon: "warning",
            showCancelButton: true,
            confirmButtonText: options.confirmButtonText || "Confirmar",
            cancelButtonText: options.cancelButtonText || "Cancelar",
            focusCancel: true,
            reverseButtons: true,
            allowOutsideClick: false,
            keydownListenerCapture: true
        });
        return result?.isConfirmed === true;
    };

    ui.confirmDiscardDraft = function (text = "Si descartas el borrador, volverás a la última versión guardada.") {
        return ui.confirm(text, {
            title: "¿Descartar borrador?",
            confirmButtonText: "Descartar borrador",
            cancelButtonText: "Conservar borrador"
        });
    };

    ui.showFeedback = function (source, text, icon) {
        if (!hasSweetAlert) return false;

        const show = async () => {
            // Los avisos de una vista esperan a que se cierre el diálogo activo.
            while (activeDialog) await activeDialog.catch(() => {});
            if (!source?.isConnected || source.dataset.alertText !== text || source.dataset.alertIcon !== icon) return null;

            await ui.showAlert({ text, icon, allowOutsideClick: false });
            return true;
        };

        const feedback = pendingFeedback.then(show);
        pendingFeedback = feedback.catch(() => {});
        return feedback;
    };
})();

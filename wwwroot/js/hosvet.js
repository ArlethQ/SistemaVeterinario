// El ojo del login funciona en el navegador, incluso mientras el servidor consulta SQL.
document.addEventListener("click", (event) => {
    const button = event.target.closest?.("[data-login-password-toggle]");
    if (!button) return;
    const input = button.closest(".password-control")?.querySelector("input");
    if (!input) return;
    const visible = input.type === "password";
    input.type = visible ? "text" : "password";
    button.setAttribute("aria-pressed", String(visible));
    button.setAttribute("aria-label", visible ? "Ocultar contraseña" : "Mostrar contraseña");
    const icon = button.querySelector("i");
    if (icon) icon.className = visible ? "bi bi-eye-slash" : "bi bi-eye";
});

// Detección inmediata de Bloq Mayús en el campo de contraseña del login.
(() => {
    function obtenerAviso(input) {
        return input.closest("label")?.querySelector("[data-caps-lock-warning]")
            ?? input.closest("form")?.querySelector("[data-caps-lock-warning]");
    }

    function actualizarBloqMayus(event) {
        const input = event.target;
        if (!input?.matches?.("[data-login-password-input]")) return;
        const aviso = obtenerAviso(input);
        if (!aviso) return;
        const activo = typeof event.getModifierState === "function" && event.getModifierState("CapsLock");
        aviso.hidden = !activo;
    }

    document.addEventListener("keydown", actualizarBloqMayus);
    document.addEventListener("keyup", actualizarBloqMayus);
    document.addEventListener("click", actualizarBloqMayus);
    document.addEventListener("mousedown", actualizarBloqMayus);
    document.addEventListener("focusout", (event) => {
        const input = event.target;
        if (!input?.matches?.("[data-login-password-input]")) return;
        const aviso = obtenerAviso(input);
        if (aviso) aviso.hidden = true;
    });
})();

window.hosvetDocumentos = {
    async iniciarSesion(clave) {
        const response = await fetch(new URL('sesion/documentos', document.baseURI), {
            method: 'POST',
            headers: { 'X-Hosvet-Sesion-Documentos': clave },
            credentials: 'same-origin',
            cache: 'no-store'
        });
        if (!response.ok) throw new Error('No se pudo habilitar el acceso a los documentos privados.');
    },
    async pdfTemporal(stream) {
        return URL.createObjectURL(new Blob([await stream.arrayBuffer()], { type: 'application/pdf' }));
    },
    liberarPdf(url) {
        URL.revokeObjectURL(url);
    }
};

window.downloadFileFromStream = async (fileName, contentStreamReference, contentType) => {
    const buffer = await contentStreamReference.arrayBuffer();
    const url = URL.createObjectURL(new Blob([buffer], {
        type: contentType || "application/octet-stream"
    }));
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName || "archivo";

    try {
        document.body.appendChild(link);
        link.click();
    } finally {
        link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 0);
    }
};

window.hosvetDownloadFile = (fileName, contentType, base64Data) => {
    const link = document.createElement("a");
    link.download = fileName;
    link.href = `data:${contentType};base64,${base64Data}`;
    document.body.appendChild(link);
    link.click();
    link.remove();
};

window.descargarArchivoBase64 = window.hosvetDownloadFile;

function extraerNombreIdentidad(identidadHtml) {
    if (!identidadHtml) return "";
    const temp = document.createElement("div");
    temp.innerHTML = identidadHtml;
    const strong = temp.querySelector("strong");
    return (strong?.textContent || "").trim();
}

function normalizarTituloImpresion(tituloBase, nombreEmpresa) {
    const empresa = (nombreEmpresa || "").trim();
    let titulo = (tituloBase || "").trim();
    if (/\|\s*e-ForVets\b/i.test(titulo)) {
        titulo = titulo.replace(/\s*\|\s*e-ForVets\b/gi, empresa ? ` | ${empresa}` : "");
    } else if (/e-ForVets/i.test(titulo)) {
        titulo = titulo.replace(/e-ForVets/gi, empresa);
    }
    titulo = titulo.replace(/\s+[-|·]\s*$/, "").trim();
    if (!titulo) return empresa || "Documento";
    if (empresa && !titulo.toLowerCase().includes(empresa.toLowerCase())) {
        return `${titulo} | ${empresa}`;
    }
    return titulo;
}

window.hosvetPrintPage = async (identidad, nombreEmpresa = "") => {
    const cabecera = document.createElement("div");
    cabecera.className = "d-none d-print-block";
    cabecera.innerHTML = identidad;
    document.body.prepend(cabecera);
    const tituloOriginal = document.title;
    const nombre = (nombreEmpresa || "").trim() || extraerNombreIdentidad(identidad);
    try {
        document.title = normalizarTituloImpresion(tituloOriginal, nombre);
        await Promise.all([...cabecera.querySelectorAll("img")].map(img => img.decode().catch(() => {})));
        window.print();
    } finally {
        document.title = tituloOriginal;
        cabecera.remove();
    }
};

window.hosvetPrintSection = async (elementId, titulo = "", identidad = "", nombreEmpresa = "") => {
    const originalElement = document.getElementById(elementId);
    if (!originalElement) {
        await window.hosvetPrintPage(identidad, nombreEmpresa);
        return;
    }

    const cloned = originalElement.cloneNode(true);
    cloned.querySelectorAll(".no-print, .d-print-none").forEach(el => el.remove());
    cloned.querySelectorAll(".d-print-block.d-none").forEach(el => el.classList.remove("d-none"));

    const printFrame = document.createElement("iframe");
    printFrame.setAttribute("aria-hidden", "true");
    printFrame.style.position = "fixed";
    printFrame.style.width = "0";
    printFrame.style.height = "0";
    printFrame.style.border = "0";
    printFrame.style.visibility = "hidden";
    document.body.appendChild(printFrame);

    const printWindow = printFrame.contentWindow;
    if (!printWindow) {
        printFrame.remove();
        await window.hosvetPrintPage(identidad, nombreEmpresa);
        return;
    }

    const nombre = (nombreEmpresa || "").trim() || extraerNombreIdentidad(identidad);
    const tituloPagina = normalizarTituloImpresion(titulo || document.title, nombre)
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;");

    const printStyles = `
        @page {
            size: A4 portrait;
            margin: 12mm;
        }
        * {
            -webkit-print-color-adjust: exact !important;
            print-color-adjust: exact !important;
            color-adjust: exact !important;
            box-sizing: border-box !important;
        }
        html, body {
            margin: 0 !important;
            padding: 0 !important;
            background: #ffffff !important;
            color: #0f172a !important;
            font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Arial, sans-serif !important;
            font-size: 11px !important;
            line-height: 1.35 !important;
        }
        .card {
            border: 0 !important;
            box-shadow: none !important;
            background: #ffffff !important;
        }
        .card-body {
            padding: 0 !important;
        }
        .app-kpi {
            border: 1px solid #cbd5e1 !important;
            border-radius: 8px !important;
            padding: 8px 10px !important;
            background: #f8fafc !important;
            break-inside: avoid;
        }
        .app-kpi-icon {
            display: none !important;
        }
        svg {
            max-width: 100% !important;
            height: auto !important;
        }
        table {
            width: 100% !important;
            border-collapse: collapse !important;
        }
        .no-print, .d-print-none {
            display: none !important;
        }
    `;

    const htmlDoc = [
        "<!DOCTYPE html>",
        "<html>",
        "<head>",
        "<meta charset='utf-8'>",
        `<title>${tituloPagina}</title>`,
        '<link rel="stylesheet" href="/lib/bootstrap/dist/css/bootstrap.min.css">',
        "<style>",
        printStyles,
        "</style>",
        "</head>",
        "<body>",
        identidad,
        cloned.outerHTML,
        "</body>",
        "</html>"
    ].join("");

    printWindow.document.open();
    printWindow.document.write(htmlDoc);
    printWindow.document.close();

    window.setTimeout(async () => {
        try {
            const imgs = [...printWindow.document.querySelectorAll("img")];
            await Promise.all(imgs.map(img => img.decode().catch(() => {})));
            const removePrintFrame = () => printFrame.remove();
            printWindow.addEventListener("afterprint", removePrintFrame, { once: true });
            printWindow.focus();
            printWindow.print();
            window.setTimeout(removePrintFrame, 60000);
        } catch (e) {
            console.error("Error al imprimir sección:", e);
            printFrame.remove();
        }
    }, 300);
};

window.hosvetPrintElement = (elementId, orientation = 'portrait', identidad = '') => {
    const originalElement = document.getElementById(elementId);
    if (!originalElement) {
        window.print();
        return;
    }

    // Clonar elemento profundamente para procesar inputs sin alterar la interfaz activa
    const cloned = originalElement.cloneNode(true);

    // Reemplazar inputs, selects y textareas por spans limpios con su valor actual
    const originalInputs = originalElement.querySelectorAll("input, select, textarea");
    const clonedInputs = cloned.querySelectorAll("input, select, textarea");

    for (let i = 0; i < originalInputs.length; i++) {
        const orig = originalInputs[i];
        const clone = clonedInputs[i];
        if (!clone) continue;

        let valText = "";
        const tag = orig.tagName.toLowerCase();

        if (tag === "select") {
            const sel = orig;
            if (sel.selectedOptions && sel.selectedOptions.length > 0) {
                valText = sel.selectedOptions[0].text;
            } else if (sel.selectedIndex >= 0 && sel.options[sel.selectedIndex]) {
                valText = sel.options[sel.selectedIndex].text;
            } else {
                valText = sel.value || "";
            }
        } else if (orig.type === "checkbox" || orig.type === "radio") {
            valText = orig.checked ? "✔" : "";
        } else if (orig.type === "date") {
            const rawDate = orig.value || orig.getAttribute("value") || "";
            if (rawDate && /^\d{4}-\d{2}-\d{2}/.test(rawDate)) {
                const parts = rawDate.split("T")[0].split("-");
                if (parts.length === 3) {
                    valText = `${parts[2]}/${parts[1]}/${parts[0]}`;
                } else {
                    valText = rawDate;
                }
            } else {
                valText = rawDate;
            }
        } else {
            valText = orig.value || orig.getAttribute("value") || "";
        }

        const span = document.createElement("span");
        span.className = "hosvet-print-text";
        if (valText && valText.trim().length > 0) {
            span.textContent = valText.trim();
        } else {
            span.innerHTML = "&nbsp;";
        }

        // Preservar formato clínico (rojo para pulso/turno noche, azul para temperatura/turno día)
        if (orig.classList.contains("turno-noche") || orig.classList.contains("text-danger") || (orig.style.color && orig.style.color.includes("red"))) {
            span.style.color = "#dc2626";
            span.style.fontWeight = "bold";
        } else if (orig.classList.contains("turno-dia") || orig.classList.contains("text-primary") || (orig.style.color && orig.style.color.includes("blue"))) {
            span.style.color = "#1d4ed8";
            span.style.fontWeight = "bold";
        }

        if (orig.classList.contains("fw-bold")) {
            span.style.fontWeight = "bold";
        }

        if (clone.parentNode) {
            clone.parentNode.replaceChild(span, clone);
        }
    }

    // Quitar botones, enlaces y elementos con la clase no-print
    cloned.querySelectorAll(".no-print, button, a.btn").forEach(el => el.remove());

    // Asegurar estructura de columnas proporcional en tablas clinicas (A4)
    const tables = cloned.querySelectorAll("table");
    tables.forEach(table => {
        if (table.querySelector("colgroup")) return;

        const rows = table.querySelectorAll("tr");
        let maxCols = 0;
        rows.forEach(r => {
            let colCount = 0;
            r.querySelectorAll("th, td").forEach(c => {
                colCount += parseInt(c.getAttribute("colspan") || "1", 10);
            });
            if (colCount > maxCols) maxCols = colCount;
        });

        if (maxCols === 19) {
            // Tabla 1: Concepto (17%) + 18 turnos (4.61% cada uno)
            const colgroup = document.createElement("colgroup");
            const col0 = document.createElement("col");
            col0.style.width = "17%";
            colgroup.appendChild(col0);
            for (let c = 0; c < 18; c++) {
                const col = document.createElement("col");
                col.style.width = "4.61%";
                colgroup.appendChild(col);
            }
            table.insertBefore(colgroup, table.firstChild);
        } else if (maxCols === 10) {
            // Tablas 2 y 3: Concepto (17%) + 9 dias (9.22% cada uno, perfectamente alineados a 2 turnos)
            const colgroup = document.createElement("colgroup");
            const col0 = document.createElement("col");
            col0.style.width = "17%";
            colgroup.appendChild(col0);
            for (let c = 0; c < 9; c++) {
                const col = document.createElement("col");
                col.style.width = "9.22%";
                colgroup.appendChild(col);
            }
            table.insertBefore(colgroup, table.firstChild);
        }
    });

    // Imprimir en un iframe oculto evita abrir una ventana about:blank con una
    // segunda copia visible del reporte detrás del diálogo de impresión.
    const printFrame = document.createElement("iframe");
    printFrame.setAttribute("aria-hidden", "true");
    printFrame.style.position = "fixed";
    printFrame.style.width = "0";
    printFrame.style.height = "0";
    printFrame.style.border = "0";
    printFrame.style.visibility = "hidden";
    document.body.appendChild(printFrame);

    const printWindow = printFrame.contentWindow;
    if (!printWindow) {
        printFrame.remove();
        window.print();
        return;
    }

    const printStyles = `
        @page {
            size: A4 ${orientation === 'landscape' ? 'landscape' : 'portrait'};
            margin: 4mm 4mm 4mm 4mm;
        }
        * {
            -webkit-print-color-adjust: exact !important;
            print-color-adjust: exact !important;
            color-adjust: exact !important;
            box-sizing: border-box !important;
        }
        html, body {
            margin: 0 !important;
            padding: 0 !important;
            background: #ffffff !important;
            color: #0f172a !important;
            font-family: Arial, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif !important;
            font-size: 6.8px !important;
            line-height: 1.15 !important;
        }
        .no-print, button, .btn {
            display: none !important;
        }
        .table-responsive {
            overflow: visible !important;
            display: block !important;
            width: 100% !important;
            margin: 0 !important;
            padding: 0 !important;
        }
        table {
            width: 100% !important;
            max-width: 100% !important;
            table-layout: fixed !important;
            border-collapse: collapse !important;
            font-size: 6.5px !important;
            margin-bottom: 2px !important;
        }
        th, td {
            border: 0.5px solid #94a3b8 !important;
            padding: 1px 0.5px !important;
            text-align: center !important;
            vertical-align: middle !important;
            word-wrap: break-word !important;
            overflow: hidden !important;
            min-width: 0 !important;
            height: 12.5px !important;
        }
        /* Primera columna con el nombre de la variable o concepto clinico */
        table th:first-child, table td:first-child {
            width: 17% !important;
            min-width: 17% !important;
            max-width: 17% !important;
            text-align: left !important;
            padding-left: 3px !important;
            font-weight: 600 !important;
            font-size: 6.5px !important;
            white-space: normal !important;
            word-break: break-word !important;
        }
        thead th {
            background-color: #f1f5f9 !important;
            font-size: 6.5px !important;
            font-weight: bold !important;
            color: #0f172a !important;
        }
        .table-primary { background-color: #e0f2fe !important; }
        .table-light { background-color: #f8fafc !important; }
        .table-warning { background-color: #fef3c7 !important; }
        .table-success { background-color: #ecfdf5 !important; }
        .bg-light { background-color: #f8fafc !important; }
        .bg-primary { background-color: #1d4ed8 !important; color: #ffffff !important; }
        .bg-danger { background-color: #dc2626 !important; color: #ffffff !important; }
        .bg-warning { background-color: #f59e0b !important; color: #111827 !important; }
        .bg-secondary { background-color: #64748b !important; color: #ffffff !important; }
        .badge {
            display: inline-block !important;
            padding: 1px 3px !important;
            font-size: 6.8px !important;
            border-radius: 2px !important;
        }
        .card {
            border: 0.5px solid #cbd5e1 !important;
            box-shadow: none !important;
            margin-bottom: 2.5px !important;
            page-break-inside: avoid !important;
            break-inside: avoid !important;
            border-radius: 3px !important;
        }
        .card-header {
            padding: 2px 4px !important;
            font-size: 7.2px !important;
        }
        .card-body {
            padding: 2px !important;
        }
        .card-body .row {
            display: flex !important;
            flex-direction: row !important;
            flex-wrap: nowrap !important;
            justify-content: space-between !important;
            margin: 0 !important;
        }
        .card-body .row > div {
            flex: 1 1 auto !important;
            padding: 1px 2px !important;
            font-size: 6.8px !important;
            text-align: center !important;
        }
        svg {
            width: 100% !important;
            max-height: 90px !important;
            display: block !important;
            margin: 0 auto !important;
        }
        .hosvet-print-text {
            display: block !important;
            width: 100% !important;
            text-align: center !important;
            font-size: 6.5px !important;
            line-height: 1.1 !important;
            min-height: 8px !important;
            white-space: nowrap !important;
            overflow: hidden !important;
            text-overflow: ellipsis !important;
        }
        .turno-noche, .text-danger {
            color: #dc2626 !important;
            font-weight: bold !important;
        }
        .turno-dia, .text-primary {
            color: #1d4ed8 !important;
            font-weight: bold !important;
        }
        .fw-bold { font-weight: bold !important; }
        .fw-semibold { font-weight: 600 !important; }
    `;

    const htmlDoc = [
        "<!DOCTYPE html>",
        "<html>",
        "<head>",
        "<meta charset='utf-8'>",
        `<title>${normalizarTituloImpresion(document.title, extraerNombreIdentidad(identidad)).replaceAll("&", "&amp;").replaceAll("<", "&lt;")}</title>`,
        '<link rel="stylesheet" href="/lib/bootstrap/dist/css/bootstrap.min.css">',
        "<style>",
        printStyles,
        "</style>",
        "</head>",
        "<body>",
        identidad,
        cloned.innerHTML,
        "</body>",
        "</html>"
    ].join("");

    printWindow.document.open();
    printWindow.document.write(htmlDoc);
    printWindow.document.close();

    window.setTimeout(() => {
        try {
            const removePrintFrame = () => printFrame.remove();
            printWindow.addEventListener("afterprint", removePrintFrame, { once: true });
            printWindow.focus();
            printWindow.print();
            window.setTimeout(removePrintFrame, 60000);
        } catch (e) {
            console.error("Error al imprimir:", e);
            printFrame.remove();
        }
    }, 450);
};

// Restriccion para entradas numericas (Cedula y RUC)
document.addEventListener('keydown', function (e) {
    const target = e.target;
    if (target && target.getAttribute('data-numeric') === 'true') {
        const allowed = ['Backspace', 'Tab', 'Enter', 'Escape', 'Delete', 'ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End'];
        if (allowed.includes(e.key) || e.ctrlKey || e.metaKey || e.altKey) {
            return;
        }
        if (!/^[0-9]$/.test(e.key)) {
            e.preventDefault();
        }
    }
});

document.addEventListener('paste', function (e) {
    const target = e.target;
    if (target && target.getAttribute('data-numeric') === 'true') {
        const pasteData = (e.clipboardData || window.clipboardData).getData('text');
        if (pasteData && /\D/.test(pasteData)) {
            e.preventDefault();
            const cleaned = pasteData.replace(/\D/g, '');
            const max = parseInt(target.getAttribute('maxlength') || '99', 10);
            const truncated = cleaned.substring(0, max);
            const start = target.selectionStart || 0;
            const end = target.selectionEnd || 0;
            const current = target.value || '';
            target.value = (current.substring(0, start) + truncated + current.substring(end)).substring(0, max);
            target.dispatchEvent(new Event('input', { bubbles: true }));
        }
    }
});

// Prevenir n?meros negativos (-) en inputs num?ricos con min >= 0
document.addEventListener('keydown', function (e) {
    const target = e.target;
    if (target && target.tagName === 'INPUT' && target.type === 'number') {
        const minAttr = target.getAttribute('min');
        if (minAttr !== null && parseFloat(minAttr) >= 0) {
            if (e.key === '-' || e.key === 'Subtract') {
                e.preventDefault();
            }
        }
    }
});

document.addEventListener('paste', function (e) {
    const target = e.target;
    if (target && target.tagName === 'INPUT' && target.type === 'number') {
        const minAttr = target.getAttribute('min');
        if (minAttr !== null && parseFloat(minAttr) >= 0) {
            const pasteData = (e.clipboardData || window.clipboardData).getData('text');
            if (pasteData && pasteData.includes('-')) {
                e.preventDefault();
                const cleaned = pasteData.replace(/-/g, '');
                target.value = cleaned;
                target.dispatchEvent(new Event('input', { bubbles: true }));
                target.dispatchEvent(new Event('change', { bubbles: true }));
            }
        }
    }
});

// ============================================================================
// Editor Visual de Documentos y Plantillas Clínicas (WYSIWYG) con Redimensionamiento
// ============================================================================
window.hosvetEditor = {
    activeImg: null,
    companyLogoToken: "[LOGOEMPRESA]",
    companyLogoUrl: null,
    setCompanyLogoUrl: function (url) {
        this.companyLogoUrl = url || null;
    },
    getContent: function(elementId, asTemplate = false) {
        const el = document.getElementById(elementId);
        if (!el) return "";
        const copy = el.cloneNode(true);
        for (const field of copy.querySelectorAll("span[data-hosvet-token]")) {
            const token = field.dataset.hosvetToken;
            field.replaceWith(token === this.companyLogoToken
                ? document.createComment("hosvet-logo-empresa")
                : document.createTextNode(asTemplate ? token : field.textContent));
        }
        return copy.innerHTML;
    },
    copyRaw: function(fromId, toId) {
        const from = document.getElementById(fromId);
        const to = document.getElementById(toId);
        if (!from || !to) return false;
        to.innerHTML = from.innerHTML;
        window.hosvetEditor.initImageResizer(toId);
        return true;
    },
    setContent: function(elementId, html) {
        const el = document.getElementById(elementId);
        if (el) {
            el.innerHTML = html || "";
            const comentarios = document.createTreeWalker(el, NodeFilter.SHOW_COMMENT);
            const camposLogo = [];
            while (comentarios.nextNode()) {
                if (comentarios.currentNode.data === "hosvet-logo-empresa")
                    camposLogo.push(comentarios.currentNode);
            }
            for (const campo of camposLogo)
                campo.replaceWith(this.createToken(this.companyLogoToken, "Logo de la empresa"));
            window.hosvetEditor.initImageResizer(elementId);
        }
    },
    format: function(command, value = null) {
        try {
            document.execCommand(command, false, value);
        } catch (e) {
            console.warn("Editor format error:", e);
        }
    },
    insertImage: function(elementId, src) {
        const editor = document.getElementById(elementId);
        if (!editor) return;

        editor.focus();
        const img = document.createElement("img");
        img.src = src;
        img.style.maxWidth = "100%";
        img.style.height = "auto";
        img.style.display = "block";
        img.style.margin = "12px auto";
        img.style.borderRadius = "4px";

        const sel = window.getSelection();
        if (sel && sel.rangeCount > 0 && editor.contains(sel.anchorNode)) {
            const range = sel.getRangeAt(0);
            range.collapse(false);
            range.insertNode(img);

            const newRange = document.createRange();
            newRange.setStartAfter(img);
            newRange.collapse(true);
            sel.removeAllRanges();
            sel.addRange(newRange);
        } else {
            editor.appendChild(img);
        }

        window.hosvetEditor.initImageResizer(elementId);
        setTimeout(function() {
            window.hosvetEditor.selectImage(img);
        }, 80);
    },
    createToken: function (token, value) {
        const node = document.createElement("span");
        node.dataset.hosvetToken = token;
        node.contentEditable = "false";
        if (token === this.companyLogoToken) {
            if (this.companyLogoUrl) {
                node.style.display = "inline-block";
                node.style.verticalAlign = "middle";
                const img = document.createElement("img");
                img.src = this.companyLogoUrl;
                img.alt = "Logo de la empresa";
                img.style.maxWidth = "120px";
                img.style.maxHeight = "54px";
                img.style.width = "auto";
                img.style.height = "auto";
                img.style.verticalAlign = "middle";
                node.appendChild(img);
            } else {
                node.textContent = value || "Logo de la empresa";
                node.className = "badge bg-primary-subtle text-primary border";
            }
            return node;
        }
        node.textContent = value || "—";
        return node;
    },
    insertCompanyLogo: function (elementId, logoUrl) {
        if (logoUrl !== undefined) {
            this.setCompanyLogoUrl(logoUrl);
        }
        this.insertToken(elementId, this.companyLogoToken, "Logo de la empresa");
    },
    insertToken: function(elementId, token, value) {
        const editor = document.getElementById(elementId);
        if (!editor || !token) return;
        const node = this.createToken(token, value);
        editor.focus();
        const sel = window.getSelection();
        if (sel && sel.rangeCount > 0 && editor.contains(sel.anchorNode)) {
            const range = sel.getRangeAt(0);
            range.deleteContents();
            range.insertNode(node);
            const newRange = document.createRange();
            newRange.setStartAfter(node);
            newRange.collapse(true);
            sel.removeAllRanges();
            sel.addRange(newRange);
        } else {
            editor.appendChild(node);
        }
    },
    _resizerInitialized: false,
    _ensureResizerUi: function() {
        if (this._resizerInitialized && document.getElementById("hosvet-img-resizer-overlay") && document.getElementById("hosvet-img-toolbar")) {
            return;
        }
        this._resizerInitialized = true;

        // Limpiar restos previos si hubiera hot-reload
        document.getElementById("hosvet-img-resizer-overlay")?.remove();
        document.getElementById("hosvet-img-toolbar")?.remove();

        // 1. Marco de selección estilo Word (position:fixed + z-index sobre cualquier modal)
        const resizerBox = document.createElement("div");
        resizerBox.id = "hosvet-img-resizer-overlay";
        resizerBox.style.cssText = "position:fixed; display:none; pointer-events:none; z-index:200000; border:2px solid #2563eb; box-sizing:border-box; box-shadow:0 0 0 1px rgba(255,255,255,0.85);";

        // 8 tiradores estilo Word: esquinas (nw, ne, sw, se) y lados (n, s, e, w)
        const handles = [
            { pos: 'nw', cursor: 'nwse-resize', top: '-6px', left: '-6px' },
            { pos: 'n',  cursor: 'ns-resize',   top: '-6px', left: 'calc(50% - 6px)' },
            { pos: 'ne', cursor: 'nesw-resize', top: '-6px', right: '-6px' },
            { pos: 'e',  cursor: 'ew-resize',   top: 'calc(50% - 6px)', right: '-6px' },
            { pos: 'se', cursor: 'nwse-resize', bottom: '-6px', right: '-6px' },
            { pos: 's',  cursor: 'ns-resize',   bottom: '-6px', left: 'calc(50% - 6px)' },
            { pos: 'sw', cursor: 'nesw-resize', bottom: '-6px', left: '-6px' },
            { pos: 'w',  cursor: 'ew-resize',   top: 'calc(50% - 6px)', left: '-6px' }
        ];
        handles.forEach(function(cfg) {
            const h = document.createElement("div");
            h.className = "hosvet-resize-handle";
            h.dataset.pos = cfg.pos;
            h.title = "Arrastra para cambiar tamaño (Shift para estirar libre)";
            let css = 'position:absolute; width:12px; height:12px; background:#ffffff; border:2px solid #2563eb; border-radius:50%; box-shadow:0 1px 4px rgba(0,0,0,0.35); pointer-events:auto; cursor:' + cfg.cursor + ';';
            if (cfg.top) css += 'top:' + cfg.top + ';';
            if (cfg.bottom) css += 'bottom:' + cfg.bottom + ';';
            if (cfg.left) css += 'left:' + cfg.left + ';';
            if (cfg.right) css += 'right:' + cfg.right + ';';
            h.style.cssText = css;
            resizerBox.appendChild(h);
        });

        // Indicador flotante de dimensiones en vivo (px y %)
        const sizeBadge = document.createElement("div");
        sizeBadge.id = "hosvet-img-size-badge";
        sizeBadge.style.cssText = "position:absolute; right:4px; bottom:4px; background:rgba(15,23,42,0.86); color:#fff; font-size:10px; font-weight:600; padding:2px 6px; border-radius:4px; pointer-events:none; white-space:nowrap;";
        resizerBox.appendChild(sizeBadge);
        document.body.appendChild(resizerBox);

        // 2. Barra flotante compacta estilo Word/Notion (sin conflicto con estilos globales de botones)
        if (!document.getElementById("hosvet-img-toolbar-style")) {
            const st = document.createElement("style");
            st.id = "hosvet-img-toolbar-style";
            st.textContent = [
                "#hosvet-img-toolbar{position:fixed;display:none;flex-wrap:wrap;align-items:center;gap:6px;padding:6px 10px;border-radius:12px;background:rgba(15,23,42,0.96);backdrop-filter:blur(10px);-webkit-backdrop-filter:blur(10px);color:#f8fafc;border:1px solid rgba(148,163,184,0.28);box-shadow:0 12px 32px rgba(15,23,42,0.42),0 2px 6px rgba(15,23,42,0.22);pointer-events:auto;z-index:200001;max-width:min(96vw,780px);font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;font-size:11px;line-height:1;}",
                "#hosvet-img-toolbar .hv-grp{display:inline-flex;align-items:center;gap:3px;}",
                "#hosvet-img-toolbar .hv-lbl{color:#94a3b8;font-size:9.5px;font-weight:700;letter-spacing:.05em;text-transform:uppercase;margin-right:3px;user-select:none;}",
                "#hosvet-img-toolbar .hv-sep{width:1px;height:18px;background:rgba(148,163,184,0.28);margin:0 2px;flex-shrink:0;}",
                "#hosvet-img-toolbar .hv-btn{appearance:none;-webkit-appearance:none;display:inline-flex;align-items:center;justify-content:center;gap:4px;height:26px;min-height:26px;min-width:26px;padding:0 7px;margin:0;border-radius:6px;border:1px solid rgba(148,163,184,0.26);background:rgba(30,41,59,0.92);color:#e2e8f0;font-size:11px;font-weight:500;line-height:1;cursor:pointer;white-space:nowrap;transition:background .12s ease,border-color .12s ease,color .12s ease;box-sizing:border-box;}",
                "#hosvet-img-toolbar .hv-btn:hover{background:#334155;border-color:rgba(148,163,184,0.55);color:#ffffff;}",
                "#hosvet-img-toolbar .hv-btn:active{transform:translateY(0.5px);}",
                "#hosvet-img-toolbar .hv-btn.hv-icon{padding:0;width:26px;}",
                "#hosvet-img-toolbar .hv-btn.hv-pct{padding:0 6px;font-size:10.5px;font-weight:600;background:rgba(15,23,42,0.65);}",
                "#hosvet-img-toolbar .hv-btn.hv-danger{background:rgba(239,68,68,0.18);border-color:rgba(248,113,113,0.45);color:#fca5a5;}",
                "#hosvet-img-toolbar .hv-btn.hv-danger:hover{background:#dc2626;border-color:#ef4444;color:#ffffff;}",
                "#hosvet-img-toolbar .hv-size-box{display:inline-flex;align-items:center;height:26px;background:#1e293b;border:1px solid rgba(148,163,184,0.32);border-radius:6px;overflow:hidden;}",
                "#hosvet-img-toolbar .hv-size-box input{width:48px;height:24px;border:none;outline:none;background:transparent;color:#fff;font-size:11px;font-weight:600;text-align:center;padding:0 2px;-moz-appearance:textfield;}",
                "#hosvet-img-toolbar .hv-size-box input::-webkit-outer-spin-button,#hosvet-img-toolbar .hv-size-box input::-webkit-inner-spin-button{-webkit-appearance:none;margin:0;}",
                "#hosvet-img-toolbar .hv-size-box span{color:#94a3b8;font-size:10px;padding:0 6px 0 1px;user-select:none;}",
                "#hosvet-img-toolbar svg{width:13px;height:13px;flex-shrink:0;display:block;}"
            ].join("");
            document.head.appendChild(st);
        }

        const toolbar = document.createElement("div");
        toolbar.id = "hosvet-img-toolbar";
        toolbar.innerHTML = [
            '<div class="hv-grp">',
                '<span class="hv-lbl">Ajuste</span>',
                '<button type="button" class="hv-btn" data-act="inline" title="En línea con el texto">En línea</button>',
                '<button type="button" class="hv-btn" data-act="wrapLeft" title="Cuadrado a la izquierda (texto fluye a la derecha)">',
                    '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="1" y="2" width="6" height="6" rx="1"/><path d="M9 3h6v1.5H9zm0 3h6v1.5H9zM1 10h14v1.5H1zm0 3h10v1.5H1z"/></svg>Izq.',
                '</button>',
                '<button type="button" class="hv-btn" data-act="alignCenter" title="Centrar imagen">',
                    '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="4" y="4" width="8" height="6" rx="1"/><path d="M2 1.5h12V3H2zm0 11h12V14H2z"/></svg>Centro',
                '</button>',
                '<button type="button" class="hv-btn" data-act="wrapRight" title="Cuadrado a la derecha (texto fluye a la izquierda)">',
                    '<svg viewBox="0 0 16 16" fill="currentColor"><rect x="9" y="2" width="6" height="6" rx="1"/><path d="M1 3h6v1.5H1zm0 3h6v1.5H1zm0 4h14v1.5H1zm0 3h10v1.5H1z"/></svg>Der.',
                '</button>',
                '<button type="button" class="hv-btn hv-icon" data-act="alignLeft" title="Bloque a la izquierda">',
                    '<svg viewBox="0 0 16 16" fill="currentColor"><path d="M2 2h12v1.5H2zm0 4h7v4H2zm0 6.5h12V14H2z"/></svg>',
                '</button>',
                '<button type="button" class="hv-btn hv-icon" data-act="alignRight" title="Bloque a la derecha">',
                    '<svg viewBox="0 0 16 16" fill="currentColor"><path d="M2 2h12v1.5H2zm5 4h7v4H7zm-5 6.5h12V14H2z"/></svg>',
                '</button>',
            '</div>',
            '<span class="hv-sep"></span>',
            '<div class="hv-grp">',
                '<span class="hv-lbl">Tamaño</span>',
                '<button type="button" class="hv-btn hv-pct" data-act="p15" title="15% del ancho">15%</button>',
                '<button type="button" class="hv-btn hv-pct" data-act="p25" title="25% del ancho">25%</button>',
                '<button type="button" class="hv-btn hv-pct" data-act="p50" title="50% del ancho">50%</button>',
                '<button type="button" class="hv-btn hv-pct" data-act="p75" title="75% del ancho">75%</button>',
                '<button type="button" class="hv-btn hv-pct" data-act="p100" title="100% del ancho">100%</button>',
                '<button type="button" class="hv-btn hv-icon" data-act="zoomOut" title="Reducir 10%">−</button>',
                '<div class="hv-size-box">',
                    '<input type="number" id="hosvet-img-width-input" min="30" max="1600" step="10" title="Ancho exacto en píxeles" />',
                    '<span>px</span>',
                '</div>',
                '<button type="button" class="hv-btn hv-icon" data-act="zoomIn" title="Aumentar 10%">+</button>',
                '<button type="button" class="hv-btn hv-pct" data-act="resetSize" title="Restablecer tamaño original">Orig.</button>',
            '</div>',
            '<span class="hv-sep"></span>',
            '<div class="hv-grp">',
                '<button type="button" class="hv-btn" data-act="borderCycle" title="Cambiar borde / sombra">',
                    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6"><rect x="2.5" y="2.5" width="11" height="11" rx="2"/></svg>Borde',
                '</button>',
                '<button type="button" class="hv-btn hv-icon" data-act="rotate" title="Rotar 90°">',
                    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M13 8a5 5 0 1 1-1.3-3.4"/><path d="M13 2.5v3h-3"/></svg>',
                '</button>',
                '<button type="button" class="hv-btn hv-icon" data-act="moveUp" title="Mover arriba">',
                    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M8 12.5v-9M4.5 7 8 3.5 11.5 7"/></svg>',
                '</button>',
                '<button type="button" class="hv-btn hv-icon" data-act="moveDown" title="Mover abajo">',
                    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M8 3.5v9M4.5 9 8 12.5 11.5 9"/></svg>',
                '</button>',
                '<button type="button" class="hv-btn hv-icon hv-danger" data-act="remove" title="Eliminar imagen (Supr)">',
                    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M2.5 4h11M6 4V2.5h4V4m-5.5 0 .7 9.5h5.6L11.5 4M6.5 7v4M9.5 7v4"/></svg>',
                '</button>',
            '</div>'
        ].join('');
        document.body.appendChild(toolbar);

        const widthInput = toolbar.querySelector('#hosvet-img-width-input');
        if (widthInput) {
            widthInput.addEventListener('mousedown', function(e) { e.stopPropagation(); });
            widthInput.addEventListener('change', function() {
                const img = window.hosvetEditor.activeImg;
                if (!img) return;
                const val = parseInt(widthInput.value, 10);
                if (!isNaN(val) && val >= 30) {
                    const parentEd = img.closest('[contenteditable="true"]');
                    const maxW = parentEd ? Math.max(200, parentEd.clientWidth - 20) : 1400;
                    img.style.width = Math.min(maxW, val) + 'px';
                    img.style.height = 'auto';
                    img.style.maxHeight = 'none';
                    window.hosvetEditor.updateResizerPosition();
                    if (parentEd) parentEd.dispatchEvent(new Event('input', { bubbles: true }));
                }
            });
        }

        // Acciones de la barra flotante
        toolbar.addEventListener('click', function(e) {
            const btn = e.target.closest('button[data-act]');
            if (!btn || !window.hosvetEditor.activeImg) return;
            e.preventDefault();
            e.stopPropagation();

            const act = btn.dataset.act;
            const img = window.hosvetEditor.activeImg;
            const parentEd = img.closest('[contenteditable="true"]');
            const maxW = parentEd ? Math.max(200, parentEd.clientWidth - 24) : 1000;
            img.style.maxHeight = 'none';
            img.style.maxWidth = '100%';

            if (act === 'p15' || act === 'p25' || act === 'p50' || act === 'p75' || act === 'p100') {
                img.style.width = act.substring(1) + '%';
                img.style.height = 'auto';
            } else if (act === 'zoomOut') {
                const curW = img.offsetWidth || 150;
                img.style.width = Math.max(36, Math.round(curW * 0.90)) + 'px';
                img.style.height = 'auto';
            } else if (act === 'zoomIn') {
                const curW = img.offsetWidth || 150;
                img.style.width = Math.min(maxW, Math.round(curW * 1.10)) + 'px';
                img.style.height = 'auto';
            } else if (act === 'resetSize') {
                const natW = img.naturalWidth || 300;
                img.style.width = Math.min(maxW, natW) + 'px';
                img.style.height = 'auto';
                img.style.transform = '';
                delete img.dataset.rot;
            } else if (act === 'inline') {
                img.style.float = 'none';
                img.style.clear = 'none';
                img.style.display = 'inline-block';
                img.style.verticalAlign = 'middle';
                img.style.margin = '2px 6px';
            } else if (act === 'wrapLeft') {
                img.style.float = 'left';
                img.style.clear = 'none';
                img.style.display = 'inline-block';
                img.style.margin = '4px 16px 8px 0';
                if (!img.style.width || img.offsetWidth > maxW * 0.75) {
                    img.style.width = '35%';
                    img.style.height = 'auto';
                }
            } else if (act === 'wrapRight') {
                img.style.float = 'right';
                img.style.clear = 'none';
                img.style.display = 'inline-block';
                img.style.margin = '4px 0 8px 16px';
                if (!img.style.width || img.offsetWidth > maxW * 0.75) {
                    img.style.width = '35%';
                    img.style.height = 'auto';
                }
            } else if (act === 'alignLeft') {
                img.style.float = 'none';
                img.style.clear = 'both';
                img.style.display = 'block';
                img.style.margin = '10px auto 10px 0';
            } else if (act === 'alignCenter') {
                img.style.float = 'none';
                img.style.clear = 'both';
                img.style.display = 'block';
                img.style.margin = '10px auto';
            } else if (act === 'alignRight') {
                img.style.float = 'none';
                img.style.clear = 'both';
                img.style.display = 'block';
                img.style.margin = '10px 0 10px auto';
            } else if (act === 'borderCycle') {
                const mode = ((parseInt(img.dataset.borderMode || '0', 10) || 0) + 1) % 4;
                img.dataset.borderMode = String(mode);
                if (mode === 0) {
                    img.style.border = 'none';
                    img.style.borderRadius = '4px';
                    img.style.boxShadow = 'none';
                    img.style.padding = '0';
                } else if (mode === 1) {
                    img.style.border = '1px solid #cbd5e1';
                    img.style.borderRadius = '6px';
                    img.style.boxShadow = 'none';
                    img.style.padding = '3px';
                    img.style.background = '#ffffff';
                } else if (mode === 2) {
                    img.style.border = '2px solid #2563eb';
                    img.style.borderRadius = '10px';
                    img.style.boxShadow = '0 6px 16px rgba(15,23,42,0.16)';
                    img.style.padding = '4px';
                    img.style.background = '#ffffff';
                } else {
                    img.style.border = 'none';
                    img.style.borderRadius = '50%';
                    img.style.boxShadow = '0 4px 12px rgba(15,23,42,0.18)';
                    img.style.padding = '0';
                }
            } else if (act === 'rotate') {
                const rot = ((parseInt(img.dataset.rot || '0', 10) || 0) + 90) % 360;
                img.dataset.rot = String(rot);
                img.style.transform = rot === 0 ? '' : ('rotate(' + rot + 'deg)');
            } else if (act === 'moveUp' && parentEd) {
                const container = (img.parentElement && img.parentElement !== parentEd && img.parentElement.childNodes.length === 1)
                    ? img.parentElement : img;
                const prev = container.previousElementSibling;
                if (prev && parentEd.contains(prev)) {
                    prev.parentNode.insertBefore(container, prev);
                    img.scrollIntoView({ block: 'nearest' });
                } else if (img.parentElement && img.parentElement !== parentEd && img.parentElement.previousElementSibling) {
                    const targetBlock = img.parentElement.previousElementSibling;
                    targetBlock.parentNode.insertBefore(img, targetBlock);
                    img.scrollIntoView({ block: 'nearest' });
                }
            } else if (act === 'moveDown' && parentEd) {
                const container = (img.parentElement && img.parentElement !== parentEd && img.parentElement.childNodes.length === 1)
                    ? img.parentElement : img;
                const next = container.nextElementSibling;
                if (next && parentEd.contains(next)) {
                    next.parentNode.insertBefore(container, next.nextSibling);
                    img.scrollIntoView({ block: 'nearest' });
                } else if (img.parentElement && img.parentElement !== parentEd && img.parentElement.nextElementSibling) {
                    const targetBlock = img.parentElement.nextElementSibling;
                    targetBlock.parentNode.insertBefore(img, targetBlock.nextSibling);
                    img.scrollIntoView({ block: 'nearest' });
                }
            } else if (act === 'remove') {
                img.remove();
                window.hosvetEditor.hideResizer();
                if (parentEd) parentEd.dispatchEvent(new Event('input', { bubbles: true }));
                return;
            }

            window.hosvetEditor.updateResizerPosition();
            if (parentEd) parentEd.dispatchEvent(new Event('input', { bubbles: true }));
        });

        // Arrastre en los 8 tiradores (esquinas mantienen proporción salvo Shift; lados ajustan ancho/alto)
        let isDragging = false;
        let dragPos = '';
        let startX = 0;
        let startY = 0;
        let startW = 0;
        let startH = 0;
        let aspect = 1;

        resizerBox.querySelectorAll('.hosvet-resize-handle').forEach(function(h) {
            h.addEventListener('mousedown', function(e) {
                const img = window.hosvetEditor.activeImg;
                if (!img) return;
                e.preventDefault();
                e.stopPropagation();

                isDragging = true;
                dragPos = h.dataset.pos;
                startX = e.clientX;
                startY = e.clientY;
                startW = img.offsetWidth || 100;
                startH = img.offsetHeight || 100;
                aspect = startH > 0 ? (startW / startH) : 1;

                function onDragMove(ev) {
                    if (!isDragging || !window.hosvetEditor.activeImg) return;
                    ev.preventDefault();

                    const currentImg = window.hosvetEditor.activeImg;
                    const parentEd = currentImg.closest('[contenteditable="true"]');
                    const maxW = parentEd ? Math.max(200, parentEd.clientWidth - 20) : 1400;

                    let dx = ev.clientX - startX;
                    let dy = ev.clientY - startY;
                    if (dragPos.includes('w')) dx = -dx;
                    if (dragPos.includes('n')) dy = -dy;

                    currentImg.style.maxHeight = 'none';
                    currentImg.style.maxWidth = '100%';

                    if (dragPos === 'e' || dragPos === 'w') {
                        const newW = Math.max(36, Math.min(maxW, Math.round(startW + dx)));
                        currentImg.style.width = newW + 'px';
                        currentImg.style.height = ev.shiftKey ? (startH + 'px') : 'auto';
                    } else if (dragPos === 'n' || dragPos === 's') {
                        const newH = Math.max(36, Math.round(startH + dy));
                        currentImg.style.height = newH + 'px';
                        if (!ev.shiftKey) {
                            const newW = Math.max(36, Math.min(maxW, Math.round(newH * aspect)));
                            currentImg.style.width = newW + 'px';
                        } else {
                            currentImg.style.width = startW + 'px';
                        }
                    } else {
                        // Esquinas: mantiene proporción por defecto (Shift permite estirar libre)
                        const newW = Math.max(36, Math.min(maxW, Math.round(startW + dx)));
                        currentImg.style.width = newW + 'px';
                        if (ev.shiftKey) {
                            const newH = Math.max(36, Math.round(startH + dy));
                            currentImg.style.height = newH + 'px';
                        } else {
                            currentImg.style.height = 'auto';
                        }
                    }

                    window.hosvetEditor.updateResizerPosition();
                }

                function onDragEnd() {
                    if (!isDragging) return;
                    isDragging = false;
                    document.removeEventListener('mousemove', onDragMove);
                    document.removeEventListener('mouseup', onDragEnd);
                    if (window.hosvetEditor.activeImg) {
                        window.hosvetEditor.updateResizerPosition();
                        const parentEd = window.hosvetEditor.activeImg.closest('[contenteditable="true"]');
                        if (parentEd) parentEd.dispatchEvent(new Event('input', { bubbles: true }));
                    }
                }

                document.addEventListener('mousemove', onDragMove);
                document.addEventListener('mouseup', onDragEnd);
            });
        });

        // Delegación global: funciona en TODOS los editores contenteditable (página y modales)
        document.addEventListener('click', function(e) {
            if (resizerBox.contains(e.target) || toolbar.contains(e.target)) return;
            const targetImg = e.target && e.target.tagName === 'IMG' ? e.target : null;
            const editor = targetImg ? targetImg.closest('[contenteditable="true"]') : null;
            if (targetImg && editor) {
                targetImg.draggable = true;
                window.hosvetEditor.selectImage(targetImg);
            } else {
                window.hosvetEditor.hideResizer();
            }
        });

        // Ocultar al presionar Escape o borrar imagen con Supr/Backspace cuando está seleccionada
        document.addEventListener('keydown', function(e) {
            const img = window.hosvetEditor.activeImg;
            if (!img) return;
            if (document.activeElement && toolbar.contains(document.activeElement)) return;
            if (e.key === 'Escape') {
                window.hosvetEditor.hideResizer();
            } else if (e.key === 'Delete' || e.key === 'Backspace') {
                const sel = window.getSelection();
                const isEditingText = sel && sel.anchorNode && sel.anchorNode.nodeType === Node.TEXT_NODE && sel.isCollapsed;
                if (!isEditingText) {
                    e.preventDefault();
                    const parentEd = img.closest('[contenteditable="true"]');
                    img.remove();
                    window.hosvetEditor.hideResizer();
                    if (parentEd) parentEd.dispatchEvent(new Event('input', { bubbles: true }));
                }
            }
        });

        // Reubicar barra al redimensionar, hacer scroll o soltar una imagen arrastrada dentro del documento
        document.addEventListener('dragend', function(e) {
            if (e.target && e.target.tagName === 'IMG' && e.target.closest('[contenteditable="true"]')) {
                setTimeout(function() {
                    window.hosvetEditor.selectImage(e.target);
                    const parentEd = e.target.closest('[contenteditable="true"]');
                    if (parentEd) parentEd.dispatchEvent(new Event('input', { bubbles: true }));
                }, 40);
            }
        }, true);

        window.addEventListener('resize', function() { window.hosvetEditor.updateResizerPosition(); });
        document.addEventListener('scroll', function() { window.hosvetEditor.updateResizerPosition(); }, true);
    },
    initImageResizer: function(elementId) {
        this._ensureResizerUi();
        const editor = document.getElementById(elementId);
        if (!editor) return;

        if (!editor.__hasResizerListener) {
            editor.__hasResizerListener = true;
            editor.addEventListener('scroll', function() { window.hosvetEditor.updateResizerPosition(); });
            editor.addEventListener('input', function() {
                if (window.hosvetEditor.activeImg) window.hosvetEditor.updateResizerPosition();
            });
            // Permitir pegar imágenes directamente desde el portapapeles (Ctrl+V) como en Word
            editor.addEventListener('paste', function(e) {
                const items = e.clipboardData && e.clipboardData.items;
                if (!items) return;
                for (let i = 0; i < items.length; i++) {
                    if (items[i].type && items[i].type.indexOf('image/') === 0) {
                        const file = items[i].getAsFile();
                        if (!file) continue;
                        e.preventDefault();
                        const reader = new FileReader();
                        reader.onload = function(ev) {
                            if (ev.target && ev.target.result) {
                                window.hosvetEditor.insertImage(elementId, ev.target.result);
                            }
                        };
                        reader.readAsDataURL(file);
                        break;
                    }
                }
            });
        }
    },
    selectImage: function(img) {
        this._ensureResizerUi();
        this.activeImg = img;
        if (img) img.draggable = true;
        this.updateResizerPosition();
    },
    hideResizer: function() {
        const resizerBox = document.getElementById("hosvet-img-resizer-overlay");
        const toolbar = document.getElementById("hosvet-img-toolbar");
        if (resizerBox) resizerBox.style.display = 'none';
        if (toolbar) toolbar.style.display = 'none';
        this.activeImg = null;
    },
    updateResizerPosition: function() {
        const resizerBox = document.getElementById("hosvet-img-resizer-overlay");
        const toolbar = document.getElementById("hosvet-img-toolbar");
        if (!resizerBox || !toolbar) return;
        if (!this.activeImg || !this.activeImg.isConnected) {
            resizerBox.style.display = 'none';
            toolbar.style.display = 'none';
            this.activeImg = null;
            return;
        }

        const rect = this.activeImg.getBoundingClientRect();
        const parentEd = this.activeImg.closest('[contenteditable="true"]');
        if (rect.width <= 0 || rect.height <= 0) {
            resizerBox.style.display = 'none';
            toolbar.style.display = 'none';
            return;
        }
        if (parentEd) {
            const edRect = parentEd.getBoundingClientRect();
            const fueraDeEditor = rect.bottom < edRect.top || rect.top > edRect.bottom || rect.right < edRect.left || rect.left > edRect.right;
            if (fueraDeEditor) {
                resizerBox.style.display = 'none';
                toolbar.style.display = 'none';
                return;
            }
        }

        // Posicionar marco (position: fixed usa coordenadas de viewport directamente)
        resizerBox.style.display = 'block';
        resizerBox.style.top = rect.top + 'px';
        resizerBox.style.left = rect.left + 'px';
        resizerBox.style.width = rect.width + 'px';
        resizerBox.style.height = rect.height + 'px';

        // Actualizar indicador de tamaño y campo numérico
        const edWidth = parentEd ? Math.max(1, parentEd.clientWidth - 20) : window.innerWidth;
        const pct = Math.min(100, Math.max(1, Math.round((rect.width / edWidth) * 100)));
        const badge = document.getElementById("hosvet-img-size-badge");
        if (badge) {
            badge.textContent = Math.round(rect.width) + ' × ' + Math.round(rect.height) + ' px · ' + pct + '%';
        }
        const widthInput = document.getElementById("hosvet-img-width-input");
        if (widthInput && document.activeElement !== widthInput) {
            widthInput.value = Math.round(rect.width);
        }

        // Posicionar barra flotante siempre visible dentro del viewport (arriba o abajo de la imagen)
        toolbar.style.display = 'flex';
        const tbRect = toolbar.getBoundingClientRect();
        const tbW = tbRect.width || 560;
        const tbH = tbRect.height || 38;
        const pad = 8;

        let tbTop = rect.top - tbH - 10;
        if (tbTop < pad) {
            tbTop = rect.bottom + 10;
            if (tbTop + tbH > window.innerHeight - pad) {
                tbTop = Math.max(pad, Math.min(window.innerHeight - tbH - pad, rect.top + 8));
            }
        }
        let tbLeft = rect.left + (rect.width / 2) - (tbW / 2);
        tbLeft = Math.max(pad, Math.min(window.innerWidth - tbW - pad, tbLeft));

        toolbar.style.top = tbTop + 'px';
        toolbar.style.left = tbLeft + 'px';
    },
    getDocument: function (titleId, editorId) {
        return {
            titulo: document.getElementById(titleId)?.value || "",
            html: this.getContent(editorId)
        };
    },
    printDocument: function(title, html) {
        const printWindow = window.open('', '_blank', 'width=900,height=900');
        if (!printWindow) {
            void window.numericaUi.showAlert({
                text: "Permite las ventanas emergentes en tu navegador para imprimir el documento.",
                icon: "warning"
            });
            return;
        }

        printWindow.document.open();
        printWindow.document.write(`<!DOCTYPE html>
<html>
<head>
    <meta charset="utf-8">
    <title>${(title || 'Documento Clínico').replaceAll('&', '&amp;').replaceAll('<', '&lt;')}</title>
    <style>
        body {
            font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
            font-size: 11pt;
            line-height: 1.5;
            color: #212529;
            margin: 20mm 25mm;
            padding: 0;
            background: #fff;
        }
        img {
            max-width: 100%;
            height: auto;
        }
        p::after, div::after {
            content: "";
            display: table;
            clear: none;
        }
        table {
            width: 100%;
            border-collapse: collapse;
            margin: 12px 0;
            clear: both;
        }
        table, th, td {
            border: 1px solid #adb5bd;
        }
        th, td {
            padding: 6px 10px;
        }
        @media print {
            @page {
                margin: 15mm 20mm;
                size: auto;
            }
            body {
                margin: 0;
            }
        }
    </style>
</head>
<body>
    ${html || ''}
    <script>
        window.onload = function() {
            setTimeout(function() {
                window.print();
            }, 300);
        };
    <\/script>
</body>
</html>`);
        printWindow.document.close();
    }
};

// Auto-inicializar el editor de imágenes estilo Word para TODOS los editores de documentos del sistema
if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', function() { window.hosvetEditor._ensureResizerUi(); });
} else {
    window.hosvetEditor._ensureResizerUi();
}

window.hosvetColaClinica = (() => {
    const STORAGE_KEY = 'hosvet_cola_sonido_activo';
    let audio;
    let listenerRegistrado = false;

    async function asegurarAudio() {
        const AudioContext = window.AudioContext || window.webkitAudioContext;
        if (!AudioContext) return false;

        audio ??= new AudioContext();
        if (audio.state !== 'running') {
            try {
                await audio.resume();
            } catch {
                return false;
            }
        }
        return audio.state === 'running';
    }

    function registrarDesbloqueo() {
        if (listenerRegistrado) return;
        listenerRegistrado = true;
        const desbloquear = async () => {
            if (localStorage.getItem(STORAGE_KEY) !== '1') return;
            const ok = await asegurarAudio();
            if (ok) {
                document.removeEventListener('pointerdown', desbloquear, true);
                document.removeEventListener('keydown', desbloquear, true);
                listenerRegistrado = false;
            }
        };
        document.addEventListener('pointerdown', desbloquear, true);
        document.addEventListener('keydown', desbloquear, true);
    }

    return {
        obtenerPreferencia() {
            try {
                return localStorage.getItem(STORAGE_KEY) === '1';
            } catch {
                return false;
            }
        },

        guardarPreferencia(activo) {
            try {
                localStorage.setItem(STORAGE_KEY, activo ? '1' : '0');
            } catch { }
        },

        async prepararAutoActivacion() {
            const ok = await asegurarAudio();
            if (!ok) registrarDesbloqueo();
            return ok;
        },

        async activar() {
            return await asegurarAudio();
        },

        async sonar() {
            if (!(await asegurarAudio())) {
                registrarDesbloqueo();
                return;
            }

            const tono = audio.createOscillator();
            const volumen = audio.createGain();
            const ahora = audio.currentTime;

            tono.frequency.setValueAtTime(660, ahora);
            tono.frequency.setValueAtTime(880, ahora + 0.13);
            volumen.gain.setValueAtTime(0.14, ahora);
            volumen.gain.exponentialRampToValueAtTime(0.001, ahora + 0.35);
            tono.connect(volumen);
            volumen.connect(audio.destination);
            tono.start(ahora);
            tono.stop(ahora + 0.35);
        }
    };
})();

window.hosvetSessionWatcher = (() => {
    const STORAGE_KEY = 'hosvet.session';
    const TAB_KEY = 'hosvet.tab_alive';
    const PERSISTENT_KEY = 'hosvet.session_persist';
    const CHANNEL_NAME = 'hosvet_tabs';
    let ref = null;
    let handlersAttached = false;
    let channel = null;

    function asegurarCanal() {
        if (channel || typeof BroadcastChannel === 'undefined') return;
        channel = new BroadcastChannel(CHANNEL_NAME);
        channel.onmessage = (ev) => {
            if (ev.data === 'ping' && ref && localStorage.getItem(STORAGE_KEY) !== null) {
                channel.postMessage('pong');
            }
        };
    }

    function verificar() {
        if (!ref) return;
        if (localStorage.getItem(STORAGE_KEY) === null) {
            try { sessionStorage.removeItem(TAB_KEY); } catch { }
            ref.invokeMethodAsync('OnBrowserSessionCleared').catch(() => {});
        }
    }

    return {
        marcarActiva(recordarme) {
            try { sessionStorage.setItem(TAB_KEY, '1'); } catch { }
            try {
                if (recordarme) localStorage.setItem(PERSISTENT_KEY, '1');
                else localStorage.removeItem(PERSISTENT_KEY);
            } catch { }
            asegurarCanal();
        },
        async verificarYVigilar(dotNetRef) {
            if (!await this.existe()) return false;
            ref = dotNetRef;
            asegurarCanal();
            if (handlersAttached) return true;
            handlersAttached = true;
            window.addEventListener('storage', (e) => {
                if (e.key === null || e.key === STORAGE_KEY) verificar();
            });
            window.addEventListener('focus', verificar);
            document.addEventListener('visibilitychange', () => {
                if (document.visibilityState === 'visible') verificar();
            });
            return true;
        },
        existe() {
            if (localStorage.getItem(STORAGE_KEY) === null) {
                try { sessionStorage.removeItem(TAB_KEY); } catch { }
                return Promise.resolve(false);
            }
            try {
                if (localStorage.getItem(PERSISTENT_KEY) === '1') {
                    sessionStorage.setItem(TAB_KEY, '1');
                    return Promise.resolve(true);
                }
            } catch { }
            try {
                if (sessionStorage.getItem(TAB_KEY) === '1') {
                    return Promise.resolve(true);
                }
            } catch { }

            if (typeof BroadcastChannel === 'undefined') {
                return Promise.resolve(true);
            }

            return new Promise((resolve) => {
                let resuelto = false;
                const probe = new BroadcastChannel(CHANNEL_NAME);
                const timer = setTimeout(() => {
                    if (resuelto) return;
                    resuelto = true;
                    try { probe.close(); } catch { }
                    try { localStorage.removeItem(STORAGE_KEY); } catch { }
                    resolve(false);
                }, 90);

                probe.onmessage = (ev) => {
                    if (resuelto || ev.data !== 'pong') return;
                    resuelto = true;
                    clearTimeout(timer);
                    try { sessionStorage.setItem(TAB_KEY, '1'); } catch { }
                    try { probe.close(); } catch { }
                    resolve(true);
                };

                probe.postMessage('ping');
            });
        },
        detener() {
            ref = null;
            try { sessionStorage.removeItem(TAB_KEY); } catch { }
            try { localStorage.removeItem(PERSISTENT_KEY); } catch { }
        }
    };
})();

window.hosvetRememberLogin = {
    guardar(username, localidad) {
        try {
            localStorage.setItem('hosvet.remember_login', JSON.stringify({
                username: String(username ?? '').trim(),
                localidad: Number(localidad ?? 0)
            }));
        } catch { }
    },
    cargar() {
        try {
            const raw = localStorage.getItem('hosvet.remember_login');
            if (!raw) return null;
            const data = JSON.parse(raw);
            if (!data || typeof data.username !== 'string' || !data.username.trim()) return null;
            return {
                username: data.username.trim(),
                localidad: Number(data.localidad ?? 0) || 0
            };
        } catch {
            return null;
        }
    },
    limpiar() {
        try { localStorage.removeItem('hosvet.remember_login'); } catch { }
    }
};

window.hosvetDraft = {
    save(key, value) {
        try { localStorage.setItem('hosvet.draft.' + key, value); } catch { }
    },
    load(key) {
        try { return localStorage.getItem('hosvet.draft.' + key); } catch { return null; }
    },
    remove(key) {
        try { localStorage.removeItem('hosvet.draft.' + key); } catch { }
    }
};
// Keep typing local to the input. Notify Blazor only when the RUC is complete,
// so intermediate keystrokes do not render the supplier form again.
(() => {
    const pending = new WeakMap();
    document.addEventListener('input', event => {
        const input = event.target;
        if (!(input instanceof HTMLInputElement) ||
            input.getAttribute('data-consultar-ruc-automatico') !== 'true') return;

        clearTimeout(pending.get(input));
        if (event.isComposing) return;
        const ruc = input.value.trim();
        if (!/^\d{10}001$/.test(ruc)) return;

        pending.set(input, setTimeout(() => {
            pending.delete(input);
            if (input.isConnected && input.value.trim() === ruc) {
                input.dispatchEvent(new CustomEvent('consultaridentificacion', {
                    bubbles: true,
                    detail: ruc
                }));
            }
        }, 300));
    });
    document.addEventListener('keydown', event => {
        if (event.key === 'Enter' && event.target instanceof HTMLInputElement) {
            clearTimeout(pending.get(event.target));
            pending.delete(event.target);
        }
    }, true);
})();
window.hosvetDialog = {
    open(dialog) {
        if (!dialog || dialog.open) return;
        dialog.oncancel = (event) => {
            event.preventDefault();
            dialog.querySelector(".btn-close")?.click();
        };
        dialog.showModal();
    },
    close(dialog) {
        dialog?.close();
    }
};

window.hosvetNotificaciones = (() => {
    let audioCtx = null;
    let desbloqueado = false;

    const asegurarContexto = () => {
        const AudioCtor = window.AudioContext || window.webkitAudioContext;
        if (!AudioCtor) return null;
        if (!audioCtx) {
            audioCtx = new AudioCtor();
        }
        if (audioCtx.state === "suspended") {
            audioCtx.resume().catch(() => { });
        }
        return audioCtx;
    };

    const desbloquear = () => {
        if (desbloqueado && audioCtx && audioCtx.state === "running") return;
        const ctx = asegurarContexto();
        if (ctx) {
            desbloqueado = true;
        }
    };

    ["click", "keydown", "touchstart"].forEach(evt => {
        window.addEventListener(evt, desbloquear, { passive: true });
    });

    const tocarTono = (ctx, inicio, duracion, frecuencia, volumen, tipo = "sine") => {
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();
        osc.type = tipo;
        osc.frequency.setValueAtTime(frecuencia, inicio);

        gain.gain.setValueAtTime(0.0001, inicio);
        gain.gain.exponentialRampToValueAtTime(volumen, inicio + 0.02);
        gain.gain.exponentialRampToValueAtTime(0.0001, inicio + duracion);

        osc.connect(gain);
        gain.connect(ctx.destination);
        osc.start(inicio);
        osc.stop(inicio + duracion + 0.02);
    };

    const reproducirAlerta = (esEmergencia = false) => {
        try {
            const ctx = asegurarContexto();
            if (!ctx) return false;
            const now = ctx.currentTime + 0.02;

            if (esEmergencia) {
                // Alerta de emergencia más larga e intensa (~3.1 segundos, 4 ciclos de doble tono)
                for (let ciclo = 0; ciclo < 4; ciclo++) {
                    const base = now + ciclo * 0.76;
                    tocarTono(ctx, base, 0.28, 920, 0.26, "triangle");
                    tocarTono(ctx, base + 0.24, 0.36, 1240, 0.28, "sawtooth");
                }
            } else {
                // Campanita corta y agradable para orden o cita normal (~0.6 segundos)
                tocarTono(ctx, now, 0.22, 880, 0.18, "sine");
                tocarTono(ctx, now + 0.16, 0.36, 1174.66, 0.20, "sine");
            }
            return true;
        } catch {
            return false;
        }
    };

    const obtenerLeidas = (clave) => {
        try {
            const raw = localStorage.getItem(clave);
            return raw ? JSON.parse(raw) : [];
        } catch {
            return [];
        }
    };

    const guardarLeidas = (clave, lista) => {
        try {
            localStorage.setItem(clave, JSON.stringify(lista || []));
        } catch { }
    };

    return {
        reproducirAlerta,
        obtenerLeidas,
        guardarLeidas
    };
})();



window.hosvetTransfusionAdjunto = {
    abrir(dialog) {
        dialog.oncancel = event => event.preventDefault();
        if (!dialog.open) dialog.showModal();
    },
    cerrar(dialog) {
        dialog.close();
    },
    async url(stream, mime) {
        return URL.createObjectURL(new Blob([await stream.arrayBuffer()], { type: mime }));
    },
    liberar(url) {
        if (url) URL.revokeObjectURL(url);
    }
};

// Asistente IA: baja al último mensaje. Sin "forzado" solo baja si el usuario ya está
// cerca del final, para no interrumpirlo si subió a leer mensajes anteriores.
window.hosvetIaScroll = (el, forzado) => {
    if (!el) return;
    const cercaDelFinal = el.scrollHeight - el.scrollTop - el.clientHeight < 140;
    if (forzado || cercaDelFinal) el.scrollTop = el.scrollHeight;
};

// Posición del asistente: solo una preferencia visual local, sin datos de sesión.
(() => {
    const clave = "hosvet.ia.posicion.v1";
    let botonActual, posicion;
    function limites(el) {
        return { x: Math.max(0, window.innerWidth - el.offsetWidth - 8),
                 y: Math.max(0, window.innerHeight - el.offsetHeight - 8) };
    }
    function colocar(el, x, y) {
        const max = limites(el);
        x = Math.max(Math.min(8, max.x), Math.min(x, max.x));
        y = Math.max(Math.min(8, max.y), Math.min(y, max.y));
        el.style.left = x + "px";
        el.style.top = y + "px";
        el.style.right = "auto";
        el.style.bottom = "auto";
        return { x: max.x ? x / max.x : 0, y: max.y ? y / max.y : 0 };
    }
    function restaurar() {
        if (!botonActual?.isConnected || !posicion) return;
        const max = limites(botonActual);
        colocar(botonActual, posicion.x * max.x, posicion.y * max.y);
    }
    window.addEventListener("resize", restaurar);
    window.hosvetIaPasear = (el, x) => {
        if (!el || el !== botonActual || !el.isConnected || el.classList.contains("ia-arrastrando")) return;
        posicion = colocar(el, x, el.getBoundingClientRect().top);
    };
    window.hosvetIaAjustar = (el) => {
        if (el === botonActual && el.isConnected) restaurar();
    };
    window.hosvetIaMover = (el, handle = el) => {
        if (!el || !handle || el === botonActual) return;
        botonActual = el;
        posicion = null;
        try {
            const valor = JSON.parse(localStorage.getItem(clave));
            if (valor && Number.isFinite(valor.x) && Number.isFinite(valor.y)) posicion = valor;
        } catch { }
        restaurar();
        let gesto = null, bloquearClick = false;
        const reducirMovimiento = window.matchMedia('(prefers-reduced-motion: reduce)');
        let cuadro = 0, inclinacion = 0, objetivo = 0, ultimoMovimiento = 0, ultimoCuadro = 0;
        const limitar = (v, max) => Math.max(-max, Math.min(max, v));
        function animarArrastre(ahora) {
            cuadro = 0;
            if (!gesto?.movido || !el.isConnected || reducirMovimiento.matches) {
                limpiarInercia();
                return;
            }
            const dt = Math.min(50, Math.max(1, ahora - ultimoCuadro));
            ultimoCuadro = ahora;
            // While held still, the character settles instead of looping a swing.
            if (ahora - ultimoMovimiento > 55) objetivo *= Math.exp(-dt / 65);
            inclinacion += (objetivo - inclinacion) * (1 - Math.exp(-dt / 65));
            if (Math.abs(inclinacion) < .05 && Math.abs(objetivo) < .05) inclinacion = objetivo = 0;
            el.style.setProperty('--numi-drag-tilt', inclinacion.toFixed(2) + 'deg');
            el.dataset.numiDragSway = (inclinacion / 11).toFixed(3);
            cuadro = requestAnimationFrame(animarArrastre);
        }
        function limpiarInercia() {
            if (cuadro) cancelAnimationFrame(cuadro);
            cuadro = inclinacion = objetivo = 0;
            el.style.removeProperty('--numi-drag-tilt');
            delete el.dataset.numiDragSway;
        }
        handle.addEventListener("pointerdown", e => {
            if (!e.isPrimary || e.button !== 0) return;
            bloquearClick = false;
            const rect = el.getBoundingClientRect();
            gesto = { id: e.pointerId, x: e.clientX, y: e.clientY,
                      left: rect.left, top: rect.top, movido: false, ultimoX: rect.left, tiempo: performance.now() };
            handle.setPointerCapture(e.pointerId);
        });
        handle.addEventListener("pointermove", e => {
            if (!gesto || gesto.id !== e.pointerId) return;
            const dx = e.clientX - gesto.x, dy = e.clientY - gesto.y;
            if (!gesto.movido && Math.hypot(dx, dy) < 7) return;
            gesto.movido = true;
            el.classList.add("ia-arrastrando");
            posicion = colocar(el, gesto.left + dx, gesto.top + dy);
            if (!reducirMovimiento.matches && !el.classList.contains('numi-compact')) {
                const ahora = performance.now(), x = el.getBoundingClientRect().left;
                const dt = Math.max(16, ahora - gesto.tiempo);
                objetivo = limitar((x - gesto.ultimoX) / dt * 10, 11);
                // The displayed body trails the direction of the movement.
                gesto.ultimoX = x; gesto.tiempo = ultimoMovimiento = ahora;
                if (!cuadro) { ultimoCuadro = ahora; cuadro = requestAnimationFrame(animarArrastre); }
            }
        });
        function terminar(e) {
            if (!gesto || gesto.id !== e.pointerId) return;
            bloquearClick = gesto.movido;
            gesto = null;
            el.classList.remove("ia-arrastrando");
            limpiarInercia();
            if (bloquearClick && posicion) {
                try { localStorage.setItem(clave, JSON.stringify(posicion)); } catch { }
            }
        }
        handle.addEventListener("pointerup", terminar);
        handle.addEventListener("pointercancel", terminar);
        handle.addEventListener("lostpointercapture", terminar);
        handle.addEventListener("click", e => {
            if (!bloquearClick || e.detail === 0) return;
            bloquearClick = false;
            e.preventDefault();
            e.stopImmediatePropagation();
        }, true);
    };
})();

// Lleva a la ficha clínica ya renderizada, dejando libre la cabecera fija.
window.hosvetIrAAtencion = (id) => {
    const destino = document.getElementById(id);
    if (!destino || !destino.getClientRects().length) return false;

    // Esperar a que el navegador termine el cambio de ruta y el enfoque del encabezado.
    requestAnimationFrame(() => requestAnimationFrame(() => {
        if (!destino.isConnected || !destino.getClientRects().length) return;
        const cabecera = destino.closest(".workspace")?.querySelector(".workspace-header");
        const altura = cabecera && ["sticky", "fixed"].includes(getComputedStyle(cabecera).position)
            ? cabecera.getBoundingClientRect().height : 0;
        destino.style.scrollMarginTop = (altura + 16) + "px";
        destino.focus({ preventScroll: true });
        destino.scrollIntoView({
            block: "start",
            inline: "nearest",
            behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "instant" : "smooth"
        });
    }));
    return true;
};

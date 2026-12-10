const vistas = new WeakMap();
const rutaPdf = "https://cdn.jsdelivr.net/npm/pdfjs-dist@6.4.299/";
let cargandoConversor;

function cargarConversor() {
    cargandoConversor ??= new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = "https://cdn.jsdelivr.net/npm/html2pdf.js@0.14.0/dist/html2pdf.bundle.min.js";
        script.crossOrigin = "anonymous";
        script.referrerPolicy = "no-referrer";
        script.onload = () => resolve(window.html2pdf);
        script.onerror = () => {
            cargandoConversor = undefined;
            script.remove();
            reject(new Error("No se pudo cargar el conversor de PDF."));
        };
        document.head.append(script);
    });
    return cargandoConversor;
}

export async function generarPdf(titulo, html, identidad = "") {
    const plantilla = document.createElement("template");
    plantilla.innerHTML = html;
    const etiquetas = new Set("P DIV SPAN BR HR STRONG B EM I U S STRIKE H1 H2 H3 H4 UL OL LI TABLE THEAD TBODY TR TH TD IMG FIGURE FIGCAPTION BLOCKQUOTE SUB SUP FONT".split(" "));
    const estilos = "font-size font-family font-weight font-style text-decoration color background-color text-align vertical-align width height max-width max-height margin-left margin-right float border border-collapse padding".split(" ");
    for (const nodo of plantilla.content.querySelectorAll("*")) {
        if (!etiquetas.has(nodo.tagName)) {
            if (["SCRIPT", "STYLE", "IFRAME", "OBJECT", "EMBED", "SVG", "MATH"].includes(nodo.tagName))
                nodo.remove();
            else
                nodo.replaceWith(...nodo.childNodes);
            continue;
        }
        const valores = estilos.map(nombre => [nombre, nodo.style.getPropertyValue(nombre)]);
        for (const atributo of [...nodo.attributes]) {
            if (nodo.tagName === "IMG" && atributo.name === "src") {
                const url = new URL(atributo.value, document.baseURI);
                if (url.origin === location.origin || /^data:image\/(png|jpe?g|webp|gif);base64,/i.test(atributo.value)) continue;
            }
            if (["alt", "colspan", "rowspan", "width", "height", "face", "color", "size"].includes(atributo.name)) continue;
            nodo.removeAttribute(atributo.name);
        }
        for (const [nombre, valor] of valores)
            if (valor && !/url\s*\(/i.test(valor)) nodo.style.setProperty(nombre, valor);
    }

    if (!plantilla.content.textContent.trim() && !plantilla.content.querySelector("img[src]"))
        throw new Error("El documento está vacío.");

    const contenido = document.createElement("article");
    contenido.style.cssText = "font: 11pt/1.5 Arial, sans-serif; color: #212529; overflow-wrap: anywhere";
    const encabezado = document.createElement("h1");
    encabezado.style.fontSize = "16pt";
    encabezado.textContent = titulo;
    for (const imagen of plantilla.content.querySelectorAll("img")) imagen.style.maxWidth ||= "100%";
    contenido.insertAdjacentHTML("afterbegin", identidad);
    contenido.append(encabezado, plantilla.content);
    const html2pdf = await cargarConversor();
    return await html2pdf().set({
        margin: [15, 20],
        image: { type: "jpeg", quality: 0.95 },
        html2canvas: { scale: 2, logging: false, backgroundColor: "#ffffff" },
        jsPDF: { unit: "mm", format: "a4", orientation: "portrait" },
        pagebreak: { mode: ["css", "legacy"], avoid: ["tr", "img"] }
    }).from(contenido).outputPdf("blob");
}

export function tomarPosicion(contenedor) {
    const estado = vistas.get(contenedor);
    if (!estado?.seleccion) return null;
    const posicion = estado.seleccion;
    estado.seleccion = null;
    estado.limpiarMarca?.();
    return posicion;
}

export async function cerrarVisor(contenedor) {
    const anterior = vistas.get(contenedor);
    vistas.delete(contenedor);
    if (anterior) await anterior.carga.destroy();
}

export async function mostrarPdf(contenedor, url, anchoSello, editable) {
    await cerrarVisor(contenedor);
    const pdfjs = await import(rutaPdf + "build/pdf.min.mjs");
    pdfjs.GlobalWorkerOptions.workerSrc = rutaPdf + "build/pdf.worker.min.mjs";
    if (!contenedor.isConnected) return;
    const carga = pdfjs.getDocument({
        url,
        isEvalSupported: false,
        cMapUrl: rutaPdf + "cmaps/",
        cMapPacked: true,
        standardFontDataUrl: rutaPdf + "standard_fonts/",
        wasmUrl: rutaPdf + "wasm/"
    });
    const estado = { carga, seleccion: null };
    vistas.set(contenedor, estado);
    const pdf = await carga.promise;

    const selector = document.createElement("select");
    selector.className = "form-select form-select-sm w-auto";
    selector.setAttribute("aria-label", "Página del documento");
    for (let numero = 1; numero <= pdf.numPages; numero++)
        selector.add(new Option("Página " + numero, numero));

    const mensaje = document.createElement("span");
    mensaje.className = "small";
    mensaje.setAttribute("role", "status");
    const barra = document.createElement("div");
    barra.className = "d-flex flex-wrap gap-2 align-items-center mb-2";
    barra.append(selector, mensaje);
    const desplazamiento = document.createElement("div");
    desplazamiento.style.cssText = "max-height:55vh; overflow:auto; background:#eef2f6; padding:8px";
    contenedor.replaceChildren(barra, desplazamiento);

    async function dibujar() {
        selector.disabled = true;
        estado.seleccion = null;
        estado.limpiarMarca = null;
        mensaje.textContent = editable ? "Haz clic sobre la página donde quieres ubicar la firma." : "";
        try {
            const numero = Number(selector.value);
            const pagina = await pdf.getPage(numero);
            const tamano = pagina.getViewport({ scale: 1 });
            const vista = pagina.getViewport({ scale: Math.min(1.5, Math.max(200, desplazamiento.clientWidth - 24) / tamano.width) });
            const hoja = document.createElement("div");
            hoja.style.cssText = "position:relative; margin:auto; width:fit-content";
            const canvas = document.createElement("canvas");
            canvas.style.cssText = "display:block; max-width:100%; height:auto";
            canvas.width = Math.ceil(vista.width);
            canvas.height = Math.ceil(vista.height);
            hoja.append(canvas);
            desplazamiento.replaceChildren(hoja);
            await pagina.render({ canvas, viewport: vista }).promise;
            if (!editable) return;

            canvas.style.cursor = "crosshair";
            const marca = document.createElement("span");
            marca.textContent = "Firma electrónica";
            marca.style.cssText = "position:absolute; pointer-events:none; background:#e4efff; border:1px dashed #1450a0; color:#143e78; font-size:12px; padding:4px; white-space:nowrap; overflow:hidden";
            marca.hidden = true;
            hoja.append(marca);
            estado.limpiarMarca = () => {
                marca.hidden = true;
                mensaje.textContent = "Haz clic sobre la página donde quieres ubicar la firma.";
            };
            canvas.addEventListener("click", evento => {
                const caja = canvas.getBoundingClientRect();
                const anchoMm = tamano.width * 25.4 / 72;
                const altoMm = tamano.height * 25.4 / 72;
                const x = (evento.clientX - caja.left) / caja.width * anchoMm;
                const y = (evento.clientY - caja.top) / caja.height * altoMm;
                if (x + anchoSello > anchoMm || y > altoMm - 12) {
                    estado.seleccion = null;
                    marca.hidden = true;
                    mensaje.textContent = "Elige un punto con más espacio para el sello.";
                    return;
                }
                estado.seleccion = { pagina: numero, x, y };
                marca.style.left = x / anchoMm * 100 + "%";
                marca.style.top = y / altoMm * 100 + "%";
                marca.style.width = anchoSello / anchoMm * 100 + "%";
                marca.hidden = false;
                mensaje.textContent = "Ubicación seleccionada. Puedes cambiarla con otro clic.";
            });
        } finally {
            selector.disabled = false;
        }
    }

    selector.addEventListener("change", () => dibujar().catch(() => {
        mensaje.textContent = "No se pudo mostrar esta página.";
    }));
    await dibujar();
}

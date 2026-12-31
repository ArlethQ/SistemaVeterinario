export function initMenuDnd(container, dotNetRef) {
    if (!container) return;
    if (container._menuDndCleanup) container._menuDndCleanup();

    let origenId = 0;
    let origenEsBloque = false;
    let origenPadre = "0";
    let ultimoMarcado = null;
    let scrollVel = 0;
    let scrollRaf = 0;

    function detenerAutoScroll() {
        scrollVel = 0;
        if (scrollRaf) {
            cancelAnimationFrame(scrollRaf);
            scrollRaf = 0;
        }
    }

    function obtenerScrollContainer() {
        if (container.scrollHeight > container.clientHeight + 2) return container;
        const ancestro = container.closest(".menu-org-scroll");
        if (ancestro && ancestro.scrollHeight > ancestro.clientHeight + 2) return ancestro;
        return null;
    }

    function pasoAutoScroll() {
        if (!scrollVel || !origenId) {
            scrollRaf = 0;
            return;
        }
        const scrollEl = obtenerScrollContainer();
        if (scrollEl) {
            scrollEl.scrollTop += scrollVel;
        } else {
            window.scrollBy(0, scrollVel);
        }
        scrollRaf = requestAnimationFrame(pasoAutoScroll);
    }

    function actualizarAutoScroll(clientY) {
        const scrollEl = obtenerScrollContainer();
        if (scrollEl) {
            const rect = scrollEl.getBoundingClientRect();
            const margen = 70;
            if (clientY < rect.top + margen) {
                scrollVel = -Math.max(6, Math.round(((rect.top + margen - clientY) / margen) * 18));
            } else if (clientY > rect.bottom - margen) {
                scrollVel = Math.max(6, Math.round(((clientY - (rect.bottom - margen)) / margen) * 18));
            } else {
                scrollVel = 0;
            }
        } else {
            const margen = 95;
            const alto = window.innerHeight || document.documentElement.clientHeight;
            if (clientY < margen) {
                scrollVel = -Math.max(6, Math.round(((margen - clientY) / margen) * 18));
            } else if (clientY > alto - margen) {
                scrollVel = Math.max(6, Math.round(((clientY - (alto - margen)) / margen) * 18));
            } else {
                scrollVel = 0;
            }
        }
        if (scrollVel !== 0 && !scrollRaf) {
            scrollRaf = requestAnimationFrame(pasoAutoScroll);
        }
    }

    function limpiarMarcas() {
        container.querySelectorAll(".dnd-dragging, .dnd-drop-above, .dnd-drop-below, .dnd-drop-inside, .dnd-block-above, .dnd-block-below")
            .forEach(el => el.classList.remove("dnd-dragging", "dnd-drop-above", "dnd-drop-below", "dnd-drop-inside", "dnd-block-above", "dnd-block-below"));
        container.querySelectorAll(".dnd-block-banner").forEach(el => el.remove());
        ultimoMarcado = null;
    }

    function buscarDestinoPorY(clientY, esBloque) {
        const selector = esBloque
            ? '.menu-tree-node[data-raiz-id]:not([data-raiz-id="0"])'
            : '[data-menu-id]';
        const candidatos = container.querySelectorAll(selector);
        let mejor = null;
        let mejorDist = Infinity;
        for (const el of candidatos) {
            const id = parseInt((esBloque ? el.dataset.raizId : el.dataset.menuId) || "0", 10);
            if (!id || id === origenId) continue;
            const rect = el.getBoundingClientRect();
            if (rect.height <= 0) continue;
            const centro = rect.top + rect.height / 2;
            const dist = Math.abs(clientY - centro);
            if (dist < mejorDist) {
                mejorDist = dist;
                mejor = el;
            }
        }
        return mejor;
    }

    function calcularInfo(target, clientY) {
        if (!origenId) return null;

        if (origenEsBloque) {
            let bloque = target && target.closest ? target.closest('.menu-tree-node[data-raiz-id]:not([data-raiz-id="0"])') : null;
            if (!bloque) bloque = buscarDestinoPorY(clientY, true);
            if (!bloque) return null;
            const destId = parseInt(bloque.dataset.raizId || "0", 10);
            if (!destId || destId === origenId) return null;
            const rect = bloque.getBoundingClientRect();
            const modoBloque = clientY < rect.top + rect.height / 2 ? "arriba" : "abajo";
            return { el: bloque, destId, modo: modoBloque, nombre: bloque.dataset.raizNombre || "", esBloque: true };
        }

        let row = target && target.closest ? target.closest("[data-menu-id]") : null;
        if (!row) row = buscarDestinoPorY(clientY, false);
        if (!row) return null;
        const destId = parseInt(row.dataset.menuId || "0", 10);
        if (!destId || destId === origenId) return null;

        const esPadre = row.dataset.esPadre === "true";
        const rect = row.getBoundingClientRect();
        let modo;
        if (esPadre && rect.height > 0) {
            const rel = (clientY - rect.top) / rect.height;
            modo = rel < 0.25 ? "arriba" : rel > 0.75 ? "abajo" : "dentro";
        } else {
            modo = clientY < rect.top + rect.height / 2 ? "arriba" : "abajo";
        }
        return { el: row, destId, modo, nombre: row.dataset.nombre || "", esBloque: false };
    }

    function onDragStart(e) {
        const row = e.target && e.target.closest ? e.target.closest("[data-menu-id]") : null;
        if (!row) return;
        origenId = parseInt(row.dataset.menuId || "0", 10);
        origenEsBloque = row.dataset.esBloque === "true";
        origenPadre = row.dataset.padre || "0";
        if (!origenId) return;

        row.classList.add("dnd-dragging");
        if (e.dataTransfer) {
            e.dataTransfer.effectAllowed = "move";
            e.dataTransfer.setData("text/plain", String(origenId));
        }
    }

    function onDragOver(e) {
        if (!origenId) return;
        e.preventDefault();
        if (e.dataTransfer) e.dataTransfer.dropEffect = "move";
        actualizarAutoScroll(e.clientY);

        if (e.target && e.target.closest && e.target.closest(".dnd-block-banner")) {
            return;
        }

        const info = calcularInfo(e.target, e.clientY);
        if (!info) return;

        if (ultimoMarcado && ultimoMarcado.el === info.el && ultimoMarcado.modo === info.modo) return;
        container.querySelectorAll(".dnd-drop-above, .dnd-drop-below, .dnd-drop-inside, .dnd-block-above, .dnd-block-below")
            .forEach(el => el.classList.remove("dnd-drop-above", "dnd-drop-below", "dnd-drop-inside", "dnd-block-above", "dnd-block-below"));
        container.querySelectorAll(".dnd-block-banner").forEach(el => el.remove());

        if (info.esBloque) {
            info.el.classList.add(info.modo === "arriba" ? "dnd-block-above" : "dnd-block-below");
            const banner = document.createElement("div");
            banner.className = "dnd-block-banner bg-primary bg-opacity-10 text-primary fw-semibold small text-center py-1 border-primary " + (info.modo === "arriba" ? "border-bottom" : "border-top");
            banner.textContent = info.modo === "arriba"
                ? `↑ Soltar bloque arriba de "${info.nombre}"`
                : `↓ Soltar bloque debajo de "${info.nombre}"`;
            if (info.modo === "arriba") info.el.prepend(banner);
            else info.el.append(banner);
        } else {
            info.el.classList.add(info.modo === "arriba" ? "dnd-drop-above" : info.modo === "dentro" ? "dnd-drop-inside" : "dnd-drop-below");
        }
        ultimoMarcado = info;
    }

    function onDrop(e) {
        if (!origenId) return;
        e.preventDefault();
        e.stopPropagation();

        const marcado = ultimoMarcado || calcularInfo(e.target, e.clientY);
        const orig = origenId;
        origenId = 0;
        detenerAutoScroll();
        limpiarMarcas();
        if (!marcado || !marcado.destId || marcado.destId === orig) return;

        dotNetRef.invokeMethodAsync("EjecutarSoltarAsync", orig, marcado.destId, marcado.modo)
            .catch(err => console.error("Error en EjecutarSoltarAsync:", err));
    }

    function onDragEnd() {
        origenId = 0;
        detenerAutoScroll();
        limpiarMarcas();
    }

    container.addEventListener("dragstart", onDragStart);
    container.addEventListener("dragover", onDragOver);
    container.addEventListener("drop", onDrop);
    container.addEventListener("dragend", onDragEnd);
    document.addEventListener("dragend", onDragEnd);

    container._menuDndCleanup = () => {
        container.removeEventListener("dragstart", onDragStart);
        container.removeEventListener("dragover", onDragOver);
        container.removeEventListener("drop", onDrop);
        container.removeEventListener("dragend", onDragEnd);
        document.removeEventListener("dragend", onDragEnd);
    };
}

export function initMenuDnd(container, dotNetRef) {
    if (!container) return;
    if (container._menuDndCleanup) container._menuDndCleanup();

    let origenId = 0;
    let origenEsBloque = false;
    let origenPadre = "0";
    let ultimoMarcado = null;

    function limpiarMarcas() {
        container.querySelectorAll(".dnd-dragging, .dnd-drop-above, .dnd-drop-below, .dnd-drop-inside, .dnd-block-below")
            .forEach(el => el.classList.remove("dnd-dragging", "dnd-drop-above", "dnd-drop-below", "dnd-drop-inside", "dnd-block-below"));
        container.querySelectorAll(".dnd-block-banner").forEach(el => el.remove());
        ultimoMarcado = null;
    }

    function onDragStart(e) {
        const row = e.target.closest("[data-menu-id]");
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

    function resolverDestino(target) {
        if (!origenId) return null;
        if (origenEsBloque) {
            const bloque = target.closest('.menu-tree-node[data-raiz-id]:not([data-raiz-id="0"])');
            if (!bloque) return null;
            const destId = parseInt(bloque.dataset.raizId || "0", 10);
            if (!destId || destId === origenId) return null;
            return { el: bloque, destId, modo: "abajo", nombre: bloque.dataset.raizNombre || "", esBloque: true };
        }

        const row = target.closest("[data-menu-id]");
        if (!row) return null;
        const destId = parseInt(row.dataset.menuId || "0", 10);
        if (!destId || destId === origenId) return null;

        const padreDest = row.dataset.padre || "0";
        const esPadre = row.dataset.esPadre === "true";
        let modo = "abajo";
        if (padreDest !== origenPadre && esPadre) {
            modo = "dentro";
        } else {
            const rect = row.getBoundingClientRect();
            const mitad = rect.top + rect.height / 2;
            modo = target && window.event && window.event.clientY < mitad ? "arriba" : "abajo";
        }
        return { el: row, destId, modo, nombre: row.dataset.nombre || "", esBloque: false };
    }

    function onDragOver(e) {
        if (!origenId) return;
        e.preventDefault();
        if (e.dataTransfer) e.dataTransfer.dropEffect = "move";

        let info;
        if (origenEsBloque) {
            const bloque = e.target.closest('.menu-tree-node[data-raiz-id]:not([data-raiz-id="0"])');
            if (!bloque) { limpiarMarcas(); return; }
            const destId = parseInt(bloque.dataset.raizId || "0", 10);
            if (!destId || destId === origenId) { limpiarMarcas(); return; }
            info = { el: bloque, destId, modo: "abajo", nombre: bloque.dataset.raizNombre || "", esBloque: true };
        } else {
            const row = e.target.closest("[data-menu-id]");
            if (!row) { limpiarMarcas(); return; }
            const destId = parseInt(row.dataset.menuId || "0", 10);
            if (!destId || destId === origenId) { limpiarMarcas(); return; }
            const padreDest = row.dataset.padre || "0";
            const esPadre = row.dataset.esPadre === "true";
            const rect = row.getBoundingClientRect();
            const modo = (padreDest !== origenPadre && esPadre)
                ? "dentro"
                : (e.clientY < rect.top + rect.height / 2 ? "arriba" : "abajo");
            info = { el: row, destId, modo, nombre: row.dataset.nombre || "", esBloque: false };
        }

        if (ultimoMarcado && ultimoMarcado.el === info.el && ultimoMarcado.modo === info.modo) return;
        container.querySelectorAll(".dnd-drop-above, .dnd-drop-below, .dnd-drop-inside, .dnd-block-below")
            .forEach(el => el.classList.remove("dnd-drop-above", "dnd-drop-below", "dnd-drop-inside", "dnd-block-below"));
        container.querySelectorAll(".dnd-block-banner").forEach(el => el.remove());

        if (info.esBloque) {
            info.el.classList.add("dnd-block-below");
            const banner = document.createElement("div");
            banner.className = "dnd-block-banner bg-primary bg-opacity-10 text-primary fw-semibold small text-center py-1 border-top border-primary";
            banner.textContent = `↓ Soltar bloque debajo de "${info.nombre}"`;
            info.el.appendChild(banner);
        } else {
            info.el.classList.add(info.modo === "arriba" ? "dnd-drop-above" : info.modo === "dentro" ? "dnd-drop-inside" : "dnd-drop-below");
        }
        ultimoMarcado = info;
    }

    function onDrop(e) {
        if (!origenId) return;
        e.preventDefault();
        e.stopPropagation();

        const marcado = ultimoMarcado || resolverDestino(e.target);
        const orig = origenId;
        origenId = 0;
        limpiarMarcas();
        if (!marcado || !marcado.destId || marcado.destId === orig) return;

        dotNetRef.invokeMethodAsync("EjecutarSoltarAsync", orig, marcado.destId, marcado.modo)
            .catch(err => console.error("Error en EjecutarSoltarAsync:", err));
    }

    function onDragEnd() {
        origenId = 0;
        limpiarMarcas();
    }

    container.addEventListener("dragstart", onDragStart);
    container.addEventListener("dragover", onDragOver);
    container.addEventListener("drop", onDrop);
    container.addEventListener("dragend", onDragEnd);

    container._menuDndCleanup = () => {
        container.removeEventListener("dragstart", onDragStart);
        container.removeEventListener("dragover", onDragOver);
        container.removeEventListener("drop", onDrop);
        container.removeEventListener("dragend", onDragEnd);
    };
}

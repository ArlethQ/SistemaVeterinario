(() => {
    const selector = 'select, textarea, input:not([type]), input:is([type="text"], [type="search"], [type="email"], [type="tel"], [type="url"], [type="number"], [type="password"], [type="date"])';
    let active = null;
    let observer = null;
    let restoreTimer = 0;
    let guardTimers = [];

    function eligible(field) {
        return field instanceof HTMLElement && field.matches(selector) &&
            !field.matches(':disabled') && !field.readOnly;
    }

    function canSelectRange(field) {
        return field.tagName === 'TEXTAREA' ||
            (field.tagName === 'INPUT' && /^(text|search|email|tel|url|password)$/i.test(field.type || 'text'));
    }

    function safeSetSelection(field, start, end, direction) {
        if (!canSelectRange(field) || start === null || end === null) return;
        try {
            field.setSelectionRange(start, end, direction || 'none');
        } catch { }
    }

    function clearGuards() {
        for (const id of guardTimers) clearTimeout(id);
        guardTimers = [];
    }

    function clear() {
        active = null;
        if (restoreTimer) {
            clearTimeout(restoreTimer);
            restoreTimer = 0;
        }
        clearGuards();
        if (observer) {
            observer.disconnect();
        }
    }

    function findReplacement(snapshot) {
        const scopes = [snapshot.parent, snapshot.scope, document.body].filter(s => s && s.isConnected);
        for (const root of scopes) {
            const list = root === snapshot.parent
                ? Array.from(root.children)
                : Array.from(root.querySelectorAll(selector));
            const matches = list.filter(c =>
                eligible(c) &&
                c.tagName === snapshot.tagName &&
                (c.type || '') === snapshot.type &&
                c.id === snapshot.id &&
                c.name === snapshot.name &&
                (c.placeholder || '') === snapshot.placeholder);
            if (matches.length === 1) return matches[0];
        }
        return null;
    }

    function runCheck() {
        if (!active) return;
        if (location.href !== active.url) {
            clear();
            return;
        }

        const snap = active;
        const now = Date.now();

        // 1. El campo enfocado fue reemplazado en el DOM durante un re-render de Blazor
        if (!snap.field.isConnected) {
            if (document.activeElement && document.activeElement !== document.body && document.activeElement !== document.documentElement) return;
            const replacement = findReplacement(snap);
            if (!replacement || !replacement.getClientRects().length || replacement.closest('[hidden], [inert]')) {
                clear();
                return;
            }
            snap.field = replacement;
            snap.parent = replacement.parentElement;
            replacement.focus({ preventScroll: true });
            if (snap.userEdited && replacement.value !== snap.lastUserValue) {
                replacement.value = snap.lastUserValue;
                safeSetSelection(replacement, snap.start, snap.end, snap.direction);
                replacement.dispatchEvent(new Event('input', { bubbles: true }));
            } else {
                safeSetSelection(replacement, snap.start, snap.end, snap.direction);
            }
            return;
        }

        // 2. El campo sigue conectado pero Blazor soltó el foco hacia document.body al actualizar el modal
        if ((document.activeElement === document.body || document.activeElement === document.documentElement || document.activeElement === null) &&
            eligible(snap.field) &&
            snap.field.getClientRects().length && !snap.field.closest('[hidden], [inert]') &&
            now - snap.focusedAt < 2500) {
            snap.field.focus({ preventScroll: true });
            if (snap.userEdited && snap.field.value !== snap.lastUserValue) {
                snap.field.value = snap.lastUserValue;
            }
            safeSetSelection(snap.field, snap.start, snap.end, snap.direction);
            return;
        }

        // 3. El campo sigue enfocado, el usuario acaba de escribir/pegar y un re-render de otro campo borró su .value
        if (document.activeElement === snap.field && snap.userEdited &&
            now - snap.editedAt < 2000 &&
            snap.field.value !== snap.lastUserValue &&
            snap.field.value === snap.initialValue) {
            snap.field.value = snap.lastUserValue;
            safeSetSelection(snap.field, snap.start, snap.end, snap.direction);
        }
    }

    function scheduleCheck() {
        if (!active || restoreTimer) return;
        restoreTimer = setTimeout(() => {
            restoreTimer = 0;
            runCheck();
        }, 0);
    }

    function scheduleValueGuards() {
        clearGuards();
        for (const delay of [30, 120, 300, 600]) {
            guardTimers.push(setTimeout(runCheck, delay));
        }
    }

    observer = new MutationObserver(() => {
        if (active) scheduleCheck();
    });

    function startTracking(field) {
        if (!eligible(field) || !field.parentElement) return;
        const scope = field.closest('form, [role="dialog"], .modal, .patient-modal') || field.parentElement;
        clear();
        active = {
            field,
            parent: field.parentElement,
            scope,
            tagName: field.tagName,
            type: field.type || '',
            id: field.id || '',
            name: field.name || '',
            placeholder: field.placeholder || '',
            initialValue: field.value,
            lastUserValue: field.value,
            userEdited: false,
            start: canSelectRange(field) ? field.selectionStart : null,
            end: canSelectRange(field) ? field.selectionEnd : null,
            direction: canSelectRange(field) ? field.selectionDirection : null,
            url: location.href,
            focusedAt: Date.now(),
            editedAt: 0
        };
        observer.observe(document.body, {
            childList: true,
            subtree: true
        });
        scheduleValueGuards();
    }

    document.addEventListener('focusin', event => {
        const field = event.target;
        if (eligible(field)) {
            if (active && active.field === field) return;
            startTracking(field);
        } else {
            clear();
        }
    }, true);

    document.addEventListener('input', event => {
        const field = event.target;
        if (!eligible(field) || event.isComposing) return;
        if (!active || active.field !== field) {
            if (document.activeElement === field) startTracking(field);
            else return;
        }
        active.userEdited = true;
        active.lastUserValue = field.value;
        active.editedAt = Date.now();
        active.start = canSelectRange(field) ? field.selectionStart : null;
        active.end = canSelectRange(field) ? field.selectionEnd : null;
        active.direction = canSelectRange(field) ? field.selectionDirection : null;
        scheduleValueGuards();
    }, true);

    document.addEventListener('pointerdown', event => {
        if (active && event.target !== active.field) {
            clear();
        }
    }, true);

    document.addEventListener('focusout', event => {
        if (!active || event.target !== active.field) return;
        if (event.relatedTarget) {
            clear();
        } else {
            scheduleCheck();
        }
    }, true);

    document.addEventListener('keydown', event => {
        if (event.key === 'Tab' || event.key === 'Escape' || event.key === 'Enter') {
            clear();
        }
    }, true);

    window.addEventListener('pagehide', clear);
})();

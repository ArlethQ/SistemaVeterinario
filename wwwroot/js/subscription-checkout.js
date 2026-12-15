const previousFocus = new WeakMap();

export function abrir(dialog) {
    if (dialog.open) return;
    previousFocus.set(dialog, document.activeElement);
    dialog.addEventListener("cancel", event => {
        event.preventDefault();
        const close = dialog.querySelector("[data-checkout-close]");
        if (close && !close.disabled) close.click();
    });
    dialog.showModal();
}

export function cerrar(dialog) {
    if (dialog.open) dialog.close();
    const trigger = previousFocus.get(dialog);
    if (trigger instanceof HTMLElement && trigger.isConnected) trigger.focus({ preventScroll: true });
    previousFocus.delete(dialog);
}

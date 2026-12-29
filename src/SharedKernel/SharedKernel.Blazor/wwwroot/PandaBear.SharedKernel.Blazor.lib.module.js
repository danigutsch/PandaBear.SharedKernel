// The browser side of LiveRefresh. Blazor loads this file as a JavaScript initializer when it starts, before any island is
// interactive, and the island imports it. A new enhanced navigation aborts the one in flight, so a refresh of the page waits for a
// form post or a navigation in flight. Every copy of this module in a document shares one state.
const key = Symbol.for('PandaBear.SharedKernel.Blazor.LiveRefresh');
const state = globalThis[key] ??= { listening: false, inFlight: false, pending: false, navigations: 0, waitedFor: -1 };

function listen(blazor) {
    if (state.listening || typeof blazor?.addEventListener !== 'function') {
        return;
    }

    state.listening = true;
    blazor.addEventListener('enhancednavigationstart', () => {
        state.inFlight = true;
        state.navigations++;
    });
    blazor.addEventListener('enhancednavigationend', () => {
        state.inFlight = false;
        queueMicrotask(run);
    });
}

function run() {
    if (!state.pending || state.inFlight) {
        return false;
    }

    state.pending = false;
    globalThis.Blazor.navigateTo(location.href, { replaceHistoryEntry: true });
    return true;
}

listen(globalThis.Blazor);

// Refreshes the page now, or once the enhanced navigation in flight has ended. Blazor reports no end for a navigation whose request
// failed, so a navigation that is still in flight at a second timed request in a row counts as lost. Returns whether the refresh started.
export function refresh(timed) {
    listen(globalThis.Blazor);
    if (state.inFlight && timed) {
        if (state.waitedFor === state.navigations) {
            state.inFlight = false;
        }

        state.waitedFor = state.navigations;
    }

    state.pending = true;
    return run();
}

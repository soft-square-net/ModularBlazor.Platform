// Calls dotnet.invokeMethodAsync('OnReturnedAsync') when the user comes back to this window or tab: for pages whose
// data can change by the clock alone, with no live message (Pages/MyWork.razor: shift grants start and end that way).
export function watch(dotnet) {
    let last = 0;
    function back() {
        if (document.visibilityState !== 'visible') return;
        const now = Date.now();
        if (now - last < 1000) return; // focus and visibilitychange arrive together
        last = now;
        dotnet.invokeMethodAsync('OnReturnedAsync').catch(() => { /* the page is gone */ });
    }
    window.addEventListener('focus', back);
    document.addEventListener('visibilitychange', back);
    return {
        dispose() {
            window.removeEventListener('focus', back);
            document.removeEventListener('visibilitychange', back);
        }
    };
}

// Keeps --blz-acting-inset on <html> equal to the height of the "acting as" banner (Components/ActingBanner.razor),
// which grows when its text wraps (Arabic, narrow screens). Layouts take it off their height so nothing hides behind
// the banner; css/app.css holds fallback values for the moment before this runs.
export function track(banner) {
    const root = document.documentElement;
    const set = () => root.style.setProperty('--blz-acting-inset', `${Math.ceil(banner.getBoundingClientRect().height)}px`);
    const observer = new ResizeObserver(set);
    observer.observe(banner);
    set();
    return {
        dispose() {
            observer.disconnect();
            root.style.removeProperty('--blz-acting-inset');
        },
    };
}

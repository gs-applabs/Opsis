// Pure formatting logic shared by the wallpaper overlay and headless regression tests.
// The host supplies timestamps/source: the browser does not send extra network requests.
'use strict';
(function (root) {
    function format(info, nowMs, language) {
        if (!info || !info.source) return '';
        const el = String(language).startsWith('el');
        const source = String(info.source);
        const observed = Date.parse(info.observedAt || '');
        const hasObservation = Number.isFinite(observed);
        const date = hasObservation ? observed : Date.parse(info.fetchedAt || '');
        const staleLabel = el ? ' · Παλαιά δεδομένα' : ' · Outdated data';
        if (!Number.isFinite(date)) return (el ? 'Πηγή: ' : 'Source: ') + source + (info.stale ? staleLabel : '');
        if (date > nowMs + 300000) return source + (el ? ' · Μη έγκυρη ώρα δεδομένων' : ' · Invalid data time') + (info.stale ? staleLabel : '');
        const minutes = Math.max(0, Math.floor((nowMs - date) / 60000));
        const age = minutes < 60
            ? (el ? `${minutes} λ. πριν` : `${minutes} min ago`)
            : (el ? `${Math.floor(minutes / 60)} ώ. πριν` : `${Math.floor(minutes / 60)} h ago`);
        const stale = info.stale || minutes >= 30;
        return source + ' · ' + (hasObservation ? '' : el ? 'Λήψη: ' : 'Fetched: ') + age +
            (hasObservation ? '' : el ? ' · Άγνωστη ώρα παρατήρησης' : ' · Observation time unknown') + (stale ? staleLabel : '');
    }
    root.OpsisWeatherFreshness = { format };
})(window);

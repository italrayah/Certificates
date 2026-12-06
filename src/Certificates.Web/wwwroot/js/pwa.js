// Installable app (PWA): registers the service worker and shows an "Install app" button when the browser allows it.
(function () {
    'use strict';
    if (!('serviceWorker' in navigator)) return;

    window.addEventListener('load', function () {
        navigator.serviceWorker.register('/sw.js', { scope: '/' }).catch(function () { /* the portal works without it */ });
    });

    var deferred = null;
    function buttons() { return Array.prototype.slice.call(document.querySelectorAll('[data-install-app]')); }

    // Chrome / Edge / Android: the browser offers installing; keep the offer for our own button.
    window.addEventListener('beforeinstallprompt', function (e) {
        e.preventDefault();
        deferred = e;
        buttons().forEach(function (b) { b.hidden = false; });
    });

    window.addEventListener('appinstalled', function () {
        deferred = null;
        buttons().forEach(function (b) { b.hidden = true; });
    });

    document.addEventListener('click', async function (e) {
        var btn = e.target.closest('[data-install-app]');
        if (!btn || !deferred) return;
        deferred.prompt();
        await deferred.userChoice;
        deferred = null;
        btn.hidden = true;
    });
})();

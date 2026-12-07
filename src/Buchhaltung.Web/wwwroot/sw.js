// Service Worker der installierbaren App (PWA).
// Bewusst schlank: Es wird NICHTS aus der Buchhaltung zwischengespeichert (keine Seiten, keine Daten, keine PDFs), damit nie
// veraltete Zahlen angezeigt werden oder etwas an der Datenbank vorbei gebucht wird. Gespeichert wird nur die Offline-Seite.
// Ist der Server nicht erreichbar (kein Tailscale, kein Netz), zeigt ein Seitenaufruf diese Seite statt einer Browser-Fehlermeldung.
const SPEICHER = "buchhaltung-offline-1";
const OFFLINE = "/offline.html";

self.addEventListener("install", (e) => {
    e.waitUntil(caches.open(SPEICHER).then((c) => c.add(new Request(OFFLINE, { cache: "reload" }))).then(() => self.skipWaiting()));
});

self.addEventListener("activate", (e) => {
    e.waitUntil((async () => {
        // Alte Speicher früherer Versionen entfernen.
        for (const name of await caches.keys()) if (name !== SPEICHER) await caches.delete(name);
        if (self.registration.navigationPreload) await self.registration.navigationPreload.enable();
        await self.clients.claim();
    })());
});

self.addEventListener("fetch", (e) => {
    // Nur Seitenaufrufe (GET) abfangen; alles andere (Blazor-Verbindung, Formulare, Downloads per fetch) geht unverändert ans Netz.
    if (e.request.mode !== "navigate" || e.request.method !== "GET") return;
    e.respondWith((async () => {
        try {
            return (await e.preloadResponse) || (await fetch(e.request));
        } catch {
            return (await caches.match(OFFLINE)) || Response.error();
        }
    })());
});

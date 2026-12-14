// Standort des Geräts für „Fahrt per Standort“ im Fahrtenbuch. Wird nur auf Knopfdruck (Abfahrt/Ankunft) einmal abgefragt, nie laufend.
// Browser geben den Standort nur über HTTPS (oder localhost) heraus.
export function standort() {
    return new Promise((fertig) => {
        if (!window.isSecureContext) return fertig({ fehler: "Den Standort gibt der Browser nur über HTTPS heraus (z. B. über die Tailscale-Adresse https://…ts.net)." });
        if (!("geolocation" in navigator)) return fertig({ fehler: "Dieser Browser kann keinen Standort bestimmen." });
        navigator.geolocation.getCurrentPosition(
            (p) => fertig({ breite: p.coords.latitude, laenge: p.coords.longitude, genauigkeit: p.coords.accuracy }),
            (e) => fertig({
                fehler: e.code === 1 ? "Standort nicht erlaubt. Bitte im Browser bzw. in den App-Einstellungen des Handys den Standort für die Buchhaltung erlauben."
                    : e.code === 3 ? "Kein Standort gefunden (Zeit abgelaufen). Bitte noch einmal versuchen, am besten im Freien."
                    : "Standort gerade nicht verfügbar. Ist die Ortung am Handy eingeschaltet?"
            }),
            { enableHighAccuracy: true, timeout: 20000, maximumAge: 0 });
    });
}

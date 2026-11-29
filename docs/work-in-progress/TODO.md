# Entwicklungs-TODO

Stand: 2026-11-28. Basis: Upstream v1.0.400.0 (9870d3f0837827fa7ec206f5889bffd2aced9e2b), Jellyfin 10.11.11. Entwicklungsregeln: ../../AGENTS.md.

VETO-01 ist implementiert und in der isolierten Preview funktional und visuell abgenommen; produktive Freigabe steht aus. QUALITY-01 ist in der isolierten Preview funktional abgenommen; produktive Freigabe steht aus. PERF-01, PERF-02 und ARCHIVE-01 bleiben offen.

## VETO-01 — Persistentes Veto-System

- [x] Ein einzelnes Veto stoppt die geplante Löschung bis zur expliziten administrativen Entscheidung; keine Abstimmung oder Schwellwertanzeige.
- [x] Veto-Historie mit Vormerkungs-ID, Medien-ID, Titel, Benutzer-ID und Name, Zeitstempel, ursprünglichem Termin, optionalem Kommentar, Status, Entscheidung, Administrator, Entscheidungszeitpunkt, optionalem Admin-Kommentar und ggf. neuem Termin dauerhaft erhalten.
- [x] Admin kann aufheben, verschieben oder ausdrücklich mit neuem Termin erneut vormerken; Historie bleibt erhalten.
- [x] Gemeinsame konsistente Persistenz, Legacy-Migration und Synchronisation aller konkurrierenden Lösch-/Veto-Übergänge; keine automatische Freigabe durch Fristablauf.
- [x] Bestehende Ratings-Oberfläche und API erweitern, eigene Vetos für Benutzer und offene/bearbeitete Vetos für Admins verfügbar machen. Bestehende Routen für Backup-Cockpit möglichst kompatibel halten.
- [x] Regressionstests, isolierte Abnahme und Deployment-/Rollback-Dokumentation.
- [ ] Vollständige API-Übergabe an Backup-Cockpit und produktive Freigabe; verbleibende Scope-/Recovery-Grenzen beachten.

## QUALITY-01 — Qualitätsmeldungen direkt am Medium

Betreiberbefund: Eine Funktion für bessere Qualitätsanfragen existiert, ihr Einstieg ist jedoch nicht auffindbar. Die bekannte Ticketübersicht befindet sich unter „Neue Medien anfordern“. Die bestehende Implementierung und tatsächlichen Einstiegspunkte sind noch zu untersuchen.

- [x] Bestehendes QualityRequest-Datenmodell, API, Konfiguration, Berechtigungen und Benutzer-/Admin-Oberfläche im exakten Versionsstand prüfen; vorhandene Funktionen wiederverwenden.
- [x] Auf der Film-Detailseite einen gut sichtbaren Einstieg „Qualitätsmeldung“ anbieten, entweder direkt als Button oder im Drei-Punkte-Kontextmenü. Direkter Button bevorzugt, sofern sauber in Jellyfin integrierbar; endgültige Platzierung bei UI-Abnahme abstimmen.
- [x] Eingabedialog für eine frei formulierte Beschreibung des Problems (z. B. „Untertitel fehlen“, schlechte Bildqualität, falsche Tonspur). Nicht auf Auflösungs-Upgrades beschränken.
- [x] Medienbezug automatisch aus der geöffneten Detailseite übernehmen; Benutzeridentität aus Jellyfin-Authentifizierung ableiten.
- [x] Meldung im vorhandenen Ticketsystem des Plugins sichtbar und administrativ bearbeitbar machen, mit erkennbarem Medienbezug und Unterscheidung von normalen Medienanfragen. Keine parallele Ticketverwaltung aufbauen.
- [x] Erfolgsfeedback, UI-Stil, vorhandene serverseitige Benutzerzuordnung und Regressionstests prüfen.
- [ ] Separate Live-Negativtests zu Berechtigungen, Fehlerfeedback, Neustartpersistenz und Schreibfehlern; bestehende asynchrone Ticketpersistenz unverändert.

Implementierungsincrement: vorhandenes QualityRequest-Modell, freitextbasierter Dialog, serverseitig benutzerbezogene Medienauflösung und Admin-Qualitätsreiter wiederverwendet. Direkter Film-Button, deutsche Beschriftung, Erfolgstoast und fokussierter JS-Regressionstest ergänzt. Kein neues Datenformat. CI und funktionale Browserabnahme erfolgreich; bestehende asynchrone Persistenz unverändert.

Abnahme: Ein normaler Benutzer öffnet einen Film, findet den Einstieg ohne Suche in anderen Menüs, meldet fehlende Untertitel und erhält eine Bestätigung. Der Administrator findet und bearbeitet die Meldung in der bestehenden Ticketübersicht.

## PERF-01 — „Neueste Medien“ beschleunigen

Betreiberbefund: Neue Medien werden gemeldet, aber beim Öffnen der Übersicht dauert es etwa 10–15 Sekunden bis zur Anzeige. Das beeinträchtigt den praktischen Nutzen. Ursache bislang nicht gemessen.

- [ ] Klick bis erste sichtbare Inhalte und bis vollständige Anzeige im Live-Bestand messen; kalte und warme Aufrufe unterscheiden.
- [ ] Client-/Server-Timing, Netzwerkaufrufe, Backend-Abfragen, Metadaten-/Bildabrufe und Rendering untersuchen; redundante Anfragen, N+1-Abfragen und blockierende Schritte identifizieren.
- [ ] Engpass gezielt beheben, z. B. durch gebündelte Abfragen, begrenzte initiale Datenmenge, geeigneten Cache oder progressive Anzeige, sofern Messungen dies rechtfertigen.
- [ ] Bestehende Benachrichtigungen, Sortierung, Aktualität und benutzerspezifische Bibliotheksberechtigungen erhalten; keine ungeprüfte globale Cache-Freigabe.
- [ ] Ladezustand sinnvoll darstellen; keine rein kosmetische Lösung ohne tatsächliche Beschleunigung.
- [ ] Vorher-/Nachher-Messungen bei vergleichbarem Bestand und Regressionstests dokumentieren.

Vorgeschlagenes Abnahmeziel (noch abzustimmen): erste nutzbare Medienanzeige innerhalb von 1–2 Sekunden im üblichen Betrieb; tatsächliche Messbedingungen und Restlatenz dokumentieren.

## PERF-02 — Idle-Last und Chat-Hintergrundaktivitäten

Betreiberbefund aus systemweiter NAS-Lastanalyse (Upstream Ratings 1.0.400.0, Jellyfin 10.11.11): 15–20 % eines logischen Kerns bei geöffneter Weboberfläche ohne Wiedergabe, wiederkehrend rund 100 % für 9–10 s; .NET-Threadpool, SQLite sqlite3_step 17,14 %, sqlite3_prepare_v2 11,96 %, sqlite3_column_type 3,81 %. Browser geschlossen: 0,08 % CPU. 77 Ratings-Aufrufe in 85 s, davon 44 Chat; TOWER 192.168.0.5. Kein direkter /Ratings/-Verweis im untersuchten Backup-Control-Code; Archiver /media-archive/api/ratings/deletions beobachtet. Kausalität einzelner Endpunkte noch offen.

- [ ] Baseline mit reproduzierbaren Zeitfenstern, sichtbarem/fokussiertem, unsichtbarem, unfokussiertem und geschlossenem Browser erfassen; Endpunktanzahl, Latenz, CPU-Zeit und Spitzen korrelieren.
- [ ] Chat bei deaktivierter Konfiguration vollständig ohne Chat-Timer, Heartbeats, DM-Abfragen und Navigations-BanStatus-Abfragen; Server-Hintergrundaktivitäten prüfen. Bestehende Chatdaten nicht löschen. Playback-Ban- und Social-Verhalten separat prüfen.
- [ ] Polling-Lebenszyklus zentralisieren bzw. idempotent machen; keine überlappenden Abfragen, unnötige Hintergrundabfragen oder Timer-Lecks bei Navigation/Benutzerwechsel. Nach Rückkehr bedarfsgerecht aktualisieren.
- [ ] Items/BatchStats, Notifications, Requests, DeletionRequests, ScheduledDeletions separat profilieren; SQL-/Library-Aufrufe und Abfrageanzahl messen. Keine ungeprüften SQL-Indexänderungen an Jellyfin.
- [ ] Bedarfsgerechte Aktualisierung, sichere benutzerspezifische Caches, gezielte Invalidierung. Keine veralteten Freigabe-/Löschentscheidungen, keine Änderung externer API-Verträge.
- [ ] Vorher-Nachher unter identischem Bestand; CI, Veto-/Löschregression, Backup-Cockpit-/Archiver-Kompatibilität und Browser-Abnahme.

Statische Erstbefunde: DM-Intervall 5 s ohne Sichtbarkeitsprüfung und ohne speicherbaren Handle; Heartbeat 30 s ohne Handle; Public-Unread 10 s; Navigation ruft BanStatus auch außerhalb der Chat-Initialisierung auf. Notifications 10 s mit nicht idempotenter Registrierung und nicht entfernten Visibility-Listenern. Request-Badge 30 s und ScheduledDeletions 300 s ohne Sichtbarkeitsprüfung. BatchStats ruft GetItemById pro ID auf (maximal 100), Ratings-Aggregation selbst erfolgt unter einem Lock aus speicherinternen Indizes. Diese Befunde sind keine Zuordnung der gemessenen CPU-Spitzen.

## ARCHIVE-01 — Spätere Archivierungsfreigabe (zurückgestellt)

- [ ] Architektur-Erweiterungspunkt für externe verbindliche Freigabe vor produktiver Entfernung ausdrücklich archivierter Medien erhalten.
- [ ] Fehlende oder nicht erreichbare Freigabe darf keine Archivlöschung autorisieren.
- [ ] Vollständige Integration erst in separatem Auftrag mit Backup-Cockpit; keine Änderungen an dessen Repository in diesem Projekt.

## Status

VETO-01: Validierter und auf dem NAS in der Preview installierter Commit f25d2b7ac3e24db3875d0a28b8bd82bebe68977d; CI 46170855115 und 46170855123 erfolgreich, elf lokale Domain-Tests bestanden, Build 0 Fehler / 951 Warnungen. Betreiber hat die abschließende Browserprüfung der Datumsvalidierung und Oberfläche am 28.11.2026 bestätigt. Produktive Installation/Freigabe ausstehend. Reale überlappende Serien-/Episodenpfade, alternative Versionen, Links und Wiederherstellung unterbrochener Löschungen bleiben Einschränkungen. QUALITY-01 ist inzwischen funktional abgenommen; PERF-01, PERF-02 und ARCHIVE-01 bleiben offen.

### QUALITY-01 Preview feedback (2026-11-28)

At 3f70e06 CI runs 46187949499 and 46187949481 succeeded; operator local build succeeded (966 warnings, zero errors), all 11 veto tests and quality detail JS test passed. Preview browser screenshots confirm direct entry and actual admin ticket with correct media, author, comment and open status. Operator reports missing admin notification and unreadable white-on-white button. Follow-up uses existing foreground request poll and popup mechanism for open/reviewing quality tickets, includes them in the existing global badge, routes notification clicks to quality detail, and makes the detail button transparent with inherited foreground color. First poll seeds existing pending IDs like ordinary requests; existing reports are counted without replaying old popups. No extra timer or server data format change. CI and browser confirmation pending; production unchanged.

### QUALITY-01 functional acceptance (2026-11-29)

Operator confirmed remaining browser checklist on installed 6c5164a: new quality report, admin popup, click-through to correct ticket, solved status decrement, no repeated popup for the same open report. Previous button and global badge acceptance recorded in idle-performance-20261128.md. CI 46191347471 / 46191347478 successful; local build zero errors / 966 warnings and 11 veto plus 3 JS test groups passed. Functional preview acceptance complete. Separate authorization-negative, persistence/restart and write-failure testing for quality tickets not explicitly evidenced; production-scale performance and production approval remain open. No production changes.


## Production rollout evidence (2026-11-29)

Operator explicitly authorized native Jellyfin restart. Host Jellyfin 10.11.11+ubu2404, service user jellyfin. Exact functional candidate 6c5164aa31e2cf05920befe84fbe989af946b63a; CI runs 46191347471 and 46191347478 successful, local 11 domain scenarios and 3 JS groups passed, Release build 966 warnings / zero errors. Candidate DLL SHA256 45450961f3ed6f98e2cd5ba617122f4bc61bdcfa3da9a90045975a51bae2498d; original DLL SHA256 259e1416163570ed241cc7cfd422145ab848e7702d1aeddf9573edfab6962cc9. Actual legacy data copied to /tmp/ratings-migration.DYVJKX and migrated using original VetoLedger.OpenOrMigrate implementation: four Cancelled schedules, zero vetoes, IDs and dates retained, reopening passed, no cancelled schedule claim, legacy hashes unchanged.

Initial stop at 00:37 failed systemd's 15-second timeout; original plugin still installed, SIGKILL, MainPID and ControlPID zero, no remaining service-user processes. Subsequent offline deployment verified service stopped, archive comparison and SHA256 succeeded. Backup /var/backups/ratings-production-20261129-003947/ratings-original.tar and SHA256SUMS, 6.7 MB. Backup taken after forced shutdown, not evidence of graceful shutdown. Explicit EnableScheduledRemovalExecution=false and meta.json autoUpdate=false verified after startup. Installed DLL hash matches candidate. At 00:39 production PID 884543, service active and public HTTP 200 after transient startup 503/000. Ledger and initialization marker created, all four schedules Cancelled, zero vetoes. Journal confirms Ratings 1.0.400.0 assembly/plugin loaded, three ratings loaded, script and playback middleware registered. Directory watcher permission errors for .Trash-1000 in Serien and Animes are separate observations, not proven fork regressions. Production installation successful; actual authenticated API and UI acceptance, Backup-Cockpit compatibility, quality ticket negative/restart tests and representative performance measurements remain open. Scheduled removal execution must stay disabled pending separate approval; no archive integration. No Backup-Cockpit code changes.

### QUALITY-01 media scope expansion (2026-11-29)

Production authenticated API smoke test returned HTTP 200 for all nine checked routes, 14–25 ms; 89 existing media requests visible. Operator reported missing quality button on an Episode; browser confirmed new function loaded, feature enabled, active detail page and anchor present. Operator explicitly requires all media types. Remove Movie-only frontend restriction; allow named, typed media detail items, including episodes, series, seasons, audio, albums, artists, books and other types, excluding the same plain navigation folder types as the existing rating UI. Existing server CreateQualityRequest already resolves any accessible item through a user-scoped query and records its type; no API change. Regression tests exercise representative media types and excluded navigation types. Actual display still requires a Jellyfin detail page with supported anchor; music/list-only views and item-specific ticket context not independently browser tested. CI and preview acceptance pending. Production remains on 6c5164a; no restart or identity change authorized by this increment.

### Expanded quality scope: preview acceptance

At 59347b3 both CI runs 46203622097 and 46203622076 succeeded. Operator local build: zero errors, 966 warnings; all eleven veto scenarios and three JS test groups passed. Preview updated and healthy, native Jellyfin remained active. Synthetic series episodes and FLAC tracks created in isolated preview media and visible inside container. Operator responded 'klappt' to the browser acceptance checklist; recorded as overall operator acceptance, not individually instrumented results for all eight checks. Production still at 6c5164a; separate restart approval required. No new data migration or API changes. Detail-page anchor remains a prerequisite; list-only media views outside the tested UI remain a possible limitation.

### Expanded quality scope: production deployment (2026-11-29 01:13 CET)

Operator explicitly approved production restart, update and TimeoutStopSec=120s. Deployed preview-tested 59347b34505a6e7e68ed9dfb81126a407a8dfc57 DLL, SHA256 3019fe125589a27fcd55e937d6dca40945a1ffbf8fd44c31185a41bace2c4dc4. Candidate hash first recorded during deployment, not independently established before it. Previous DLL hash verified. systemd drop-in /etc/systemd/system/jellyfin.service.d/90-shutdown-timeout.conf effective TimeoutStopUSec=2min. Shutdown Result=success, ExecMainStatus=0, inactive; Ratings logged flushed pending data writes. Offline archive and candidate checksums verified at /var/backups/ratings-production-20261129-011306 (ratings-before-update.tar, candidate.dll, SHA256SUMS, ledger-before.sha256). After start PID 981652 active, three consecutive public HTTP 200, plugin assembly and middleware loaded, three ratings loaded. Ledger and initialization marker match pre-update SHA256; four Cancelled schedules and zero vetoes retained. Explicit scheduled execution=false and plugin autoUpdate=false verified. Existing .Trash-1000 watcher errors recur; unrelated remediation not performed. Production deployment successful, expanded media button production browser acceptance and remaining performance/Backup-Cockpit compatibility checks pending. No deletion execution approval.

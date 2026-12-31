<p align="center">
  <img src="UmlautAdaptarr/SettingsUi/logo.png" width="104" height="104" alt="UmlautAdaptarr Deluxe">
</p>

<h1 align="center">UmlautAdaptarr Deluxe</h1>

<p align="center">
  <strong>Smarter Matching. Reliable Imports.</strong><br>
  by JobbeDeluxe
</p>

<p align="center">
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/releases/latest"><img src="https://img.shields.io/github/v/release/JobbeDeluxe/UmlautAdaptarr-Deluxe?label=Release&amp;style=flat-square&amp;color=00a8cb" alt="Stabiles Release"></a>
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/actions/workflows/publish-container.yml"><img src="https://img.shields.io/github/actions/workflow/status/JobbeDeluxe/UmlautAdaptarr-Deluxe/publish-container.yml?branch=master&amp;label=Build&amp;style=flat-square" alt="Build auf master"></a>
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/stargazers"><img src="https://img.shields.io/github/stars/JobbeDeluxe/UmlautAdaptarr-Deluxe?style=flat-square&amp;label=Sterne&amp;color=f2b92f" alt="GitHub-Sterne"></a>
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues"><img src="https://img.shields.io/github/issues/JobbeDeluxe/UmlautAdaptarr-Deluxe?style=flat-square&amp;label=Issues" alt="Offene Issues"></a>
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/pkgs/container/umlautadaptarr-deluxe"><img src="https://img.shields.io/badge/Docker-Downloads-2496ED?style=flat-square&amp;logo=docker&amp;logoColor=white" alt="Docker-Downloads auf GHCR"></a>
</p>

<p align="center">
  <a href="#schnellstart">Schnellstart</a> ·
  <a href="#prowlarr">Prowlarr</a> ·
  <a href="#serienregeln">Serienregeln</a> ·
  <a href="#sabnzbd">SABnzbd</a> ·
  <a href="#homepage">Homepage</a> ·
  <a href="#updates">Updates</a> ·
  <a href="#mitmachen">Mitmachen</a>
</p>

**UmlautAdaptarr Deluxe (UAD)** hilft Sonarr, Lidarr und Readarr, Releases mit
deutschen Titeln, Umlauten und abweichenden Schreibweisen zu finden und
zuzuordnen. UAD sitzt zwischen deiner Anwendung und dem Indexer. Es erweitert
die Suche um passende Titelvarianten und passt die Namen der Treffer für den
Import an.

Die Weiterentwicklung von JobbeDeluxe basiert auf
[UmlautAdaptarr von PCJones](https://github.com/PCJones/UmlautAdaptarr).

## Was UAD für dich erledigt

| Anwendung | Funktion |
| --- | --- |
| Sonarr | Deutsche Serientitel und TVDB-Aliase erkennen, Staffeln umrechnen und Release-Namen korrigieren |
| Lidarr und Readarr | Musik, Bücher und Hörbücher anhand von Titel und Künstler oder Autor zuordnen |
| Prowlarr und NZBHydra | Newznab- und Torznab-Indexer über den HTTP-Proxy oder direkt anbinden |
| SABnzbd | Entpackte Dateien vor dem Import nach denselben Serienregeln umbenennen |

Du kannst mehrere Instanzen derselben Anwendung verbinden, etwa Sonarr für HD
und 4K. UAD speichert Indexer-Antworten standardmäßig 12 Minuten im Cache.
Für Radarr gibt es derzeit keine eigene Titelzuordnung.

## Schnellstart

Für Docker auf **AMD64 oder ARM64**. Das Beispiel setzt voraus, dass Sonarr
und Prowlarr im selben Compose-Netz laufen und Sonarr dort unter `sonarr`
erreichbar ist. Ergänze den Dienst unter `services` in deinem Stack.

```yaml
services:
  umlautadaptarr:
    image: ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:latest
    restart: unless-stopped
    ports:
      - "127.0.0.1:5005:5005"
    volumes:
      - ./umlautadaptarr-settings:/app/settings-data
    environment:
      Sonarr__0__Enabled: "true"
      Sonarr__0__Host: http://sonarr:8989
      Sonarr__0__ApiKey: "${SONARR_API_KEY:?SONARR_API_KEY fehlt}"
      Settings__SettingsAdminKey: "${UMLAUTADAPTARR_SETTINGS_KEY:?UMLAUTADAPTARR_SETTINGS_KEY fehlt}"
```

1. Trage in der `.env` neben der Compose-Datei den Sonarr-API-Key als
   `SONARR_API_KEY` und ein eigenes Passwort als `UMLAUTADAPTARR_SETTINGS_KEY` ein.
2. Prüfe die Konfiguration und starte UAD.

   ```sh
   docker compose config -q
   docker compose up -d umlautadaptarr
   ```

3. Öffne auf dem Docker-Host [http://127.0.0.1:5005/settings](http://127.0.0.1:5005/settings)
   und melde dich als **admin** mit dem Settings-Passwort an.
4. Verbinde die gewünschten Indexer in [Prowlarr](#prowlarr). Für die
   automatische Dateiumbenennung ergänze den [gemeinsamen Scripts-Ordner](#sabnzbd).

Für eine zweite Sonarr-Instanz verwende `Sonarr__1__Enabled`,
`Sonarr__1__Host` und `Sonarr__1__ApiKey`. Für Lidarr und Readarr kannst
du dieselben Felder mit `Lidarr__0__` bzw. `Readarr__0__` verwenden.

[Zugriff per SSH](FORK.md#settings-seite-öffnen) ·
[Parallelbetrieb mit dem Original](FORK.md#original-und-fork-parallel-betreiben) ·
[Eigene Titel-API](docs/development.md#eigene-titel-api-betreiben)

## Prowlarr

1. Öffne **Einstellungen → Indexer** und erstelle einen **HTTP-Proxy**.
   Im gemeinsamen Docker-Netz verwende den Host `umlautadaptarr` und Port
   `5006`. Vergib den Tag `umlautadaptarr` und teste die Verbindung.
   Falls du `Settings__ApiKey` gesetzt hast, nutze diesen Schlüssel als
   Proxy-Passwort. Sonst bleiben die Anmeldefelder leer.
2. Gib jedem Indexer, den UAD bearbeiten soll, denselben Tag. Ändere bei
   diesen Indexern den Anfang der URL von `https://` auf `http://`.
   So erreicht die Anfrage den lokalen Proxy. UAD ruft den Indexer per HTTPS ab.
3. Teste die Indexer und starte eine Suche in Sonarr.

Wenn Prowlarr außerhalb des Docker-Netzes läuft, veröffentliche Port `5006`
auf einer für Prowlarr erreichbaren Host-Adresse. Für Prowlarr direkt auf dem
Docker-Host genügt `127.0.0.1:5006:5006`. Als Proxy-Host dient dann `127.0.0.1`.

<details>
<summary>Indexer direkt anbinden, ohne HTTP-Proxy</summary>

Für einen Indexer unter `https://indexer.example` lautet die API-URL im
gemeinsamen Docker-Netz `http://umlautadaptarr:5005/_/indexer.example`.
Der Indexer-API-Key bleibt im dafür vorgesehenen Feld. Falls du zusätzlich
`Settings__ApiKey` gesetzt hast, ersetze `_` durch diesen UAD-Schlüssel.

</details>

## Serienregeln

Bei **Ab ins Beet! Die Garten-Soap** zählt Sonarr die Staffeln fortlaufend,
während Releases das Kalenderjahr verwenden. UAD übersetzt in beide Richtungen.

| Schritt | Beispiel |
| --- | --- |
| Sonarr sucht | `S22E10` |
| UAD sucht zusätzlich beim Indexer | `S2026E10` |
| Gefundener Release | `Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10.German` |
| Ergebnis für Sonarr | `Ab.ins.Beet.Die.Garten-Soap.S22E10.German` |

Öffne unter `/settings` den Bereich **Serienregeln**. Die mitgelieferten
Vorschläge sind standardmäßig aktiv. Du kannst sie einzeln oder gemeinsam
abschalten. Eigene Regeln haben Vorrang.

- **Vorschau** prüft die Indexer-Suche und die Umbenennung getrennt anhand des
  aktuellen Entwurfs. Du kannst dafür direkt ein Beispiel aus einer Regel laden.
- **JSON exportieren** lädt deine eigenen Regeln einschließlich ungespeicherter
  Änderungen als `eigene-regeln.json` herunter. **JSON importieren** ersetzt
  den Entwurf durch die Regeln aus der Datei.
- **Speichern** übernimmt die Änderungen für die nächste Suche.

### Fehlende Jahreszahl automatisch ergänzen

UAD übernimmt das Jahr aus dem Sonarr-Titel, wenn dieser auf `(JJJJ)` endet.
Bei **Human Target (2010)** wird so aus `Human.Target.S02E09` der Titel
`Human.Target.(2010).S02E09`. Die frühere feste Regel für diese Serie ist
aus dem Katalog entfernt. Die Automatik gilt auch für weitere Staffeln.

Der Schalter **Fehlende Jahreszahl automatisch ergänzen** ist standardmäßig
aktiv. Eigene Regeln und aktive Katalogregeln haben Vorrang. UAD prüft den
Serientitel oder einen bekannten Alias und lässt vorhandene Jahreszahlen
stehen. Kennt UAD mehrere gleichnamige Serien, muss der Indexer-Treffer
die passende TVDB-ID enthalten.

Zum Testen wähle unter **Vorschau** die TVDB-ID `94801` und gib
`Human.Target.S02E09.German` als Release-Titel ein. Die Serie muss in
Sonarr vorhanden und von UAD eingelesen sein. **Umbenennung prüfen**
zeigt das Ergebnis, ohne eine Zuordnung für SABnzbd anzulegen.

<details>
<summary>Einstellungsseite mit Regelkatalog und Beispielregel ansehen</summary>

![UAD-Einstellungen mit Jahresautomatik, dem Vorschlag für Ab ins Beet und dem JSON-Import und -Export](docs/einstellungen.png)

</details>

[Regeln selbst erstellen](FORK.md#serien-und-episoden-zuordnen) ·
[Mitgelieferter Katalog](docs/bundled-release-rules.md)

## SABnzbd

Ergänze die folgenden Einträge in den **bestehenden Diensten** deiner
Compose-Datei. Beide Container brauchen denselben Host-Ordner. Wenn du bereits
einen Scripts-Ordner hast, verwende dessen Pfad auf beiden Seiten.

```yaml
services:
  umlautadaptarr:
    volumes:
      - ./umlautadaptarr-settings:/app/settings-data
      - "/BIG/Docker/plex/sabnzbd-scripts:/app/sabnzbd-scripts"
    environment:
      Settings__SabnzbdScriptsDirectory: /app/sabnzbd-scripts
  sabnzbd:
    volumes:
      - "/BIG/Docker/plex/sabnzbd-scripts:/scripts:ro"
```

Übernimm den Settings-Mount aus dem Schnellstart nur einmal. Falls du
`environment` als Liste führst, ergänze dort
`- Settings__SabnzbdScriptsDirectory=/app/sabnzbd-scripts`.

Prüfe die Konfiguration mit `docker compose config -q` und starte beide
Dienste mit `docker compose up -d umlautadaptarr sabnzbd`. Trage in SABnzbd
unter **Folders → Scripts Folder** den Pfad `/scripts` ein und wähle für
die Sonarr-Kategorie das Skript `sabnzbd-release-rename.py`.

UAD schreibt das Skript und die wirksamen Regeln in den gemeinsamen Ordner.
Nach dem Speichern aktualisiert es `release-renames.json` innerhalb von etwa
zehn Sekunden. Die Datei enthält eigene Regeln und aktive Vorschläge.

Für die Jahresautomatik legt UAD beim Treffer eine Zuordnung unter
`year-matches` im selben Scripts-Ordner ab. Das Skript sucht sie anhand
des korrigierten Job- oder NZB-Namens. Es ergänzt das Jahr nur bei einer
Datei mit passendem Serientitel, Staffel und Folge. Andere Folgen bleiben
unverändert. Neue Zuordnungen gelten für 30 Tage. Der Schalter wird
zusammen mit den Regeln synchronisiert.

[Manuelle Einrichtung ohne gemeinsamen Ordner](FORK.md#dateien-einzeln-bereitstellen)

## Homepage

Ab `0.10.3-dev` zeigt das Custom-API-Widget in Homepage die laufende UAD-Version,
Titelkorrekturen und Verarbeitungsfehler der letzten 24 Stunden. Homepage ruft
`GET /api/v1/status` auf Port `5005` mit dem Settings-Login per HTTP Basic ab.
Nach dem Start erscheinen die Zähler ab dem ersten Ereignis, spätestens nach
24 Stunden.

[Status-API und Homepage-Widget einrichten](FORK.md#homepage)

## Updates

| Docker-Image | Kanal |
| --- | --- |
| `ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:latest` | Stabil |
| `ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:dev` | Entwicklung |

Die Einstellungsseite zeigt die installierte Version und prüft beim Öffnen,
ob für deinen Kanal ein neueres Release vorliegt. Der Hinweis führt direkt
zur Release-Seite. Für ein Update mit Compose genügt

```sh
docker compose up -d --no-deps --pull always umlautadaptarr
```

Behalte beim Containerwechsel denselben Ordner unter `/app/settings-data`.
Dort liegen die gespeicherten Regeln, Deaktivierungen und Backend-Einstellungen.

Unter **Titelquelle** kannst du eine eigene Backend-URL eintragen. Das
Fallback-Backend von PCJones ist standardmäßig aktiv. Wenn du es deaktivierst,
entfallen auch die Suche nach Seriennamen und die Abfrage fehlender Titel
über dieses Backend.

## Mitmachen

Eine neue Serienregel kannst du direkt aus dem Editor vorschlagen. Exportiere
deine Regeln und kopiere **nur die betreffende Regel** in das Feld
**Proposed rule (JSON)**. Ergänze die TVDB-ID, ein Beispiel mit dem erwarteten
Ergebnis und ein ähnliches Beispiel, bei dem die Regel nicht greifen soll.

[Regel vorschlagen](https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues/new?template=release-rule.yml) ·
[Fehler melden oder Hilfe suchen](https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues) ·
[Dev-Image](docs/development.md#dev-image-testen) ·
[Regressionstests](FORK.md#regressionstests)

## Herkunft und Lizenz

Das Originalprojekt [UmlautAdaptarr von PCJones](https://github.com/PCJones/UmlautAdaptarr)
weist derzeit keine Projektlizenz aus. Für UmlautAdaptarr Deluxe ist daher
noch keine gemeinsame Lizenz festgelegt. Lizenzhinweise einzelner Bestandteile
gelten für die jeweils genannten Dateien.

Metadatenquellen des Originalprojekts sind [TheTVDB](https://thetvdb.com/)
und [TMDb](https://www.themoviedb.org/).

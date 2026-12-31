# UmlautAdaptarr Deluxe betreiben

## Versionen und Releases

Das Docker-Tag `latest` steht für die stabile Version, `dev` für die jüngste
Entwicklungsversion. Für einen festen Stand kannst du die Versionsnummer als
Docker-Tag nutzen, etwa `0.8.9-dev` oder `0.8.9`.

Unter **Actions → Publish container → Run workflow** wählst du den Branch
und die Art der Veröffentlichung. GitHub und Docker verwenden dieselbe
Versionsnummer. Nur der Git-Tag beginnt zusätzlich mit `v`.

| Branch | Auswahl | Ergebnis |
| --- | --- | --- |
| `dev` | `fix` | Start bei `0.8.0-dev`, danach jeweils ein Schritt weiter. Auf `0.8.24-dev` folgt `0.9.0-dev`. |
| `dev` | `minor` | Bei größeren Änderungen direkt zur nächsten Reihe, etwa von `0.8.9-dev` auf `0.9.0-dev`. |
| `master` | `stable` | Die jüngste Dev-Version ohne `-dev` veröffentlichen. |
| beliebig | `rebuild` | Ein vorhandenes Image über seinen Git-Tag neu bauen, auch für ältere `-jobbe`-Tags. |

Für eine stabile Freigabe übernimmst du den getesteten Commit per Fast-Forward
von `dev` nach `master`. Der Workflow prüft, ob der Commit auf `master` exakt
dem jüngsten Dev-Tag entspricht. Nach `0.8.9-dev` wird so `0.8.9` stabil,
der nächste Fix erhält `0.8.10-dev`.

## Bestehenden Container ersetzen

Wenn du das Original durch den Fork ersetzt, trage in deinem bestehenden
Compose-Dienst das Image `ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:latest` ein.
Dienstname, Containername, Ports und Umgebungsvariablen bleiben wie bisher.
Für die Zuordnung `192.168.178.19:5006:5006` erreicht Prowlarr den Proxy weiterhin
unter `192.168.178.19:5006`. Der bestehende Proxy samt Indexer-Tags gilt weiter.

Mit Compose kannst du das aktuelle Image ziehen und gezielt nur diesen Dienst neu erstellen:

```sh
docker compose up -d --no-deps --pull always umlautadaptarr
```

## Original und Fork parallel betreiben

Der folgende Aufbau ist für zwei gleichzeitig laufende Instanzen gedacht.
Der zweite Container bekommt hierfür am Host den eigenen Port `5506`.

Auf dem Docker-Host ausführen:

```sh
git clone https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe.git
cd UmlautAdaptarr-Deluxe
docker compose -f compose.fork.yml up -d --build
```

Der Fork hat den Compose-Projektnamen `umlautadaptarr-fork` und verwendet Host-Port
`5506` für den HTTP-Proxy. Für die Anbindung an Sonarr und gegebenenfalls Lidarr oder
Readarr übernimm die passenden Umgebungsvariablen deiner bestehenden Instanz in die
optionale lokale Datei `.env.umlautadaptarr-fork`. Für Sonarr sind das zum Beispiel
`SONARR__0__ENABLED`, `SONARR__0__HOST` und `SONARR__0__APIKEY`. Der konfigurierte
Host muss aus dem Fork-Container erreichbar sein.

| Wo läuft Prowlarr? | Host und Port des neuen HTTP-Proxys |
| --- | --- |
| Direkt auf demselben Host | `127.0.0.1:5506` |
| Im selben Docker-Netz wie der Fork | `umlautadaptarr-fork:5006` |
| Auf einem anderen Rechner oder über die LAN-IP des Docker-Hosts | Starte Compose mit `UMLAUTADAPTARR_BIND_IP` auf der betreffenden Host-IP und verwende diese IP mit Port `5506`. |

Wenn Prowlarr in Docker läuft, kannst du seinen Container mit
`docker network connect umlautadaptarr-fork_default <Prowlarr-Container>`
an das Netz des Forks anbinden. Hinterlege die Netzzuordnung in Prowlarrs
Compose-Datei, wenn sie bei einer Neuerstellung des Containers bestehen bleiben soll.

1. Erstelle in Prowlarr einen zweiten HTTP-Indexer-Proxy mit dem Tag `umlautadaptarr-fork`.
2. Gib zunächst einem betroffenen Indexer diesen Tag und entferne bei ihm den Tag
   des Original-Proxys. Verwende für diesen Indexer wie bisher die `http://`-URL
   in Prowlarr. UmlautAdaptarr kommuniziert mit dem Indexer per HTTPS.
3. Teste den Indexer und eine gemischte Suche. Für einen Rückwechsel tausche bei
   diesem Indexer die beiden Tags wieder.

## Settings-Seite öffnen

Der [Schnellstart](README.md#schnellstart) zeigt einen vollständigen Dienst
für Sonarr. Für eine bestehende Installation reichen die folgenden Ergänzungen.

Ergänze beim bestehenden UmlautAdaptarr-Dienst unter `ports:` den HTTP-Port für
die Einstellungen. Unter `volumes:` kommt die Ablage für die gespeicherten
Einstellungen hinzu. Vorhandene Einträge bleiben in den jeweiligen Listen.

```yaml
ports:
  - "127.0.0.1:5005:5005"
volumes:
  - "./umlautadaptarr-settings:/app/settings-data"
environment:
  - "Settings__SettingsAdminKey=${UMLAUTADAPTARR_SETTINGS_KEY:-}"
```

Lege `UMLAUTADAPTARR_SETTINGS_KEY` in der lokalen `.env` des Stacks fest.
Wenn bereits `Settings__ApiKey` gesetzt ist, kann dieser auch für den
Browser-Login verwendet werden, solange kein separater Settings-Key gesetzt
ist. Der Benutzername lautet `admin`.

Die Seite öffnet sich unter `http://127.0.0.1:5005/settings` auf dem Docker-Host.
Von einem anderen Rechner kannst du den Port per SSH weiterleiten und dieselbe
Adresse im Browser öffnen.

```sh
ssh -N -L 5005:127.0.0.1:5005 root@192.168.178.19
```

Die Vorschau lädt ein Beispiel aus der ausgewählten Regel. Die Indexer-Suche
und die Umbenennung für Sonarr lassen sich getrennt prüfen. Unter **SABnzbd**
steht die Einrichtung des gemeinsamen Scripts-Ordners. Die Download-Links
stehen unter **Manuelle Einrichtung und Downloads**.
Gespeicherte Regeln wirken bei der nächsten Suche. Falls du eine Regeldatei
unter `/app/release-renames.json` eingebunden hast, übernimmt der Editor sie
als Ausgangspunkt. Browser-Änderungen werden in `settings-data/settings.json`
gespeichert.

## Homepage

Hat dein Dienst einen Settings-Schlüssel, liefert `GET /api/v1/status` die
laufende Version und zwei Zähler für die letzten 24 Stunden. Die API verwendet
HTTP Basic mit dem Benutzer `admin` und dem Passwort aus `Settings__SettingsAdminKey`.
Ist dieses leer, gilt `Settings__ApiKey`. Ohne Schlüssel antwortet die API mit
HTTP 404, bei fehlenden oder falschen Zugangsdaten mit HTTP 401.

```json
{"version":"0.10.3-dev","corrections24h":42,"errors24h":2}
```

- `corrections24h` zählt jede erfolgreiche Änderung eines Titels in einem Suchfeed,
  auch bei der saisonbasierten Zusatzsuche. Bei erneuter Verarbeitung desselben
  Feeds zählt die Änderung erneut.
- `errors24h` zählt fehlgeschlagene Indexer-Abrufe, Fehler bei der Verarbeitung
  von XML oder einzelnen Titeln und abgebrochene Suchen. Eine Suche kann mehrere
  Fehler auslösen.

Die Zähler laufen im Arbeitsspeicher mit Sekundenauflösung. Nach jedem Start
sind beide Werte zunächst `null`. Sobald die erste Korrektur oder der erste
Fehler auftritt, zeigt die API beide Zähler seit dem Start an. Die erste
Korrektur ergibt beispielsweise `1` Korrektur und `0` Fehler. Nach 24 Stunden
zählen nur noch Ereignisse aus den letzten 24 Stunden. Bleibt der Dienst
den ganzen ersten Tag ohne Ereignisse, stehen dann beide Zähler auf `0`.

Setze im Homepage-Container `HOMEPAGE_VAR_UAD_PASSWORD` auf das Settings-Passwort.
Homepage ruft die API serverseitig ab. Ersetze in der `services.yaml` die beiden
Beispieladressen durch die aus dem Browser bzw. dem Homepage-Container erreichbaren
Adressen. Ein Klick auf den Dienst öffnet die Settings-Seite.
Homepage lädt das Logo über `icon` direkt vom Branch `master`. Änderungen
am Logo werden nach Ablauf des Caches sichtbar. Für eine lokale Kopie
lege `logo.png` im Homepage-Container unter `/app/public/icons/umlautadaptarr.png`
ab und verwende `icon: /icons/umlautadaptarr.png`.

```yaml
- Medien:
    - UmlautAdaptarr Deluxe:
        icon: https://raw.githubusercontent.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/master/UmlautAdaptarr/SettingsUi/logo.png
        href: https://uad.example.org/settings
        widget:
          type: customapi
          url: http://umlautadaptarr:5005/api/v1/status
          username: admin
          password: "{{HOMEPAGE_VAR_UAD_PASSWORD}}"
          refreshInterval: 60000
          mappings:
            - field: version
              label: Version
              format: text
            - field: corrections24h
              label: Korrekturen (24 h)
              format: text
              remap:
                - value: null
                  to: "–"
            - field: errors24h
              label: Fehler (24 h)
              format: text
              remap:
                - value: null
                  to: "–"
```

Das [Custom-API-Widget](https://gethomepage.dev/widgets/services/customapi/)
zeigt für `null` einen Strich an und aktualisiert die Werte jede Minute.

## Serien und Episoden zuordnen

Der Fork und das SABnzbd-Skript verwenden dieselbe wirksame Regelliste:
eigene Regeln gefolgt von den aktiven Vorschlägen des
[versionierten Katalogs](docs/bundled-release-rules.md). Die bisherige
[`release-renames.json`](UmlautAdaptarr/release-renames.json) dient als
kompatibler Ausgangspunkt für bestehende, eingebundene Regeldateien.
Bei „Ab ins Beet“ läuft die Zuordnung ab `S2005 → S01` durchgehend um eine
Staffel pro Releasejahr. `S2025 → S21` und `S2026 → S22` bestätigen den Abstand
in der [TVDB-Staffelliste](https://thetvdb.com/series/off-to-bed-the-garden-soap).
Künftige Releases im selben Schema erhalten automatisch die nächste Staffelnummer.
So wird `Ab.ins.Beet.Die.Garten-Soap.2014.S2027E01` zu
`Ab.ins.Beet.Die.Garten-Soap.S23E01`. Auflösung, Sprache und Releasegruppe bleiben erhalten.
Bei einer Sonarr-Suche nach Staffel 22 fragt der Proxy zusätzlich Staffel 2026
beim Indexer ab. Wenn die strukturierte Suche keinen passenden Treffer liefert,
sucht er per Volltext, zum Beispiel nach `Ab ins Beet Die Garten Soap S2026E10`.
Passende Treffer gehen mit der Sonarr-Nummer zurück an Prowlarr. SABnzbd verwendet
dieselbe Zuordnung für den Dateinamen.

Für deine eigenen Regeln kannst du eine Kopie der mitgelieferten JSON-Datei anlegen.
Ergänze das Array beispielsweise um diese beiden Regeln:

```json
[
  {
    "from": "Andere.Serie.S{season}E{episode}",
    "to": "Andere.Serie.S{season}E{episode}",
    "searchTitle": "Andere Serie",
    "seasonAnchors": [
      { "from": 100, "to": 3 },
      { "from": 101, "to": 4 }
    ]
  },
  {
    "from": "Andere.Serie.S03E08",
    "to": "Andere.Serie.S02E10"
  }
]
```

`from` wird am Anfang des Namens gesucht. Das passende Stück wird durch `to`
ersetzt. `{episode}` übernimmt die Folgennummer. Für `{season}` gib mindestens
zwei unterschiedliche Ausgangsstaffeln in `seasonAnchors` an. Alle Paare müssen
denselben Abstand haben. Im Beispiel wird `S102E07` dadurch zu `S05E07`.
Die Fortsetzung beginnt ab der kleinsten Ausgangsstaffel. Falls beide
Nummernkreise überlappen, verwende im Ausgangsmuster nach Möglichkeit einen
eindeutigen Zusatz aus den Originalnamen. So lassen sich bereits korrigierte
Dateien beim erneuten Aufruf erkennen.

`maxEpisode` kann die Folgennummer bei Bedarf begrenzen. Die erste passende
Regel gewinnt. Setze konkrete Ausnahmen daher vor die Staffelregel.
Ein leeres Array `[]` enthält keine eigenen Regeln. Mitgelieferte
Vorschläge werden separat über die Schalter in den Einstellungen deaktiviert.

Mit `searchTitle` schaltest du für eine Staffelregel auch die umgekehrte
Indexer-Suche ein. Gib hier den Serientitel für die Suche an. Das optionale
`tvdbId` ordnet die Regel auch Anfragen zu, die die Serie über eine TVDB-ID
identifizieren, beispielsweise `"tvdbId": "161441"`.

Für Compose wählst du die Kopie über `RELEASE_RENAME_RULES_FILE` aus. Spielst du
zuerst das Update für einen bestehenden Fork ein, hole den neuen Stand mit
`git pull --ff-only` und baue das Image neu. Bei späteren Änderungen der
Regeldatei reicht es, den Fork-Container neu zu erstellen.

```sh
RELEASE_RENAME_RULES_FILE=/pfad/release-renames.json docker compose -f compose.fork.yml up -d --build --force-recreate
```

## Dateinamen mit SABnzbd korrigieren

### Gemeinsamen Scripts-Ordner automatisch befüllen

Wenn beide Container auf demselben Docker-Host laufen, binde denselben
Host-Ordner in beide ein. Du kannst einen vorhandenen SABnzbd-Scripts-Ordner
weiterverwenden. Ergänze die Einträge unter deinen bestehenden Diensten.

```yaml
services:
  umlautadaptarr:
    volumes:
      - "/BIG/Docker/plex/sabnzbd-scripts:/app/sabnzbd-scripts"
    environment:
      - Settings__SabnzbdScriptsDirectory=/app/sabnzbd-scripts
  sabnzbd:
    volumes:
      - "/BIG/Docker/plex/sabnzbd-scripts:/scripts:ro"
```

Wenn dein `environment:`-Abschnitt bereits Einträge wie `- TZ=Europe/Berlin`
enthält, füge die Variable als weitere Zeile mit `- NAME=WERT` hinzu.
`Settings__SabnzbdScriptsDirectory` ist der Pfad im UmlautAdaptarr-Container,
also das Ziel seines Mounts. Der Host-Pfad links vom Doppelpunkt muss in beiden
Diensten gleich sein.

In SABnzbd trägst du `/scripts` unter **Folders → Scripts Folder** ein und
wählst `sabnzbd-release-rename.py` als Skript für deine Sonarr-Kategorie.
Wenn der Scripts-Ordner bereits eingerichtet ist, übernimm dessen vorhandenen
Containerpfad und den zugehörigen Host-Ordner.

UmlautAdaptarr legt dort beim Start das ausführbare Skript und
`release-renames.json` ab. Beim Speichern in der Settings-Seite aktualisiert
sich die Regeldatei innerhalb von etwa zehn Sekunden. Ein neues Image kann beim
Start auch das Skript aktualisieren. SABnzbd liest die aktuelle Regeldatei
bei jedem Job. Für die Jahresautomatik verwaltet UAD zusätzlich
`year-matches` im gemeinsamen Ordner. Der manuelle Download von Skript und
Regeldatei unterstützt die festen Regeln. Für die Zuordnung pro Download
braucht SABnzbd Zugriff auf den gemeinsamen Ordner.

### Dateien einzeln bereitstellen

Damit auch die entpackte MKV vor dem Import den korrigierten Namen erhält:

1. Lege `scripts/sabnzbd-release-rename.py` und dieselbe `release-renames.json`
   nebeneinander im **Scripts Folder** von SABnzbd ab. Falls du die erste Version
   bereits eingerichtet hast, wähle das neue Skript anstelle von
   `sabnzbd-ab-ins-beet.py`. Python 3 muss in der Umgebung von SABnzbd verfügbar
   sein. Unter Linux mache das Skript mit `chmod +x sabnzbd-release-rename.py` ausführbar.
2. Wähle das Skript beim Download oder als Post-Processing-Skript für die
   Sonarr-Kategorie. Falls die Kategorie bereits ein Skript verwendet, rufe
   `python3 /pfad/zum/sabnzbd-release-rename.py` darin nach dem Entpacken auf.
3. Prüfe bei diesem Job das Skriptprotokoll in der SABnzbd-History. Wenn Sonarr mit
   `TBA` auf den Episodentitel wartet, prüfe zusätzlich **Media Management →
   Importing → Episode Title Required**.

Für eine bereits entpackte Datei lässt sich das Skript auch einzeln aufrufen.
Der erste Befehl zeigt eine Vorschau, der zweite benennt die Datei tatsächlich um.

```sh
python3 sabnzbd-release-rename.py "/pfad/zur/originalen.mkv"
python3 sabnzbd-release-rename.py --apply "/pfad/zur/originalen.mkv"
```

Anschließend kannst du die Folge bei Bedarf über Sonarrs **Manual Import** zuordnen.

## Regressionstests

```sh
dotnet run --project tests/FeedRegression
```

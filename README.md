<p align="center">
  <img src="UmlautAdaptarr/SettingsUi/logo.png" width="104" height="104" alt="UmlautAdaptarr Deluxe">
</p>

<h1 align="center">UmlautAdaptarr Deluxe</h1>

<p align="center">
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/releases"><img src="https://img.shields.io/github/v/release/JobbeDeluxe/UmlautAdaptarr-Deluxe?label=Release&amp;style=flat-square&amp;color=00a8cb" alt="Aktuelles Release"></a>
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/actions/workflows/publish-container.yml"><img src="https://img.shields.io/github/actions/workflow/status/JobbeDeluxe/UmlautAdaptarr-Deluxe/publish-container.yml?branch=master&amp;label=Build&amp;style=flat-square" alt="Build auf master"></a>
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/pkgs/container/umlautadaptarr-deluxe">Docker-Images</a> ·
  <a href="https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues">Issues</a>
</p>

<p align="center">
  <a href="#schnellstart">Schnellstart</a> ·
  <a href="#stack">Stacks</a> ·
  <a href="#prowlarr">Prowlarr</a> ·
  <a href="#einstellungen">Einstellungen</a> ·
  <a href="#serienregeln">Serienregeln</a> ·
  <a href="#sabnzbd">SABnzbd</a> ·
  <a href="#homepage">Homepage</a> ·
  <a href="#updates">Updates</a> ·
  <a href="#mitmachen">Mitmachen</a>
</p>

**UmlautAdaptarr Deluxe (UAD)** hilft Sonarr, Lidarr und Readarr, Releases mit
deutschen Titeln, Umlauten und abweichenden Schreibweisen zu finden. UAD sitzt
zwischen deiner Anwendung und dem Indexer. Es erweitert die Suche um passende
Titelvarianten und korrigiert die Namen der Treffer für den Import.

Bei **Ab ins Beet! Die Garten-Soap** sucht Sonarr nach `S22E10`, während der
Indexer die Folge als `S2026E10` führt. UAD sucht zusätzlich nach der
Jahresstaffel und liefert passende Treffer als `S22E10` zurück.

| Anwendung | Funktion |
| --- | --- |
| Sonarr | Deutsche Serientitel und TVDB-Aliase erkennen, Staffeln umrechnen und fehlende Jahreszahlen ergänzen |
| Lidarr und Readarr | Musik, Bücher und Hörbücher anhand von Titel und Künstler oder Autor zuordnen |
| Prowlarr und NZBHydra | Newznab- und Torznab-Indexer über den HTTP-Proxy oder direkt anbinden |
| SABnzbd | Entpackte Dateien vor dem Import nach denselben Serienregeln umbenennen |
| Homepage | Version, Titelkorrekturen und Verarbeitungsfehler anzeigen |

Für Radarr gibt es derzeit keine eigene Titelzuordnung.

## Schnellstart

Für Docker Compose auf **AMD64 oder ARM64**. UAD braucht mindestens eine
aktivierte, erreichbare Instanz von Sonarr, Lidarr oder Readarr.

**Brauche ich `Settings__ApiKey`?** Nein. Im gemeinsamen Docker-Netz kannst du
den Schlüssel weglassen und in Prowlarr beim Proxy Benutzername und Passwort
leer lassen. Setze ihn nur, wenn du für den Proxy oder direkte Suchanfragen
ein [zusätzliches Passwort](#proxy-passwort) möchtest.

| Zugang | Woher kommt der Wert? | Wofür wird er verwendet? |
| --- | --- | --- |
| `SONARR_API_KEY` | Aus Sonarr | UAD liest damit deine Serien ein. Jede aktivierte Anwendung braucht ihren eigenen API-Key. |
| `UMLAUTADAPTARR_SETTINGS_KEY` | Selbst gewähltes Passwort für `Settings__SettingsAdminKey` | Anmeldung als `admin` unter `/settings` und für die Status-API in Homepage. |
| `UMLAUTADAPTARR_PROXY_KEY` | Optionales, selbst gewähltes Passwort für `Settings__ApiKey` | Prowlarr meldet sich damit am UAD-Proxy an. Bei direkter Suche steht es in der URL. |

1. Lege neben deiner Compose-Datei eine `.env` an. Trage den API-Key aus
   **Sonarr → Settings → General** und ein eigenes Settings-Passwort ein.

   ```dotenv
   UAD_TAG=latest
   SONARR_API_KEY=dein-sonarr-api-key
   UMLAUTADAPTARR_SETTINGS_KEY=dein-settings-passwort
   ```

   `latest` ist die stabile Version und der Standard, wenn du `UAD_TAG`
   weglässt. Setze `UAD_TAG=dev` nur zum [Testen neuer Funktionen](#updates).

2. Wähle den passenden Stack.

   - [Minimal-Stack](#minimal-stack) · UAD zu einem vorhandenen Sonarr- und Prowlarr-Stack hinzufügen.
   - [Maximaler Ausbau-Stack](#maximaler-ausbau-stack) · Zwei Sonarr-Instanzen, Lidarr, Prowlarr, SABnzbd und Homepage gemeinsam betreiben.

3. Öffne [http://127.0.0.1:5005/settings](http://127.0.0.1:5005/settings)
   auf dem Docker-Host. Melde dich als **admin** mit dem Settings-Passwort an.
4. Richte den [Proxy in Prowlarr](#prowlarr) ein und prüfe eine Suche.
   Im großen Stack kannst du anschließend [SABnzbd](#sabnzbd) und
   [Homepage](#homepage) einrichten.

## Stack

### Minimal-Stack

Ergänze den Dienst aus [docker-compose.yml](docker-compose.yml) unter
`services` in deinem vorhandenen Stack. Sonarr und Prowlarr müssen UAD im
gemeinsamen Docker-Netz erreichen können. Wenn Sonarr anders heißt, setze
in der `.env` beispielsweise `SONARR_HOST=http://sonarr-hd:8989`.

```yaml
services:
  umlautadaptarr:
    image: ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:${UAD_TAG:-latest}
    restart: unless-stopped
    ports:
      - "127.0.0.1:5005:5005"
    volumes:
      - ./umlautadaptarr-settings:/app/settings-data
    environment:
      Sonarr__0__Enabled: "true"
      Sonarr__0__Host: ${SONARR_HOST:-http://sonarr:8989}
      Sonarr__0__ApiKey: "${SONARR_API_KEY:?SONARR_API_KEY fehlt}"
      Settings__SettingsAdminKey: "${UMLAUTADAPTARR_SETTINGS_KEY:?UMLAUTADAPTARR_SETTINGS_KEY fehlt}"
```

```sh
docker compose config -q
docker compose up -d umlautadaptarr
```

Der Settings-Ordner bleibt beim Containerwechsel erhalten. Port `5005` ist
lokal am Docker-Host erreichbar. Prowlarr nutzt intern `umlautadaptarr:5006`.

### Maximaler Ausbau-Stack

[compose.full.yml](compose.full.yml) enthält einen vollständigen Beispielstack
mit Sonarr für HD und 4K, Lidarr, Prowlarr, SABnzbd, UAD und Homepage. Eine
vorhandene Readarr-Instanz kannst du zusätzlich verbinden. Wenn du bereits
einen Medienstack hast, übernimm den UAD-Dienst und ergänze bei SABnzbd
den Mount für `/scripts` und bei Homepage `HOMEPAGE_VAR_UAD_PASSWORD`.
Passe die Hostnamen an deine vorhandenen Dienste an.

**Gemeinsamer Scripts-Ordner**

`SAB_SCRIPTS_DIR` ist der gemeinsame Host-Pfad, hier `/srv/sabnzbd/scripts`.
UAD schreibt dort `sabnzbd-release-rename.py`, `release-renames.json` und
die Zuordnungen in `year-matches`. SABnzbd liest dieselben Dateien über
seinen eigenen Mount.

| Dienst | Host-Pfad | Pfad im Container | Zugriff |
| --- | --- | --- | --- |
| UmlautAdaptarr Deluxe | `/srv/sabnzbd/scripts` | `/app/sabnzbd-scripts` | Lesen und Schreiben |
| SABnzbd | `/srv/sabnzbd/scripts` | `/scripts` | Nur Lesen |
| Homepage | `/srv/medien/homepage` | `/app/config` | Konfiguration mit `services.yaml` |

Nach dem ersten UAD-Start trägst du in SABnzbd unter **Folders → Scripts Folder**
`/scripts` ein. Wähle für die Sonarr-Kategorie `sabnzbd-release-rename.py`.

**Umgebungsvariablen**

Ergänze die `.env` aus Schritt 1. Passe die Pfade
und die Benutzer- und Gruppen-ID an deinen Docker-Host an. `STACK_DIR`
enthält die Konfigurationen. Unter `DATA_DIR` liegen Downloads und Medien.

```dotenv
STACK_DIR=/srv/medien
DATA_DIR=/srv/daten
SAB_SCRIPTS_DIR=/srv/sabnzbd/scripts
PUID=1000
PGID=1000
TZ=Europe/Berlin
SONARR_4K_API_KEY=dein-sonarr-4k-api-key
LIDARR_API_KEY=dein-lidarr-api-key
```

<details>
<summary>Vollständigen Ausbau-Stack anzeigen</summary>

```yaml
x-media: &media
  restart: unless-stopped
  environment:
    PUID: "${PUID:-1000}"
    PGID: "${PGID:-1000}"
    TZ: "${TZ:-Europe/Berlin}"

services:
  sonarr:
    <<: *media
    image: lscr.io/linuxserver/sonarr:latest
    ports:
      - "127.0.0.1:8989:8989"
    volumes:
      - "${STACK_DIR:-/srv/medien}/sonarr:/config"
      - "${DATA_DIR:-/srv/daten}:/data"

  sonarr-4k:
    <<: *media
    image: lscr.io/linuxserver/sonarr:latest
    ports:
      - "127.0.0.1:8990:8989"
    volumes:
      - "${STACK_DIR:-/srv/medien}/sonarr-4k:/config"
      - "${DATA_DIR:-/srv/daten}:/data"

  lidarr:
    <<: *media
    image: lscr.io/linuxserver/lidarr:latest
    ports:
      - "127.0.0.1:8686:8686"
    volumes:
      - "${STACK_DIR:-/srv/medien}/lidarr:/config"
      - "${DATA_DIR:-/srv/daten}:/data"

  prowlarr:
    <<: *media
    image: lscr.io/linuxserver/prowlarr:latest
    ports:
      - "127.0.0.1:9696:9696"
    volumes:
      - "${STACK_DIR:-/srv/medien}/prowlarr:/config"

  sabnzbd:
    <<: *media
    image: lscr.io/linuxserver/sabnzbd:latest
    ports:
      - "127.0.0.1:8080:8080"
    volumes:
      - "${STACK_DIR:-/srv/medien}/sabnzbd:/config"
      - "${DATA_DIR:-/srv/daten}:/data"
      - "${SAB_SCRIPTS_DIR:-/srv/sabnzbd/scripts}:/scripts:ro"

  umlautadaptarr:
    image: ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:${UAD_TAG:-latest}
    restart: unless-stopped
    depends_on:
      - sonarr
      - sonarr-4k
      - lidarr
    ports:
      - "127.0.0.1:5005:5005"
    volumes:
      - "${STACK_DIR:-/srv/medien}/umlautadaptarr:/app/settings-data"
      - "${SAB_SCRIPTS_DIR:-/srv/sabnzbd/scripts}:/app/sabnzbd-scripts"
    environment:
      Sonarr__0__Enabled: "true"
      Sonarr__0__Name: Sonarr
      Sonarr__0__Host: http://sonarr:8989
      Sonarr__0__ApiKey: "${SONARR_API_KEY:?SONARR_API_KEY fehlt}"
      Sonarr__1__Enabled: "true"
      Sonarr__1__Name: Sonarr 4K
      Sonarr__1__Host: http://sonarr-4k:8989
      Sonarr__1__ApiKey: "${SONARR_4K_API_KEY:?SONARR_4K_API_KEY fehlt}"
      Lidarr__Enabled: "true"
      Lidarr__Host: http://lidarr:8686
      Lidarr__ApiKey: "${LIDARR_API_KEY:?LIDARR_API_KEY fehlt}"
      Readarr__Enabled: "${READARR_ENABLED:-false}"
      Readarr__Host: "${READARR_HOST:-http://readarr:8787}"
      Readarr__ApiKey: "${READARR_API_KEY:-}"
      Settings__SettingsAdminKey: "${UMLAUTADAPTARR_SETTINGS_KEY:?UMLAUTADAPTARR_SETTINGS_KEY fehlt}"
      Settings__ApiKey: "${UMLAUTADAPTARR_PROXY_KEY:-}"
      Settings__SabnzbdScriptsDirectory: /app/sabnzbd-scripts

  homepage:
    image: ghcr.io/gethomepage/homepage:latest
    restart: unless-stopped
    ports:
      - "127.0.0.1:3000:3000"
    volumes:
      - "${STACK_DIR:-/srv/medien}/homepage:/app/config"
    environment:
      HOMEPAGE_ALLOWED_HOSTS: "localhost:3000,127.0.0.1:3000"
      HOMEPAGE_VAR_UAD_PASSWORD: "${UMLAUTADAPTARR_SETTINGS_KEY:?UMLAUTADAPTARR_SETTINGS_KEY fehlt}"
```

</details>

**Erstinstallation**

1. Starte zuerst die Anwendungen, deren API-Schlüssel UAD benötigt. Die
   Platzhalter aus der `.env` reichen für diesen Schritt.

   ```sh
   docker compose -f compose.full.yml up -d sonarr sonarr-4k lidarr prowlarr sabnzbd
   ```

2. Öffne auf dem Docker-Host Sonarr auf Port `8989`, Sonarr 4K auf `8990`
   und Lidarr auf `8686`. Trage die drei API-Schlüssel in die `.env` ein.
   Sonarr 4K hört im Container ebenfalls auf Port `8989`.
3. Prüfe den Stack und starte alle Dienste.

   ```sh
   docker compose -f compose.full.yml config -q
   docker compose -f compose.full.yml up -d
   ```

4. Verwende in SABnzbd für abgeschlossene Downloads z. B. `/data/downloads/complete`.
   Sonarr und Lidarr sehen diesen Pfad über denselben Daten-Mount. Die
   Medienordner können unter `/data/serien`, `/data/serien-4k` und
   `/data/musik` liegen.
5. Öffne Prowlarr auf Port `9696` und SABnzbd auf `8080`. Im Docker-Netz
   verwenden die Anwendungen `http://sabnzbd:8080` als Download-Client.
   Für Homepage auf Port `3000` ergänze die [Widget-Konfiguration](#homepage)
   in `/srv/medien/homepage/services.yaml` (bei geändertem `STACK_DIR` entsprechend).

**Readarr ergänzen**

Für eine bereits laufende Instanz setze
`READARR_ENABLED=true`, `READARR_HOST=http://readarr:8787` und
`READARR_API_KEY` in der `.env`. Die URL muss aus dem UAD-Container
erreichbar sein.

<details>
<summary>Separater Stack in Portainer oder Docker Compose</summary>

Verwende den Dienst aus dem Minimal-Stack und setze die Variablen aus der
`.env` in Portainer unter **Environment variables**. Nutze für den
Settings-Ordner einen absoluten Host-Pfad, etwa
`/srv/umlautadaptarr/settings:/app/settings-data`.

Wenn Sonarr und Prowlarr in einem anderen Stack laufen, verbinde UAD mit
deren bestehendem Netzwerk. Ersetze `medien_default` durch den tatsächlichen
Netzwerknamen aus `docker network ls`. Ergänze auf oberster Ebene der
Compose-Datei folgenden Block. Damit nutzt der eigenständige UAD-Stack
dieses Netzwerk als Standard.

```yaml
networks:
  default:
    name: medien_default
    external: true
```

Für den Zugriff von einem anderen Rechner kannst du den Settings-Port per SSH
weiterleiten und anschließend lokal `http://127.0.0.1:5005/settings` öffnen.

```sh
ssh -N -L 5005:127.0.0.1:5005 benutzer@192.168.178.19
```

</details>

<details>
<summary>Weitere Instanzen und optionale Einstellungen</summary>

Ergänze die benötigten Einträge unter `environment` im UAD-Dienst und setze
die zugehörigen Schlüssel in der `.env`. Für eine zweite Sonarr-Instanz
verwende einen eigenen Namen und die nächste Nummer.

```yaml
environment:
  Sonarr__1__Enabled: "true"
  Sonarr__1__Name: Sonarr 4K
  Sonarr__1__Host: http://sonarr-4k:8989
  Sonarr__1__ApiKey: "${SONARR_4K_API_KEY}"
  Lidarr__Enabled: "true"
  Lidarr__Host: http://lidarr:8686
  Lidarr__ApiKey: "${LIDARR_API_KEY}"
  Readarr__Enabled: "true"
  Readarr__Host: http://readarr:8787
  Readarr__ApiKey: "${READARR_API_KEY}"
```

Wenn du nur Lidarr oder Readarr nutzt, entferne die Sonarr-Einträge aus dem
Minimal-Stack und aktiviere die gewünschte Anwendung mit ihren drei Variablen.

| Variable | Bedeutung |
| --- | --- |
| `Settings__SettingsAdminKey` | Passwort für Einstellungen und Status-API |
| `Settings__ApiKey` | [Optionales Proxy-Passwort](#proxy-passwort), standardmäßig leer |
| `Settings__IndexerRequestsCacheDurationInMinutes` | Indexer-Antworten zwischenspeichern, standardmäßig 12 Minuten |
| `Settings__TitleApiPrimaryHost` | Eigene Titel-API, z. B. `http://umlautadaptarr-backend:8080/api/v1` |
| `Settings__SabnzbdScriptsDirectory` | Zielpfad des gemeinsamen Scripts-Ordners im UAD-Container |

In einem `environment`-Abschnitt mit Listeneinträgen verwende die Schreibweise
`- Settings__SabnzbdScriptsDirectory=/app/sabnzbd-scripts`.

</details>

<details>
<summary>Bestehenden Container ersetzen oder eine zweite Instanz testen</summary>

**Umstieg vom Original**

Setze im bestehenden Dienst das Image
`ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:latest` ein. Behalte Dienstnamen,
Proxy-Port, Indexer-Tags und die Zugangsdaten deiner Anwendungen bei. Ergänze
für die Einstellungen Port `5005`, den Settings-Mount und das Passwort aus
dem Schnellstart. Erstelle den Dienst mit dem [Update-Befehl](#updates) neu.

**Paralleler Test**

Die Datei [compose.parallel.yml](compose.parallel.yml) baut den lokalen
Quellstand und verwendet eigene Einstellungen sowie die Host-Ports `5505`
und `5506`. Klone das Projekt und lege im Projektordner die Datei
`.env.umlautadaptarr-test` mit den folgenden Container-Variablen an.
Der Sonarr-Host muss aus dem Testcontainer erreichbar sein.

```sh
git clone --branch dev https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe.git
cd UmlautAdaptarr-Deluxe
```

```dotenv
Sonarr__0__Enabled=true
Sonarr__0__Host=http://sonarr:8989
Sonarr__0__ApiKey=dein-sonarr-api-key
Settings__SettingsAdminKey=dein-test-passwort
```

```sh
docker compose -f compose.parallel.yml up -d --build
```

| Prowlarr läuft … | Proxy für die Testinstanz |
| --- | --- |
| Direkt auf dem Docker-Host | `127.0.0.1:5506` |
| Im Netz der Testinstanz | `umlautadaptarr-test:5006` |
| Auf einem anderen Rechner | `UMLAUTADAPTARR_BIND_IP` auf die erreichbare Host-IP setzen und deren Port `5506` verwenden |

Wenn Sonarr und Prowlarr in einem anderen Docker-Netz laufen, verbinde den
Testdienst vor dem Start über ein externes Netzwerk wie oben beschrieben.
Alternativ kannst du einen laufenden Prowlarr-Container mit
`docker network connect umlautadaptarr-test_default <Prowlarr-Container>`
an das Standardnetz des Teststacks anbinden. Hinterlege die Netzzuordnung
für spätere Neuerstellungen auch in der Compose-Datei.

Lege in Prowlarr einen zweiten HTTP-Indexer-Proxy mit dem Tag
`umlautadaptarr-test` an. Wechsle zunächst bei einem Indexer vom bisherigen
Tag zum Test-Tag und prüfe eine Suche. Für den Rückwechsel setze den
ursprünglichen Tag wieder ein. Die Test-Einstellungen erreichst du unter
`http://127.0.0.1:5505/settings`.

</details>
## Prowlarr

1. Öffne **Einstellungen → Indexer** und erstelle einen **HTTP-Proxy**.
   Im gemeinsamen Docker-Netz verwende den Host `umlautadaptarr` und Port
   `5006`. Vergib den Tag `umlautadaptarr` und teste die Verbindung.
   Lass Benutzername und Passwort leer, solange du kein
   [Proxy-Passwort](#proxy-passwort) eingerichtet hast.
2. Gib jedem Indexer, den UAD bearbeiten soll, denselben Tag. Ändere bei
   diesen Indexern den Anfang der URL von `https://` auf `http://`.
   So erreicht die Anfrage den lokalen Proxy. UAD ruft den Indexer per HTTPS ab.
3. Teste die Indexer und starte eine Suche in Sonarr.

Wenn Prowlarr außerhalb des Docker-Netzes läuft, veröffentliche Port `5006`
auf einer für Prowlarr erreichbaren Host-Adresse. Für Prowlarr direkt auf dem
Docker-Host genügt `127.0.0.1:5006:5006`. Als Proxy-Host dient dann `127.0.0.1`.

### Proxy-Passwort

Standardmäßig akzeptiert UAD Proxy-Anfragen ohne Anmeldung. Jeder Client,
der Port `5006` erreicht, kann den Proxy dann nutzen. Wenn du den Zugriff
auf Clients mit Passwort beschränken möchtest, gehe so vor.

1. Ergänze in deiner `.env` ein eigenes Passwort, z. B.
   `UMLAUTADAPTARR_PROXY_KEY=dein-proxy-passwort`.
2. Der große Stack übergibt den Wert bereits an UAD. Im Minimal-Stack
   ergänze unter `environment` beim Dienst `umlautadaptarr` diese Zeile.

   ```yaml
   Settings__ApiKey: "${UMLAUTADAPTARR_PROXY_KEY}"
   ```

3. Erstelle den UAD-Container mit `docker compose up -d umlautadaptarr` neu.
   Beim großen Stack verwende `docker compose -f compose.full.yml up -d umlautadaptarr`.
4. Trage in Prowlarr beim HTTP-Proxy als Benutzernamen z. B. `uad` und als
   Passwort den Wert aus `UMLAUTADAPTARR_PROXY_KEY` ein. Teste die Verbindung.
   Ohne das richtige Passwort antwortet der Proxy mit HTTP 407.

<details>
<summary>Indexer direkt anbinden, ohne HTTP-Proxy</summary>

Für einen Indexer unter `https://indexer.example` lautet die API-URL im
gemeinsamen Docker-Netz `http://umlautadaptarr:5005/_/indexer.example`.
Der Unterstrich `_` ist der Platzhalter für die Suche ohne Proxy-Passwort.
Wenn du `Settings__ApiKey` gesetzt hast, ersetze `_` durch diesen UAD-Schlüssel.
Den API-Key des Indexers trägst du weiterhin im dafür vorgesehenen Feld ein.

</details>

## Einstellungen

Unter `/settings` siehst du die installierte Version, die Titelquellen,
Serienregeln, die Vorschau und die SABnzbd-Einrichtung. **Speichern** übernimmt
Änderungen für die nächste Suche.

<details>
<summary>Screenshot der Einstellungen mit Titelquellen und Regelkatalog</summary>

![Einstellungen mit aktivem Fallback, Jahresautomatik und dem Vorschlag für Ab ins Beet](docs/einstellungen.png)

</details>

- Unter **Titelquelle** siehst du die verwendeten Backends. Das primäre Backend liefert Titel zu TVDB-IDs. Trägst du
  eine eigene URL ein, hat sie Vorrang vor `Settings__TitleApiPrimaryHost`.
  Ein leeres Feld verwendet wieder den Compose-Wert oder den Standard.
- Mit **Fallback-Backend verwenden** fragt UAD bei fehlenden Titeln und
  Ausfällen die PCJones-API ab. Mit deaktiviertem Fallback entfallen auch die
  Namenssuche und die Abfrage fehlender Titel über dieses Backend.
- Für den **Zugang** lautet der Benutzername `admin`. Das Passwort kommt aus
  `Settings__SettingsAdminKey`. Nur wenn dieser Wert fehlt, verwendet UAD
  ersatzweise `Settings__ApiKey`. Sind beide leer, sind die Einstellungen
  und die Status-API deaktiviert.

[Eigene Titel-API betreiben](docs/development.md#eigene-titel-api-betreiben)

## Serienregeln

UAD prüft zuerst deine eigenen Regeln und dann die aktiven Vorschläge aus
dem [Regelkatalog](docs/bundled-release-rules.md). Du kannst Vorschläge
einzeln oder gemeinsam abschalten. Die Auswahl bleibt bei Updates erhalten.
Vorschau, Indexer-Suche und SABnzbd verwenden dieselbe Regelliste.

### Eine Zuordnung prüfen

1. Öffne **Serienregeln → Voreingestellte Vorschläge** und wähle bei
   **Ab ins Beet! Die Garten-Soap** die Option **In Vorschau übernehmen**.
2. Klicke auf **Indexer-Suche prüfen** und **Umbenennung prüfen**.
   Die Vorschau verwendet den aktuellen Entwurf, ohne zu speichern oder
   einen Indexer abzufragen.

| Schritt | Ergebnis |
| --- | --- |
| Sonarr sucht | TVDB `161441`, Staffel `22`, Folge `10` |
| Zusätzlicher Suchtext | `Ab ins Beet Die Garten Soap S2026E10` |
| Release | `Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10.German.1080p` |
| Titel für Sonarr | `Ab.ins.Beet.Die.Garten-Soap.S22E10.German.1080p` |

<details>
<summary>Screenshot der Vorschau mit beiden Ergebnissen</summary>

![Die Vorschau übersetzt Sonarr-Staffel 22 in die Jahresstaffel 2026 und den Release zurück in S22E10](docs/vorschau.png)

</details>

Die Zuordnung beginnt bei `S2005 → S01` und läuft pro Jahr eine Staffel weiter.
Auf `S2025 → S21` und `S2026 → S22` folgt automatisch `S2027 → S23`.
UAD fragt die Jahresstaffel zunächst strukturiert ab. Bleibt ein passender
Treffer aus, nutzt es den Suchtext aus der Vorschau. Sprache, Auflösung und
Releasegruppe bleiben beim Umbenennen erhalten.
[TVDB-Staffelliste](https://thetvdb.com/series/off-to-bed-the-garden-soap)

### Eigene Regeln

Wähle **Neue Regel** und fülle für eine fortlaufende Zuordnung die Felder
wie im Beispiel aus. Die Staffelpaare stehen jeweils in einer eigenen Zeile.
Mit `100 = 3` und `101 = 4` wird aus `Andere.Serie.S102E07` automatisch
`Andere.Serie.S05E07`.

<details>
<summary>Screenshot einer eigenen Staffelregel</summary>

![Eigene Regel für Andere Serie mit den Staffelpaaren 100 = 3 und 101 = 4](docs/serienregeln.png)

</details>

- **Release-Muster** und **Sonarr-Muster** ersetzen den passenden Anfang des
  Namens. `{episode}` übernimmt die Folgennummer. Für `{season}` brauchst du
  mindestens zwei verschiedene Ausgangsstaffeln mit demselben Abstand zur
  Zielstaffel. Die Zuordnung gilt ab der kleinsten Ausgangsstaffel.
- **Suchname** aktiviert die zusätzliche Indexer-Suche für fortlaufende
  Regeln. Mit der optionalen **TVDB-ID** erkennt UAD die Serie auch anhand
  ihrer ID. **Höchste Folgennummer** begrenzt den Bereich auf Folgen bis
  zum angegebenen Wert.
- Die erste passende Regel gewinnt. Setze Einzelausnahmen vor die allgemeine
  Regel. Bei überlappenden Staffelnummern hilft ein eindeutiger Zusatz im
  Release-Muster, bereits korrigierte Namen zu erkennen.

<details>
<summary>JSON-Beispiel und Import einer vorhandenen Regeldatei</summary>

**JSON exportieren** lädt deine eigenen Regeln einschließlich ungespeicherter
Änderungen als `eigene-regeln.json` herunter. **JSON importieren** ersetzt
den Entwurf. Prüfe ihn in der Vorschau und klicke auf **Speichern**.
Ein leeres Array `[]` entfernt alle eigenen Regeln. Die Vorschläge steuerst
du über ihre eigenen Schalter.

```json
[
  {
    "from": "Andere.Serie.S03E08",
    "to": "Andere.Serie.S02E10"
  },
  {
    "from": "Andere.Serie.S{season}E{episode}",
    "to": "Andere.Serie.S{season}E{episode}",
    "searchTitle": "Andere Serie",
    "seasonAnchors": [
      { "from": 100, "to": 3 },
      { "from": 101, "to": 4 }
    ]
  }
]
```

Die [mitgelieferte Datei](UmlautAdaptarr/release-renames.json) dient als
Ausgangspunkt für ältere Installationen. Eine vorhandene Datei kannst du
im parallelen Teststack über `RELEASE_RENAME_RULES_FILE` einbinden. Sobald
`settings.json` existiert, haben die dort gespeicherten Regeln Vorrang.
Importiere Änderungen dann über die Einstellungsseite.

```sh
RELEASE_RENAME_RULES_FILE=/pfad/release-renames.json docker compose -f compose.parallel.yml up -d --build --force-recreate
```

</details>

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

## SABnzbd

Im [maximalen Ausbau-Stack](#maximaler-ausbau-stack) sind beide Mounts und
`Settings__SabnzbdScriptsDirectory` schon gesetzt. Beim Minimal-Stack ergänze
die folgenden Einträge in deinen bestehenden Diensten. Verwende einen
vorhandenen Scripts-Ordner auf beiden Seiten.

```yaml
services:
  umlautadaptarr:
    volumes:
      - ./umlautadaptarr-settings:/app/settings-data
      - "/srv/sabnzbd/scripts:/app/sabnzbd-scripts"
    environment:
      Settings__SabnzbdScriptsDirectory: /app/sabnzbd-scripts
  sabnzbd:
    volumes:
      - "/srv/sabnzbd/scripts:/scripts:ro"
```

Übernimm den Settings-Mount aus dem Minimal-Stack nur einmal. Falls du
`environment` als Liste führst, ergänze dort
`- Settings__SabnzbdScriptsDirectory=/app/sabnzbd-scripts`.

Nach einer Änderung am Minimal-Stack prüfe die Konfiguration mit
`docker compose config -q` und starte beide Dienste mit
`docker compose up -d umlautadaptarr sabnzbd`. Trage in SABnzbd
unter **Folders → Scripts Folder** den Pfad `/scripts` ein und wähle für
die Sonarr-Kategorie das Skript `sabnzbd-release-rename.py`.

UAD schreibt beim Start das Skript und die wirksamen Regeln in den gemeinsamen Ordner.
Nach dem Speichern aktualisiert es `release-renames.json` innerhalb von etwa
zehn Sekunden. Die Datei enthält eigene Regeln und aktive Vorschläge.
SABnzbd liest sie bei jedem Job neu. Ein neues Image kann beim Start auch
das Skript aktualisieren.

Für die Jahresautomatik legt UAD beim Treffer eine Zuordnung unter
`year-matches` im selben Scripts-Ordner ab. Das Skript sucht sie anhand
des korrigierten Job- oder NZB-Namens. Es ergänzt das Jahr nur bei einer
Datei mit passendem Serientitel, Staffel und Folge. Andere Folgen bleiben
unverändert. Neue Zuordnungen gelten für 30 Tage. Der Schalter wird
zusammen mit den Regeln synchronisiert.

<details>
<summary>Screenshot der SABnzbd-Einstellungen und manueller Download</summary>

![SABnzbd-Einstellungen mit dem Exportpfad und den Downloads für Regeln und Skript](docs/sabnzbd.png)

Ohne gemeinsamen Ordner kannst du feste Regeln manuell nutzen. Für die
Jahresautomatik pro Download braucht SABnzbd den gemeinsamen Ordner.

1. Lade unter **SABnzbd → Manuelle Einrichtung und Downloads** die
   gespeicherten Regeln und das Skript herunter. Lege beide Dateien
   nebeneinander im **Scripts Folder** ab. Aktualisiere die Regeldatei
   nach Änderungen erneut.
2. Python 3 muss in SABnzbd verfügbar sein. Mache das Skript unter Linux
   mit `chmod +x sabnzbd-release-rename.py` ausführbar. Ersetze bei
   älteren Installationen `sabnzbd-ab-ins-beet.py` durch das neue Skript.
3. Wähle das Skript für die Sonarr-Kategorie. Falls bereits ein Skript läuft,
   rufe darin nach dem Entpacken `python3 /pfad/zum/sabnzbd-release-rename.py` auf.
4. Prüfe das Skriptprotokoll in der SABnzbd-History. Wenn Sonarr bei `TBA`
   auf den Episodentitel wartet, prüfe **Media Management → Importing →
   Episode Title Required**.

Für eine bereits entpackte Datei zeigt der erste Befehl eine Vorschau. Der
zweite benennt die Datei um. Anschließend kannst du Sonarrs **Manual Import**
verwenden.

```sh
python3 sabnzbd-release-rename.py "/pfad/zur/originalen.mkv"
python3 sabnzbd-release-rename.py --apply "/pfad/zur/originalen.mkv"
```

</details>

## Homepage

`GET /api/v1/status` liefert die laufende Version und zwei Zähler für
die letzten 24 Stunden. Die API verwendet
HTTP Basic mit dem Benutzer `admin` und dem Passwort aus `Settings__SettingsAdminKey`.
Ist dieses leer, gilt `Settings__ApiKey`. Ohne Schlüssel antwortet die API mit
HTTP 404, bei fehlenden oder falschen Zugangsdaten mit HTTP 401.

```json
{"version":"0.10.4","corrections24h":42,"errors24h":2}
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

Am Docker-Host kannst du den Endpunkt direkt prüfen. `curl` fragt nach dem
Settings-Passwort.

```sh
curl -fsS --user admin http://127.0.0.1:5005/api/v1/status
```

### Widget einrichten

Der große Stack setzt `HOMEPAGE_VAR_UAD_PASSWORD` automatisch. Bei einer
eigenen Homepage-Installation setze die Variable auf das Settings-Passwort.
Homepage ruft die API serverseitig ab. Passe in der `services.yaml` die beiden
Adressen an. `href` muss im Browser erreichbar sein, `widget.url` im Homepage-Container.
Ein Klick auf den Dienst öffnet die Settings-Seite.
Homepage lädt das Logo über `icon` direkt vom Branch `master`. Für eine lokale Kopie
lege `logo.png` im Homepage-Container unter `/app/public/icons/umlautadaptarr.png`
ab und verwende `icon: /icons/umlautadaptarr.png`.

```yaml
- Medien:
    - UmlautAdaptarr Deluxe:
        icon: https://raw.githubusercontent.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/master/UmlautAdaptarr/SettingsUi/logo.png
        href: http://127.0.0.1:5005/settings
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

## Updates

| Docker-Image | Kanal |
| --- | --- |
| `ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:latest` | Stabil |
| `ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:dev` | Neue Funktionen testen |

Der Standard ist `UAD_TAG=latest`. Zum Testen neuer Funktionen kannst du in
der `.env` auf `UAD_TAG=dev` wechseln. Für eine feste Version trage die
Versionsnummer ein, etwa `UAD_TAG=0.10.4`.
Die Einstellungsseite zeigt die installierte Version und prüft beim Öffnen,
ob für deinen Kanal ein neueres Release vorliegt. Der Hinweis führt direkt
zur Release-Seite. Für ein Update mit Compose genügt

```sh
docker compose up -d --no-deps --pull always umlautadaptarr
```

Beim großen Stack ergänze hinter `docker compose` jeweils `-f compose.full.yml`.
Behalte beim Containerwechsel denselben Ordner unter `/app/settings-data`.
Dort liegen die gespeicherten Regeln, Deaktivierungen und Backend-Einstellungen.

<details>
<summary>Images veröffentlichen und Releases erstellen</summary>

Unter **Actions → Publish container → Run workflow** wählst du Branch und
Aktion. Der Git-Tag beginnt mit `v`, der Docker-Tag enthält nur die Version.

| Branch | Aktion | Ergebnis |
| --- | --- | --- |
| `dev` | `fix` | Nächster Patch, z. B. `0.10.4-dev → 0.10.5-dev`. Auf Patch 24 folgt die nächste Reihe. |
| `dev` | `minor` | Nächste Reihe, z. B. `0.11.0-dev` |
| `master` | `stable` | Letzten getesteten Dev-Stand ohne `-dev` veröffentlichen |
| Beliebig | `rebuild` | Vorhandenen Git-Tag neu bauen, auch ältere `-jobbe`-Tags |

Für eine stabile Freigabe übernimmst du den getesteten Commit per Fast-Forward
auf `master`. Der Workflow prüft, ob der Commit exakt dem jüngsten Dev-Tag
entspricht. Nach `0.10.4-dev` wird so `0.10.4` stabil.

</details>

## Mitmachen

Eine neue Serienregel kannst du direkt aus dem Editor vorschlagen. Exportiere
deine Regeln und kopiere **nur die betreffende Regel** in das Feld
**Proposed rule (JSON)**. Ergänze die TVDB-ID, ein Beispiel mit dem erwarteten
Ergebnis und ein ähnliches Beispiel, bei dem die Regel nicht greifen soll.

[Regel vorschlagen](https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues/new?template=release-rule.yml) ·
[Fehler melden oder Hilfe suchen](https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues) ·
[Dev-Image](docs/development.md#dev-image-testen) ·
[Regressionstests](#regressionstests)

### Regressionstests

```sh
dotnet run --project tests/FeedRegression
dotnet run --project tests/FeedRegression -c Release -- --check-sabnzbd
```

Der zweite Aufruf prüft zusätzlich das SABnzbd-Skript mit Python 3.

## Herkunft und Lizenz

UmlautAdaptarr Deluxe wird von JobbeDeluxe entwickelt und basiert auf
[UmlautAdaptarr von PCJones](https://github.com/PCJones/UmlautAdaptarr).
Das Originalprojekt weist derzeit keine Projektlizenz aus. Für UmlautAdaptarr
Deluxe ist daher noch keine gemeinsame Lizenz festgelegt. Lizenzhinweise einzelner Bestandteile
gelten für die jeweils genannten Dateien.

Metadatenquellen des Originalprojekts sind [TheTVDB](https://thetvdb.com/)
und [TMDb](https://www.themoviedb.org/).

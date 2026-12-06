# UmlautAdaptarr parallel betreiben

Auf dem Docker-Host ausführen:

```sh
git clone --branch fix/issue-92 https://github.com/JobbeDeluxe/UmlautAdaptarr.git UmlautAdaptarr-Fork
cd UmlautAdaptarr-Fork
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

## „Ab ins Beet“ mit SABnzbd

Der Fork korrigiert im Suchergebnis den bestätigten GLOTZE-Release
`Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10.…-GLOTZE` auf
`Ab.ins.Beet.Die.Garten-Soap.S22E10.…-GLOTZE`. Staffel und Folge entsprechen
der [TVDB-Aired-Order](https://thetvdb.com/series/off-to-bed-the-garden-soap/episodes/11733043).
Die Anpassung greift, wenn der Indexer diesen Release im Feed liefert.

Damit auch die entpackte MKV vor dem Import den korrigierten Namen erhält:

1. Kopiere `scripts/sabnzbd-ab-ins-beet.py` in den in SABnzbd unter **Folders →
   Scripts Folder** eingestellten Ordner. Python 3 muss in der Umgebung von SABnzbd
   verfügbar sein. Unter Linux mache die Datei mit `chmod +x sabnzbd-ab-ins-beet.py`
   ausführbar.
2. Wähle das Skript beim Download oder als Post-Processing-Skript für die
   Sonarr-Kategorie. Falls die Kategorie bereits ein Skript verwendet, rufe
   `python3 /pfad/zum/sabnzbd-ab-ins-beet.py` darin nach dem Entpacken auf.
3. Prüfe bei diesem Job das Skriptprotokoll in der SABnzbd-History. Wenn Sonarr mit
   `TBA` auf den Episodentitel wartet, prüfe zusätzlich **Media Management →
   Importing → Episode Title Required**.

Für eine bereits entpackte Datei lässt sich das Skript auch einzeln aufrufen.
Der erste Befehl zeigt eine Vorschau, der zweite benennt die Datei tatsächlich um.

```sh
python3 sabnzbd-ab-ins-beet.py "/pfad/zur/originalen.mkv"
python3 sabnzbd-ab-ins-beet.py --apply "/pfad/zur/originalen.mkv"
```

Anschließend kannst du die Folge bei Bedarf über Sonarrs **Manual Import** der
Staffel 22, Folge 10 zuordnen. Weitere Folgen und Releases brauchen jeweils eine
bestätigte Zuordnung, bevor sie automatisch umbenannt werden.

## Regressionstests

```sh
dotnet run --project tests/FeedRegression
```

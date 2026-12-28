# Entwicklung und optionale Titel-API

## Dev-Image testen

Das Image `ghcr.io/jobbedeluxe/umlautadaptarr-deluxe:dev` enthält den Entwicklungsstand.
Trage den gewünschten Tag in den bestehenden Compose-Dienst ein und aktualisiere
UmlautAdaptarr.

```sh
docker compose up -d --no-deps --pull always umlautadaptarr
```

Zum Rückwechsel nutze den Tag `latest`.

## Eigene Titel-API betreiben

Standard für TVDB-ID-Abfragen ist `https://umlautadaptarr.unlimited8.de/api/v1`.
Bei fehlenden Titeln und Ausfällen greift UAD auf die PCJones-API zurück,
solange **Fallback-Backend verwenden** unter **Titelquelle** aktiv ist.
Für ein eigenes Backend im selben Docker-Netz lässt sich die Basis-URL setzen.

```yaml
environment:
  - Settings__TitleApiPrimaryHost=http://umlautadaptarr-backend:8080/api/v1
```

Eine gespeicherte URL aus der Settings-Seite hat Vorrang vor Compose. Ein
leeres URL-Feld verwendet wieder die Compose-Einstellung oder den Standard.
Der TheTVDB-Key bleibt im Backend. Im Log zeigt
`Primary title backend provided … TV titles` die Zahl der übernommenen Titel.

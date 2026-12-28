# Mitgelieferte Vorschläge

Der Katalog liegt in `UmlautAdaptarr/bundled-release-rules.json`. Seine Version
wird bei Änderungen erhöht, veröffentlichte Regel-IDs bleiben stabil. Neue
Vorschläge sind standardmäßig aktiv. In den Einstellungen unter
**Serienregeln → Voreingestellte Vorschläge** lässt sich der eingeklappte
Bereich öffnen; die Anzahl steht rechts im Titel des Bereichs.

Eigene Regeln stehen in der wirksamen Liste zuerst. Danach folgen aktive
Vorschläge. Sowohl die Vorschau und der Indexer-Adapter als auch der
SABnzbd-Export verwenden dieselbe Reihenfolge und dieselben Schalter. Die
herunterladbare Datei enthält die *wirksamen* Regeln, nicht den Katalog oder
die Opt-outs. Eine deaktivierte mitgelieferte Regel entfernt keine
selbst angelegte Regel, auch wenn sie dasselbe Muster benutzt.

Die Schalter werden über **Speichern** im beständigen Settings-Volume
gesichert. Einzelne Abschaltungen sind anhand stabiler IDs in
`disabledBundledRuleIds` gespeichert. Auch gerade unbekannte IDs bleiben
erhalten. `bundledRulesEnabled: false` schaltet den ganzen Katalog aus,
einschließlich neuer Vorschläge, bis er ausdrücklich wieder aktiviert wird.
Eine ältere API-Anwendung, die beide Felder nicht mitsendet, ändert die
vorhandenen Einstellungen nicht.

Beim Einlesen älterer Einstellungen gehört die unveränderte frühere Ab-ins-Beet-Standardregel
zum Katalog statt zur Benutzerliste. Abgewandelte Versionen bleiben als
eigene Regeln erhalten. Eine zuvor nicht vorhandene Regel lässt sich nicht
zuverlässig von einem individuellen Regelset unterscheiden; für den neuen
Katalog gelten die neuen expliziten Schalter.

## Katalogänderungen

**Version 2**

Die feste Regel für *Human Target (2010)* entfällt. Die
[Jahresautomatik](../README.md#fehlende-jahreszahl-automatisch-ergänzen)
übernimmt das Jahr aus dem Sonarr-Titel. Eigene Regeln bleiben erhalten.
Die Staffelzuordnung für *Ab ins Beet!* gilt weiterhin.

**Version 1**

- TVDB 161441, *Ab ins Beet! Die Garten-Soap*: die bestehende Zuordnung
  S2025 → S21, S2026 → S22 und fortlaufend wird ohne doppelte Anwendung als
  Vorschlag geführt.
- TVDB 94801, *Human Target (2010)*: Namen im Muster
  `Human.Target.S02E01` bis `Human.Target.S02E13` erhalten das Jahr
  `(2010)`. Andere Staffeln, Mehrfolgen-Releases, unpassende Folgennummern
  und Namen mit bereits vorhandenem Jahr bleiben unangetastet. Der Adapter
  überspringt die Regel bei einer widersprechenden TVDB-ID. SABnzbd erhält
  keinen TVDB-Kontext; dort bildet das bewusst eng gefasste Dateinamensmuster
  die Grenze.
- *Zwei Weihnachtsmänner* wird noch nicht als Vorschlag ausgeliefert:
  Die rückwärtige Indexer-Suche für Teil1/Teil2 hängt von
  [Issue #2](https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/issues/2) ab.

Weitere Beispiele über die Vorlage **Reusable release rule** melden;
keine Zugangsdaten oder Downloadlinks anhängen. Vor Aufnahme immer ein
passendes und ein ähnlich benanntes, unpassendes Beispiel prüfen.

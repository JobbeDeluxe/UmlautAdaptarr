"use strict";

const byId = id => document.getElementById(id);
let rules = [];
let selected = -1;
let disabledBundledRules = new Set();

function showBundledRules(catalog) {
  const entries = catalog?.rules ?? [];
  byId("bundled-count").textContent = String(entries.length);
  byId("bundled-list").replaceChildren(...entries.map(entry => {
    const row = document.createElement("li");
    const label = document.createElement("label");
    label.className = "check-option";
    const toggle = document.createElement("input");
    toggle.type = "checkbox";
    toggle.checked = !disabledBundledRules.has(entry.id);
    toggle.addEventListener("change", () => {
      if (toggle.checked) disabledBundledRules.delete(entry.id);
      else disabledBundledRules.add(entry.id);
    });
    label.append(toggle, entry.name);
    const description = document.createElement("small");
    description.textContent = "TVDB " + entry.rule.tvdbId + " · " + entry.rule.from + " → " + entry.rule.to;
    const example = document.createElement("button");
    example.type = "button";
    example.textContent = "In Vorschau übernehmen";
    example.addEventListener("click", () => {
      showPreviewExample(entry.rule);
      byId("preview-release").focus();
    });
    row.append(label, description, example);
    return row;
  }));
}


function message(text, state = "info") {
  const status = byId("status");
  status.textContent = state === "error" ? "Fehler – " + text : text;
  status.dataset.state = state;
  status.dataset.error = String(state === "error");
}

async function request(path, method = "GET", data = null) {
  const options = { method };
  if (data !== null) {
    options.headers = { "Content-Type": "application/json", "X-UmlautAdaptarr-Settings": "1" };
    options.body = JSON.stringify(data);
  }
  let response;
  try {
    response = await fetch(path, options);
  } catch {
    throw new Error("UmlautAdaptarr ist nicht erreichbar. Prüfe die Verbindung und versuche es erneut.");
  }
  const payload = await response.json().catch(() => null);
  if (!response.ok) {
    if (response.status === 401) throw new Error("Bitte lade die Seite neu und melde dich erneut an.");
    if (response.status === 413) throw new Error("Die Einstellungen sind zu groß. Entferne einige Regeln und versuche es erneut.");
    throw new Error(payload?.error || payload?.detail || "Der Server hat die Anfrage abgelehnt (HTTP " + response.status + ").");
  }
  return payload;
}

async function checkUpdates() {
  const status = byId("update-status");
  status.textContent = "Suche nach Updates …";
  try {
    const update = await request("/settings/update");
    if (update?.available) {
      const link = byId("update-link");
      link.href = "https://github.com/JobbeDeluxe/UmlautAdaptarr-Deluxe/releases/tag/v" + encodeURIComponent(update.latest);
      link.textContent = "Update auf " + update.latest + " verfügbar";
      link.hidden = false;
      status.textContent = "";
      return;
    }
    status.textContent = update ? "Aktuell" : "Update-Prüfung nicht verfügbar";
  } catch {
    status.textContent = "Update-Prüfung nicht verfügbar";
  }
}

function collectRule() {
  if (selected < 0) return;

  const rule = { ...rules[selected], from: byId("from").value.trim(), to: byId("to").value.trim() };
  for (const [field, key] of [["search-title", "searchTitle"], ["tvdb-id", "tvdbId"]]) {
    const value = byId(field).value.trim();
    if (value) rule[key] = value;
    else delete rule[key];
  }
  const rows = byId("anchors").value.split(/\r?\n/).map(line => line.trim()).filter(Boolean);
  if (rows.length) {
    rule.seasonAnchors = rows.map(line => {
      const match = /^([0-9]{1,4})\s*=\s*([0-9]{1,4})$/.exec(line);
      if (!match) throw new Error("Staffelpaare bitte als «2025 = 21» eingeben, eins pro Zeile.");
      return { from: Number(match[1]), to: Number(match[2]) };
    });
  } else {
    delete rule.seasonAnchors;
  }
  const maxEpisode = byId("max-episode");
  if (maxEpisode.validity.badInput || !maxEpisode.checkValidity()) {
    throw new Error("Die höchste Folgennummer muss zwischen 1 und 999 liegen.");
  }
  if (maxEpisode.value) rule.maxEpisode = maxEpisode.valueAsNumber;
  else delete rule.maxEpisode;
  rules[selected] = rule;
}

function showRule(index, resetPreview = true) {
  selected = index;
  const picker = byId("rule-picker");
  picker.replaceChildren(...rules.map((rule, position) =>
    new Option(rule?.searchTitle || rule?.from || "Neue Regel", position)));
  if (selected >= 0) picker.value = selected;
  else picker.append(new Option("Keine Regeln", ""));

  const rule = rules[selected] || {};
  byId("rule-fields").disabled = selected < 0;
  byId("remove-rule").disabled = selected < 0;
  byId("export-button").disabled = rules.length === 0;
  byId("from").value = rule.from ?? "";
  byId("to").value = rule.to ?? "";
  byId("search-title").value = rule.searchTitle ?? "";
  byId("tvdb-id").value = rule.tvdbId ?? "";
  byId("anchors").value = Array.isArray(rule.seasonAnchors)
    ? rule.seasonAnchors.filter(Boolean).map(anchor => anchor.from + " = " + anchor.to).join("\n")
    : "";
  byId("max-episode").value = rule.maxEpisode ?? "";
  byId("load-example").disabled = selected < 0;
  if (resetPreview) showPreviewExample(rule);
}

function showPreviewExample(rule) {
  const anchor = (Array.isArray(rule.seasonAnchors) ? rule.seasonAnchors : [])
    .filter(pair => Number.isInteger(pair?.from) && Number.isInteger(pair.to))
    .reduce((newest, pair) => newest === null || pair.from > newest.from ? pair : newest, null);
  const episode = Math.min(10, Math.max(1, Number(rule.maxEpisode) || 10));
  const hasEpisode = typeof rule.from === "string" && rule.from.includes("{episode}");
  byId("preview-title").value = rule.searchTitle ?? "";
  byId("preview-id").value = rule.tvdbId ?? "";
  byId("preview-season").value = anchor?.to ?? "";
  byId("preview-episode").value = anchor && hasEpisode ? episode : "";
  let release = typeof rule.from === "string" ? rule.from : "";
  if (anchor) release = release.replace("{season}", String(anchor.from).padStart(2, "0"));
  if (hasEpisode) release = release.replace("{episode}", String(episode).padStart(2, "0")) + ".German.1080p";
  byId("preview-release").value = release.includes("{season}") ? "" : release;
  previewOutput("search-result", "Hier erscheint der Suchtext.");
  previewOutput("release-result", "Hier erscheint der Titel für Sonarr.");
}

function previewOutput(id, text, isError = false) {
  const output = byId(id);
  output.textContent = isError ? "Fehler – " + text : text;
  output.dataset.error = String(isError);
}

function draft() {
  collectRule();
  return {
    primaryTitleApiHost: byId("backend").value.trim(),
    fallbackEnabled: byId("fallback-enabled").checked,
    yearMatchingEnabled: byId("year-matching-enabled").checked,
    rules,
    bundledRulesEnabled: byId("bundled-enabled").checked,
    disabledBundledRuleIds: [...disabledBundledRules].sort()
  };
}

function numberOrNull(id) {
  const input = byId(id);
  if (input.validity.badInput || !input.checkValidity()) {
    throw new Error("Bitte gib gültige Staffel- und Folgennummern für die Vorschau ein.");
  }
  return input.value ? input.valueAsNumber : null;
}

byId("rule-picker").addEventListener("change", event => {
  try {
    const next = Number(event.target.value);
    collectRule();
    showRule(next);
  } catch (error) {
    event.target.value = selected;
    message(error.message, "error");
  }
});

byId("add-rule").addEventListener("click", () => {
  try {
    collectRule();
    rules.push({ from: "", to: "" });
    showRule(rules.length - 1);
    markUnsaved();
    byId("from").focus();
  } catch (error) {
    message(error.message, "error");
  }
});

byId("remove-rule").addEventListener("click", () => {
  if (selected < 0) return;
  rules.splice(selected, 1);
  showRule(Math.min(selected, rules.length - 1));
  message("Regel aus dem Entwurf entfernt. Speichere, um die Änderung zu übernehmen.");
});

byId("import-button").addEventListener("click", () => byId("import-rules").click());
byId("export-button").addEventListener("click", () => {
  try {
    collectRule();
    const json = new Blob([JSON.stringify(rules, null, 2)], { type: "application/json" });
    const link = document.createElement("a");
    link.href = URL.createObjectURL(json);
    link.download = "eigene-regeln.json";
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
    message("Eigene Regeln aus dem aktuellen Entwurf exportiert.");
  } catch (error) {
    message(error.message, "error");
  }
});

byId("import-rules").addEventListener("change", async event => {
  const file = event.target.files[0];
  if (!file) return;
  try {
    if (file.size > 200 * 1024) throw new Error("Die JSON-Datei darf höchstens 200 KB groß sein.");
    const imported = JSON.parse((await file.text()).replace(/^\uFEFF/, ""));
    if (!Array.isArray(imported) || imported.some(rule => !rule || Array.isArray(rule) || typeof rule !== "object")) {
      throw new Error("Die Datei muss ein JSON-Array mit Regelobjekten enthalten.");
    }
    rules = imported;
    showRule(rules.length ? 0 : -1);
    message("Regeln importiert. Speichere, um sie zu übernehmen.");
  } catch (error) {
    message(error instanceof SyntaxError ? "Die Datei enthält kein gültiges JSON." : error.message, "error");
  } finally {
    event.target.value = "";
  }
});

byId("load-example").addEventListener("click", () => {
  try {
    collectRule();
    showPreviewExample(rules[selected]);
  } catch (error) {
    message(error.message, "error");
  }
});

function bindPreview(buttonId, outputId, resultKey, readInputs, noMatch) {
  byId(buttonId).addEventListener("click", async event => {
    event.target.disabled = true;
    previewOutput(outputId, "Vorschau wird berechnet …");
    try {
      const inputs = readInputs();
      const result = await request("/settings/preview", "POST", { settings: draft(), ...inputs });
      previewOutput(outputId, result[resultKey] ?? noMatch);
    } catch (error) {
      previewOutput(outputId, error.message, true);
    } finally {
      event.target.disabled = false;
    }
  });
}

bindPreview("preview-search", "search-result", "search", () => {
  const searchTitle = byId("preview-title").value.trim();
  const tvdbId = byId("preview-id").value.trim();
  if (!searchTitle && !tvdbId) throw new Error("Gib einen Seriennamen oder eine TVDB-ID ein.");
  if (tvdbId && !/^[1-9]\d*$/.test(tvdbId)) throw new Error("Gib eine gültige TVDB-ID ein.");
  const season = numberOrNull("preview-season");
  if (season === null) throw new Error("Gib die Staffelnummer aus Sonarr ein.");
  return { searchTitle, tvdbId, season, episode: numberOrNull("preview-episode") };
}, "Keine abweichende Indexer-Suche. Prüfe Suchnamen oder TVDB-ID und die Staffelpaare der Regel.");

bindPreview("preview-rename", "release-result", "release", () => {
  const releaseTitle = byId("preview-release").value.trim();
  if (!releaseTitle) throw new Error("Gib einen Release-Titel oder Dateinamen ein.");
  const tvdbId = byId("preview-id").value.trim();
  if (tvdbId && !/^[1-9]\d*$/.test(tvdbId)) throw new Error("Gib eine gültige TVDB-ID ein.");
  return { releaseTitle, tvdbId };
}, "Keine passende Umbenennung. Vergleiche den Beginn des Dateinamens und seine Staffel mit dem Release-Muster.");

function markUnsaved() {
  message("Ungespeicherte Änderungen");
}

for (const section of ["titelquelle", "serienregeln"]) {
  byId(section).addEventListener("input", event => {
    if (event.target.id !== "rule-picker" && event.target.id !== "import-rules") markUnsaved();
  });
}

byId("save").addEventListener("click", async event => {
  const button = event.currentTarget;
  button.disabled = true;
  button.textContent = "Speichert …";
  byId("editor").inert = true;
  message("Einstellungen werden gespeichert …");
  try {
    const result = await request("/settings/api", "PUT", draft());
    if (!result || !("effectivePrimaryHost" in result)) {
      throw new Error("Der Server hat das Speichern nicht bestätigt.");
    }
    byId("effective-backend").textContent = result.effectivePrimaryHost || "Nicht konfiguriert";
    showRule(selected, false);
    message("✓ Gespeichert um " + new Date().toLocaleTimeString("de-DE"), "saved");
  } catch (error) {
    message("Speichern fehlgeschlagen. " + error.message, "error");
  } finally {
    byId("editor").inert = false;
    button.textContent = "Speichern";
    button.disabled = false;
  }
});

request("/settings/api").then(result => {
  byId("version").textContent = result.version;
  checkUpdates();
  byId("backend").value = result.settings.primaryTitleApiHost ?? "";
  byId("backend").placeholder = result.configuredPrimaryHost ?? "";
  byId("effective-backend").textContent = result.effectivePrimaryHost || "Nicht konfiguriert";
  byId("fallback-enabled").checked = result.settings.fallbackEnabled !== false;
  byId("year-matching-enabled").checked = result.settings.yearMatchingEnabled !== false;
  byId("fallback-host").textContent = result.fallbackHost || "Nicht konfiguriert";
  byId("sabnzbd-info").textContent = result.sabnzbdAutoExport
    ? "Der Export ist für " + result.sabnzbdScriptsDirectory + " konfiguriert. Gespeicherte Regeln erscheinen dort innerhalb von etwa zehn Sekunden."
    : "Der automatische Export ist noch nicht eingerichtet.";
  rules = result.settings.rules;
  byId("bundled-enabled").checked = result.settings.bundledRulesEnabled !== false;
  disabledBundledRules = new Set(result.settings.disabledBundledRuleIds ?? []);
  showBundledRules(result.bundledRuleCatalog);
  showRule(rules.length ? 0 : -1);
  byId("editor").hidden = false;
  byId("save").disabled = false;
  message("");
}).catch(error => message("Einstellungen konnten nicht geladen werden – " + error.message, "error"));

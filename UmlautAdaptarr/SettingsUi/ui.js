"use strict";

const byId = id => document.getElementById(id);
let rules = [];
let selected = -1;

function message(text, isError = false) {
  const status = byId("status");
  status.textContent = text;
  status.dataset.error = String(isError);
}

async function request(path, method = "GET", data = null) {
  const options = { method };
  if (data !== null) {
    options.headers = { "Content-Type": "application/json", "X-UmlautAdaptarr-Settings": "1" };
    options.body = JSON.stringify(data);
  }
  const response = await fetch(path, options);
  const payload = await response.json().catch(() => null);
  if (!response.ok) {
    throw new Error(payload?.error || payload?.detail || "Anfrage fehlgeschlagen (HTTP " + response.status + ").");
  }
  return payload;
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

function showRule(index) {
  selected = index;
  const picker = byId("rule-picker");
  picker.replaceChildren(...rules.map((rule, position) =>
    new Option(rule?.searchTitle || rule?.from || "Neue Regel", position)));
  if (selected >= 0) picker.value = selected;
  else picker.append(new Option("Keine Regeln", ""));

  const rule = rules[selected] || {};
  byId("rule-fields").disabled = selected < 0;
  byId("remove-rule").disabled = selected < 0;
  byId("from").value = rule.from ?? "";
  byId("to").value = rule.to ?? "";
  byId("search-title").value = rule.searchTitle ?? "";
  byId("tvdb-id").value = rule.tvdbId ?? "";
  byId("anchors").value = Array.isArray(rule.seasonAnchors)
    ? rule.seasonAnchors.filter(Boolean).map(anchor => anchor.from + " = " + anchor.to).join("\n")
    : "";
  byId("max-episode").value = rule.maxEpisode ?? "";
}

function draft() {
  collectRule();
  return { primaryTitleApiHost: byId("backend").value.trim(), rules };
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
    message(error.message, true);
  }
});

byId("add-rule").addEventListener("click", () => {
  try {
    collectRule();
    rules.push({ from: "", to: "" });
    showRule(rules.length - 1);
    byId("from").focus();
  } catch (error) {
    message(error.message, true);
  }
});

byId("remove-rule").addEventListener("click", () => {
  if (selected < 0) return;
  rules.splice(selected, 1);
  showRule(Math.min(selected, rules.length - 1));
  message("Regel aus dem Entwurf entfernt. Speichere, um die Änderung zu übernehmen.");
});

byId("import-button").addEventListener("click", () => byId("import-rules").click());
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
    message("Regeln in den Entwurf übernommen.");
  } catch (error) {
    message(error.message, true);
  } finally {
    event.target.value = "";
  }
});

byId("run-preview").addEventListener("click", async event => {
  event.target.disabled = true;
  try {
    const result = await request("/settings/preview", "POST", {
      settings: draft(),
      searchTitle: byId("preview-title").value.trim(),
      tvdbId: byId("preview-id").value.trim(),
      season: numberOrNull("preview-season"),
      episode: numberOrNull("preview-episode"),
      releaseTitle: byId("preview-release").value.trim()
    });
    byId("search-result").textContent = result.search ?? "Keine passende Suchregel";
    byId("release-result").textContent = result.release ?? "Keine passende Umbenennungsregel";
    message("Vorschau für den aktuellen Entwurf berechnet.");
  } catch (error) {
    byId("search-result").textContent = "–";
    byId("release-result").textContent = "–";
    message(error.message, true);
  } finally {
    event.target.disabled = false;
  }
});

byId("save").addEventListener("click", async event => {
  event.target.disabled = true;
  try {
    const result = await request("/settings/api", "PUT", draft());
    byId("effective-backend").textContent = result.effectivePrimaryHost || "PCJones";
    showRule(selected);
    message("Einstellungen gespeichert.");
  } catch (error) {
    message(error.message, true);
  } finally {
    event.target.disabled = false;
  }
});

request("/settings/api").then(result => {
  byId("backend").value = result.settings.primaryTitleApiHost ?? "";
  byId("backend").placeholder = result.configuredPrimaryHost ?? "";
  byId("effective-backend").textContent = result.effectivePrimaryHost || "PCJones";
  if (result.sabnzbdAutoExport) {
    byId("sabnzbd-info").textContent =
      "Der automatische Export in den gemeinsamen Scripts-Ordner ist konfiguriert. Wähle das Skript einmal für deine Sonarr-Kategorie in SABnzbd.";
  }
  rules = result.settings.rules;
  showRule(rules.length ? 0 : -1);
  byId("editor").hidden = false;
  byId("save").disabled = false;
  message("");
}).catch(error => message(error.message, true));

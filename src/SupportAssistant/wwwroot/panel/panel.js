"use strict";

const $ = (id) => document.getElementById(id);
const statusText = { Pending: "Sırada bekliyor", Processing: "İşleniyor", Ready: "Hazır", Failed: "Hata" };

// Text only ever enters the page through textContent. File names, questions and answers come
// from other people and must not be able to run code in the session of the business.
function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text) node.textContent = text;
  return node;
}

async function api(method, path, body) {
  const headers = {};
  if (method !== "GET") {
    // Fetched every time, because the token changes with login and logout.
    headers["X-CSRF-TOKEN"] = (await api("GET", "/api/auth/csrf")).token;
  }
  if (body && !(body instanceof FormData)) {
    headers["Content-Type"] = "application/json";
    body = JSON.stringify(body);
  }

  const response = await fetch(path, { method, headers, body });
  if (response.status === 401 && !path.startsWith("/api/auth/")) {
    // The session ended in the meantime.
    showLogin();
  }

  const content = response.headers.get("Content-Type")?.includes("json") ? await response.json() : null;
  if (!response.ok) {
    throw Object.assign(new Error(content?.detail ?? "İşlem tamamlanamadı. Lütfen tekrar deneyin."), { status: response.status });
  }
  return content;
}

// Runs an action of the user and reports the result next to the button that was used.
async function run(container, action, success = "") {
  const status = container.querySelector(".status");
  const button = container.querySelector("button:not(.link, .quiet)");
  status.className = "status";
  status.textContent = "";
  button.disabled = true;
  try {
    await action();
    status.classList.add("success");
    status.textContent = success;
  } catch (error) {
    status.classList.add("error");
    status.textContent = error instanceof TypeError ? "Sunucuya ulaşılamadı." : error.message;
  } finally {
    button.disabled = false;
  }
}

// --- Account ---

function showLogin() {
  clearTimeout(documentTimer);
  document.querySelector("support-assistant")?.remove();
  $("panel").hidden = $("account").hidden = true;
  $("auth").hidden = false;
}

async function showPanel() {
  const { email } = await api("GET", "/api/auth/me");
  $("email").textContent = email;
  $("auth").hidden = true;
  $("panel").hidden = $("account").hidden = false;
  await Promise.all([loadDocuments(), loadBot(), loadQuestions()]);
}

for (const [id, path] of [["login-form", "/api/auth/login"], ["register-form", "/api/auth/register"]]) {
  $(id).addEventListener("submit", (event) => {
    event.preventDefault();
    const form = event.target;
    run(form, async () => {
      await api("POST", path, Object.fromEntries(new FormData(form)));
      form.reset();
      await showPanel();
    });
  });
}

for (const button of document.querySelectorAll("[data-show]")) {
  button.addEventListener("click", () => {
    $("login-form").hidden = $("register-form").hidden = true;
    $(button.dataset.show).hidden = false;
    $(button.dataset.show).querySelector("input").focus();
  });
}

$("logout").addEventListener("click", async () => {
  await api("POST", "/api/auth/logout");
  // A reload also removes the data of this account from the page.
  location.reload();
});

// --- Documents ---

let documentTimer;

async function loadDocuments() {
  clearTimeout(documentTimer);
  const documents = await api("GET", "/api/documents");
  $("documents").replaceChildren(...documents.map(documentRow));
  if (documents.length === 0) {
    $("documents").append(element("li", "empty", "Henüz belge yok. İlk belgenizi yukarıdan yükleyin."));
  }
  if (documents.some((d) => d.status === "Pending" || d.status === "Processing")) {
    documentTimer = setTimeout(() => loadDocuments().catch(console.error), 1500);
  }
}

function documentRow(doc) {
  const row = element("li", "document");
  const info = element("div");
  const size = `${Math.max(1, Math.round(doc.sizeBytes / 1024)).toLocaleString("tr")} KB`;
  info.append(
    element("strong", "", doc.fileName),
    element("span", doc.status === "Failed" ? "detail failed" : "detail",
      [size, statusText[doc.status], doc.error].filter(Boolean).join(" · ")));

  const remove = element("button", "quiet", "Sil");
  remove.type = "button";
  remove.setAttribute("aria-label", `${doc.fileName} belgesini sil`);
  remove.addEventListener("click", () => {
    if (confirm(`"${doc.fileName}" silinsin mi? Bot artık bu belgeyi kullanamaz.`)) {
      run($("upload-form").parentElement, async () => {
        await api("DELETE", `/api/documents/${doc.id}`);
        await loadDocuments();
      }, "Belge silindi.");
    }
  });
  row.append(info, remove);
  return row;
}

$("upload-form").addEventListener("submit", (event) => {
  event.preventDefault();
  const form = event.target;
  run(form.parentElement, async () => {
    await api("POST", "/api/documents", new FormData(form));
    form.reset();
    await loadDocuments();
  }, "Belge yüklendi.");
});

// --- Bot ---

let botId;

async function loadBot() {
  const bot = await api("GET", "/api/panel/bot");
  botId = bot.publicId;
  const fields = $("bot-form").elements;
  fields.botName.value = bot.botName;
  fields.welcomeMessage.value = bot.welcomeMessage;
  fields.allowedOrigins.value = bot.allowedOrigins.join("\n");
  $("embed-code").textContent = `<script src="${location.origin}/widget.js" data-bot="${botId}" defer></` + "script>";
  startWidget();
}

// The real widget, so the business sees exactly what its visitors will see.
function startWidget() {
  document.querySelector("support-assistant")?.remove();
  const script = element("script");
  script.src = "/widget.js";
  script.dataset.bot = botId;
  document.body.append(script);
  script.addEventListener("load", () => script.remove());
}

$("bot-form").addEventListener("submit", (event) => {
  event.preventDefault();
  const fields = event.target.elements;
  run(event.target, async () => {
    const saved = await api("PUT", "/api/panel/bot", {
      botName: fields.botName.value,
      welcomeMessage: fields.welcomeMessage.value,
      allowedOrigins: fields.allowedOrigins.value.split("\n"),
    });
    fields.allowedOrigins.value = saved.allowedOrigins.join("\n");
    startWidget();
  }, "Kaydedildi.");
});

$("copy").addEventListener("click", (event) =>
  run(event.target.parentElement, async () => {
    try {
      await navigator.clipboard.writeText($("embed-code").textContent);
    } catch {
      throw new Error("Tarayıcı kopyalamaya izin vermedi. Kodu seçip elle kopyalayın.");
    }
  }, "Kopyalandı."));

// --- Questions ---

async function loadQuestions() {
  const onlyUnanswered = $("unanswered").checked;
  const questions = await api("GET", `/api/panel/questions?unanswered=${onlyUnanswered}`);
  $("questions").replaceChildren(...questions.map((turn) => {
    const row = element("li");
    row.append(
      element("strong", "", turn.question),
      element("span", turn.answered ? "detail" : "detail failed", turn.answer),
      element("span", "detail", new Date(turn.createdAt).toLocaleString("tr")));
    return row;
  }));
  if (questions.length === 0) {
    $("questions").append(element("li", "empty", onlyUnanswered ? "Cevaplanamayan soru yok." : "Henüz soru sorulmadı."));
  }
}

$("unanswered").addEventListener("change", () => loadQuestions().catch(console.error));
$("refresh").addEventListener("click", () => loadQuestions().catch(console.error));

showPanel().catch((error) => {
  if (error.status !== 401) console.error(error);
  showLogin();
});

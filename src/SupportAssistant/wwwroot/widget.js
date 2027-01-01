// Chat widget. Usage: <script src="https://HOST/widget.js" data-bot="PUBLIC_BOT_ID" defer></script>
(() => {
  "use strict";

  // Only available while the script runs for the first time, so it is read before anything else.
  const script = document.currentScript;
  const botId = script.dataset.bot;
  const api = `${new URL(script.src).origin}/api/widget/${encodeURIComponent(botId)}`;

  const css = `
    :host { all: initial; }
    * { box-sizing: border-box; font-family: system-ui, -apple-system, "Segoe UI", sans-serif; }
    [hidden] { display: none !important; }
    button { cursor: pointer; }
    :focus-visible { outline: 3px solid #e3a72f; outline-offset: 2px; }

    .launcher {
      position: fixed; right: 20px; bottom: 20px; z-index: 2147483000;
      min-height: 52px; padding: 0 22px; border: 0; border-radius: 26px;
      background: #1d4e89; color: #fff; font-size: 16px; font-weight: 600;
      box-shadow: 0 6px 20px rgb(16 32 56 / .28);
    }
    .launcher:hover { background: #163d6c; }

    .panel {
      position: fixed; right: 20px; bottom: 84px; z-index: 2147483000;
      display: flex; flex-direction: column;
      width: 380px; height: min(580px, calc(100dvh - 104px));
      background: #fff; color: #17212f; border-radius: 14px; overflow: hidden;
      box-shadow: 0 16px 48px rgb(16 32 56 / .3); font-size: 15px; line-height: 1.5;
    }
    header { display: flex; align-items: center; gap: 12px; padding: 12px 12px 12px 18px; background: #1d4e89; color: #fff; }
    h2 { flex: 1; margin: 0; font-size: 16px; font-weight: 600; overflow-wrap: anywhere; }
    .close { width: 40px; height: 40px; border: 0; border-radius: 8px; background: none; color: #fff; font-size: 24px; line-height: 1; }
    .close:hover { background: rgb(255 255 255 / .16); }

    .messages { flex: 1; overflow-y: auto; padding: 16px; display: flex; flex-direction: column; gap: 12px; }
    .message { max-width: 88%; padding: 10px 14px; border-radius: 12px; white-space: pre-wrap; overflow-wrap: anywhere; }
    .bot { align-self: flex-start; background: #eef2f7; border-bottom-left-radius: 3px; }
    .visitor { align-self: flex-end; background: #1d4e89; color: #fff; border-bottom-right-radius: 3px; }
    .error { align-self: flex-start; background: #fdecea; color: #8a1c12; }

    details { align-self: flex-start; max-width: 88%; margin-top: -6px; font-size: 14px; }
    summary { cursor: pointer; padding: 6px 4px; color: #1d4e89; font-weight: 600; }
    .source { margin: 4px 0 8px; padding: 2px 0 2px 12px; border-left: 3px solid #e3a72f; overflow-wrap: anywhere; }
    .source strong { display: block; font-weight: 600; }
    .source span { color: #48566a; white-space: pre-wrap; }

    form { display: flex; gap: 8px; padding: 12px 12px 6px; border-top: 1px solid #d9e0e9; }
    input { flex: 1; min-width: 0; height: 44px; padding: 0 12px; border: 1px solid #8593a6; border-radius: 8px; background: #fff; color: #17212f; font-size: 16px; }
    form button { height: 44px; padding: 0 16px; border: 0; border-radius: 8px; background: #1d4e89; color: #fff; font-size: 15px; font-weight: 600; }
    form button:disabled { background: #6b7a8f; cursor: default; }
    .notice { margin: 0; padding: 0 14px 12px; color: #566377; font-size: 12px; }

    @media (max-width: 480px) {
      .panel { inset: 0; width: auto; height: auto; border-radius: 0; }
      /* The chat fills the screen here, so the launcher would cover the send button. */
      .launcher[aria-expanded="true"] { display: none; }
    }
  `;

  // Text only ever enters the page through textContent, so answers, documents and
  // settings cannot inject HTML into the website of the business.
  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  function build(settings) {
    const host = document.createElement("support-assistant");
    // The shadow root keeps the styles of the website out of the widget and the other way round.
    const root = host.attachShadow({ mode: "open" });
    // Unlike a <style> element, this also works on websites that forbid inline styles.
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(css);
    root.adoptedStyleSheets = [sheet];

    const launcher = element("button", "launcher", "Soru sor");
    launcher.type = "button";
    launcher.setAttribute("aria-expanded", "false");
    launcher.setAttribute("aria-controls", "panel");

    const panel = element("section", "panel");
    panel.id = "panel";
    panel.hidden = true;
    panel.setAttribute("role", "dialog");
    panel.setAttribute("aria-labelledby", "title");

    const header = element("header");
    const title = element("h2", "", settings.botName);
    title.id = "title";
    const close = element("button", "close", "×");
    close.type = "button";
    close.setAttribute("aria-label", "Sohbeti kapat");
    header.append(title, close);

    const messages = element("div", "messages");
    // Screen readers announce new messages without moving the focus.
    messages.setAttribute("role", "log");
    messages.setAttribute("aria-live", "polite");
    messages.tabIndex = 0;
    messages.setAttribute("aria-label", "Mesajlar");
    messages.append(element("div", "message bot", settings.welcomeMessage));

    const form = element("form");
    const input = element("input");
    input.type = "text";
    input.maxLength = 500;
    input.placeholder = "Sorunuzu yazın";
    input.autocomplete = "off";
    input.setAttribute("aria-label", "Sorunuz");
    const send = element("button", "", "Gönder");
    form.append(input, send);

    const notice = element("p", "notice",
      "Cevapları yapay zekâ hazırlar, hatalı olabilir. Sorularınız 30 gün saklanır; kişisel bilgi yazmayın.");

    panel.append(header, messages, form, notice);
    root.append(panel, launcher);
    document.body.append(host);

    let conversationId = null;

    function setOpen(open) {
      panel.hidden = !open;
      launcher.setAttribute("aria-expanded", String(open));
      (open ? input : launcher).focus();
    }

    function show(...nodes) {
      messages.append(...nodes);
      messages.scrollTop = messages.scrollHeight;
    }

    function sourceList(sources) {
      const details = element("details");
      details.append(element("summary", "", `Kaynaklar (${sources.length})`));
      for (const source of sources) {
        const item = element("div", "source");
        const place = [source.document, source.heading, source.pageNumber && `sayfa ${source.pageNumber}`];
        item.append(element("strong", "", place.filter(Boolean).join(" › ")), element("span", "", source.text));
        details.append(item);
      }
      return details;
    }

    async function ask(question) {
      if (!question || send.disabled) return;
      input.value = "";
      send.disabled = true;
      const waiting = element("div", "message bot", "Belgelere bakıyorum…");
      show(element("div", "message visitor", question), waiting);

      try {
        const response = await fetch(`${api}/chat`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          // The widget needs no login, so cookies stay out of it.
          credentials: "omit",
          body: JSON.stringify({ conversationId, question }),
        });
        const body = await response.json();
        if (!response.ok) throw new Error(body.detail);
        conversationId = body.conversationId;
        waiting.remove();
        show(element("div", "message bot", body.answer));
        if (body.sources.length > 0) show(sourceList(body.sources));
      } catch (error) {
        waiting.remove();
        // Browser errors such as "Failed to fetch" are English and do not help a visitor.
        const message = error instanceof TypeError || error instanceof SyntaxError ? "" : error.message;
        show(element("div", "message error", message || "Bağlantı kurulamadı. Lütfen tekrar deneyin."));
        // Lets the visitor try again without typing the question a second time.
        input.value = question;
      } finally {
        send.disabled = false;
        input.focus();
      }
    }

    launcher.addEventListener("click", () => setOpen(panel.hidden));
    close.addEventListener("click", () => setOpen(false));
    panel.addEventListener("keydown", (event) => {
      if (event.key === "Escape") setOpen(false);
    });
    form.addEventListener("submit", (event) => {
      event.preventDefault();
      ask(input.value.trim());
    });
    // Lets a page offer example questions, as the demo page does.
    document.addEventListener("support-assistant:ask", (event) => {
      if (!host.isConnected) return;
      setOpen(true);
      ask(String(event.detail).slice(0, 500));
    });
  }

  fetch(`${api}/`, { credentials: "omit" })
    .then((response) => (response.ok ? response.json() : Promise.reject(new Error(`HTTP ${response.status}`))))
    .then(build)
    // No half-working button on the website; the console tells the owner why.
    .catch((error) => console.warn("Support Assistant yüklenemedi. Bot kimliğini ve izinli siteleri kontrol edin.", error));
})();

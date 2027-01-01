"use strict";

for (const button of document.querySelectorAll(".examples button")) {
  button.addEventListener("click", () =>
    document.dispatchEvent(new CustomEvent("support-assistant:ask", { detail: button.textContent })));
}

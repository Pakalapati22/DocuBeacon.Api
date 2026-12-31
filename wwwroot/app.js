const $ = (id) => document.getElementById(id);

const dropzone = $("dropzone");
const fileInput = $("file-input");
const messages = $("messages");
const question = $("question");
const askButton = $("ask");

const OFFLINE = "Can't reach DocuBeacon. Check that the server is still running.";

/** Creates an element. Text always goes through textContent, so document text is never parsed as HTML. */
function el(tag, className = "", text = "") {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text) node.textContent = text;
  return node;
}

function button(className, text, onClick) {
  const node = el("button", className, text);
  node.type = "button";
  node.addEventListener("click", onClick);
  return node;
}

const plural = (count, noun) => `${count} ${noun}${count === 1 ? "" : "s"}`;

function errorMessage(status, body) {
  try {
    const { detail, title } = JSON.parse(body);
    if (detail || title) return detail || title;
  } catch {
    // The body is not JSON, so use the general message.
  }
  return `Something went wrong (error ${status}). Try again.`;
}

async function send(url, options) {
  let response;
  try {
    response = await fetch(url, options);
  } catch {
    throw new Error(OFFLINE);
  }
  const body = await response.text();
  if (!response.ok) throw Object.assign(new Error(errorMessage(response.status, body)), { status: response.status });
  return body;
}

const getJson = async (url) => JSON.parse(await send(url));

/* Documents */

async function refreshDocuments() {
  const list = $("documents");
  const empty = $("documents-empty");
  try {
    const documents = await getJson("/documents");
    list.replaceChildren(...documents.map(documentRow));
    $("document-total").textContent = documents.length || "";
    empty.textContent = "Nothing here yet.";
    empty.hidden = documents.length > 0;
  } catch (error) {
    empty.textContent = error.message;
    empty.hidden = false;
  }
}

function documentRow(doc) {
  const name = doc.fileName ?? "Text added through the API";
  const row = el("li");
  const remove = button("dismiss", "×", () => confirmRemoval(row, doc, name));
  remove.title = "Remove";
  remove.setAttribute("aria-label", `Remove ${name}`);
  row.append(el("span", "document-name", name), el("span", "document-chunks", plural(doc.chunks, "chunk")), remove);
  return row;
}

/** Asks inside the row before removing, because the only way back is to upload the file again. */
function confirmRemoval(row, doc, name) {
  const original = [...row.childNodes];
  const message = el("p", "", `Remove ${name}?`);
  message.setAttribute("role", "status");
  const remove = button("remove", "Remove", async () => {
    remove.disabled = true;
    try {
      await send(`/documents/${doc.id}`, { method: "DELETE" });
    } catch (error) {
      // 404 means that it's already gone, for example removed in another tab.
      if (error.status !== 404) {
        message.textContent = error.message;
        remove.disabled = false;
        return;
      }
    }
    await refreshDocuments();
    fileInput.focus({ preventScroll: true }); // The focused button is gone, so keep keyboard users in this panel.
  });
  const cancel = button("", "Cancel", () => {
    row.classList.remove("confirming");
    row.replaceChildren(...original);
    row.querySelector(".dismiss").focus();
  });
  const actions = el("div", "confirm-actions");
  actions.append(remove, cancel);
  row.classList.add("confirming");
  row.replaceChildren(message, actions);
  cancel.focus();
}

/* Uploads: one request per file, one at a time, so each file gets its own progress and result. */

const uploadQueue = [];
let uploading = false;

function addFiles(files) {
  for (const file of files) {
    const item = el("li", "upload");
    const top = el("div", "upload-top");
    const status = el("div", "upload-status", "Waiting");
    const bar = el("div", "bar");
    bar.append(el("i"));
    top.append(el("span", "upload-name", file.name));
    item.append(top, status, bar);
    $("uploads").append(item);
    uploadQueue.push({ file, item, top, status, bar });
  }
  processUploads();
}

async function processUploads() {
  if (uploading) return;
  uploading = true;
  while (uploadQueue.length > 0) {
    const upload = uploadQueue.shift();
    try {
      const result = await sendPdf(upload);
      const [file] = result.files;
      upload.status.textContent =
        `${file.replaced ? "Replaced earlier version" : "Added"}: ${plural(file.pages, "page")}, ${plural(file.chunksStored, "chunk")}`;
      setTimeout(() => upload.item.remove(), 6000);
      await refreshDocuments();
    } catch (error) {
      upload.item.classList.add("failed");
      upload.status.textContent = error.message;
      const dismiss = button("dismiss", "×", () => upload.item.remove());
      dismiss.setAttribute("aria-label", `Dismiss ${upload.file.name}`);
      upload.top.append(dismiss);
    }
    upload.bar.remove();
  }
  uploading = false;
}

/** Uses XMLHttpRequest because fetch does not report upload progress. */
function sendPdf({ file, status, bar }) {
  return new Promise((resolve, reject) => {
    const form = new FormData();
    form.append("files", file);

    const request = new XMLHttpRequest();
    request.open("POST", "/documents/pdf");
    status.textContent = "Uploading";
    request.upload.addEventListener("progress", (event) => {
      if (event.lengthComputable) bar.firstChild.style.width = `${(event.loaded / event.total) * 100}%`;
    });
    request.upload.addEventListener("load", () => {
      status.textContent = "Reading and indexing";
      bar.firstChild.style.width = "";
      bar.classList.add("busy");
    });
    request.addEventListener("load", () => {
      if (request.status === 200) resolve(JSON.parse(request.responseText));
      else reject(new Error(errorMessage(request.status, request.responseText)));
    });
    request.addEventListener("error", () =>
      reject(new Error("The upload was interrupted. The file may be too large, or the server may have stopped.")));
    request.send(form);
  });
}

fileInput.addEventListener("change", () => {
  addFiles(fileInput.files);
  fileInput.value = ""; // Lets the same file be chosen again.
});

// Files can be dropped anywhere on the page, which also stops the browser from opening a missed drop.
const hasFiles = (event) => event.dataTransfer?.types.includes("Files");
let dragDepth = 0;

function setDragDepth(depth) {
  dragDepth = depth;
  document.body.classList.toggle("dragging", depth > 0);
}

window.addEventListener("dragenter", (event) => { if (hasFiles(event)) setDragDepth(dragDepth + 1); });
window.addEventListener("dragleave", (event) => { if (hasFiles(event)) setDragDepth(Math.max(0, dragDepth - 1)); });
window.addEventListener("dragover", (event) => { if (hasFiles(event)) event.preventDefault(); });
window.addEventListener("drop", (event) => {
  if (!hasFiles(event)) return;
  event.preventDefault();
  setDragDepth(0);
  addFiles(event.dataTransfer.files);
});

/* Questions */

let asking = false;

function updateComposer() {
  askButton.disabled = asking || !question.value.trim();
  question.style.height = "auto";
  question.style.height = `${question.scrollHeight}px`;
}

async function ask(text, answer) {
  asking = true;
  updateComposer();
  answer.replaceChildren(el("p", "pending", "Searching your documents and writing an answer"));
  try {
    renderAnswer(answer, await getJson(`/ask?q=${encodeURIComponent(text)}`));
  } catch (error) {
    const box = el("div", "error");
    const retry = el("button", "", "Try again");
    retry.type = "button";
    retry.addEventListener("click", () => { if (!asking) ask(text, answer); });
    box.append(el("p", "", error.message), retry);
    answer.replaceChildren(box);
  }
  asking = false;
  updateComposer();
}

function renderAnswer(container, { answer, sources }) {
  const cards = sources.map(sourceCard);
  const text = el("div", "answer-text");

  // Turn [1] and [1, 2] into buttons that open the source. Leave numbers without a source as plain text.
  for (const part of answer.trim().split(/(\[\d+(?:\s*,\s*\d+)*\])/)) {
    const numbers = /^\[[\d\s,]+\]$/.test(part) ? part.match(/\d+/g).map(Number) : [];
    if (numbers.length > 0 && numbers.every((n) => cards[n - 1])) {
      text.append(...numbers.map((n) => citation(n, sources[n - 1], cards[n - 1])));
    } else {
      text.append(part);
    }
  }

  container.replaceChildren(text);
  if (cards.length > 0) {
    const section = el("section", "sources");
    section.append(el("h3", "", "Sources"), ...cards);
    container.append(section);
  }
}

function sourceLabel({ fileName, page }) {
  return fileName ? `${fileName}, page\u00a0${page}` : "Text added through the API";
}

function citation(number, source, card) {
  const button = el("button", "cite", String(number));
  button.type = "button";
  button.title = sourceLabel(source);
  button.setAttribute("aria-label", `Source ${number}: ${sourceLabel(source)}`);
  button.addEventListener("click", () => {
    card.open = true;
    card.scrollIntoView({ block: "nearest", behavior: "smooth" });
    card.querySelector("summary").focus({ preventScroll: true });
  });
  card.classList.add("cited");
  return button;
}

function sourceCard(source, index) {
  const card = el("details", "source");
  const summary = el("summary");
  const score = el("span", "source-score", `Score ${source.score.toFixed(2)}`);
  score.title = "Cosine similarity to your question. 1.00 is the closest match.";
  summary.append(el("span", "source-number", String(index + 1)), el("span", "source-name", sourceLabel(source)), score);
  card.append(summary, el("div", "source-text", source.text));
  return card;
}

$("composer").addEventListener("submit", (event) => {
  event.preventDefault();
  const text = question.value.trim();
  if (!text || asking) return;

  $("welcome")?.remove();
  const exchange = el("article", "exchange");
  const answer = el("div", "answer");
  exchange.append(el("h2", "", text), answer);
  messages.append(exchange);

  question.value = "";
  ask(text, answer);
  exchange.scrollIntoView({ block: "start", behavior: "smooth" });
});

question.addEventListener("input", updateComposer);
question.addEventListener("keydown", (event) => {
  // isComposing: Enter also confirms a word in Japanese or Chinese input, and that must not send.
  if (event.key === "Enter" && !event.shiftKey && !event.isComposing) {
    event.preventDefault();
    $("composer").requestSubmit();
  }
});

updateComposer();
refreshDocuments();
